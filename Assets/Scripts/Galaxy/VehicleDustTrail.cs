using UnityEngine;
using UnityEngine.Rendering;

// Procedural dust left behind by a moving ground vehicle. The effect name comes
// from VehiclesTypes.json ("dustTrailEffect"), so each vehicle can opt in or
// choose a different ground FX without a code change.
//
// The particle system lives under the Scene root, not under the vehicle, so the
// vehicle's authored 2.1/canon scale never stretches the puffs. Emission is
// driven by PilotableVehicle.Drive() and follows the actual terrain surface
// (sand, rock, snow...) using the same TerrainSurface data as landing dust.
public class VehicleDustTrail : MonoBehaviour
{
    [Header("Effect")]
    public string effectName = "SandDustTrail";
    [Tooltip("Particles per second at full speed.")]
    public float emissionRate = 140f;
    [Tooltip("Baseline puffs per second while moving slowly.")]
    public float minimumRate = 18f;
    [Tooltip("Speed (m/s) that produces the full emission rate.")]
    public float fullRateSpeed = 18f;
    [Tooltip("Distance behind the vehicle where puffs appear (metres).")]
    public float rearOffset = 1.6f;
    public float spread = 1.1f;
    public float lifetime = 2.2f;
    public float size = 1.8f;
    public int maxParticles = 900;

    private Transform source;
    private ParticleSystem dust;
    private ParticleSystemRenderer dustRenderer;
    private Material dustMaterial;
    private Texture2D dustTexture;
    private TerrainSurface surface;
    private TerrainSurfaceType surfaceType = TerrainSurfaceType.Default;
    private bool surfaceResolved;
    private Vector3 lastGroundPoint;
    private float emitAccumulator;

    public bool IsEnabled
    {
        get { return !string.IsNullOrEmpty(effectName)
            && !string.Equals(effectName, "None", System.StringComparison.OrdinalIgnoreCase); }
    }

    public void Initialize(string fxName, Transform vehicle)
    {
        if (!string.IsNullOrEmpty(fxName))
            effectName = fxName;

        source = vehicle;

        if (IsEnabled)
            EnsureEffect();
    }

    public void Stop()
    {
        emitAccumulator = 0f;
    }

    // Called by PilotableVehicle.Drive() while the vehicle is occupied.
    public void UpdateTrail(float speed, float groundY)
    {
        if (source == null || dust == null || IsEnabled == false)
            return;

        float speedRatio = Mathf.Clamp01(Mathf.Abs(speed) / Mathf.Max(0.1f, fullRateSpeed));

        if (speedRatio <= 0.02f || float.IsNaN(groundY))
        {
            emitAccumulator = 0f;
            return;
        }

        Vector3 groundPoint = new Vector3(source.position.x, groundY, source.position.z);

        // Surface can change at tile boundaries: re-resolve every few metres.
        if (surfaceResolved == false || Vector3.Distance(groundPoint, lastGroundPoint) > 4f)
        {
            ResolveSurface(groundPoint);
            lastGroundPoint = groundPoint;
        }

        DustProfile profile = BuildProfile();

        if (profile.visible == false)
        {
            emitAccumulator = 0f;
            return;
        }

        emitAccumulator += (minimumRate + emissionRate * speedRatio) * Time.deltaTime;

        int count = Mathf.FloorToInt(emitAccumulator);
        emitAccumulator -= count;
        count = Mathf.Min(count, 24);

        for (int i = 0; i < count; i++)
        {
            EmitPuff(profile, groundPoint, speedRatio);
        }
    }

    private struct DustProfile
    {
        public bool visible;
        public Color color;
        public float size;
        public float lifetime;
        public float amount;
    }

    private DustProfile BuildProfile()
    {
        DustProfile profile = new DustProfile();
        profile.visible = true;
        profile.color = new Color(0.78f, 0.70f, 0.54f);
        profile.size = size;
        profile.lifetime = lifetime;
        profile.amount = 1f;

        switch (surfaceType)
        {
            case TerrainSurfaceType.Sand:
                profile.color = new Color(0.86f, 0.76f, 0.56f);
                profile.size *= 1.15f;
                profile.lifetime *= 1.25f;
                break;
            case TerrainSurfaceType.Dirt:
                profile.color = new Color(0.52f, 0.40f, 0.28f);
                profile.size *= 0.95f;
                break;
            case TerrainSurfaceType.Rock:
                profile.color = new Color(0.58f, 0.55f, 0.51f);
                profile.size *= 0.8f;
                profile.lifetime *= 0.75f;
                break;
            case TerrainSurfaceType.Snow:
                profile.color = new Color(0.93f, 0.95f, 1f);
                profile.lifetime *= 1.4f;
                break;
            case TerrainSurfaceType.Grass:
                profile.color = new Color(0.52f, 0.54f, 0.38f);
                profile.amount *= 0.6f;
                break;
            case TerrainSurfaceType.Metal:
            case TerrainSurfaceType.Water:
                profile.visible = false;
                break;
        }

        if (surface != null)
        {
            if (surface.dustEnabled == false)
                profile.visible = false;

            Color tint = surface.dustTint;
            profile.color = new Color(
                profile.color.r * tint.r,
                profile.color.g * tint.g,
                profile.color.b * tint.b,
                tint.a);
            profile.size *= Mathf.Max(0.05f, surface.dustSize);
            profile.amount *= Mathf.Max(0.05f, surface.dustAmount);
        }

        // Allow the JSON effect name to bias the look without extra fields.
        string fx = effectName.ToLowerInvariant();
        if (fx.Contains("snow"))
            profile.color = new Color(0.93f, 0.95f, 1f);
        else if (fx.Contains("dirt") || fx.Contains("mud"))
            profile.color = new Color(0.52f, 0.40f, 0.28f);

        return profile;
    }

