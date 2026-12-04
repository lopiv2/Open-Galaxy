using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Per-tile vegetation drawn with GPU instancing.
//
// One component is attached to each close terrain tile, so bushes/trees stream
// in and out with the terrain instead of living in a global forest that would
// float when tiles unload. Placements are deterministic per tile coordinate
// (same layout every time the tile is rebuilt) and heights come straight from
// TerrainGenerator, so no physics raycasts or collider baking are required.
// ExecuteAlways + OnRenderObject make the same component visible both in play
// mode and in the editor Terrain Preview window.
[ExecuteAlways]
public class TileVegetation : MonoBehaviour
{
    private const int MaxInstancesPerBatch = 1023;

    private Mesh mesh;
    private Material[] materials;
    private Mesh lodMesh;
    private Material[] lodMaterials;
    private float lodDistanceSqr;
    private Matrix4x4[] localMatrices;
    private Matrix4x4[][] worldBatches;
    private int[] batchCounts;
    // Flat world matrices for the per-instance LOD path (grass-style:
    // near = full mesh, far = billboard, beyond maxDistance culled).
    private Matrix4x4[] worldFlat;
    private Matrix4x4[] nearScratch;
    private Matrix4x4[] farScratch;
    private Bounds localBounds;
    private Transform viewer;
    private float maxDistanceSqr;
    private Vector3 lastWorldPosition;
    private bool initialized;
    private VegetationSettings settingsRef;

    // Scene wind link: a Unity WindZone (Create > Wind Zone) scales the JSON
    // wind at runtime. No zone = JSON values as-is. Cached + rescanned.
    private static WindZone cachedZone;
    private static float nextZoneScan;

    public static void Attach(GameObject tile, Vector2Int coordinate, float tileSize,
        TerrainGenerator generator, VegetationPrototype prototype, Transform viewer,
        int vertsPerSide = 0)
    {
        if (tile == null || generator == null || prototype == null || prototype.mesh == null)
        {
            return;
        }

        TileVegetation vegetation = tile.AddComponent<TileVegetation>();
        vegetation.hideFlags = tile.hideFlags;
        vegetation.Initialize(coordinate, tileSize, generator, prototype, viewer, vertsPerSide);
    }

    private void Initialize(Vector2Int coordinate, float tileSize, TerrainGenerator generator,
        VegetationPrototype prototype, Transform viewer, int vertsPerSide = 0)
    {
        mesh = prototype.mesh;
        materials = prototype.materials;
        lodMesh = prototype.lodMesh;
        lodMaterials = prototype.lodMaterials;
        this.viewer = viewer;

        VegetationSettings settings = prototype.settings;
        settingsRef = settings;
        float distance = Mathf.Max(1f, settings.maxDistance);
        maxDistanceSqr = distance * distance;
        float lodDist = Mathf.Max(0f, settings.lodDistance);
        lodDistanceSqr = lodDist * lodDist;

        int requested = Mathf.Max(0, settings.countPerTile);
        int maxAttempts = Mathf.Clamp(settings.placementAttempts, 1, 16);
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

                // Underwater: failed attempt, so vegetation concentrates on land.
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

                // Grass-carpet mode: keep clumps, clear the rest.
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

                // Glue to the rendered mesh surface (see TileGrass): the
                // tile mesh is linear between grid vertices, so analytic
                // heights float above bumps. No manual offset needed.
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

        int batchCount = Mathf.Max(1,
            Mathf.CeilToInt(localMatrices.Length / (float)MaxInstancesPerBatch));
        worldBatches = new Matrix4x4[batchCount][];
        batchCounts = new int[batchCount];

        for (int batch = 0; batch < batchCount; batch++)
        {
            int offset = batch * MaxInstancesPerBatch;
            int count = Mathf.Clamp(localMatrices.Length - offset, 0, MaxInstancesPerBatch);
            batchCounts[batch] = count;
            worldBatches[batch] = new Matrix4x4[count];
        }

        localBounds = new Bounds(
            new Vector3(tileSize * 0.5f, 0f, tileSize * 0.5f),
            new Vector3(tileSize, 2000f, tileSize));

        RebuildWorldMatrices();
        initialized = true;
    }

