using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Dense camera-anchored grass field (native-detail feel).
//
// TileGrass scatters a few hundred billboards over a whole 1 km tile, so it
// can never look like a carpet (roughly one blade per thousand m2). This
// field instead keeps thousands of billboards inside a small disc around the
// viewer (player camera in play mode, dummy viewer in the editor preview),
// recycling the slots that fall behind as the viewer moves. Slot positions
// are world-stable, so patch clumps don't swim; only recycled slots resample
// height/yaw/scale. TileGrass stays as the sparse far layer (disc edge out
// to its maxDistance).
[ExecuteAlways]
public class GrassField : MonoBehaviour
{
    private const int MaxInstancesPerBatch = 1023;

    private class Layer
    {
        public Mesh mesh;
        public Material material;
        public GrassSettings settings;
        public float radius;
        public Matrix4x4[] matrices;
        public Vector2[] xz;
        public int cursor;
    }

    private TerrainGenerator generator;
    private Transform target;
    private Transform frame;
    private float tileSize = 1000f;
    private int tileVertsPerSide;
    private float radiusCap = 70f;
    private int recyclePerFrame = 600;
    private float maxAltitude = 250f;
    private readonly List<Layer> layers = new List<Layer>();
    private readonly Matrix4x4[] scratch = new Matrix4x4[MaxInstancesPerBatch];
    private Vector3 lastFramePos;
    private Matrix4x4 frameToWorld = Matrix4x4.identity;
    private Matrix4x4 worldToFrame = Matrix4x4.identity;
    private float groundAtCenter;
    private int tick;
    private bool initialized;

    public void Initialize(TerrainGenerator generator, GrassPrototype[] prototypes,
        Transform target, Transform frame, float tileSize,
        float radiusCap, int recyclePerFrame, float maxAltitude,
        int vertsPerSide = 0)
    {
        this.generator = generator;
        this.target = target;
        this.frame = frame;
        this.tileSize = Mathf.Max(1f, tileSize);
        this.radiusCap = Mathf.Max(10f, radiusCap);
        this.recyclePerFrame = Mathf.Max(50, recyclePerFrame);
        this.maxAltitude = Mathf.Max(50f, maxAltitude);
        this.tileVertsPerSide = Mathf.Max(0, vertsPerSide);
        layers.Clear();

        if (generator != null && prototypes != null)
        {
            foreach (GrassPrototype prototype in prototypes)
            {
                if (prototype == null || prototype.mesh == null
                    || prototype.material == null || prototype.settings == null
                    || prototype.settings.enabled == false)
                    continue;

                int count = prototype.settings.fieldCount > 0
                    ? prototype.settings.fieldCount
                    : Mathf.Max(0, prototype.settings.countPerTile);
                if (count <= 0)
                    continue;

                Layer layer = new Layer
                {
                    mesh = prototype.mesh,
                    material = prototype.material,
                    settings = prototype.settings,
                    radius = Mathf.Min(
                        Mathf.Max(1f, prototype.settings.maxDistance), this.radiusCap),
                    matrices = new Matrix4x4[count],
                    xz = new Vector2[count],
                    cursor = 0
                };

                Matrix4x4 zero = Matrix4x4.TRS(
                    Vector3.zero, Quaternion.identity, Vector3.zero);
                for (int i = 0; i < count; i++)
                    layer.matrices[i] = zero;

                layers.Add(layer);
            }
        }

        RefreshFrameMatrices();
        Vector2 center = FrameCenter();
        groundAtCenter = SampleHeight(center.x, center.y);

        // Synchronous prefill so the field is populated from the first frame
        // (also what fills it in the editor preview).
        foreach (Layer layer in layers)
            for (int i = 0; i < layer.matrices.Length; i++)
                Respawn(layer, i, center.x, center.y);

        initialized = true;
    }

    private void RefreshFrameMatrices()
    {
        if (frame != null)
        {
            frameToWorld = frame.localToWorldMatrix;
            worldToFrame = frame.worldToLocalMatrix;
            lastFramePos = frame.position;
        }
        else
        {
            frameToWorld = Matrix4x4.identity;
            worldToFrame = Matrix4x4.identity;
        }
    }

    private Vector2 FrameCenter()
    {
        // In play mode the disc follows the active camera (native detail
        // behaviour): on foot the ship can be hundreds of metres away while
        // the player walks through bare ground. In the editor preview there
        // is no gameplay camera, so the dummy viewer anchor is used.
        Transform follow = target;
        if (Application.isPlaying && Camera.main != null)
            follow = Camera.main.transform;

        Vector3 targetWorld;
        if (follow != null)
            targetWorld = follow.position;
        else
            return Vector2.zero;

        Vector3 local = worldToFrame.MultiplyPoint(targetWorld);
        return new Vector2(local.x, local.z);
    }

    private float SampleHeight(float frameX, float frameZ)
    {
        if (generator == null)
            return 0f;

        Vector2Int tile = new Vector2Int(
            Mathf.FloorToInt(frameX / tileSize),
            Mathf.FloorToInt(frameZ / tileSize));
        Vector3 local = new Vector3(
            frameX - tile.x * tileSize, 0f, frameZ - tile.y * tileSize);
        return generator.GetHeightAtLocalPosition(tile, local);
    }