    private void ResolveSurface(Vector3 groundPoint)
    {
        surface = null;
        surfaceType = TerrainSurfaceType.Default;
        surfaceResolved = true;

        Vector3 origin = groundPoint + Vector3.up * 4f;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 10f, ~0, QueryTriggerInteraction.Ignore);

        Collider best = null;
        float bestY = float.NegativeInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.transform == null)
                continue;

            if (source != null && hit.transform.IsChildOf(source))
                continue;

            if (Mathf.Abs(hit.point.y - groundPoint.y) > 2f)
                continue;

            if (hit.point.y > bestY)
            {
                bestY = hit.point.y;
                best = hit.collider;
            }
        }

        if (best == null)
            return;

        surface = TerrainSurface.FromCollider(best);
        surfaceType = TerrainSurface.Resolve(best);
    }

    private void EmitPuff(DustProfile profile, Vector3 groundPoint, float speedRatio)
    {
        Vector3 forward = source.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.forward;

        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        Vector3 rear = groundPoint - forward * rearOffset;
        Vector3 offset = right * Random.Range(-spread, spread)
            + forward * Random.Range(-spread * 0.4f, spread * 0.4f);

        Vector3 position = rear + offset + Vector3.up * Random.Range(0.05f, 0.35f);

        Vector3 velocity = -forward * Random.Range(0.25f, 1.15f) * (0.5f + speedRatio)
            + right * Random.Range(-0.9f, 0.9f)
            + Vector3.up * Random.Range(0.35f, 1.3f);

        Color color = profile.color;
        color.a = profile.amount * Random.Range(0.78f, 1f);

        ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams();
        emit.position = position;
        emit.velocity = velocity;
        emit.startLifetime = profile.lifetime * Random.Range(0.85f, 1.35f);
        emit.startSize = profile.size * Random.Range(1f, 1.8f);
        emit.startColor = color;
        emit.rotation = Random.Range(0f, 360f);
        emit.angularVelocity = Random.Range(-18f, 18f);
        emit.applyShapeToPosition = true;

        dust.Emit(emit, 1);
    }

    private bool EnsureEffect()
    {
        if (dust != null)
            return true;

        Scene scene = SceneFunctions.GetScene();
        Transform anchor = scene != null ? scene.transform : transform;

        GameObject go = new GameObject("VehicleDustTrail_" + effectName);
        go.transform.SetParent(anchor, false);
        go.SetActive(false);

        dust = go.AddComponent<ParticleSystem>();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = dust.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSpeed = 0f;
        main.startSize = 1f;
        main.startLifetime = 1f;
        main.startColor = Color.white;
        main.gravityModifier = 0.08f;
        main.maxParticles = Mathf.Max(32, maxParticles);

        ParticleSystem.EmissionModule emission = dust.emission;
        emission.enabled = false;

        ParticleSystem.ShapeModule shape = dust.shape;
        shape.enabled = false;

        ParticleSystem.ColorOverLifetimeModule colorOverLifetime = dust.colorOverLifetime;
        colorOverLifetime.enabled = true;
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
                new GradientAlphaKey(1f, 0.08f),
                new GradientAlphaKey(0.85f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            });
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

        ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = dust.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f,
            new AnimationCurve(
                new Keyframe(0f, 0.55f),
                new Keyframe(0.4f, 1f),
                new Keyframe(1f, 1.5f)));

        ParticleSystem.LimitVelocityOverLifetimeModule limitVelocity = dust.limitVelocityOverLifetime;
        limitVelocity.enabled = true;
        limitVelocity.limit = 4f;
        limitVelocity.dampen = 0.08f;
        limitVelocity.space = ParticleSystemSimulationSpace.World;

        ParticleSystem.NoiseModule noise = dust.noise;
        noise.enabled = true;
        noise.strength = 0.22f;
        noise.frequency = 0.5f;
        noise.scrollSpeed = 0.2f;
        noise.damping = true;
        noise.octaveCount = 2;

        dustRenderer = go.GetComponent<ParticleSystemRenderer>();
        dustRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        dustRenderer.alignment = ParticleSystemRenderSpace.View;
        dustRenderer.sortMode = ParticleSystemSortMode.Distance;
        dustRenderer.shadowCastingMode = ShadowCastingMode.Off;
        dustRenderer.receiveShadows = false;
        dustRenderer.maxParticleSize = 8f;

        dustMaterial = CreateDustMaterial();
        if (dustMaterial != null)
            dustRenderer.sharedMaterial = dustMaterial;

        dust.gameObject.SetActive(true);
        dust.Play(false);
        return true;
    }

    private Material CreateDustMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Particles/Lit");
        if (shader == null)
            shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        if (shader == null)
            return null;

        dustTexture = CreatePuffTexture();
        Material material = new Material(shader);
        material.name = "VehicleDustTrail_Runtime";

        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", dustTexture);
        if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", dustTexture);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);

        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3000;

        return material;
    }

    private static Texture2D CreatePuffTexture()
    {
        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "VehicleDustTrailPuff";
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
                float noise = Mathf.Lerp(0.55f, 1f, Mathf.PerlinNoise(dx * 4.2f + 13.7f, dy * 4.2f + 7.1f));
                float radial = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - radius));
                pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(radial * radial * noise));
            }
        }

        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void OnDestroy()
    {
        if (dust != null)
            Destroy(dust.gameObject);

        if (dustMaterial != null)
            Destroy(dustMaterial);

        if (dustTexture != null)
            Destroy(dustTexture);

        dust = null;
        dustMaterial = null;
        dustTexture = null;
    }
}
