using System.Collections.Generic;
using UnityEngine;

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
    private ParticleSystem[] systems;

    public void ApplySettings(WeatherSettings newSettings, Scene sceneRef)
    {
        settings = newSettings ?? new WeatherSettings();
        scene = sceneRef;
        ClearFX();
        BuildFX();
        ApplyPostFX();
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
        systems = null;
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

        int count = settings.type == WeatherType.Sandstorm ? 1 : (settings.type == WeatherType.Cloudy ? 0 : 1);
        if (count <= 0) return;

        systems = new ParticleSystem[count];
        for (int i = 0; i < count; i++)
        {
            GameObject go = new GameObject("WeatherParticles_" + i);
            go.transform.SetParent(weatherRoot.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ConfigureParticleSystem(ps, settings.type, settings.intensity);
            systems[i] = ps;
        }
    }

    private void ConfigureParticleSystem(ParticleSystem ps, WeatherType type, float intensity)
    {
        intensity = Mathf.Clamp01(intensity <= 0f ? 0.5f : intensity);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = type == WeatherType.Sandstorm ? 3.5f : 2.5f;
        main.startSpeed = type == WeatherType.Sandstorm ? 8f : (type == WeatherType.Snow ? 2f : 6f);
        main.startSize = type == WeatherType.Snow ? 0.15f : (type == WeatherType.Rain ? 0.08f : 0.6f);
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
        else
        {
            vel.x = new ParticleSystem.MinMaxCurve(-6f, 6f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            vel.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
        }

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit == null) unlit = Shader.Find("Unlit/Color");
        if (unlit != null)
        {
            Material mat = new Material(unlit);
            if (type == WeatherType.Snow) mat.color = new Color(0.95f, 0.97f, 1f, 0.9f);
            else if (type == WeatherType.Rain) mat.color = new Color(0.75f, 0.8f, 0.9f, 0.55f);
            else mat.color = new Color(0.82f, 0.7f, 0.55f, 0.45f);
            renderer.material = mat;
        }

        ps.Play();
    }

    private void ApplyPostFX()
    {
        if (settings == null || scene == null) return;
        // Light fog tweaks by weather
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
            SceneFunctions.SetFogDistanceAndColor(120f, 1800f, "#D7B88C");
        }
    }

    void LateUpdate()
    {
        if (weatherRoot == null) return;
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 p = cam.transform.position;
        p.y += 120f;
        weatherRoot.transform.position = p;
    }

    public static PlanetWeatherController Ensure(Scene sceneRef)
    {
        if (Instance != null) return Instance;
        GameObject go = new GameObject("PlanetWeatherController");
        if (sceneRef != null && sceneRef.transform != null)
            go.transform.SetParent(sceneRef.transform, false);
        return go.AddComponent<PlanetWeatherController>();
    }
}
