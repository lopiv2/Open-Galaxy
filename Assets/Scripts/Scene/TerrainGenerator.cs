using UnityEngine;

/// <summary>
/// Generates a single terrain tile mesh using FastNoiseLite with varied, natural terrain.
/// Uses a biome blending system similar to the proven terrain manager.
/// </summary>
public class TerrainGenerator
{
    private readonly int seed;
    private readonly float tileSize;
    private readonly int verticesPerSide;
    private readonly float maxHeight;
    private readonly AnimationCurve heightCurve;
    private readonly float tileNoiseScale;

    private readonly FastNoiseLite mountainNoise;
    private readonly FastNoiseLite hillNoise;
    private readonly FastNoiseLite desertNoise;
    private readonly FastNoiseLite plainsNoise;
    private readonly FastNoiseLite biomeNoise;
    private readonly FastNoiseLite cliffMaskNoise;
    private readonly FastNoiseLite cliffCanyonNoise;
    private readonly FastNoiseLite cliffRegionNoise;

    // Amplitude multipliers for each biome - these need to be MUCH larger
    public float plainsAmp = 50f;
    public float desertAmp = 100f;
    public float hillsAmp = 200f;
    public float mountAmp = 400f;

    // Cliff / mesa layer. Disabled by default so existing planets keep the
    // exact same terrain. Everything is world-space, so tiles stay seamless.
    public bool cliffsEnabled = false;
    public float cliffMesaHeight = 60f;
    public float cliffMesaRoughness = 25f;
    public float cliffEdgeWidth = 0.02f;
    public float cliffCanyonDepth = 55f;
    public float cliffCanyonWidth = 0.06f;
    public float cliffStrength = 1f;
    // 0..1: fraction of the planet covered by cliff regions. The regions are
    // picked by a low-frequency noise seeded from the planet seed, so the
    // same seed always produces the same cliff/dune zones anywhere in the
    // world. 0 = none, 1 = everywhere.
    public float cliffCoverage = 1f;
    public float cliffRegionFrequency = 0.00012f;
    public float cliffRegionFeather = 0.06f;
    public float cliffMaskThreshold = 0.45f;
    public float cliffMaskFrequency = 0.00045f;

    private float appliedMaskFrequency = -1f;
    private float appliedRegionFrequency = -1f;

    // Biome percentages
    public float plainsShare = 0.25f;
    public float desertShare = 0.25f;
    public float hillsShare = 0.25f;
    // Uniform vertical offset applied before cliffs (lets ocean worlds sit
    // their terrain mostly below sea level). 0 = historical behaviour.
    public float baseHeight;
    // Anything below this height counts as submerged (vegetation/props/POIs
    // skip it, landing is refused). NegativeInfinity = dry planet.
    public float waterLevel = float.NegativeInfinity;

    public TerrainGenerator(
        int seed,
        float tileSize,
        int verticesPerSide,
        float maxHeight,
        AnimationCurve heightCurve,
        float tileNoiseScale = 0.2f
    )
    {
        this.seed = seed;
        this.tileSize = tileSize;
        this.verticesPerSide = verticesPerSide;
        this.maxHeight = maxHeight;
        this.heightCurve = heightCurve ?? AnimationCurve.Linear(0, 0, 1, 1);
        this.tileNoiseScale = tileNoiseScale;

        mountainNoise = new FastNoiseLite(seed);
        hillNoise = new FastNoiseLite(seed + 1);
        desertNoise = new FastNoiseLite(seed + 2);
        plainsNoise = new FastNoiseLite(seed + 3);
        biomeNoise = new FastNoiseLite(seed + 4);
        cliffMaskNoise = new FastNoiseLite(seed + 5);
        cliffCanyonNoise = new FastNoiseLite(seed + 6);
        cliffRegionNoise = new FastNoiseLite(seed + 7);

        InitializeNoiseGenerators();
    }

