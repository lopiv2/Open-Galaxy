using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Grass carpet (terrain-detail style), separate from TileVegetation on purpose.
// One billboard mesh per entry, scattered by patch noise, drawn with GPU
// instancing. Far instances shrink away between fadeStart and maxDistance
// instead of popping. No per-instance GameObjects, no LOD meshes: the prefab
// IS the billboard.
// ExecuteAlways + OnRenderObject make it visible both in play mode and in
// the editor Terrain Preview window.
[ExecuteAlways]
public class TileGrass : MonoBehaviour
{
    private const int MaxInstancesPerBatch = 1023;

    private Mesh mesh;
    private Material material;
    private Matrix4x4[] localMatrices;
    private Matrix4x4[] worldFlat;
    private Matrix4x4[] scratch;
    private Bounds localBounds;
    private Transform viewer;
    private float maxDistanceSqr;
    private float fadeStartSqr;
    private Vector3 lastWorldPosition;
    private bool initialized;
    private GrassSettings settingsRef;

    public static void Attach(GameObject tile, Vector2Int coordinate, float tileSize,
        TerrainGenerator generator, GrassPrototype prototype, Transform viewer,
        int vertsPerSide = 0)
    {
        if (tile == null || generator == null || prototype == null || prototype.mesh == null)
        {
            return;
        }

        TileGrass grass = tile.AddComponent<TileGrass>();
        grass.hideFlags = tile.hideFlags;
        grass.Initialize(coordinate, tileSize, generator, prototype, viewer, vertsPerSide);
    }

    private void Initialize(Vector2Int coordinate, float tileSize, TerrainGenerator generator,
        GrassPrototype prototype, Transform viewer, int vertsPerSide = 0)
    {
        mesh = prototype.mesh;
        material = prototype.material;
        this.viewer = viewer;

        GrassSettings settings = prototype.settings;
        settingsRef = settings;
        float distance = Mathf.Max(1f, settings.maxDistance);
        maxDistanceSqr = distance * distance;
        float fade = settings.fadeStart > 0f ? Mathf.Min(settings.fadeStart, distance) : distance * 0.6f;
        fadeStartSqr = fade * fade;

        int requested = Mathf.Max(0, settings.countPerTile);
        int maxAttempts = Mathf.Clamp(settings.placementAttempts, 1, 8);
        float maxSlope = settings.maxSlope;

        System.Random random = new System.Random(
            settings.seedOffset
            ^ coordinate.x * 73856093
            ^ coordinate.y * 19349663);

        List<Matrix4x4> placements = new List<Matrix4x4>(requested);

        for (int i = 0; i < requested; i++)
        {
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                float x = (float)random.NextDouble() * tileSize;
                float z = (float)random.NextDouble() * tileSize;
                Vector3 sample = new Vector3(x, 0f, z);
                float height = generator.GetHeightAtLocalPosition(coordinate, sample);

                if (height < generator.waterLevel)
                {
                    continue;
                }

                if (maxSlope > 0f && maxSlope < 90f)
                {
                    const float step = 2f;
                    float left = generator.GetHeightAtLocalPosition(
                        coordinate, sample + new Vector3(-step, 0f, 0f));
                    float right = generator.GetHeightAtLocalPosition(
                        coordinate, sample + new Vector3(step, 0f, 0f));
                    float back = generator.GetHeightAtLocalPosition(
                        coordinate, sample + new Vector3(0f, 0f, -step));
                    float front = generator.GetHeightAtLocalPosition(
                        coordinate, sample + new Vector3(0f, 0f, step));

                    Vector3 normal = new Vector3(left - right, step * 2f, back - front).normalized;
                    if (Vector3.Angle(normal, Vector3.up) > maxSlope)
                    {
                        continue;
                    }
                }

                if (settings.patchScale > 0f)
                {
                    float wx = (coordinate.x * tileSize + x) * settings.patchScale;
                    float wz = (coordinate.y * tileSize + z) * settings.patchScale;
                    if (PatchNoise(wx, wz, settings.seedOffset) < settings.patchThreshold)
                    {
                        continue;
                    }
                }

                float scale = Mathf.Lerp(settings.minScale, settings.maxScale, (float)random.NextDouble());
                float yaw = (float)random.NextDouble() * 360f;

                // Glue to the rendered mesh surface (not the analytic noise
                // height): the tile mesh is linear between grid vertices, so
                // on rugged ground the chord deviates from the analytic
                // height and blades would float or sink. No manual offset.
                float groundY = height;
                if (vertsPerSide > 1)
                {
                    groundY = generator.GetMeshHeight(
                        coordinate.x * tileSize + x,
                        coordinate.y * tileSize + z,
                        vertsPerSide);
                }

                placements.Add(Matrix4x4.TRS(
                    new Vector3(x, groundY + settings.yOffset * scale, z),
                    Quaternion.Euler(0f, yaw, 0f),
                    Vector3.one * scale));
                break;
            }
        }

        localMatrices = placements.ToArray();
        worldFlat = new Matrix4x4[localMatrices.Length];
        scratch = new Matrix4x4[MaxInstancesPerBatch];

        localBounds = new Bounds(
            new Vector3(tileSize * 0.5f, 0f, tileSize * 0.5f),
            new Vector3(tileSize, 2000f, tileSize));

