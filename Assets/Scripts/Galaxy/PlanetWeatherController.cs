using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

[DefaultExecutionOrder(10)]
public class PlanetWeatherController : MonoBehaviour
{
    public static PlanetWeatherController Instance;

    public enum WeatherType
    {
        Clear,
        Sunny,
        Cloudy,
        Rain,
        Snow,
        Sandstorm
    }

    [System.Serializable]
    public class WeatherSettings
    {
        public WeatherType type = WeatherType.Clear;
        public float intensity = 0.5f;
        public int seed;
        public bool auto;
    }

    private WeatherSettings settings;
    private Scene scene;
    private GameObject weatherRoot;
    private readonly List<ParticleSystem> systems = new List<ParticleSystem>();
    private readonly List<Material> ownedMats = new List<Material>();
    private readonly List<Texture2D> ownedTextures = new List<Texture2D>();
    private Material sandParticleMat;
    private Material softParticleMat;

    // Dune-style wall
    private GameObject[] sandWallGOs;
    private Material sandWallMat;
    private const int SandWallCount = 14;
    private const float SandWallRadius = 2600f;
    private const float SandWallWidth = 2400f;
    private const float SandWallHeight = 2100f;
    private float wallSpin;

    // Screen dust overlay (brownout)
    private GameObject dustOverlayGO;
    private Image dustOverlayImage;

    // Wind: base direction per entry (seeded, so each planet/visit
    // differs), drifted slowly at runtime so the grass wave visibly
    // veers over minutes. Only vegetation/particles read it, so planets
    // without vegetation are unaffected by design.
    private Vector3 windDir = Vector3.right;
    private float windAngle;
    private float gustPhase;
    private float gustValue = 1f;
    private WindZone windZone;

    // Timed rotation while on the planet.
    private WeatherOption[] rotationPool;
    private float rotationInterval;
    private float rotationTimer;
    private System.Random rotationRng;
    private string rotationPlanet = "";

    // Fog smoothing so storm fronts arrive gradually instead of snapping.
    private bool fogInit;
    private float fogNearCur = 800f;
    private float fogFarCur = 7000f;
    private Color fogColCur = new Color(0.84f, 0.72f, 0.55f);