    private void RebuildWorldMatrices()
    {
        Matrix4x4 tileToWorld = transform.localToWorldMatrix;
        int index = 0;

        if (worldFlat == null || worldFlat.Length != localMatrices.Length)
            worldFlat = new Matrix4x4[localMatrices.Length];

        for (int batch = 0; batch < worldBatches.Length; batch++)
        {
            Matrix4x4[] matrices = worldBatches[batch];
            for (int i = 0; i < matrices.Length; i++)
            {
                Matrix4x4 w = tileToWorld * localMatrices[index];
                matrices[i] = w;
                worldFlat[index] = w;
                index++;
            }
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

    // Play mode: one draw per frame.
    private void Update()
    {
        if (Application.isPlaying)
        {
            Draw(null);
        }
    }

    // Edit mode: draw for the camera that is about to render. Update is
    // throttled in the editor, so relying on it left the terrain preview empty
    // until something forced a player-loop tick.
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
            || worldBatches == null || batchCounts == null
            || mesh == null || materials == null || materials.Length == 0)
        {
            return;
        }

        if (transform.position != lastWorldPosition)
        {
            RebuildWorldMatrices();
        }

        // Same camera-following rule as TileGrass: instanced grass/LOD is
        // culled around the player camera in play mode (native detail
        // behaviour), around the fixed viewer otherwise (ship anchor in
        // game setup, dummy viewer in the editor preview).
        Transform target = viewer;
        if ((Application.isPlaying || target == null) && Camera.main != null)
            target = Camera.main.transform;

        // No viewer (e.g. a standalone editor preview) means no distance culling.
        // With a LOD mesh, instances are bucketed individually (terrain-detail
        // style): near = full mesh, far = billboard, beyond maxDistance culled.
        // Without LOD, the whole tile shares one mesh (per-tile switch).
        bool useInstanceLod = lodMesh != null && lodMaterials != null && lodMaterials.Length > 0
            && lodDistanceSqr > 0f && target != null && worldFlat != null;

        if (target != null && !useInstanceLod)
        {
            Bounds worldBounds = new Bounds(
                transform.TransformPoint(localBounds.center),
                Vector3.Scale(localBounds.size, transform.lossyScale));

            float sqrDist = worldBounds.SqrDistance(target.position);
            if (sqrDist > maxDistanceSqr)
            {
                return;
            }
            if (lodMesh != null && lodMaterials != null && lodMaterials.Length > 0
                && lodDistanceSqr > 0f && sqrDist > lodDistanceSqr)
            {
                if (Application.isPlaying && settingsRef != null)
                    ApplySceneWind(lodMaterials, settingsRef);
                DrawBatch(lodMesh, lodMaterials, worldBatches, batchCounts, camera);
                return;
            }
        }
        else if (target != null)
        {
            Bounds worldBounds = new Bounds(
                transform.TransformPoint(localBounds.center),
                Vector3.Scale(localBounds.size, transform.lossyScale));

            if (worldBounds.SqrDistance(target.position) > maxDistanceSqr)
            {
                return;
            }
        }

        if (useInstanceLod)
        {
            DrawInstanceLod(target, camera);
            return;
        }

        if (Application.isPlaying && settingsRef != null)
            ApplySceneWind(materials, settingsRef);
        DrawBatch(mesh, materials, worldBatches, batchCounts, camera);
    }

    private void DrawBatch(Mesh drawMesh, Material[] drawMaterials,
        Matrix4x4[][] batches, int[] counts, Camera camera)
    {
        int subMeshCount = Mathf.Clamp(drawMesh.subMeshCount, 1, drawMaterials.Length);
        for (int sub = 0; sub < subMeshCount; sub++)
        {
            Material subMaterial = drawMaterials[sub];
            if (subMaterial == null)
                continue;

            for (int batch = 0; batch < batches.Length; batch++)
            {
                if (counts[batch] == 0)
                {
                    continue;
                }

                Graphics.DrawMeshInstanced(
                    drawMesh,
                    sub,
                    subMaterial,
                    batches[batch],
                    counts[batch],
                    null,
                    ShadowCastingMode.Off,
                    false,
                    gameObject.layer,
                    camera,
                    LightProbeUsage.Off);
            }
        }
    }

