using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Ground impact FX for vehicle laser bolts: a laser_splash flash quad on the
// hit surface (like footprints, but for lasers), plus dust puffs on sand dirt
// ground or spark streaks on metal. Impacts are scheduled with the bolt travel
// delay (distance / speed) so the flash lands when the visible bolt arrives.
public class VehicleLaserImpact : MonoBehaviour
{
    private const int SplashPoolSize = 16;
    private const float SplashSize = 1.4f;
    private const float SplashLife = 1f;
    private const float SplashLift = 0.06f;

    // Scorch decal: black stain that lingers like footprints, then fades.
    private const int ScorchPoolSize = 24;
    private const float ScorchSize = 1.1f;
    private const float ScorchLife = 18f;
    private const float ScorchFade = 4f;
    private const float ScorchLift = 0.03f;
    private const float ScorchAlpha = 0.78f;

    private static VehicleLaserImpact instance;

    private readonly List<Pending> pending = new List<Pending>();
    private readonly List<Splash> splashes = new List<Splash>();
    private readonly List<Splash> scorches = new List<Splash>();
    private Mesh quadMesh;
    private Texture2D splashTexture;
    private Texture2D splashNormal;
    private ParticleSystem puffs;
    private ParticleSystemRenderer puffRenderer;
    private Texture2D puffTexture;

    private class Pending
    {
        public Vector3 position;
        public Vector3 normal;
        public TerrainSurfaceType surface;
        public float dueTime;
        public Color tint;
    }

    private class Splash
    {
        public GameObject gameObject;
        public MeshRenderer renderer;
        public Material material;
        public Color baseColor;
        public float bornTime;
        public float grow;
        public float life;
        public float maxAlpha;
        public float size;
        public float fadeFrom;
        public bool emissive;
    }

    public static void Schedule(Vector3 position, Vector3 normal, Collider collider, float delay, Color tint)
    {
        EnsureInstance();
        if (instance == null)
            return;

        TerrainSurfaceType surface = TerrainSurfaceType.Default;
        if (collider != null)
        {
            try { surface = TerrainSurface.Resolve(collider); }
            catch (System.Exception) { surface = TerrainSurfaceType.Default; }
        }

        if (normal.sqrMagnitude < 0.001f)
            normal = Vector3.up;
        normal.Normalize();

        instance.pending.Add(new Pending
        {
            position = position,
            normal = normal,
            surface = surface,
            dueTime = Time.time + Mathf.Max(0f, delay),
            tint = tint
        });
    }