        RebuildWorldMatrices();
        initialized = true;
    }

    private void RebuildWorldMatrices()
    {
        Matrix4x4 tileToWorld = transform.localToWorldMatrix;
        for (int i = 0; i < localMatrices.Length; i++)
        {
            worldFlat[i] = tileToWorld * localMatrices[i];
        }

        lastWorldPosition = transform.position;
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
    }

    private void Update()
    {
        if (Application.isPlaying)
        {
            Draw(null);
        }
    }

    private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (!Application.isPlaying)
        {
            Draw(camera);
        }
    }

    private void Draw(Camera camera)
    {
        if (!initialized || localMatrices == null || localMatrices.Length == 0
            || worldFlat == null || mesh == null || material == null)
        {
            return;
        }

        if (transform.position != lastWorldPosition)
        {
            RebuildWorldMatrices();
        }

        // Native terrain grass follows the camera, not an anchor object: on
        // foot the ship (viewer) can be hundreds of metres away while the
        // player walks through bare ground. In play mode the active camera
        // wins; the viewer stays as fallback (and is the only reference in
        // the editor preview, where there is no gameplay camera).
        Transform target = viewer;
        if ((Application.isPlaying || target == null) && Camera.main != null)
            target = Camera.main.transform;

        // Draw every submesh with the single grass material (mirrors
        // TileVegetation.DrawBatch, which draws all submeshes instead of
        // only submesh 0, so multi-part billboards are never half-missing).
        int subMeshCount = Mathf.Max(1, mesh.subMeshCount);

        if (Application.isPlaying && settingsRef != null)
            TileVegetation.ApplySceneWind(material, settingsRef.windStrength, settingsRef.windSpeed, settingsRef.windFrequency);

        // No viewer: draw everything (standalone editor preview).
        if (target == null)
        {
            int offset = 0;
            int remaining = worldFlat.Length;
            while (remaining > 0)
            {
                int count = Mathf.Min(remaining, MaxInstancesPerBatch);
                for (int i = 0; i < count; i++)
                    scratch[i] = worldFlat[offset + i];
                DrawMatrices(scratch, count, subMeshCount, camera);
                offset += count;
                remaining -= count;
            }
            return;
        }

        Vector3 vp = target.position;
        int n = 0;
        for (int i = 0; i < worldFlat.Length; i++)
        {
            Matrix4x4 w = worldFlat[i];
            float dx = w.m03 - vp.x;
            float dz = w.m23 - vp.z;
            float flat2 = dx * dx + dz * dz;
            if (flat2 > maxDistanceSqr)
                continue;

            if (flat2 > fadeStartSqr)
            {
                float t = (Mathf.Sqrt(flat2) - Mathf.Sqrt(fadeStartSqr))
                    / Mathf.Max(1f, Mathf.Sqrt(maxDistanceSqr) - Mathf.Sqrt(fadeStartSqr));
                float s = Mathf.Max(0.001f, 1f - t);
                Vector3 pos = new Vector3(w.m03, w.m13, w.m23);
                Vector3 scl = new Vector3(w.m00, w.m11, w.m22) * s;
                float yaw = Mathf.Atan2(w.m02, w.m00);
                w = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f), scl);
            }

            scratch[n++] = w;
            if (n == MaxInstancesPerBatch)
            {
                DrawMatrices(scratch, n, subMeshCount, camera);
                n = 0;
            }
        }

        if (n > 0)
        {
            DrawMatrices(scratch, n, subMeshCount, camera);
        }
    }

    private void DrawMatrices(Matrix4x4[] matrices, int count, int subMeshCount, Camera camera)
    {
        for (int sub = 0; sub < subMeshCount; sub++)
        {
            Graphics.DrawMeshInstanced(
                mesh, sub, material, matrices, count,
                null, ShadowCastingMode.Off, false,
                gameObject.layer, camera, LightProbeUsage.Off);
        }
    }

    private void LateUpdate()
    {
        if (initialized && worldFlat != null
            && transform.position != lastWorldPosition)
        {
            RebuildWorldMatrices();
        }
    }

    private static float PatchHash(int x, int y, int seed)
    {
        int h = x * 374761393 + y * 668265263 + seed * 1442695041;
        h = (h ^ (h >> 13)) * 1274126177;
        h ^= h >> 16;
        return (h & 0x7fffffff) / (float)0x7fffffff;
    }

    private static float PatchNoise(float x, float y, int seed)
    {
        float total = 0f;
        float amp = 0.65f;
        float freq = 1f;
        for (int o = 0; o < 2; o++)
        {
            float fx = x * freq;
            float fz = y * freq;
            int x0 = Mathf.FloorToInt(fx);
            int z0 = Mathf.FloorToInt(fz);
            float tx = fx - x0;
            float tz = fz - z0;
            float sx = tx * tx * (3f - 2f * tx);
            float sz = tz * tz * (3f - 2f * tz);
            float a = PatchHash(x0, z0, seed + o * 101);
            float b = PatchHash(x0 + 1, z0, seed + o * 101);
            float c = PatchHash(x0, z0 + 1, seed + o * 101);
            float d = PatchHash(x0 + 1, z0 + 1, seed + o * 101);
            total += Mathf.Lerp(Mathf.Lerp(a, b, sx), Mathf.Lerp(c, d, sx), sz) * amp;
            amp *= 0.35f;
            freq *= 2.7f;
        }
        return total;
    }
}

// Resolved runtime data for one GrassSettings entry. Built once per planet
// by TerrainStreamer so every tile shares the same mesh and material.
public class GrassPrototype
{
    public Mesh mesh;
    public Material material;
    public GrassSettings settings;
}