    // Per-instance LOD + culling. Scratch buffers avoid per-frame allocation;
    // flushed in 1023-instance chunks that DrawMeshInstanced accepts.
    private void DrawInstanceLod(Transform target, Camera camera)
    {
        if (nearScratch == null || nearScratch.Length != MaxInstancesPerBatch)
        {
            nearScratch = new Matrix4x4[MaxInstancesPerBatch];
            farScratch = new Matrix4x4[MaxInstancesPerBatch];
        }

        if (Application.isPlaying && settingsRef != null)
        {
            ApplySceneWind(materials, settingsRef);
            ApplySceneWind(lodMaterials, settingsRef);
        }

        Vector3 vp = target.position;
        int nn = 0;
        int nf = 0;

        for (int i = 0; i < worldFlat.Length; i++)
        {
            Matrix4x4 w = worldFlat[i];
            float dx = w.m03 - vp.x;
            float dy = w.m13 - vp.y;
            float dz = w.m23 - vp.z;
            float d2 = dx * dx + dy * dy + dz * dz;

            if (d2 > maxDistanceSqr)
                continue;

            if (d2 > lodDistanceSqr)
            {
                farScratch[nf++] = w;
                if (nf == MaxInstancesPerBatch)
                {
                    DrawMatrices(lodMesh, lodMaterials, farScratch, nf, camera);
                    nf = 0;
                }
            }
            else
            {
                nearScratch[nn++] = w;
                if (nn == MaxInstancesPerBatch)
                {
                    DrawMatrices(mesh, materials, nearScratch, nn, camera);
                    nn = 0;
                }
            }
        }

        if (nf > 0)
            DrawMatrices(lodMesh, lodMaterials, farScratch, nf, camera);
        if (nn > 0)
            DrawMatrices(mesh, materials, nearScratch, nn, camera);
    }

    private void DrawMatrices(Mesh drawMesh, Material[] drawMaterials,
        Matrix4x4[] matrices, int count, Camera camera)
    {
        int subMeshCount = Mathf.Clamp(drawMesh.subMeshCount, 1, drawMaterials.Length);
        for (int sub = 0; sub < subMeshCount; sub++)
        {
            Material subMaterial = drawMaterials[sub];
            if (subMaterial == null)
                continue;

            Graphics.DrawMeshInstanced(
                drawMesh,
                sub,
                subMaterial,
                matrices,
                count,
                null,
                ShadowCastingMode.Off,
                false,
                gameObject.layer,
                camera,
                LightProbeUsage.Off);
        }
    }

    // Deterministic 2D value noise (two octaves) for grass patch masks.
    // Integer lattice, same layout every time a tile rebuilds.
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

    // Scales the JSON wind by the scene WindZone (if any). windMain (m/s)
    // acts as a strength multiplier, turbulence as extra speed. Direction
    // follows the zone transform. Materials are shared per prototype, so
    // every tile writes the same values (idempotent). No zone = JSON as-is.
    internal static void ApplySceneWind(Material[] mats, VegetationSettings s)
    {
        if (s == null)
            return;
        ApplySceneWind(mats, s.windStrength, s.windSpeed, s.windFrequency);
    }

    internal static void ApplySceneWind(Material mat, float strength, float speed, float frequency)
    {
        ApplySceneWind(mat != null ? new Material[] { mat } : null, strength, speed, frequency);
    }

    internal static void ApplySceneWind(Material[] mats, float strength, float speed, float frequency)
    {
        float now = Time.realtimeSinceStartup;
        if (cachedZone == null && now >= nextZoneScan)
        {
            nextZoneScan = now + 5f;
            cachedZone = Object.FindAnyObjectByType<WindZone>(FindObjectsInactive.Exclude);
        }
        if (cachedZone == null || mats == null)
            return;

        float strengthMult = 1f + Mathf.Max(0f, cachedZone.windMain);
        float speedMult = 1f + Mathf.Max(0f, cachedZone.windTurbulence) * 0.5f;
        Vector3 fwd = cachedZone.transform.forward;
        Vector2 dir = new Vector2(fwd.x, fwd.z);
        if (dir.sqrMagnitude < 0.0001f)
            dir = new Vector2(1f, 0f);
        dir.Normalize();

        foreach (Material m in mats)
        {
            if (m == null)
                continue;
            if (m.HasProperty("_WindStrength"))
                m.SetFloat("_WindStrength", strength * strengthMult);
            if (m.HasProperty("_WindSpeed"))
                m.SetFloat("_WindSpeed", speed * speedMult);
            if (m.HasProperty("_WindDirection"))
                m.SetVector("_WindDirection", new Vector4(dir.x, 0f, dir.y, 0f));
        }
    }

    // Play mode: keep matrices in sync when the floating origin moves a tile.
    private void LateUpdate()
    {
        if (initialized && worldBatches != null
            && transform.position != lastWorldPosition)
        {
            RebuildWorldMatrices();
        }
    }
}

// Resolved runtime data for one VegetationSettings entry. Built once per
// planet by TerrainStreamer so every tile shares the same mesh and materials.
// materials[] is parallel to mesh submeshes; material is materials[0] for
// single-material callers.
public class VegetationPrototype
{
    public Mesh mesh;
    public Material material;
    public Material[] materials;
    public Mesh lodMesh;
    public Material[] lodMaterials;
    public VegetationSettings settings;
}