    private static void EnsureInstance()
    {
        if (instance != null)
            return;

        Scene scene = SceneFunctions.GetScene();
        Transform parent = scene != null ? scene.transform : null;

        GameObject go = new GameObject("VehicleLaserImpacts");
        if (parent != null)
            go.transform.SetParent(parent, false);
        go.transform.position = Vector3.zero;
        instance = go.AddComponent<VehicleLaserImpact>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        BuildResources();
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void Update()
    {
        float now = Time.time;

        for (int i = pending.Count - 1; i >= 0; i--)
        {
            if (now < pending[i].dueTime)
                continue;
            Pending p = pending[i];
            pending.RemoveAt(i);
            SpawnImpact(p.position, p.normal, p.surface, p.tint);
        }

        for (int i = 0; i < splashes.Count; i++)
            FadeDecal(splashes[i], now);
        for (int i = 0; i < scorches.Count; i++)
            FadeDecal(scorches[i], now);
    }

    private static void FadeDecal(Splash s, float now)
    {
        if (s == null || s.gameObject == null || s.gameObject.activeSelf == false)
            return;
        float age = now - s.bornTime;
        if (age >= s.life)
        {
            s.gameObject.SetActive(false);
            return;
        }
        float t = s.life > 0f ? age / s.life : 1f;
        float scale = s.size * (1f + s.grow * t);
        s.gameObject.transform.localScale = Vector3.one * scale;
        float a = s.maxAlpha;
        if (t > s.fadeFrom && s.fadeFrom < 1f)
        {
            float f = (t - s.fadeFrom) / Mathf.Max(0.001f, 1f - s.fadeFrom);
            a *= (1f - f) * (1f - f);
        }
        Color c = s.baseColor;
        c.a = a;
        SetMaterialColor(s.material, c, s.emissive);
    }

    private void SpawnImpact(Vector3 position, Vector3 normal, TerrainSurfaceType surface, Color tint)
    {
        SpawnSplash(position, normal, tint);
        SpawnScorch(position, normal);

        switch (surface)
        {
            case TerrainSurfaceType.Sand:
                EmitPuffs(position, normal, DustColor(new Color(0.86f, 0.76f, 0.56f)), 10, 2.2f, 1.6f);
                break;
            case TerrainSurfaceType.Dirt:
                EmitPuffs(position, normal, DustColor(new Color(0.52f, 0.40f, 0.28f)), 8, 1.8f, 1.3f);
                break;
            case TerrainSurfaceType.Grass:
                EmitPuffs(position, normal, DustColor(new Color(0.52f, 0.54f, 0.38f)), 6, 1.6f, 1.2f);
                break;
            case TerrainSurfaceType.Snow:
                EmitPuffs(position, normal, DustColor(new Color(0.93f, 0.95f, 1f)), 8, 2.0f, 1.4f);
                break;
            case TerrainSurfaceType.Rock:
                EmitPuffs(position, normal, DustColor(new Color(0.58f, 0.55f, 0.51f)), 4, 1.2f, 0.9f);
                EmitSparks(position, normal, 6);
                break;
            case TerrainSurfaceType.Metal:
                EmitSparks(position, normal, 14);
                break;
            case TerrainSurfaceType.Water:
                EmitPuffs(position, normal, DustColor(new Color(0.75f, 0.85f, 0.9f)), 6, 1.6f, 1.2f);
                break;
            default:
                EmitPuffs(position, normal, DustColor(new Color(0.7f, 0.65f, 0.55f)), 5, 1.5f, 1.1f);
                break;
        }

        Audio audioManager = AudioFunctions.GetAudioManager();
        if (audioManager != null)
            AudioFunctions.PlayAudioClip(audioManager, "impact01_laserhitshield", "External", position, 0, 1, 120, 0.25f);
    }

    private static Color DustColor(Color c)
    {
        c.a = 1f;
        return c;
    }

    private void SpawnSplash(Vector3 position, Vector3 normal, Color tint)
    {
        Splash s = GetSplash();
        if (s == null)
            return;

        s.gameObject.transform.position = position + normal * SplashLift;
        s.gameObject.transform.rotation = Quaternion.LookRotation(normal, Vector3.up);
        s.gameObject.transform.localScale = Vector3.one * SplashSize;
        s.gameObject.SetActive(true);

        tint.a = 1f;
        s.baseColor = tint;
        s.life = SplashLife;
        s.maxAlpha = 1f;
        s.size = SplashSize;
        s.fadeFrom = 0f;
        s.emissive = true;
        SetMaterialColor(s.material, tint, true);
        s.bornTime = Time.time;
        s.grow = 0.6f;
    }

    // Scorch: the same laser texture, untinted, left on the surface like a
    // footprint. Normal alpha blending (not additive), full strength until
    // the last seconds, then fades out.
    private void SpawnScorch(Vector3 position, Vector3 normal)
    {
        Splash s = GetScorch();
        if (s == null)
            return;

        float jitter = Random.Range(0f, 360f);
        s.gameObject.transform.position = position + normal * ScorchLift;
        s.gameObject.transform.rotation = Quaternion.LookRotation(normal, Vector3.up)
            * Quaternion.Euler(0f, 0f, jitter);
        s.gameObject.transform.localScale = Vector3.one * ScorchSize * Random.Range(0.85f, 1.2f);
        s.gameObject.SetActive(true);

        Color scorchBlack = new Color(0.02f, 0.02f, 0.02f, 1f);
        s.baseColor = scorchBlack;
        s.life = ScorchLife;
        s.maxAlpha = ScorchAlpha;
        s.size = ScorchSize;
        s.fadeFrom = Mathf.Clamp01((ScorchLife - ScorchFade) / ScorchLife);
        s.emissive = false;
        SetMaterialColor(s.material, scorchBlack, false);
        s.bornTime = Time.time;
        s.grow = 0f;
    }

    private Splash GetScorch()
    {
        for (int i = 0; i < scorches.Count; i++)
        {
            if (scorches[i] != null && scorches[i].gameObject != null && scorches[i].gameObject.activeSelf == false)
                return scorches[i];
        }
        if (scorches.Count >= ScorchPoolSize)
        {
            Splash oldest = scorches[0];
            for (int i = 1; i < scorches.Count; i++)
            {
                if (scorches[i].bornTime < oldest.bornTime)
                    oldest = scorches[i];
            }
            return oldest;
        }

        GameObject go = new GameObject("VehicleLaserScorch");
        Scene scene = SceneFunctions.GetScene();
        go.transform.SetParent(scene != null ? scene.transform : transform, false);

        MeshFilter filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = quadMesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sharedMaterial = BuildScorchMaterial();

        Splash s = new Splash
        {
            gameObject = go,
            renderer = renderer,
            material = renderer.sharedMaterial,
            baseColor = new Color(0.02f, 0.02f, 0.02f, 1f),
            bornTime = -10f,
            grow = 0f,
            life = ScorchLife,
            maxAlpha = ScorchAlpha,
            size = ScorchSize,
            fadeFrom = Mathf.Clamp01((ScorchLife - ScorchFade) / ScorchLife),
            emissive = false
        };
        go.SetActive(false);
        scorches.Add(s);
        return s;
    }

    private Material BuildScorchMaterial()
    {
        Shader shader = null;
        if (splashNormal != null)
            shader = Shader.Find("Universal Render Pipeline/Particles/Lit");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
            shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        if (shader == null)
            return null;

        Material material = new Material(shader);
        material.name = "VehicleLaserScorch";
        if (splashTexture != null)
        {
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", splashTexture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", splashTexture);
        }
        if (splashNormal != null && material.HasProperty("_BumpMap"))
        {
            material.SetTexture("_BumpMap", splashNormal);
            if (material.HasProperty("_BumpScale")) material.SetFloat("_BumpScale", 1f);
            material.EnableKeyword("_NORMALMAP");
        }
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 2f);
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.DisableKeyword("_ALPHATEST_ON");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3000;
        return material;
    }

    // URP shaders read _BaseColor; Material.color only drives _Color.
    // Set both so Lit and Unlit paths tint identically. Emission (hot glow)
    // only for the flash; the scorch stays matte black.
    private static void SetMaterialColor(Material material, Color color, bool emissive)
    {
        if (material == null)
            return;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_EmissionColor"))
        {
            if (emissive == true)
            {
                material.SetColor("_EmissionColor", new Color(color.r * 2.5f, color.g * 2.5f, color.b * 2.5f, 1f));
                material.EnableKeyword("_EMISSION");
            }
            else
            {
                material.SetColor("_EmissionColor", Color.black);
                material.DisableKeyword("_EMISSION");
            }
        }
    }

    private Splash GetSplash()
    {
        for (int i = 0; i < splashes.Count; i++)
        {
            if (splashes[i] != null && splashes[i].gameObject != null && splashes[i].gameObject.activeSelf == false)
                return splashes[i];
        }
        if (splashes.Count >= SplashPoolSize)
        {
            Splash oldest = splashes[0];
            for (int i = 1; i < splashes.Count; i++)
            {
                if (splashes[i].bornTime < oldest.bornTime)
                    oldest = splashes[i];
            }
            return oldest;
        }

        GameObject go = new GameObject("VehicleLaserSplash");
        Scene scene = SceneFunctions.GetScene();
        go.transform.SetParent(scene != null ? scene.transform : transform, false);

        MeshFilter filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = quadMesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sharedMaterial = BuildSplashMaterial();

        Splash s = new Splash
        {
            gameObject = go,
            renderer = renderer,
            material = renderer.sharedMaterial,
            baseColor = Color.white,
            bornTime = -10f,
            grow = 0.6f,
            life = SplashLife,
            maxAlpha = 1f,
            size = SplashSize,
            fadeFrom = 0f,
            emissive = true
        };
        go.SetActive(false);
        splashes.Add(s);
        return s;
    }

    private void EmitPuffs(Vector3 position, Vector3 normal, Color color, int count, float lifetime, float size)
    {
        if (puffs == null || count <= 0)
            return;

        for (int i = 0; i < count; i++)
        {
            Vector3 velocity = normal * Random.Range(0.8f, 2.2f)
                + Random.onUnitSphere * Random.Range(0.4f, 1.4f)
                + Vector3.up * Random.Range(0.2f, 0.8f);

            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams();
            emit.position = position + normal * 0.1f + Random.onUnitSphere * 0.15f;
            emit.velocity = velocity;
            emit.startLifetime = lifetime * Random.Range(0.8f, 1.3f);
            emit.startSize = size * Random.Range(0.7f, 1.4f);
            emit.startColor = color;
            emit.rotation = Random.Range(0f, 360f);
            emit.angularVelocity = Random.Range(-30f, 30f);
            emit.applyShapeToPosition = true;
            puffs.Emit(emit, 1);
        }
    }

    private void EmitSparks(Vector3 position, Vector3 normal, int count)
    {
        if (puffs == null || count <= 0)
            return;

        for (int i = 0; i < count; i++)
        {
            Vector3 velocity = normal * Random.Range(2f, 7f)
                + Random.onUnitSphere * Random.Range(2f, 8f);

            Color spark = Color.Lerp(new Color(1f, 0.85f, 0.4f), Color.white, Random.value * 0.6f);

            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams();
            emit.position = position + normal * 0.08f;
            emit.velocity = velocity;
            emit.startLifetime = Random.Range(0.25f, 0.6f);
            emit.startSize = Random.Range(0.06f, 0.16f);
            emit.startColor = spark;
            emit.applyShapeToPosition = true;
            puffs.Emit(emit, 1);
        }
    }

    private void BuildResources()
    {
        quadMesh = new Mesh();
        quadMesh.name = "VehicleLaserSplashQuad";
        quadMesh.vertices = new Vector3[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f)
        };
        quadMesh.uv = new Vector2[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };
        quadMesh.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
        quadMesh.RecalculateNormals();

        splashTexture = Resources.Load<Texture2D>("fx/laser_splash_fx");
        splashNormal = Resources.Load<Texture2D>("fx/laser_splash_fx_n");

        if (splashTexture == null)
            Debug.LogWarning("[VehicleLaserImpact] falta Resources/fx/laser_splash_fx (splash sin textura).");

        GameObject puffGO = new GameObject("VehicleLaserImpactPuffs");
        Scene scene = SceneFunctions.GetScene();
        puffGO.transform.SetParent(scene != null ? scene.transform : transform, false);
        puffs = puffGO.AddComponent<ParticleSystem>();
        puffs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = puffs.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSpeed = 0f;
        main.startSize = 1f;
        main.startLifetime = 1f;
        main.startColor = Color.white;
        main.gravityModifier = 0.6f;
        main.maxParticles = 512;

        ParticleSystem.EmissionModule emission = puffs.emission;
        emission.enabled = false;

        ParticleSystem.ShapeModule shape = puffs.shape;
        shape.enabled = false;

        ParticleSystem.ColorOverLifetimeModule fade = puffs.colorOverLifetime;
        fade.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(Color.white, 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.1f),
                new GradientAlphaKey(0.8f, 0.6f),
                new GradientAlphaKey(0f, 1f)
            });
        fade.color = new ParticleSystem.MinMaxGradient(gradient);

        puffRenderer = puffGO.GetComponent<ParticleSystemRenderer>();
        puffRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        puffRenderer.sortMode = ParticleSystemSortMode.Distance;
        puffRenderer.shadowCastingMode = ShadowCastingMode.Off;
        puffRenderer.receiveShadows = false;

        puffTexture = BuildPuffTexture();
        Material mat = BuildPuffMaterial(puffTexture);
        if (mat != null)
            puffRenderer.sharedMaterial = mat;

        puffs.gameObject.SetActive(true);
        puffs.Play(false);
    }

    private Material BuildSplashMaterial()
    {
        // Lit when the ground normal map exists so the scorch catches scene
        // light; falls back to Unlit additive flash without it.
        Shader shader = null;
        if (splashNormal != null)
            shader = Shader.Find("Universal Render Pipeline/Particles/Lit");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
            shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        if (shader == null)
            return null;

        Material material = new Material(shader);
        material.name = "VehicleLaserSplash";
        if (splashTexture != null)
        {
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", splashTexture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", splashTexture);
        }
        if (splashNormal != null && material.HasProperty("_BumpMap"))
        {
            material.SetTexture("_BumpMap", splashNormal);
            if (material.HasProperty("_BumpScale")) material.SetFloat("_BumpScale", 1f);
            material.EnableKeyword("_NORMALMAP");
        }
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 2f);
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.One);
        material.DisableKeyword("_ALPHATEST_ON");
        // Sin esta keyword URP pinta opaco e ignora el alfa (cuadrados).
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3000;
        return material;
    }

    private static Material BuildPuffMaterial(Texture2D texture)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
            shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        if (shader == null)
            return null;

        Material material = new Material(shader);
        material.name = "VehicleLaserImpactPuff";
        if (texture != null)
        {
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
        }
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        // Sin esta keyword URP pinta opaco e ignora el alfa (cuadrados).
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3000;
        return material;
    }

    private static Texture2D BuildPuffTexture()
    {
        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "VehicleLaserImpactPuff";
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
                float radial = Mathf.Clamp01(1f - radius);
                pixels[y * size + x] = new Color(1f, 1f, 1f, radial * radial);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }
}