    public void ApplySettings(WeatherSettings newSettings, Scene sceneRef)
    {
        settings = newSettings ?? new WeatherSettings();
        scene = sceneRef;
        ClearFX();
        BuildFX();
        ApplyPostFX();
        SyncWindZone(false);
    }

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        ClearFX();
        if (Instance == this) Instance = null;
    }

    private void ClearFX()
    {
        if (weatherRoot != null)
        {
            Destroy(weatherRoot);
            weatherRoot = null;
        }
        systems.Clear();

        if (sandWallGOs != null)
        {
            foreach (var go in sandWallGOs)
                if (go != null) Destroy(go);
            sandWallGOs = null;
        }
        sandWallMat = null;

        if (dustOverlayGO != null)
        {
            Destroy(dustOverlayGO);
            dustOverlayGO = null;
            dustOverlayImage = null;
        }

        foreach (var m in ownedMats)
            if (m != null) Destroy(m);
        ownedMats.Clear();
        foreach (var t in ownedTextures)
            if (t != null) Destroy(t);
        ownedTextures.Clear();
        sandParticleMat = null;
        softParticleMat = null;

        wallSpin = 0f;
        gustValue = 1f;
        fogInit = false;
    }

    // Enables automatic weather changes every intervalSeconds while on the
    // planet. Interval <= 0 disables rotation (single pick per entry).
    public void ConfigureRotation(WeatherOption[] options, float intervalSeconds, int seed, bool randomize, string planetName)
    {
        rotationPool = options;
        rotationInterval = Mathf.Max(0f, intervalSeconds);
        rotationTimer = 0f;
        rotationPlanet = planetName ?? "";
        int s = seed == 0 ? 12345 : seed;
        rotationRng = randomize
            ? new System.Random(s ^ System.Environment.TickCount ^ unchecked((int)0x85EBCA6B))
            : new System.Random(s);
    }

    private void RotateWeather()
    {
        if (settings == null || rotationPool == null || rotationPool.Length < 2 || rotationRng == null)
            return;

        string current = settings.type.ToString();
        var pool = new System.Collections.Generic.List<WeatherOption>(rotationPool);
        WeatherOption picked = GalaxyPlanetEntry.RollWeatherOption(pool, rotationRng, current);
        if (picked == null || string.Equals(picked.type, current, System.StringComparison.OrdinalIgnoreCase))
            return;

        settings.type = ParseWeatherType(picked.type);
        if (picked.intensity > 0f) settings.intensity = Mathf.Clamp01(picked.intensity);
        settings.seed = rotationRng.Next(int.MinValue, int.MaxValue);

        ClearFX();
        BuildFX();
        fogInit = false;
        ApplyPostFX();
        SyncWindZone(false);
        rotationTimer = 0f;

        HudFunctions.AddToMissionLog(WeatherChangeMessage(settings.type, rotationPlanet));
    }

    private static WeatherType ParseWeatherType(string wType)
    {
        switch ((wType ?? "clear").Trim().ToLowerInvariant())
        {
            case "sunny": return WeatherType.Sunny;
            case "cloudy": return WeatherType.Cloudy;
            case "rain": return WeatherType.Rain;
            case "snow": return WeatherType.Snow;
            case "sandstorm":
            case "tormenta":
            case "tormenta de arena":
                return WeatherType.Sandstorm;
            default: return WeatherType.Clear;
        }
    }

    private static string WeatherChangeMessage(WeatherType type, string planet)
    {
        string where = string.IsNullOrEmpty(planet) ? "Conditions" : "Conditions over " + planet;
        switch (type)
        {
            case WeatherType.Sandstorm: return where + " changing: sandstorm approaching!";
            case WeatherType.Rain: return where + " changing: rain moving in.";
            case WeatherType.Snow: return where + " changing: snow moving in.";
            case WeatherType.Cloudy: return where + " changing: clouding over.";
            default: return where + " clearing up.";
        }
    }

    private void BuildFX()
    {
        if (settings == null || settings.type == WeatherType.Clear || settings.type == WeatherType.Sunny)
            return;

        weatherRoot = new GameObject("WeatherFX");
        if (scene != null && scene.transform != null)
            weatherRoot.transform.SetParent(scene.transform, false);

        int s = settings.seed != 0 ? settings.seed : (scene != null ? scene.planetSeed : 0);
        UnityEngine.Random.InitState(s == 0 ? 12345 : s);

        float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        windAngle = ang;
        windDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)).normalized;
        gustPhase = UnityEngine.Random.Range(0f, 100f);

        if (settings.type == WeatherType.Sandstorm)
        {
            BuildSandstormFX();
            return;
        }

        if (settings.type == WeatherType.Cloudy)
            return; // clouds deck handles it

        // Rain / snow: single local system (legacy behaviour)
        GameObject go = new GameObject("WeatherParticles");
        go.transform.SetParent(weatherRoot.transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ConfigureParticleSystem(ps, settings.type, settings.intensity);
        systems.Add(ps);
    }

    // ------------------------------------------------------------------
    // SANDSTORM — Dune style: wall on horizon + ground streaks + air dust
    // + brownout overlay + crushing fog. All scaled by intensity 0..1.
    // ------------------------------------------------------------------
    private void BuildSandstormFX()
    {
        float I = EffectiveIntensity();

        // 1) Near streaks: fast horizontal grains whipping past camera.
        CreateSandParticles(
            "SandStreaks_Near",
            new Vector3(140f, 26f, 140f),
            count: Mathf.RoundToInt(Mathf.Lerp(1200, 4500, I)),
            rate: Mathf.Lerp(900f, 4200f, I),
            lifetime: 1.6f,
            speedAlongWind: Mathf.Lerp(28f, 65f, I),
            upJitter: 3.5f,
            size: Mathf.Lerp(0.25f, 0.55f, I),
            alpha: Mathf.Lerp(0.55f, 0.9f, I),
            color: new Color(0.85f, 0.68f, 0.47f));

        // 2) Mid dust: big soft billboards, low alpha, fills the air.
        CreateSandParticles(
            "SandDust_Mid",
            new Vector3(700f, 130f, 700f),
            count: Mathf.RoundToInt(Mathf.Lerp(500, 1600, I)),
            rate: Mathf.Lerp(250f, 1100f, I),
            lifetime: 5f,
            speedAlongWind: Mathf.Lerp(10f, 24f, I),
            upJitter: 2.0f,
            size: Mathf.Lerp(9f, 26f, I),
            alpha: Mathf.Lerp(0.10f, 0.30f, I),
            color: new Color(0.80f, 0.60f, 0.40f));

        // 3) Ground roll: low dense layer hugging the surface.
        CreateSandParticles(
            "SandRoll_Ground",
            new Vector3(420f, 12f, 420f),
            count: Mathf.RoundToInt(Mathf.Lerp(800, 2500, I)),
            rate: Mathf.Lerp(500f, 2200f, I),
            lifetime: 3f,
            speedAlongWind: Mathf.Lerp(18f, 42f, I),
            upJitter: 1.2f,
            size: Mathf.Lerp(3f, 8f, I),
            alpha: Mathf.Lerp(0.20f, 0.45f, I),
            color: new Color(0.78f, 0.58f, 0.38f));
        // systems already added inside; shift emitter slightly below camera handled in LateUpdate.

        BuildSandWall(I);
        BuildDustOverlay();
    }

    private float EffectiveIntensity()
    {
        if (settings == null) return 0.5f;
        float i = settings.intensity <= 0f ? 0.5f : settings.intensity;
        return Mathf.Clamp01(i);
    }

    private ParticleSystem CreateSandParticles(string name, Vector3 box, int count, float rate,
        float lifetime, float speedAlongWind, float upJitter, float size, float alpha, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(weatherRoot.transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = lifetime;
        main.startSpeed = 0f; // motion comes from velocityOverLifetime (wind)
        main.startSize = size;
        main.maxParticles = Mathf.Max(100, count);
        main.startColor = new Color(color.r, color.g, color.b, alpha);

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = rate;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = box;

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        Vector3 w = windDir * speedAlongWind;
        float spread = speedAlongWind * 0.35f;
        vel.x = new ParticleSystem.MinMaxCurve(w.x - spread, w.x + spread);
        vel.z = new ParticleSystem.MinMaxCurve(w.z - spread, w.z + spread);
        vel.y = new ParticleSystem.MinMaxCurve(-upJitter, upJitter);

        // Turbulence-ish: size grows over life so grains melt into dust.
        var sizeLife = ps.sizeOverLifetime;
        sizeLife.enabled = true;
        AnimationCurve curve = new AnimationCurve(
            new Keyframe(0f, 0.6f), new Keyframe(0.5f, 1f), new Keyframe(1f, 1.8f));
        sizeLife.size = new ParticleSystem.MinMaxCurve(1f, curve);

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(color, 0f),
                new GradientColorKey(color * 0.92f, 1f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(alpha, 0.15f),
                new GradientAlphaKey(alpha, 0.7f),
                new GradientAlphaKey(0f, 1f)
            });
        colLife.color = new ParticleSystem.MinMaxGradient(g);

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.maxParticleSize = 64f;
        renderer.sortingFudge = -10;
        if (sandParticleMat == null)
            sandParticleMat = CreateSoftParticleMaterial("SandPuff");
        if (sandParticleMat != null)
            renderer.sharedMaterial = sandParticleMat;

        ps.Play();
        systems.Add(ps);
        return ps;
    }

    // Same soft-puff recipe as ShipLandingDust: radial falloff broken by
    // noise so billboards never read as squares/circles.
    private Material CreateSoftParticleMaterial(string texName)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Lit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) return null;

        Texture2D tex = CreatePuffTexture(texName);
        Material material = new Material(shader);
        if (tex != null)
        {
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", tex);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", tex);
        }
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
        try
        {
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        catch { }
        material.renderQueue = 3000;
        ownedMats.Add(material);
        return material;
    }

    private Texture2D CreatePuffTexture(string texName)
    {
        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = texName;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float radius = Mathf.Sqrt(dx * dx + dy * dy);
                float noise = Mathf.PerlinNoise(dx * 4.2f + 13.7f, dy * 4.2f + 7.1f);
                noise = Mathf.Lerp(0.55f, 1f, noise);
                float radial = Mathf.Clamp01(1f - radius);
                radial = Mathf.SmoothStep(0f, 1f, radial);
                radial *= radial;
                float alpha = Mathf.Clamp01(radial * noise);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        ownedTextures.Add(texture);
        return texture;
    }

    private void BuildSandWall(float intensity)
    {
        Texture2D tex = GenerateSandWallTexture();
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit == null) unlit = Shader.Find("Unlit/Color");
        if (unlit == null) return;

        sandWallMat = new Material(unlit);
        sandWallMat.mainTexture = tex;
        sandWallMat.SetTexture("_BaseMap", tex);
        sandWallMat.SetTexture("_MainTex", tex);
        // Dark burning orange-brown wall, nearly opaque at full intensity.
        Color wallCol = Color.Lerp(new Color(0.78f, 0.55f, 0.34f), new Color(0.45f, 0.26f, 0.13f), intensity);
        wallCol.a = Mathf.Lerp(0.82f, 0.985f, intensity);
        sandWallMat.color = wallCol;
        sandWallMat.SetFloat("_Surface", 1f);
        sandWallMat.SetFloat("_Blend", 0f);
        sandWallMat.SetOverrideTag("RenderType", "Transparent");
        sandWallMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        sandWallMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        sandWallMat.SetInt("_ZWrite", 0);
        sandWallMat.SetFloat("_Cull", 0f);
        sandWallMat.DisableKeyword("_ALPHATEST_ON");
        sandWallMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        sandWallMat.renderQueue = (int)RenderQueue.Transparent + 10;
        ownedMats.Add(sandWallMat);

        sandWallGOs = new GameObject[SandWallCount];
        Scene sc = scene;
        for (int i = 0; i < SandWallCount; i++)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
            wall.name = "SandstormWall_" + i;
            if (sc != null) wall.transform.SetParent(sc.transform, true);
            Collider c = wall.GetComponent<Collider>();
            if (c != null) Destroy(c);
            var r = wall.GetComponent<Renderer>();
            r.sharedMaterial = sandWallMat;
            // Alternate flip to hide tiling repetition.
            wall.transform.localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0) ? 0f : 180f);
            sandWallGOs[i] = wall;
        }
    }

    private Texture2D GenerateSandWallTexture()
    {
        int w = 256, h = 256;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Repeat;
        ownedTextures.Add(tex);
        int s = settings != null ? settings.seed : 0;
        float ox = (s % 1000) * 0.13f;
        for (int y = 0; y < h; y++)
        {
            float v = (float)y / (h - 1); // 0 bottom, 1 top
            for (int x = 0; x < w; x++)
            {
                float u = (float)x / (w - 1);
                float n = Mathf.PerlinNoise(u * 7f + ox, v * 9f + ox * 0.7f) * 0.6f
                        + Mathf.PerlinNoise(u * 18f - ox, v * 26f) * 0.28f
                        + Mathf.PerlinNoise(u * 45f, v * 60f + ox) * 0.12f;
                // Turbulent top edge: eat alpha near the very top with noise.
                float topEdge = 1f - Mathf.Clamp01((v - 0.72f - n * 0.22f) / 0.28f);
                // Denser at bottom.
                float a = Mathf.Clamp01(0.55f + n * 0.7f) * Mathf.Clamp01(topEdge * 1.6f + 0.25f);
                // Slight vertical shading.
                float shade = 0.75f + 0.45f * n - v * 0.15f;
                tex.SetPixel(x, y, new Color(shade, shade * 0.92f, shade * 0.88f, a));
            }
        }
        tex.Apply();
        return tex;
    }

    private void BuildDustOverlay()
    {
        dustOverlayGO = new GameObject("SandstormOverlay");
        Canvas canvas = dustOverlayGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 120;
        dustOverlayGO.AddComponent<UnityEngine.UI.CanvasScaler>();
        dustOverlayGO.AddComponent<UnityEngine.UI.GraphicRaycaster>();

        GameObject imageGO = new GameObject("DustImage");
        imageGO.transform.SetParent(dustOverlayGO.transform, false);
        RectTransform rt = imageGO.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        dustOverlayImage = imageGO.AddComponent<Image>();
        dustOverlayImage.color = new Color(0.72f, 0.48f, 0.27f, 0.22f);
        dustOverlayImage.raycastTarget = false;
    }

    private void ConfigureParticleSystem(ParticleSystem ps, WeatherType type, float intensity)
    {
        intensity = Mathf.Clamp01(intensity <= 0f ? 0.5f : intensity);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = 2.5f;
        main.startSpeed = (type == WeatherType.Snow) ? 2f : 6f;
        main.startSize = (type == WeatherType.Snow) ? 0.15f : 0.08f;
        main.maxParticles = Mathf.RoundToInt(Mathf.Lerp(200, 2000, intensity));

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = Mathf.Lerp(80f, 1200f, intensity);

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(800f, 10f, 800f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        if (type == WeatherType.Snow)
        {
            vel.x = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            vel.y = new ParticleSystem.MinMaxCurve(-2f, -1f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
        }
        else if (type == WeatherType.Rain)
        {
            vel.x = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
            vel.y = new ParticleSystem.MinMaxCurve(-25f, -15f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
        }

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.maxParticleSize = 64f;
        if (softParticleMat == null)
            softParticleMat = CreateSoftParticleMaterial("WeatherPuff");
        if (softParticleMat != null)
            renderer.sharedMaterial = softParticleMat;

        // Tint via particle color (material stays white, texture carries alpha).
        var mainColor = ps.main;
        if (type == WeatherType.Snow) mainColor.startColor = new Color(0.95f, 0.97f, 1f, 0.9f);
        else if (type == WeatherType.Rain) mainColor.startColor = new Color(0.75f, 0.8f, 0.9f, 0.55f);
        else mainColor.startColor = new Color(0.82f, 0.7f, 0.55f, 0.45f);

        ps.Play();
    }

    private void ApplyPostFX()
    {
        if (settings == null || scene == null) return;
        if (settings.type == WeatherType.Rain)
        {
            SceneFunctions.SetFogDistanceAndColor(500f, 4500f, "#B9C4D1");
        }
        else if (settings.type == WeatherType.Snow)
        {
            SceneFunctions.SetFogDistanceAndColor(700f, 6000f, "#E8EEF5");
        }
        else if (settings.type == WeatherType.Sandstorm)
        {
            ApplySandstormFrame(0f); // immediate, no gust yet
        }
    }

    void Update()
    {
        if (settings == null) return;

        // Timed rotation: re-roll the weather every interval while on planet.
        if (rotationInterval > 0f && rotationPool != null && rotationPool.Length > 1 && rotationRng != null)
        {
            rotationTimer += Time.deltaTime;
            if (rotationTimer >= rotationInterval)
                RotateWeather();
        }

        if (settings.type != WeatherType.Sandstorm)
        {
            // No storm: make sure the suns are back at full glow.
            if (PlanetDayNightController.Instance != null)
                PlanetDayNightController.Instance.StormDim = 0f;
        }
        // Living wind for every weather (not just storms): slow veering so
        // the grass/leaf wave changes direction over minutes, plus a gentle
        // breeze breathing so strength differs from moment to moment. The
        // base angle is seeded per entry, so each planet/visit differs.
        // Vegetation reads this through the WindZone (TileVegetation /
        // TileGrass / GrassField); planets without vegetation ignore it.
        float bt = Time.time + gustPhase * 13.7f;
        float sway = Mathf.Sin(bt * 0.05f) * 0.4f;
        float bSlow = 0.5f + 0.5f * Mathf.Sin(bt * 0.35f);
        float bFast = 0.5f + 0.5f * Mathf.Sin(bt * 2.1f + Mathf.Sin(bt * 0.9f) * 2f);
        if (settings.type == WeatherType.Sandstorm)
        {
            // Gusts: slow hurricane breathing 0.7..1.15 + fast flutter.
            float t = Time.time + gustPhase;
            float slow = 0.5f + 0.5f * Mathf.Sin(t * 0.35f);
            float fast = 0.5f + 0.5f * Mathf.Sin(t * 2.1f + Mathf.Sin(t * 0.9f) * 2f);
            gustValue = 0.72f + 0.28f * slow + 0.12f * fast;
            sway += Mathf.Sin(bt * 0.6f) * 0.25f * EffectiveIntensity();
        }
        else
        {
            gustValue = 0.88f + 0.12f * bSlow + 0.05f * bFast;
        }
        float va = windAngle + sway;
        windDir = new Vector3(Mathf.Cos(va), 0f, Mathf.Sin(va)).normalized;
        SyncWindZone(true);
    }

    void LateUpdate()
    {
        if (settings == null) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 cp = cam.transform.position;

        if (weatherRoot != null)
        {
            Vector3 p = cp;
            // Keep emitters around eye level; ground layer extends below.
            p.y += 40f;
            weatherRoot.transform.position = p;
        }

        if (settings.type != WeatherType.Sandstorm) return;

        // Wall ring follows the player in XZ, sits from ground to sky.
        if (sandWallGOs != null)
        {
            wallSpin += Time.deltaTime * (2f + 6f * EffectiveIntensity() * gustValue);
            for (int i = 0; i < sandWallGOs.Length; i++)
            {
                GameObject wall = sandWallGOs[i];
                if (wall == null) continue;
                float ang = (float)i / sandWallGOs.Length * Mathf.PI * 2f + wallSpin * 0.02f;
                Vector3 wallPos = new Vector3(
                    cp.x + Mathf.Cos(ang) * SandWallRadius + windDir.x * wallSpin * 4f,
                    cp.y + SandWallHeight * 0.18f,
                    cp.z + Mathf.Sin(ang) * SandWallRadius + windDir.z * wallSpin * 4f);
                wall.transform.position = wallPos;
                wall.transform.localScale = new Vector3(SandWallWidth, SandWallHeight, 1f);
                Vector3 toCam = new Vector3(cp.x - wallPos.x, 0f, cp.z - wallPos.z);
                if (toCam.sqrMagnitude > 0.01f)
                {
                    Quaternion face = Quaternion.LookRotation(toCam.normalized);
                    wall.transform.rotation = face * Quaternion.Euler(0f, 0f, (i % 2 == 0) ? 0f : 180f);
                }
            }
            if (sandWallMat != null)
            {
                Vector2 uv = sandWallMat.GetTextureOffset("_BaseMap");
                uv.x -= Time.deltaTime * (0.02f + 0.08f * EffectiveIntensity() * gustValue);
                sandWallMat.SetTextureOffset("_BaseMap", uv);
                sandWallMat.SetTextureOffset("_MainTex", uv);
            }
        }

        ApplySandstormFrame(Time.time);
        SyncWindZone(true);
    }

    // Runs every frame AFTER the cloud deck (Update) so the storm wins.
    // Fog is smoothed toward its target so fronts arrive over seconds.
    private void ApplySandstormFrame(float now)
    {
        float I = EffectiveIntensity();
        float Ie = Mathf.Clamp01(I * gustValue);

        // Fog crush: at I=1 you see almost nothing (hurricane brownout).
        float fogNearTarget = Mathf.Lerp(90f, 10f, Ie);
        float fogFarTarget = Mathf.Lerp(2300f, 200f, Ie);
        Color fogColTarget = Color.Lerp(
            new Color(0.84f, 0.72f, 0.55f),
            new Color(0.42f, 0.25f, 0.12f), Ie);

        if (!fogInit)
        {
            fogNearCur = fogNearTarget;
            fogFarCur = fogFarTarget;
            fogColCur = fogColTarget;
            fogInit = true;
        }
        else
        {
            float k = Mathf.Clamp01(Time.deltaTime / 6f);
            fogNearCur = Mathf.Lerp(fogNearCur, fogNearTarget, k);
            fogFarCur = Mathf.Lerp(fogFarCur, fogFarTarget, k);
            fogColCur = Color.Lerp(fogColCur, fogColTarget, k);
        }
        SceneFunctions.SetFogDistanceAndColor(fogNearCur, fogFarCur, "#" + ColorUtility.ToHtmlStringRGB(fogColCur));

        // Dim + warm the sun so the whole scene chokes.
        if (scene != null && scene.sceneLight != null)
        {
            float dim = 1f - 0.72f * Ie;
            scene.sceneLight.intensity *= dim;
            scene.sceneLight.color = Color.Lerp(scene.sceneLight.color, new Color(1f, 0.55f, 0.28f), 0.55f * Ie);
        }

        // Storm darkens the skybox and hides the suns behind the brownout.
        if (PlanetDayNightController.Instance != null)
        {
            PlanetDayNightController.Instance.ApplyStormDarkening(Ie);
            PlanetDayNightController.Instance.StormDim = Ie;
        }

        if (dustOverlayImage != null)
        {
            float flicker = 0.06f * Mathf.Sin(now * 7f + gustPhase) + 0.04f * Mathf.Sin(now * 17f);
            float a = Mathf.Clamp01(Mathf.Lerp(0.14f, 0.52f, Ie) + flicker * Ie);
            dustOverlayImage.color = new Color(0.70f, 0.45f, 0.24f, a);
            if (dustOverlayGO != null && !dustOverlayGO.activeSelf && a > 0.003f)
                dustOverlayGO.SetActive(true);
        }
    }

    // Drives the scene WindZone from the active weather so vegetation
    // (TileVegetation reads the zone), particles and audio share one wind.
    // Clear/Sunny = breeze, rain/snow = moderate, sandstorm = violent gusts.
    // Reuses the auto "PlanetWind" zone from TerrainStreamer when present.
    private void SyncWindZone(bool useGust)
    {
        if (settings == null)
            return;

        if (windZone == null)
        {
            windZone = Object.FindAnyObjectByType<WindZone>(FindObjectsInactive.Exclude);
            if (windZone == null)
            {
                GameObject go = new GameObject("PlanetWind (auto)");
                if (scene != null && scene.transform != null)
                    go.transform.SetParent(scene.transform, false);
                windZone = go.AddComponent<WindZone>();
                windZone.mode = WindZoneMode.Directional;
            }
        }

        float I = EffectiveIntensity();
        float main = 0.5f;
        float turb = 0.2f;

        switch (settings.type)
        {
            case WeatherType.Sunny: main = 0.4f; turb = 0.15f; break;
            case WeatherType.Cloudy: main = 1.0f; turb = 0.4f; break;
            case WeatherType.Rain: main = 1.8f; turb = 0.6f; break;
            case WeatherType.Snow: main = 1.0f; turb = 0.3f; break;
            case WeatherType.Sandstorm:
                main = 2.0f + 3.0f * I;
                turb = 0.6f + 0.6f * I;
                break;
        }

        // Breeze breathing for every weather: vegetation strength differs
        // from moment to moment, violent in storms, gentle otherwise.
        if (useGust)
        {
            main *= gustValue;
            turb *= Mathf.Lerp(1f, gustValue, 0.5f);
        }

        windZone.windMain = main;
        windZone.windTurbulence = turb;
        if (windDir.sqrMagnitude > 0.001f)
            windZone.transform.rotation = Quaternion.LookRotation(windDir.normalized);
    }

    public static PlanetWeatherController Ensure(Scene sceneRef)
    {        if (Instance != null) return Instance;
        GameObject go = new GameObject("PlanetWeatherController");
        if (sceneRef != null && sceneRef.transform != null)
            go.transform.SetParent(sceneRef.transform, false);
        return go.AddComponent<PlanetWeatherController>();
    }
}
