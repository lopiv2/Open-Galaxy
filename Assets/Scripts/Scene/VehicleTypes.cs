[System.Serializable]
public class VehicleType
{
    public string type;
    public string displayName;
    public string prefab;
    // Canon length in meters. Props auto-scale so their longest horizontal
    // extent matches it (Sandcrawler ~= 37 m, X-34 ~= 3.4 m).
    public float targetLength;

    // Handling data for pilotable vehicles. maxSpeedKmh is the player-facing
    // value and is converted to m/s at runtime; maxSpeed is the legacy m/s
    // field kept for older entries.
    public float maxSpeedKmh;
    public float maxSpeed;
    public float reverseSpeed;
    public float acceleration;
    public float brakeStrength;
    public float turnSpeed;
    public float boostMultiplier;

    // Hover height above the terrain and the hard ceiling it must not exceed.
    public float hoverHeight;
    public float maxAltitude;

    // Radius of the blue boarding ring (metres).
    public float boardRadius;

    // Audio clips from Resources/audio/audioclips. Arrays allow several
    // ignition/shutdown variants; engineSound is the looping engine clip.
    public string[] ignitionSounds;
    public string[] shutdownSounds;
    public string engineSound;

    // Ground FX played while driving. Empty / "None" disables it.
    // "SandDustTrail" is the procedural dust cloud left behind the vehicle.
    public string dustTrailEffect;

    public float soundDistance;
    public float soundVolume;
    public float engineIdlePitch;
    public float engineMaxPitch;
}

[System.Serializable]
public class VehicleTypes
{
    public VehicleType[] vehicleTypesData;
}
