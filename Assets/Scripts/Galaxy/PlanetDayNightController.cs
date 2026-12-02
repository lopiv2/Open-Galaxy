using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Day/night authority on planets: drives the Directional Light for real
// (intensity + color + rotation), follows/hides the Tatooine-style suns,
// shows a moon + stars at night and darkens the fog after the cloud deck.
[DefaultExecutionOrder(-5)]
public class PlanetDayNightController : MonoBehaviour
{
    public static PlanetDayNightController Instance;

    [System.Serializable]
    public class TimeSettings
    {
        public bool isCycle;
        public float timeOfDay; // 0..1 (0=midnight, 0.25=sunrise, 0.5=noon, 0.75=sunset)
        public float dayLengthSeconds = 600f;
        public int timeSeed;
    }

    private TimeSettings settings;
    private Scene scene;
    private float cycleOffsetSeconds;

    private GameObject moonGO;
    private LensFlareComponentSRP moonFlare;
    private Material moonMat;
    private GameObject starfield;
    private readonly List<GameObject> sunGOs = new List<GameObject>();

    // Last computed daylight 1=day, 0=night. Weather reads this if needed.
    public float Daylight { get; private set; } = 1f;
    public float SunElevation { get; private set; } = 1f;
    // 0..1 cycle position (0=medianoche, 0.25=amanecer, 0.5=mediodía).
    public float CurrentTimeOfDay
    {
        get { return settings != null ? Mathf.Repeat(settings.timeOfDay, 1f) : 0.5f; }
    }

    public void ApplySettings(TimeSettings newSettings, Scene sceneRef)
    {
        settings = newSettings ?? new TimeSettings();
        scene = sceneRef;

        int seed = settings.timeSeed != 0 ? settings.timeSeed : 0;
        cycleOffsetSeconds = 0f;
        if (settings.isCycle && seed != 0)
        {
            UnityEngine.Random.InitState(seed);
            cycleOffsetSeconds = UnityEngine.Random.Range(0f, Mathf.Max(1f, settings.dayLengthSeconds));
        }

        CacheSceneRefs();
        EnsureMoon();
        EnsureSkyboxClone();
        StormDim = 0f;
        ApplyFrame();
    }

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (moonGO != null) Destroy(moonGO);
        moonGO = null;
        moonFlare = null;
        moonMat = null;
        sunGOs.Clear();
        if (skyboxClone != null)
        {
            // Hand back the shared asset before the exit routine sets space.
            if (RenderSettings.skybox == skyboxClone)
                RenderSettings.skybox = originalSkybox;
            Destroy(skyboxClone);
            skyboxClone = null;
            originalSkybox = null;
        }
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (settings == null || scene == null) return;