    private void InitializeNoiseGenerators()
    {
        // Mountain peaks: sharp, craggy features
        mountainNoise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        mountainNoise.SetFrequency(0.002f);
        mountainNoise.SetFractalType(FastNoiseLite.FractalType.Ridged);
        mountainNoise.SetFractalOctaves(5);
        mountainNoise.SetFractalLacunarity(2.2f);
        mountainNoise.SetFractalGain(0.6f);

        // Rolling hills: medium scale undulation
        hillNoise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        hillNoise.SetFrequency(0.005f);
        hillNoise.SetFractalType(FastNoiseLite.FractalType.FBm);
        hillNoise.SetFractalOctaves(3);
        hillNoise.SetFractalLacunarity(2.0f);
        hillNoise.SetFractalGain(0.3f);

        // Desert: cellular noise for rocky appearance
        desertNoise.SetNoiseType(FastNoiseLite.NoiseType.Cellular);
        desertNoise.SetFrequency(0.01f);

        // Plains: large rolling terrain
        plainsNoise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        plainsNoise.SetFrequency(0.0005f);
        plainsNoise.SetFractalType(FastNoiseLite.FractalType.FBm);
        plainsNoise.SetFractalOctaves(3);
        plainsNoise.SetFractalLacunarity(2.0f);
        plainsNoise.SetFractalGain(0.3f);

        // Biome selector: determines which terrain type appears where
        biomeNoise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        biomeNoise.SetFrequency(0.0005f);
        biomeNoise.SetFractalType(FastNoiseLite.FractalType.FBm);
        biomeNoise.SetFractalOctaves(2);
        biomeNoise.SetFractalLacunarity(2.0f);
        biomeNoise.SetFractalGain(0.5f);

        // Cliff mask: low-frequency patches that decide where mesas appear.
        // Frequency is configurable per planet; applied on first sample.
        cliffMaskNoise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        cliffMaskNoise.SetFrequency(cliffMaskFrequency);
        cliffMaskNoise.SetFractalType(FastNoiseLite.FractalType.FBm);
        cliffMaskNoise.SetFractalOctaves(3);
        cliffMaskNoise.SetFractalLacunarity(2.0f);
        cliffMaskNoise.SetFractalGain(0.5f);

        // Canyon carve: ridged noise digs a network of gorges between mesas.
        cliffCanyonNoise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        cliffCanyonNoise.SetFrequency(0.0012f);
        cliffCanyonNoise.SetFractalType(FastNoiseLite.FractalType.Ridged);
        cliffCanyonNoise.SetFractalOctaves(4);
        cliffCanyonNoise.SetFractalLacunarity(2.1f);
        cliffCanyonNoise.SetFractalGain(0.55f);

        // Cliff regions: very low frequency noise decides which parts of the
        // planet have mesas/canyons at all. Derived from the planet seed, so
        // travelling in any direction always sees the same zones.
        cliffRegionNoise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        cliffRegionNoise.SetFrequency(cliffRegionFrequency);
        cliffRegionNoise.SetFractalType(FastNoiseLite.FractalType.FBm);
        cliffRegionNoise.SetFractalOctaves(2);
        cliffRegionNoise.SetFractalLacunarity(2f);
        cliffRegionNoise.SetFractalGain(0.5f);
    }

