using UnityEngine;

// Explicit impact surface for a spawned prop. Weapon FX (laser splash dust
// vs sparks) resolves through TerrainSurface.Resolve, which checks this
// first: placement JSON wins over the PropsTypes catalog, and both win over
// the texture-name fallback. Empty/unset means auto-detect.
[DisallowMultipleComponent]
public class PropSurface : MonoBehaviour
{
    [Tooltip("sand, rock, metal, dirt, grass, snow, water. Default = auto-detect.")]
    public TerrainSurfaceType surfaceType = TerrainSurfaceType.Default;

    // Parses PropsTypes/PlanetPOIs "surfaceMaterial" values.
    // "" / "auto" / "default" all mean auto-detect (Default).
    public static TerrainSurfaceType Parse(string value)
    {
        if (string.IsNullOrEmpty(value))
            return TerrainSurfaceType.Default;

        string lower = value.Trim().ToLowerInvariant();

        if (lower == "auto" || lower == "default" || lower == "none" || lower == "-")
            return TerrainSurfaceType.Default;
        if (lower == "sand")
            return TerrainSurfaceType.Sand;
        if (lower == "rock" || lower == "stone")
            return TerrainSurfaceType.Rock;
        if (lower == "metal" || lower == "hull" || lower == "plating")
            return TerrainSurfaceType.Metal;
        if (lower == "dirt" || lower == "mud" || lower == "adobe")
            return TerrainSurfaceType.Dirt;
        if (lower == "grass")
            return TerrainSurfaceType.Grass;
        if (lower == "snow" || lower == "ice")
            return TerrainSurfaceType.Snow;
        if (lower == "water")
            return TerrainSurfaceType.Water;

        return TerrainSurfaceType.Default;
    }

    public static bool IsAuto(string value)
    {
        return Parse(value) == TerrainSurfaceType.Default;
    }
}