        if (settings.isCycle && settings.dayLengthSeconds > 1f)
        {
            // Scaled time: the cycle freezes while paused (timeScale 0).
            float t = (Time.time + cycleOffsetSeconds) % settings.dayLengthSeconds / settings.dayLengthSeconds;
            settings.timeOfDay = t;
        }
    }

    void LateUpdate()
    {
        if (settings == null || scene == null) return;
        ApplyFrame();
    }

    public void ApplyNow() => ApplyFrame();

    private void ApplyFrame()
    {
        if (settings == null || scene == null) return;
        if (scene.sceneLightGO == null)
            scene.sceneLightGO = GameObject.Find("Directional Light");
        if (scene.sceneLightGO != null && scene.sceneLight == null)
            scene.sceneLight = scene.sceneLightGO.GetComponent<Light>();
        if (scene.sceneLightGO != null && scene.lensFlare == null)
            scene.lensFlare = scene.sceneLightGO.GetComponent<LensFlareComponentSRP>();

        float tod = Mathf.Repeat(settings.timeOfDay, 1f);

        // Sun path: elevation -1..1, azimuth rotates east->west.
        float sunEl = Mathf.Sin((tod - 0.25f) * Mathf.PI * 2f);
        float az = tod * Mathf.PI * 2f;
        float cosEl = Mathf.Cos(Mathf.Asin(Mathf.Clamp(sunEl, -1f, 1f)));
        Vector3 sunDir = new Vector3(Mathf.Cos(az) * cosEl, sunEl, Mathf.Sin(az) * cosEl).normalized;
        SunElevation = sunEl;

        // Daylight factor with soft terminator. NOTE: do NOT use
        // Mathf.SmoothStep(from, to, t) here: this Unity build evaluates it as
        // from + (to-from)*Hermite(Clamp01(t)) (raw t, not normalized), which
        // is only correct for the [0,1] range. Manual normalize + Hermite:
        float d = Mathf.Clamp01((sunEl + 0.08f) / 0.26f);
        d = d * d * (3f - 2f * d);
        Daylight = d;

        // Light rotation: shine from sun toward origin.
        if (scene.sceneLightGO != null)
        {
            scene.sceneLightGO.transform.position = Vector3.zero;
            if (sunDir.sqrMagnitude > 0.001f)
                scene.sceneLightGO.transform.rotation = Quaternion.LookRotation(-sunDir);
        }

        // Intensity + color (THIS was missing before: SetLighting never touched Light.intensity).
        float intensity = Mathf.Lerp(0.07f, 1.15f, d);
        Color dayCol = new Color(1f, 0.97f, 0.92f);
        Color nightCol = new Color(0.42f, 0.52f, 0.85f);
        Color col = Color.Lerp(nightCol, dayCol, d);
        // Golden hour tint near horizon (wide band so dawn/dusk read clearly).
        float horizonBand = Mathf.Clamp01(1f - Mathf.Abs(sunEl) / 0.45f) * Mathf.Clamp01(d + 0.15f);
        col = Color.Lerp(col, new Color(1f, 0.52f, 0.26f), horizonBand * 0.65f);

        // Sandstorms choke the sun a bit even at day (weather multiplies further).
        if (scene.sceneLight != null)
        {
            scene.sceneLight.intensity = intensity;
            scene.sceneLight.color = col;
        }

        // Sun flare follows daylight, off at night.
        if (scene.lensFlare != null)
        {
            scene.lensFlare.enabled = d > 0.02f;
            scene.lensFlare.intensity = Mathf.Lerp(0f, 1.4f, d);
        }

        UpdateSuns(sunDir, d);
        UpdateMoon(-sunDir, 1f - d);
        UpdateStars(d);
        ApplyNightFog(d, horizonBand);
        ApplySkyboxTint(d, horizonBand);
    }

    // --- Skybox day/night tint -------------------------------------------
    // Planet skyboxes (Skybox/Cubemap) expose _Tint + _Exposure but nothing
    // ever drove them, so the sky stayed blue at midnight. We clone the
    // material once (never mutate the shared Resources asset) and scale it
    // with the daylight factor.
    private Material skyboxClone;
    private Material originalSkybox;
    private Color skyTintDay = new Color(0.5f, 0.5f, 0.5f, 0.5f);
    private float skyExposureDay = 1f;

    private void EnsureSkyboxClone()
    {
        Material current = RenderSettings.skybox;
        if (current == null) return;
        if (skyboxClone != null && current == skyboxClone) return;
        // Stale clone from a previous run: drop it, re-clone from the asset.
        if (skyboxClone != null)
        {
            Destroy(skyboxClone);
            skyboxClone = null;
        }
        originalSkybox = current;
        skyboxClone = new Material(current);
        skyboxClone.name = current.name + "_DayNightClone";
        if (skyboxClone.HasProperty("_Tint")) skyTintDay = skyboxClone.GetColor("_Tint");
        if (skyboxClone.HasProperty("_Exposure")) skyExposureDay = skyboxClone.GetFloat("_Exposure");
        RenderSettings.skybox = skyboxClone;
    }

    private void ApplySkyboxTint(float daylight, float horizonBand)
    {
        if (skyboxClone == null) EnsureSkyboxClone();
        if (skyboxClone == null) return;
        float n = 1f - daylight;
        Color nightTint = new Color(skyTintDay.r * 0.16f, skyTintDay.g * 0.20f, skyTintDay.b * 0.42f, skyTintDay.a);
        Color tint = Color.Lerp(skyTintDay, nightTint, n * 0.92f);
        // Golden-hour kiss near sunrise/sunset (strong enough to read).
        tint = Color.Lerp(tint,
            new Color(skyTintDay.r * 1.15f, skyTintDay.g * 0.70f, skyTintDay.b * 0.48f, skyTintDay.a),
            horizonBand * 0.6f);
        if (skyboxClone.HasProperty("_Tint")) skyboxClone.SetColor("_Tint", tint);
        if (skyboxClone.HasProperty("_Exposure"))
            skyboxClone.SetFloat("_Exposure", Mathf.Lerp(skyExposureDay, skyExposureDay * 0.35f, n) * (1f - horizonBand * 0.1f));
    }

    // Called by PlanetWeatherController (runs later) so storms darken the
    // sky on top of the day/night base, which is re-applied every frame.
    public void ApplyStormDarkening(float amount)
    {
        if (skyboxClone == null) return;
        amount = Mathf.Clamp01(amount);
        if (amount <= 0.001f) return;
        if (skyboxClone.HasProperty("_Exposure"))
            skyboxClone.SetFloat("_Exposure", skyboxClone.GetFloat("_Exposure") * (1f - 0.55f * amount));
        if (skyboxClone.HasProperty("_Tint"))
        {
            Color c = skyboxClone.GetColor("_Tint");
            skyboxClone.SetColor("_Tint", Color.Lerp(c, c * new Color(0.92f, 0.70f, 0.50f, 1f), amount * 0.7f));
        }
    }

    private void CacheSceneRefs()
    {
        sunGOs.Clear();
        // Suns spawned by GalaxySunFunctions are named sun_<planet>_<i>.
        foreach (var go in GameObject.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
        {
            if (go != null && go.name.StartsWith("sun_"))
                sunGOs.Add(go);
        }
        if (starfield == null)
            starfield = GameObject.Find("starfield");
    }

    // Dim factor set by PlanetWeatherController (sandstorm brownout hides suns).
    public float StormDim { get; set; }

    private readonly List<Vector3> sunOffsets = new List<Vector3>();

    private void UpdateSuns(Vector3 sunDir, float daylight)
    {
        if (sunGOs.Count > 0)
        {
            // System change replaces the sun objects: drop dead refs so the
            // new suns are re-cached (and re-separated) below.
            bool anyAlive = false;
            foreach (var s in sunGOs) if (s != null) { anyAlive = true; break; }
            if (!anyAlive) { sunGOs.Clear(); sunOffsets.Clear(); }
        }

        if (sunGOs.Count == 0)
        {
            // Lazy re-cache (suns spawn after us on entry).
            foreach (var go in GameObject.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
            {
                if (go != null && go.name.StartsWith("sun_") && !sunGOs.Contains(go))
                    sunGOs.Add(go);
            }
            if (sunGOs.Count == 0)
            {
                // No suns in the scene (e.g. direct planet entry without a
                // system change): spawn this planet's suns from JSON.
                if (scene != null && !string.IsNullOrEmpty(scene.currentLocation))
                {
                    GalaxySunFunctions.SpawnSunsForSystem(scene.currentLocation);
                    foreach (var go in GameObject.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
                    {
                        if (go != null && go.name.StartsWith("sun_") && !sunGOs.Contains(go))
                            sunGOs.Add(go);
                    }
                }
                if (sunGOs.Count == 0) return;
            }
            sunOffsets.Clear();
        }

        Camera cam = Camera.main;
        Vector3 anchor = cam != null ? cam.transform.position : Vector3.zero;

        // Primary sun follows the day cycle; the others (Tatooine's binary
        // twin) keep their angular separation as a rigid offset.
        const float SunDistance = 21000f;
        if (sunOffsets.Count != sunGOs.Count)
        {
            sunOffsets.Clear();
            Vector3 p0 = sunGOs[0] != null ? sunGOs[0].transform.position : anchor;
            for (int i = 0; i < sunGOs.Count; i++)
            {
                if (sunGOs[i] == null) { sunOffsets.Add(Vector3.zero); continue; }
                sunOffsets.Add((sunGOs[i].transform.position - p0) * (SunDistance / 22000f));
            }
        }

        // White-hot at noon, burning orange near the horizon.
        float heat = SunElevation > -0.05f ? Mathf.Clamp01(1f - SunElevation / 0.4f) : 0f;
        Color discCol = Color.Lerp(new Color(5f, 3.4f, 1.8f, 1f), new Color(6f, 1.5f, 0.45f, 1f), heat * 0.85f);
        Shader skyBody = Shader.Find("OpenGalaxy/SkyBody");
        bool up = SunElevation > -0.12f && StormDim < 0.75f;

        for (int i = 0; i < sunGOs.Count; i++)
        {
            GameObject sun = sunGOs[i];
            if (sun == null) continue;
            sun.SetActive(up);
            if (!up) continue;
            Vector3 target = anchor + sunDir * SunDistance;
            if (i > 0 && i < sunOffsets.Count)
                target += sunOffsets[i];
            sun.transform.position = target;
            // Fog-immune disc so the sun survives the planet fog range.
            var renderer = sun.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                Material mat = renderer.sharedMaterial;
                if (mat != null)
                {
                    if (skyBody != null && mat.shader != skyBody)
                        mat.shader = skyBody;
                    mat.color = discCol;
                }
            }
            var flare = sun.GetComponent<LensFlareComponentSRP>();
            if (flare != null) flare.intensity = (0.4f + 2.0f * daylight) * (1f - StormDim);
        }
    }

    private void EnsureMoon()
    {
        if (moonGO != null) return;
        moonGO = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        moonGO.name = "PlanetMoon";
        moonGO.layer = 0;
        var col = moonGO.GetComponent<Collider>();
        if (col != null) Destroy(col);
        var rend = moonGO.GetComponent<MeshRenderer>();
        rend.shadowCastingMode = ShadowCastingMode.Off;
        rend.receiveShadows = false;
        Shader moonShader = Shader.Find("OpenGalaxy/SkyBody");
        if (moonShader == null) moonShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (moonShader == null) moonShader = Shader.Find("Unlit/Color");
        moonMat = new Material(moonShader);
        moonMat.color = new Color(0.85f, 0.90f, 1f, 1f);
        rend.material = moonMat;
        moonFlare = moonGO.AddComponent<LensFlareComponentSRP>();
        moonFlare.intensity = 0.5f;
        moonFlare.scale = 0.6f;
        moonFlare.useOcclusion = false;
        if (scene != null && scene.transform != null)
            moonGO.transform.SetParent(scene.transform, true);
        moonGO.transform.localScale = Vector3.one * 380f;
    }

    private void UpdateMoon(Vector3 moonDir, float nightFactor)
    {
        if (moonGO == null) EnsureMoon();
        if (moonGO == null) return;
        Camera cam = Camera.main;
        Vector3 anchor = cam != null ? cam.transform.position : Vector3.zero;
        float moonEl = -SunElevation;
        bool up = moonEl > -0.10f;
        moonGO.SetActive(up);
        if (!up) return;
        moonGO.transform.position = anchor + moonDir.normalized * 19500f;
        if (moonMat != null)
        {
            float b = Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(nightFactor));
            moonMat.color = new Color(0.82f * b + 0.1f, 0.87f * b + 0.1f, 1f * b + 0.1f, 1f);
        }
        if (moonFlare != null)
            moonFlare.intensity = Mathf.Lerp(0f, 0.7f, Mathf.Clamp01(nightFactor));
    }

    private void UpdateStars(float daylight)
    {
        if (starfield == null)
            starfield = GameObject.Find("starfield");
        if (starfield == null) return;
        bool wantStars = daylight < 0.35f;
        int starLayer = LayerMask.NameToLayer("starfield");
        int invisLayer = LayerMask.NameToLayer("invisible");
        int target = wantStars ? starLayer : invisLayer;
        if (target >= 0 && starfield.layer != target)
            starfield.layer = target;
    }

    private void ApplyNightFog(float daylight, float horizonBand)
    {
        // Runs AFTER GalaxyPlanetEntry.UpdateCloudDeck, so tint the final fog.
        float n = 1f - daylight;
        // Warm haze at dawn/dusk so the whole atmosphere glows orange.
        if (horizonBand > 0.01f && daylight > 0.05f)
        {
            Color fog = RenderSettings.fogColor;
            Color warm = new Color(1f, 0.58f, 0.32f, fog.a);
            RenderSettings.fogColor = Color.Lerp(fog, warm, horizonBand * 0.45f);
        }
        if (n <= 0.001f) return;
        Color fogNow = RenderSettings.fogColor;
        Color nightFog = fogNow * 0.16f + new Color(0.02f, 0.03f, 0.07f, 0f);
        RenderSettings.fogColor = Color.Lerp(fogNow, nightFog, n * 0.85f);
    }

    public static PlanetDayNightController Ensure(Scene sceneRef)
    {
        if (Instance != null) return Instance;
        GameObject go = new GameObject("PlanetDayNightController");
        if (sceneRef != null && sceneRef.transform != null)
            go.transform.SetParent(sceneRef.transform, false);
        return go.AddComponent<PlanetDayNightController>();
    }
}
