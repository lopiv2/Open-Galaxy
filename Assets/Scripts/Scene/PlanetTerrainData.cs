using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Per-planet terrain data split from StarSystems.json.
// StarSystems.json keeps only the 14 identity fields:
//   Planet, X, Y, Z, sectorRadius, Region, Sector, Grid,
//   System, SystemNumber, seed, SystemSunType, planetType, faction
// Everything else (terrain, water, cliffs, vegetation, skybox, weather,
// suns, hyperroutes, prefab, distance...) lives in:
//   Assets/Resources/files/terrainData/<Planet>.json
// as a single StarSystem object. Missing file = planet without overrides.
public static class PlanetTerrainData
{
    public const string TerrainFolder = "terrainData";

    private static readonly Dictionary<string, StarSystem> cache =
        new Dictionary<string, StarSystem>(System.StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> missing =
        new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, StarSystem> bulkCache;

    public static string ResourcePath(string planet)
    {
        return OGGetAddress.files + TerrainFolder + "/" + planet;
    }

    public static string AssetPath(string planet)
    {
        return "Assets/Resources/files/" + TerrainFolder + "/" + SafeFileName(planet) + ".json";
    }

    public static string SafeFileName(string planet)
    {
        if (string.IsNullOrEmpty(planet))
            return "_unnamed";
        char[] invalid = Path.GetInvalidFileNameChars();
        System.Text.StringBuilder sb = new System.Text.StringBuilder(planet.Length);
        foreach (char c in planet)
        {
            bool bad = false;
            foreach (char badChar in invalid)
            {
                if (c == badChar) { bad = true; break; }
            }
            // Keep Windows + Unity friendly: '/' and '\' would create subfolders.
            if (c == '/' || c == '\\')
                bad = true;
            sb.Append(bad ? '_' : c);
        }
        string result = sb.ToString().Trim();
        return string.IsNullOrEmpty(result) ? "_unnamed" : result;
    }

    public static void ClearCache()
    {
        cache.Clear();
        missing.Clear();
        bulkCache = null;
    }

    // Load the terrain file for one planet (cached). Returns null when the
    // planet has no terrainData file yet.
    public static StarSystem TryLoadTerrain(string planet)
    {
        if (string.IsNullOrEmpty(planet))
            return null;

        StarSystem cached;
        if (cache.TryGetValue(planet, out cached))
            return cached;
        if (missing.Contains(planet))
            return null;

        // Bulk cache first (GalaxyRoutes pre-loads everything with one call).
        if (bulkCache != null && bulkCache.TryGetValue(planet, out cached))
        {
            cache[planet] = cached;
            return cached;
        }

        TextAsset asset = Resources.Load<TextAsset>(ResourcePath(planet)) as TextAsset;
        // Fallback for planets whose name needed filename sanitizing.
        if (asset == null && !string.Equals(SafeFileName(planet), planet, System.StringComparison.Ordinal))
            asset = Resources.Load<TextAsset>(OGGetAddress.files + TerrainFolder + "/" + SafeFileName(planet)) as TextAsset;

        if (asset == null)
        {
            missing.Add(planet);
            return null;
        }

        StarSystem terrain = null;
        try { terrain = JsonUtility.FromJson<StarSystem>(asset.text); }
        catch (System.Exception e)
        {
            Debug.LogWarning("[PlanetTerrainData] No se pudo parsear " + ResourcePath(planet) + ": " + e.Message);
        }

        if (terrain == null)
        {
            missing.Add(planet);
            return null;
        }

        cache[planet] = terrain;
        return terrain;
    }

    // Load every terrainData file at once (one Resources.LoadAll instead of
    // thousands of per-planet loads). Used by GalaxyRoutes / map code.
    public static Dictionary<string, StarSystem> LoadAll()
    {
        if (bulkCache != null)
            return bulkCache;

        bulkCache = new Dictionary<string, StarSystem>(System.StringComparer.OrdinalIgnoreCase);
        TextAsset[] assets = Resources.LoadAll<TextAsset>(OGGetAddress.files + TerrainFolder);
        if (assets == null)
            return bulkCache;

        foreach (TextAsset asset in assets)
        {
            if (asset == null || string.IsNullOrEmpty(asset.text))
                continue;
            StarSystem terrain = null;
            try { terrain = JsonUtility.FromJson<StarSystem>(asset.text); }
            catch { continue; }
            if (terrain == null)
                continue;
            string key = !string.IsNullOrEmpty(terrain.Planet) ? terrain.Planet : asset.name;
            if (!string.IsNullOrEmpty(key) && !bulkCache.ContainsKey(key))
                bulkCache.Add(key, terrain);
            if (!string.IsNullOrEmpty(key) && !cache.ContainsKey(key))
                cache[key] = terrain;
        }

        return bulkCache;
    }

    // Merge base (StarSystems.json, 14 fields) with its terrainData file.
    // Base wins for the 14 identity fields; terrain file provides the rest.
    // Always returns a NEW StarSystem so the caller's base object is untouched.
    public static StarSystem Merge(StarSystem baseSystem)
    {
        if (baseSystem == null)
            return null;

        StarSystem terrain = TryLoadTerrain(baseSystem.Planet);
        if (terrain == null)
            return baseSystem; // no overrides: backwards compatible

        StarSystem merged = Clone(baseSystem);
        ApplyTerrain(merged, terrain);
        return merged;
    }

    public static StarSystem FindMerged(StarSystems all, string planet)
    {
        if (all == null || all.starSystemsData == null || string.IsNullOrEmpty(planet))
            return null;
        foreach (StarSystem candidate in all.starSystemsData)
        {
            if (candidate != null && string.Equals(candidate.Planet, planet, System.StringComparison.OrdinalIgnoreCase))
                return Merge(candidate);
        }
        return null;
    }

    public static StarSystem Clone(StarSystem source)
    {
        if (source == null)
            return null;
        return JsonUtility.FromJson<StarSystem>(JsonUtility.ToJson(source));
    }

    // Copy every non-identity field from terrain onto target.
    public static void ApplyTerrain(StarSystem target, StarSystem terrain)
    {
        if (target == null || terrain == null)
            return;

        target.terrainTexture = terrain.terrainTexture;
        target.cliffs = terrain.cliffs;
        target.detailTexture = terrain.detailTexture;
        target.detailTiling = terrain.detailTiling;
        target.detailStrength = terrain.detailStrength;
        target.detailNormalStrength = terrain.detailNormalStrength;
        target.detailHeightScale = terrain.detailHeightScale;
        target.detailAOStrength = terrain.detailAOStrength;
        target.detailFadeDistance = terrain.detailFadeDistance;
        target.skybox = terrain.skybox;
        target.overlays = terrain.overlays;
        target.vegetation = terrain.vegetation;
        target.grass = terrain.grass;
        target.footsteps = terrain.footsteps;
        target.landingDust = terrain.landingDust;
        target.cloudCoverage = terrain.cloudCoverage;
        target.cloudOpacity = terrain.cloudOpacity;
        target.cloudTint = terrain.cloudTint;
        target.cloudAltitude = terrain.cloudAltitude;
        target.cloudThickness = terrain.cloudThickness;
        target.cloudPuffs = terrain.cloudPuffs;
        target.cloudWhiteout = terrain.cloudWhiteout;
        target.weatherType = terrain.weatherType;
        target.weatherIntensity = terrain.weatherIntensity;
        target.weatherSeed = terrain.weatherSeed;
        target.weatherAuto = terrain.weatherAuto;
        target.weatherOptions = terrain.weatherOptions;
        target.weatherDeterministic = terrain.weatherDeterministic;
        target.weatherChangeSeconds = terrain.weatherChangeSeconds;
        target.timeOfDayMode = terrain.timeOfDayMode;
        target.timeOfDay = terrain.timeOfDay;
        target.dayLengthSeconds = terrain.dayLengthSeconds;
        target.timeSeed = terrain.timeSeed;
        target.relief = terrain.relief;
        target.water = terrain.water;
        // Galaxy extras moved out of StarSystems.json under the strict split.
        target.planetPrefab = terrain.planetPrefab;
        target.planetDistance = terrain.planetDistance;
        target.suns = terrain.suns;
        target.hyperrouteStops = terrain.hyperrouteStops;
    }
}
