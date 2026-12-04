using System.Collections.Generic;

[System.Serializable]
public class WeatherOption
{
    public string type;
    public float weight;
    public float intensity;
}

[System.Serializable]
public class StarSystem
{
    public string Planet;
    public float X;
    public float Y;
    public float Z;
    public float sectorRadius;
    public string Region;
    public string Sector;
    public string Grid;
    public string System;
    public int SystemNumber;
    public int seed;
    public string SystemSunType;
    public string planetType;
    public string planetPrefab;
    // Optional per-planet terrain texture keywords (StarSystems.json).
    // Comma-separated, matched against texture names in
    // Resources/objects/terrain/textures. Empty = inherit from PlanetTypes.
    public string terrainTexture;
    // Optional per-planet cliff/mesa terrain settings (StarSystems.json).
    // Missing block = no cliffs, exactly like before.
    public CliffSettings cliffs;
    // Optional base name of the close-up detail texture set. The four maps
    // are expected as <name>_d / _n / _h / _ao in the terrain textures folder.
    public string detailTexture;
    // Optional per-planet close-up detail tuning. Zero = streamer default
    // (tiling 0.05, strength 0.6, normal 0.8, height 0.015, AO 0.8, fade 350).
    public float detailTiling;
    public float detailStrength;
    public float detailNormalStrength;
    public float detailHeightScale;
    public float detailAOStrength;
    public float detailFadeDistance;
    // Optional per-planet skybox material name in Resources/Skyboxes.
    // Empty = fallback chain by planetType in GalaxyPlanetEntry.
    public string skybox;
    // Optional per-planet texture overlays (paths, cliff-foot sand, cities...).
    public TerrainOverlay[] overlays;
    // Optional per-planet vegetation (trees, bushes, dry shrubs...). Each entry
    // is instantiated per terrain tile around the ship by TerrainStreamer.
    public VegetationSettings[] vegetation;
    // Optional grass carpet (terrain-detail style billboards). Separate block
    // from vegetation on purpose: billboard-only, patch scatter, fade shrink.
    public GrassSettings[] grass;
    // Optional per-planet footstep surfaces (sand, rock, metal...). Each entry
    // maps a ground/overlay texture keyword to an audioclip in
    // Resources/audio/audioclips. First keyword match wins; an entry with an
    // empty/default texture acts as fallback when nothing else matches.
    public FootstepSurface[] footsteps;
    // Optional landing dust tuning. The surface family (sand, rock, snow...)
    // is detected per tile from its ground texture; this block tints/tunes
    // the kicked-up dust for the whole planet. Missing block = defaults.
    public LandingDustSettings landingDust;
    // Optional per-planet cloud roof override (StarSystems.json). Zero/empty
    // means "use the PlanetTypes.json climate defaults for planetType".
    public float cloudCoverage;
    public float cloudOpacity;
    public string cloudTint;
    public float cloudAltitude;
    public float cloudThickness;
    public int cloudPuffs;
    public float cloudWhiteout;
    // Weather (optional). If empty/clear, runtime falls back to planetType defaults.
    public string weatherType;
    public float weatherIntensity;
    public int weatherSeed;
    public bool weatherAuto;
    public WeatherOption[] weatherOptions;
    // When true the weather roll is deterministic (weatherSeed decides, same
    // result every entry). When false (default) each entry rolls differently.
    public bool weatherDeterministic;
    // Seconds between automatic weather changes while on the planet.
    // 0 = weather is picked once per entry and stays.
    public float weatherChangeSeconds;
    // Day/night cycle (optional).
    public string timeOfDayMode; // fixed | cycle
    public float timeOfDay; // 0..1 when fixed
    public float dayLengthSeconds;
    public int timeSeed;
    // Optional per-planet relief profile (see ReliefSettings). Missing block
    // keeps the historical Tatooine constants, exactly like before.
    public ReliefSettings relief;
    // Optional per-planet ocean (see WaterSettings). Missing/disabled block
    // means a dry planet, exactly like before.
    public WaterSettings water;
    public string faction;
    public float planetDistance;
    public List<StarSystemSun> suns;
    public List<HyperrouteStop> hyperrouteStops;
}