    // Places one slot at a random point of the disc. A few tries to satisfy
    // water/slope/patch; failures park the slot at zero scale (invisible).
    private void Respawn(Layer layer, int index, float centerX, float centerZ)
    {
        GrassSettings settings = layer.settings;

        for (int attempt = 0; attempt < 3; attempt++)
        {
            float angle = Random.value * Mathf.PI * 2f;
            float dist = Mathf.Sqrt(Random.value) * layer.radius;
            float x = centerX + Mathf.Cos(angle) * dist;
            float z = centerZ + Mathf.Sin(angle) * dist;
            float height = SampleHeight(x, z);

            if (height < generator.waterLevel)
                continue;

            if (settings.maxSlope > 0f && settings.maxSlope < 90f)
            {
                const float step = 2f;
                float left = SampleHeight(x - step, z);
                float right = SampleHeight(x + step, z);
                float back = SampleHeight(x, z - step);
                float front = SampleHeight(x, z + step);
                Vector3 normal = new Vector3(
                    left - right, step * 2f, back - front).normalized;
                if (Vector3.Angle(normal, Vector3.up) > settings.maxSlope)
                    continue;
            }

            if (settings.patchScale > 0f)
            {
                float wx = x * settings.patchScale;
                float wz = z * settings.patchScale;
                if (PatchNoise(wx, wz, settings.seedOffset) < settings.patchThreshold)
                    continue;
            }

            float scale = Mathf.Lerp(settings.minScale, settings.maxScale, Random.value);
            float yaw = Random.value * 360f;
            // Glue to the rendered mesh surface (see TileGrass): bilinear
            // match of the tile grid, no manual offset.
            float groundY = height;
            if (tileVertsPerSide > 1)
                groundY = generator.GetMeshHeight(x, z, tileVertsPerSide);
            Matrix4x4 local = Matrix4x4.TRS(
                new Vector3(x, groundY + settings.yOffset * scale, z),
                Quaternion.Euler(0f, yaw, 0f),
                Vector3.one * scale);
            layer.matrices[index] = frameToWorld * local;
            layer.xz[index] = new Vector2(x, z);
            return;
        }

        layer.matrices[index] = Matrix4x4.TRS(
            Vector3.zero, Quaternion.identity, Vector3.zero);
        layer.xz[index] = new Vector2(centerX, centerZ);
    }

    private void Recycle(Vector2 center, int budget)
    {
        foreach (Layer layer in layers)
        {
            if (budget <= 0)
                return;

            float radiusSqr = layer.radius * layer.radius;
            int count = layer.matrices.Length;

            for (int n = 0; n < count && budget > 0; n++)
            {
                layer.cursor++;
                if (layer.cursor >= count)
                    layer.cursor = 0;

                Vector2 p = layer.xz[layer.cursor];
                float dx = p.x - center.x;
                float dz = p.y - center.y;
                if (dx * dx + dz * dz > radiusSqr)
                {
                    Respawn(layer, layer.cursor, center.x, center.y);
                    budget--;
                }
            }
        }
    }

    private void RefreshAndDraw(Camera camera)
    {
        if (!initialized || layers.Count == 0 || generator == null)
            return;

        if (frame != null && frame.position != lastFramePos)
        {
            // Floating origin shift: recompose every stored matrix once.
            Matrix4x4 oldToWorld = frameToWorld;
            RefreshFrameMatrices();
            Matrix4x4 delta = frameToWorld * oldToWorld.inverse;
            foreach (Layer layer in layers)
                for (int i = 0; i < layer.matrices.Length; i++)
                    layer.matrices[i] = delta * layer.matrices[i];
        }

        Vector3 targetWorld = target != null
            ? target.position
            : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
        Vector2 center = FrameCenter();

        tick++;
        if (tick % 30 == 0)
            groundAtCenter = SampleHeight(center.x, center.y);

        // Too high above ground (fast flight): skip work, resume on descent.
        if (targetWorld.y - groundAtCenter > maxAltitude)
            return;

        Recycle(center, recyclePerFrame);

        bool windy = Application.isPlaying;
        foreach (Layer layer in layers)
        {
            if (windy)
                TileVegetation.ApplySceneWind(layer.material,
                    layer.settings.windStrength,
                    layer.settings.windSpeed,
                    layer.settings.windFrequency);

            int subMeshCount = Mathf.Max(1, layer.mesh.subMeshCount);
            int offset = 0;
            int remaining = layer.matrices.Length;
            while (remaining > 0)
            {
                int count = Mathf.Min(remaining, MaxInstancesPerBatch);
                for (int i = 0; i < count; i++)
                    scratch[i] = layer.matrices[offset + i];
                for (int sub = 0; sub < subMeshCount; sub++)
                {
                    Graphics.DrawMeshInstanced(
                        layer.mesh, sub, layer.material, scratch, count,
                        null, ShadowCastingMode.Off, false,
                        gameObject.layer, camera, LightProbeUsage.Off);
                }
                offset += count;
                remaining -= count;
            }
        }
    }

    private void Update()
    {
        if (Application.isPlaying)
            RefreshAndDraw(null);
    }

    private void HandleBeginCameraRendering(
        ScriptableRenderContext context, Camera camera)
    {
        if (!Application.isPlaying)
            RefreshAndDraw(camera);
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
    }

    // Deterministic 2D value noise (two octaves) for grass patch masks.
    // Same layout as TileGrass/TileVegetation so clumps agree everywhere.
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
