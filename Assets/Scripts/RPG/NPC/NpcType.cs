using System;

// H1/M04 - World NPC catalog row. Roles are data, never duplicated prefabs:
// the prefab carries the character + WorldNpcInteractable component and the
// catalog decides if this instance is a merchant, a mission giver, etc.
[Serializable]
public class NpcType
{
    public string type = "";
    public string displayName = "";
    public string role = "merchant"; // merchant | mission_giver
    public string prefab = "objects/characters/rebel_pilot";
    public string planet = "Tatooine";
    public string poi = "TOSCHE STATION";
    public float offsetX;
    public float offsetZ;
    public float yaw;
    public float interactionRange = 5f;
    public float scale = 1f;
    public string greeting = "";
}

[Serializable]
public class NpcTypes
{
    public NpcType[] npcTypesData = new NpcType[0];
}