// Per-planet cliff generation, read from the "cliffs" block of a system in
// StarSystems.json. Zero/empty values fall back to the defaults below.
[System.Serializable]
public class CliffSettings
{
    public bool enabled;
    public float mesaHeight;
    public float mesaRoughness;
    public float edgeWidth;
    public float canyonDepth;
    public float canyonWidth;
    public float strength;
    // Fraction of the planet covered by cliff regions (deterministic zones).
    public float coverage;
    public float regionFrequency;
    public float regionFeather;
    public float maskThreshold;
    public float maskFrequency;
    public float slopeStart;
    public float slopeSoftness;
    public string textureType;
    // Mesh resolution. The distant ring needs enough vertices to keep the
    // mesa walls visible while flying; 8 per side flattens them completely.
    public int verticesPerSide;
    public int outerVerticesPerSide;
    public float highDetailRadiusKm;
}

// Per-planet vegetation entry, read from the optional "vegetation" array of a
// StarSystems.json planet. The prefab is loaded from Resources/<folder><prefab>
// and drawn with GPU instancing per terrain tile. The optional material name
// overrides the prefab material (also relative to Resources/<folder>).
[System.Serializable]
public class VegetationSettings
{
    public bool enabled = true;
    public string label;
    public string folder = "objects/trees/";
    public string prefab;
    public string material;
    // Instances per 1000 x 1000 m terrain tile (before slope rejection).
    public int countPerTile = 500;
    public float minScale = 2f;
    public float maxScale = 3.5f;
    // Slopes steeper than this (degrees from up) are skipped. 0 = no filter.
    public float maxSlope = 30f;
    // Tile-level draw distance from the ship, in metres.
    public float maxDistance = 800f;
    // Optional LOD: second prefab drawn when the tile is farther than
    // lodDistance (e.g. decimated trunk + billboard foliage from PlantFactory).
    // Empty = no LOD, always full mesh. Same folder as prefab.
    public string lodPrefab;
    public string lodMaterial;
    public float lodDistance = 400f;
    // LOD mesh index inside the same prefab when lodPrefab is empty.
    // These Sequoia FBX contain LOD0..LOD3 as child meshes: 0=full, 2=far.
    // 0 = disabled (always full mesh).
    public int lodIndex = 0;
    // Vertical offset added to the terrain height (m, before scale).
    // For centered pivots (base at -20), set half height (20) to sit on ground.
    public float yOffset = 0f;
    // How many random placements to try before giving up on one instance.
    public int placementAttempts = 6;
    // Wind parameters pushed to the material instance at runtime.
    public float windStrength = 0.06f;
    public float windSpeed = 2.2f;
    public float windFrequency = 0.15f;
    // Per-planet offset so two planets do not share the same shrub layout.
    public int seedOffset = 17;
    // Grass-carpet mode (terrain-detail style): when patchScale > 0,
    // placements only stick where a low-frequency noise mask exceeds
    // patchThreshold (0..1) -> clumps and clearings instead of uniform
    // scatter. patchScale is features per metre (0.02 = 50 m patches).
    public float patchScale;
    public float patchThreshold = 0.5f;
    // Per-instance color variation (0 = off). Mixes the albedo toward a
    // dry tint by a world-position hash, like terrain grass healthy/dry.
    public float colorVariation;
}

// Dedicated grass carpet (terrain-detail style): camera-cheap billboards
// scattered by patch noise, shrunk away with distance. Separate from
// VegetationSettings (trees/bushes) on purpose: no LOD meshes here, the
// prefab IS the billboard, and far instances fade by shrinking.
[System.Serializable]
public class GrassSettings
{
    public bool enabled = true;
    public string label;
    public string folder = "objects/trees/";
    public string prefab;
    public string material;
    // Instances per 1000 x 1000 m terrain tile (before patch/slope rejects).
    // fieldCount overrides this for the dense camera-anchored GrassField
    // (0 = reuse countPerTile).
    public int countPerTile = 1500;
    public int fieldCount;
    public float minScale = 0.8f;
    public float maxScale = 1.6f;
    // Slopes steeper than this (degrees from up) are skipped. 0 = no filter.
    public float maxSlope = 45f;
    // Tile-level draw distance and shrink-fade start (m). Beyond fadeStart
    // instances shrink to zero at maxDistance instead of popping.
    public float maxDistance = 150f;
    public float fadeStart = 90f;
    // Patch noise mask (features per metre + acceptance threshold).
    public float patchScale = 0.02f;
    public float patchThreshold = 0.55f;
    // Per-instance color variation (0 = off).
    public float colorVariation = 0.6f;
    // Vertical offset added to the terrain height (m, before scale).
    public float yOffset = 0f;
    // How many random placements to try before giving up on one instance.
    public int placementAttempts = 2;
    // Wind parameters pushed to the material instance at runtime.
    public float windStrength = 0.2f;
    public float windSpeed = 3.5f;
    public float windFrequency = 0.7f;
    // Per-planet offset so two planets do not share the same grass layout.
    public int seedOffset = 401;
}

