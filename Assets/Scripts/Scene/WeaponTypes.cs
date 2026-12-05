// Foot weapon catalog (a pie), mirroring VehiclesTypes.json / ShipTypes.json.
// Each entry describes a hand weapon: visuals, animation clips, ballistics,
// ammo and audio. Loaded from Resources/files/WeaponTypes.json.
[System.Serializable]
public class FootWeaponType
{
    // Unique id, e.g. "dh17_blaster".
    public string type;
    public string displayName;
    // Prefab under Resources/objects/weapons/ (instantiated in the hand).
    // Created with the Unity MCP (manage_asset), never hand-written YAML.
    public string prefab;
    // Hand bone the weapon parents to. Mixamo rigs: "mixamorig:RightHand".
    public string handAnchor = "mixamorig:RightHand";
    // Optional muzzle anchor inside the weapon prefab ("Muzzle").
    // Empty = barrel tip estimated from the weapon bounds.
    public string muzzleName = "Muzzle";

    // Animation clips / controller states (Humanoid, see WEAPONS.md).
    public string drawClip = "DrawingGun";
    // Seconds of the draw animation before the weapon appears in the hand.
    public float drawTime = 0.45f;
    public string shootClip = "Shooting";

    // Ballistics (same bolt pipeline as walkers/ships).
    public float fireInterval = 0.25f;
    public float boltSpeed = 160f;
    // red | green | yellow (ship laser materials + impact tint).
    public string boltColor = "red";
    public float damage = 10f;
    public float range = 300f;

    // Ammo (full sandbox model).
    public int magazineSize = 20;
    public int startReserve = 120;
    public float reloadTime = 1.6f;
    public bool infiniteReserve = false;

    // Audio clips from Resources/audio/audioclips.
    public string fireAudio = "weapon02_xwinglaser";
    public string dryAudio = "beep05_error";
    public string reloadAudio = "";
    public string drawAudio = "";
}

[System.Serializable]
public class FootWeaponTypes
{
    public FootWeaponType[] weaponTypesData;
}
