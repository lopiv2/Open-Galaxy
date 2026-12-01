[System.Serializable]
public class PropType
{
    public string type;
    public string displayName;
    // Resources folder holding the prefab, with trailing slash.
    public string folder;
    public string prefab;
    // Canon length in meters. The longest horizontal extent is scaled to
    // this (native FBX sizes vary). <= 0 keeps the native size.
    public float targetLength;
    // Optional catalog metadata used by the terrain preview tool.
    // Examples: "building", "vehicle", "landmark".
    public string category;
    public string[] tags;
    // True when every instance of this type can be boarded by the player.
    // A prop entry can also opt in with its own "pilotable" flag.
    public bool pilotable;
    // Impact surface for weapon FX (laser splash dust vs sparks).
    // Values: sand, rock, metal, dirt, grass, snow, water. Empty = auto
    // (guessed from the model texture, like terrain tiles).
    public string surfaceMaterial;
}

[System.Serializable]
public class PropTypes
{
    public PropType[] propTypesData;
}