    // Large deterministic zones where cliffs are allowed. Coverage is a
    // threshold on this field: 0.5 means roughly half the planet is cliff
    // country and half is open dunes, with soft transitions between them.
    public float SampleCliffRegion(float worldX, float worldZ)
    {
        float coverage = Mathf.Clamp01(cliffCoverage);

        if (coverage <= 0.0001f)
            return 0f;
        if (coverage >= 0.9999f)
            return 1f;

        float frequency = Mathf.Max(0.000001f, cliffRegionFrequency);

        if (Mathf.Approximately(frequency, appliedRegionFrequency) == false)
        {
            cliffRegionNoise.SetFrequency(frequency);
            appliedRegionFrequency = frequency;
        }

        float field = (cliffRegionNoise.GetNoise(worldX, worldZ) + 1f) * 0.5f;
        float threshold = 1f - coverage;
        float feather = Mathf.Max(0.001f, cliffRegionFeather);

        return Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(threshold, threshold + feather, field));
    }

    // Sharp plateau mask: raising the ground where this is 1 carves a
    // near-vertical mesa wall regardless of the base terrain slope.
    public float SampleCliffPlateau(float worldX, float worldZ)
    {
        float frequency = Mathf.Max(0.00001f, cliffMaskFrequency);

        if (Mathf.Approximately(frequency, appliedMaskFrequency) == false)
        {
            cliffMaskNoise.SetFrequency(frequency);
            appliedMaskFrequency = frequency;
        }

        float threshold = Mathf.Clamp(cliffMaskThreshold, 0f, 0.98f);
        float field = (cliffMaskNoise.GetNoise(worldX, worldZ) + 1f) * 0.5f;
        float edge = Mathf.Clamp(cliffEdgeWidth, 0.002f, 0.25f);

        return Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(threshold, threshold + edge, field));
    }

    // Ridged noise carves the gorge network between mesas. Exposed so the
    // road planner can follow canyon floors instead of cutting their walls.
    public float SampleCliffCanyon(float worldX, float worldZ)
    {
        float ridge = cliffCanyonNoise.GetNoise(worldX, worldZ);
        float canyonWidth = Mathf.Clamp(cliffCanyonWidth, 0.002f, 0.5f);

        return Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(0.35f, 0.35f + canyonWidth, ridge));
    }

    // Raises mesas and cuts canyon gorges. Works on top of the base biome
    // height; coverage/strength come from the per-planet JSON settings.
    private float ApplyCliffs(float height, float worldX, float worldZ)
    {
        if (cliffsEnabled == false)
            return height;

        float strength = Mathf.Clamp01(cliffStrength);

        if (strength <= 0.0001f)
            return height;

        // Region mask comes first: outside cliff country the terrain is
        // exactly the original biome height, so travelling shows clear
        // stretches of dunes between mesa fields.
        float region = SampleCliffRegion(worldX, worldZ);

        if (region <= 0.0001f)
            return height;

        float plateau = SampleCliffPlateau(worldX, worldZ);

        // Rough top so mesas are not perfectly flat cardboard.
        float topNoise = (hillNoise.GetNoise(worldX * tileNoiseScale, worldZ * tileNoiseScale) + 1f) * 0.5f;
        float mesaTop = Mathf.Max(0f, cliffMesaHeight) + topNoise * Mathf.Max(0f, cliffMesaRoughness);

        // Ridged lines become canyon gorges cut through the mesas.
        float canyon = SampleCliffCanyon(worldX, worldZ);

        float carved = height
            + plateau * mesaTop
            - canyon * Mathf.Max(0f, cliffCanyonDepth);

        return Mathf.Lerp(height, carved, strength * region);
    }

    // Baked per-vertex masks for the shader. R = sand apron around a mesa
    // foot, G = cliff region strength, B = plateau strength. The apron samples
    // a fixed world-space radius so it stays consistent between detailed and
    // distant tiles and is wide enough to be visible from flight view.
    // sampleStep is kept for caller compatibility; a tile-dependent radius
    // would make the mask change at LOD seams.
    public Vector3 SampleCliffVertexMasks(float worldX, float worldZ, float sampleStep)
    {
        if (cliffsEnabled == false || cliffStrength <= 0.0001f)
            return Vector3.zero;

        float region = SampleCliffRegion(worldX, worldZ);
        if (region <= 0.0001f)
            return Vector3.zero;

        float plateau = SampleCliffPlateau(worldX, worldZ);
        const float footRadius = 220f;

        float nearPlateau = plateau;
        nearPlateau = Mathf.Max(nearPlateau,
            SampleCliffPlateau(worldX + footRadius, worldZ));
        nearPlateau = Mathf.Max(nearPlateau,
            SampleCliffPlateau(worldX - footRadius, worldZ));
        nearPlateau = Mathf.Max(nearPlateau,
            SampleCliffPlateau(worldX, worldZ + footRadius));
        nearPlateau = Mathf.Max(nearPlateau,
            SampleCliffPlateau(worldX, worldZ - footRadius));

        // Keep the apron on the low ground beside a wall. Mathf.SmoothStep
        // takes a normalised t, unlike HLSL smoothstep(edge0, edge1, value).
        float lowerSide = 1f - Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(0.05f, 0.40f, plateau));

        return new Vector3(region * nearPlateau * lowerSide, region, plateau);
    }

    // Compact cliff dataset for route planning: X = sand apron, Y = region,
    // Z = mesa top, W = canyon floor. The road router uses W to follow gorges
    // and the edges of Z/W to avoid near-vertical walls.
    public Vector4 SampleCliffRouteMasks(float worldX, float worldZ, float sampleStep)
    {
        Vector3 masks = SampleCliffVertexMasks(worldX, worldZ, sampleStep);

        return new Vector4(
            masks.x,
            masks.y,
            masks.z,
            masks.y > 0.0001f ? SampleCliffCanyon(worldX, worldZ) * masks.y : 0f);
    }

    private float SampleTerrainHeight(float worldX, float worldZ)
    {
        // Get biome control value (0 to 1)
        float biomeControl = biomeNoise.GetNoise(worldX * tileNoiseScale * 0.2f, worldZ * tileNoiseScale * 0.2f);
        biomeControl = (biomeControl + 1f) / 2f;

        // Sample each biome's height - noise is [-1, 1], so (noise + 1f) gives [0, 2], multiply by amplitude
        float hPlains = (plainsNoise.GetNoise(worldX * tileNoiseScale, worldZ * tileNoiseScale) + 1f) * plainsAmp;
        float hDesert = (desertNoise.GetNoise(worldX * tileNoiseScale, worldZ * tileNoiseScale) + 1f) * desertAmp;
        float hHills = (hillNoise.GetNoise(worldX * tileNoiseScale, worldZ * tileNoiseScale) + 1f) * hillsAmp;
        float hMount = (mountainNoise.GetNoise(worldX * tileNoiseScale, worldZ * tileNoiseScale) + 1f) * mountAmp;

        // Calculate biome boundaries
        float valueA = plainsShare;
        float valueB = plainsShare + desertShare + hillsShare;

        if (valueA > 0.5f) valueA = 0.49f;
        if (valueB > 1f) valueB = 0.98f;

        float height = 0f;

        // Blend between biomes
        if (biomeControl < valueA)
        {
            float blendFactor = Mathf.InverseLerp(0.0f, valueA, biomeControl);
            height = Mathf.Lerp(hPlains, hDesert, blendFactor);
        }
        else if (biomeControl < valueB)
        {
            float blendFactor = Mathf.InverseLerp(valueA, valueB, biomeControl);
            height = Mathf.Lerp(hDesert, hHills, blendFactor);
        }
        else
        {
            float blendFactor = Mathf.InverseLerp(valueB, 1.0f, biomeControl);
            height = Mathf.Lerp(hHills, hMount, blendFactor);
        }

        height += baseHeight;

        return ApplyCliffs(height, worldX, worldZ);
    }

    public Mesh GenerateMesh(Vector2Int tileCoordinate)
    {
        return GenerateMesh(tileCoordinate, verticesPerSide);
    }

    public Mesh GenerateMesh(Vector2Int tileCoordinate, int vertsPerSide)
    {
        vertsPerSide = Mathf.Max(2, vertsPerSide);
        Mesh mesh = new Mesh();
        mesh.name = $"Terrain_Tile_{tileCoordinate.x}_{tileCoordinate.y}";

        Vector3[] vertices = new Vector3[vertsPerSide * vertsPerSide];
        Vector2[] uvs = new Vector2[vertsPerSide * vertsPerSide];
        Color[] colors = new Color[vertsPerSide * vertsPerSide];
        int[] triangles = new int[(vertsPerSide - 1) * (vertsPerSide - 1) * 6];

        float step = tileSize / (vertsPerSide - 1);
        float tileWorldX = tileCoordinate.x * tileSize;
        float tileWorldZ = tileCoordinate.y * tileSize;

        int vertexIndex = 0;

        for (int z = 0; z < vertsPerSide; z++)
        {
            for (int x = 0; x < vertsPerSide; x++)
            {
                float worldX = tileWorldX + x * step;
                float worldZ = tileWorldZ + z * step;

                float height = SampleTerrainHeight(worldX, worldZ);

                vertices[vertexIndex] = new Vector3(
                    x * step,
                    height,
                    z * step
                );

                uvs[vertexIndex] = new Vector2(
                    x / (float)(vertsPerSide - 1),
                    z / (float)(vertsPerSide - 1)
                );

                Vector3 cliffMasks = SampleCliffVertexMasks(worldX, worldZ, step);
                colors[vertexIndex] = new Color(
                    cliffMasks.x,
                    cliffMasks.y,
                    cliffMasks.z,
                    1f
                );

                vertexIndex++;
            }
        }

        int triangleIndex = 0;

        for (int z = 0; z < vertsPerSide - 1; z++)
        {
            for (int x = 0; x < vertsPerSide - 1; x++)
            {
                int topLeft = z * vertsPerSide + x;
                int topRight = topLeft + 1;
                int bottomLeft = topLeft + vertsPerSide;
                int bottomRight = bottomLeft + 1;

                triangles[triangleIndex++] = topLeft;
                triangles[triangleIndex++] = bottomLeft;
                triangles[triangleIndex++] = topRight;

                triangles[triangleIndex++] = topRight;
                triangles[triangleIndex++] = bottomLeft;
                triangles[triangleIndex++] = bottomRight;
            }
        }

        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.colors = colors;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();

        return mesh;
    }

    public float GetHeightAtLocalPosition(Vector2Int tileCoordinate, Vector3 localPosition)
    {
        float worldX = tileCoordinate.x * tileSize + localPosition.x;
        float worldZ = tileCoordinate.y * tileSize + localPosition.z;

        return SampleTerrainHeight(worldX, worldZ);
    }

    // Height of the RENDERED mesh surface (not the analytic noise height).
    // Tile meshes are linear between grid vertices, so on rugged ground the
    // chord can deviate ~1 m from the analytic height: vegetation placed at
    // the analytic height floats above bumps and sinks in hollows. Bilinear
    // interpolation of the same grid reproduces the visual surface exactly,
    // gluing placements to the ground with no manual yOffset tuning.
    public float GetMeshHeight(float worldX, float worldZ, int vertsPerSide)
    {
        float step = tileSize / Mathf.Max(2, vertsPerSide - 1);
        float gx = worldX / step;
        float gz = worldZ / step;
        int x0 = Mathf.FloorToInt(gx);
        int z0 = Mathf.FloorToInt(gz);
        float tx = gx - x0;
        float tz = gz - z0;

        float h00 = SampleTerrainHeight(x0 * step, z0 * step);
        float h10 = SampleTerrainHeight((x0 + 1) * step, z0 * step);
        float h01 = SampleTerrainHeight(x0 * step, (z0 + 1) * step);
        float h11 = SampleTerrainHeight((x0 + 1) * step, (z0 + 1) * step);

        return Mathf.Lerp(
            Mathf.Lerp(h00, h10, tx),
            Mathf.Lerp(h01, h11, tx),
            tz);
    }
}