// Per-planet terrain texture overlays. Up to three are applied by
// TerrainStreamer; missing/empty entries leave that slot unused.
// mode: "patch", "cliffFoot", "path" or "poiPath".
[System.Serializable]
public class TerrainOverlay
{
    public bool enabled = true;
    public string label;
    // Base name of <name>_d/_n/_ao in the terrain textures folder.
    public string texture;
    public string mode = "patch";
    public float tiling = 0.05f;
    public float strength = 0.7f;
    public float fadeDistance = 600f;
    public float normalStrength = 0.6f;
    public float aoStrength = 0.5f;
    // Path controls (metres / radians).
    public float width = 3f;
    public float feather = 4f;
    // Fine edge noise. This does not change the route; it only wobbles the
    // painted edge along each segment.
    public float wanderAmplitude = 10f;
    public float wanderFrequency = 0.002f;
    // Route shape. Empty/unknown preset = "balanced". curviness/maxDetour
    // use -1 to mean "derive from the preset"; this keeps old JSONs working.
    public string curvePreset = "";
    public float curviness = -1f;
    // True when curviness was set explicitly, including a deliberate 0
    // (straight). Missing field + 0 means "use the preset".
    public bool curvinessSet = false;
    public float maxDetour = -1f;
    // Extra distance kept between the road centre and a steep wall.
    public float wallClearance = 6f;
    public float angle = 0f;
    public float offset = 0f;
    // Patch / cliff-foot / edge breakup controls.
    public float noiseScale = 0.002f;
    public float threshold = 0.5f;
    public float patchFeather = 0.12f;
    public float seedOffset = 0f;
    // If true, waypoints come from PlanetPOIs.json instead of a free trail.
    public bool connectPois = false;
    // Optional footstep audioclip for this overlay surface (name in
    // Resources/audio/audioclips, without extension). Path overlays win over
    // the base terrain texture when the foot is on/near their segments.
    public string footstepClip;
}

// Per-planet footstep surface entry ("footsteps" array in StarSystems.json).
// "texture" is a keyword matched (contains, case-insensitive) against the
// tile ground/overlay texture name. "clip" is the audioclip name in
// Resources/audio/audioclips. An empty/"default" texture is the fallback.
[System.Serializable]
public class FootstepSurface
{
    public string texture;
    public string clip;
    public float volume = 0.6f;
    public float pitchMin = 0.92f;
    public float pitchMax = 1.08f;
}

// Per-planet tuning for the ship landing dust ("landingDust" block in
// StarSystems.json). The surface type still comes from each terrain tile's
// texture, so rock tiles keep their grey dust; these values tint and scale
// the effect on that planet only (Tatooine = warm sand).
[System.Serializable]
public class LandingDustSettings
{
    public bool enabled = true;
    // Hex colour multiplied over the surface-family default ("" = white).
    public string color;
    // Multipliers over the per-surface defaults (<= 0 = keep default).
    public float amount = 1f;
    public float size = 1f;
    public float speed = 1f;
    public float lifetime = 1f;
    public float updraft = 1f;
    // Optional altitude override where the descent dust starts (0 = default).
    public float altitude;
    // Optional touchdown audio (audioclip name without extension).
    public string audioClip;
    public float audioVolume = 0.8f;
}

[System.Serializable]
public class StarSystemSun
{
    public string sunType;
    public float angle;
    public float distance;
    public float scale;
}

// Per-planet relief profile ("relief" block). Missing block = Tatooine
// constants (the historical look). Amps are in metres, shares sum to ~1.
[System.Serializable]
public class ReliefSettings
{
    public float plainsAmp = 25f;
    public float desertAmp = 90f;
    public float hillsAmp = 120f;
    public float mountAmp = 220f;
    public float plainsShare = 0.25f;
    public float desertShare = 0.25f;
    public float hillsShare = 0.25f;
    public float baseHeight;
}

// Per-planet ocean ("water" block). Missing/disabled = dry planet, exactly
// like before. Level is in the same metres as terrain heights.
[System.Serializable]
public class WaterSettings
{
    public bool enabled;
    public float level;
    public string color = "#2E6F8E";
    public float opacity = 0.78f;
}

// A stop of a star system on a hyperroute, read from StarSystems.json
// ("hyperrouteStops": [{ "route": "Corellian Run", "order": 0 }]).
// Stops are sorted by order to draw the route legs.
[System.Serializable]
public class HyperrouteStop
{
    public string route;
    public int order;
}

[System.Serializable]
public class StarSystems
{
    public StarSystem[] starSystemsData;
}
