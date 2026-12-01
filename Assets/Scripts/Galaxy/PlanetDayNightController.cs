using System.Collections.Generic;
using UnityEngine;

public class PlanetDayNightController : MonoBehaviour
{
    public static PlanetDayNightController Instance;

    [System.Serializable]
    public class TimeSettings
    {
        public bool isCycle;
        public float timeOfDay; // 0..1
        public float dayLengthSeconds = 600f;
        public int timeSeed;
    }

    private TimeSettings settings;
    private Scene scene;
    private float cycleOffsetSeconds;

    public void ApplySettings(TimeSettings newSettings, Scene sceneRef)
    {
        settings = newSettings ?? new TimeSettings();
        scene = sceneRef;

        int seed = settings.timeSeed != 0 ? settings.timeSeed : 0;
        cycleOffsetSeconds = 0f;
        if (seed != 0)
        {
            UnityEngine.Random.InitState(seed);
            cycleOffsetSeconds = UnityEngine.Random.Range(0f, Mathf.Max(1f, settings.dayLengthSeconds));
        }

        ApplyNow();
    }

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (settings == null || scene == null) return;

        if (settings.isCycle && settings.dayLengthSeconds > 1f)
        {
            float t = (Time.unscaledTime + cycleOffsetSeconds) % settings.dayLengthSeconds / settings.dayLengthSeconds;
            settings.timeOfDay = t;
        }

        ApplyNow();
    }

    public void ApplyNow()
    {
        if (settings == null) return;

        float tod = Mathf.Repeat(settings.timeOfDay, 1f);
        // 0.25 sunrise, 0.5 noon, 0.75 sunset
        float angle = (tod * 360f) - 90f; // put noon around +Y
        Quaternion rot = Quaternion.Euler(angle, 30f, 0f);

        float intensity = 1f;
        Color lightColor = new Color(1f, 0.98f, 0.95f);

        if (tod < 0.20f || tod > 0.80f)
        {
            // night
            intensity = 0.12f;
            lightColor = new Color(0.55f, 0.62f, 0.85f);
        }
        else if (tod < 0.30f)
        {
            // sunrise
            float k = Mathf.InverseLerp(0.20f, 0.30f, tod);
            intensity = Mathf.Lerp(0.12f, 1f, k);
            lightColor = Color.Lerp(new Color(1f, 0.55f, 0.35f), new Color(1f, 0.98f, 0.95f), k);
        }
        else if (tod < 0.70f)
        {
            // day
            intensity = 1f;
            lightColor = new Color(1f, 0.98f, 0.95f);
        }
        else
        {
            // sunset
            float k = Mathf.InverseLerp(0.70f, 0.80f, tod);
            intensity = Mathf.Lerp(1f, 0.12f, k);
            lightColor = Color.Lerp(new Color(1f, 0.98f, 0.95f), new Color(1f, 0.45f, 0.25f), k);
        }

        SceneFunctions.SetLighting(ColorUtility.ToHtmlStringRGB(lightColor), true, intensity, 1f,
            0f, 0f, 0f, rot.eulerAngles.x, rot.eulerAngles.y, rot.eulerAngles.z);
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
