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
}

[System.Serializable]
public class PropTypes
{
    public PropType[] propTypesData;
}
