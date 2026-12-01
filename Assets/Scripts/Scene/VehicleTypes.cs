[System.Serializable]
public class VehicleTurret
{
    // Transform (bone or anchor) that is rotated to follow the reticle.
    public string boneName;
    // WeaponManagement.weaponType that activates this turret: lasers, ion,
    // plasma, torpedos... Empty means it always follows the reticle.
    public string weaponType;
    // Optional muzzle anchor used as the origin for a single shot.
    public string muzzleName;
    // Ship-style bank: parent whose children are alternating muzzles
    // (gunbank01 -> gunbank01-01, gunbank01-02...). When empty, the pivot's
    // own children are used as muzzles (AT-ST Cannon Pivot -> Cannon.L/R),
    // otherwise the pivot itself fires.
    public string bankName;
    public float yawLimit = 180f;
    public float pitchMin = -45f;
    public float pitchMax = 45f;
    public float aimSpeed = 180f;
    // When true the turret cannot aim behind the vehicle's own forward axis.
    public bool restrictForward;
    // When true and the desired yaw exceeds yawLimit, the excess rotates the
    // whole hull (AT-ST neck ±45° drags the body; a tank turret with
    // yawLimit >= 180 spins freely and never drags the hull).
    public bool turnHullWithTurret;
    // Neck-style pivots aim but never fire (canFire = false).
    public bool canFire = true;
    // Seconds between shots for this turret. <= 0 uses the vehicle default.
    public float fireInterval;
}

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

    // "hover" keeps the classic landspeeder controller. "walker" uses the
    // ground controller: it walks on the terrain, plays a walk clip and
    // steers its cannons with the aiming reticle.
    public string movementType = "hover";

    // Walker animation clips (names of imported FBX clips / controller states).
    public string idleAnimation;
    public string walkAnimation = "Walk";
    public float animationSpeed = 1f;
    public float stepHeight = 2f;

    // Head/cannon pivots rotated by the selected weapon. See VehicleTurret.
    public VehicleTurret[] turrets;
    public float aimDistance = 400f;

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
    // Multiplies the engine pitch curve so its playback speed can be matched
    // to the walker animation. 1 = unchanged, <1 slower, >1 faster.
    public float enginePlaybackSpeed = 1f;
}

[System.Serializable]
public class VehicleTypes
{
    public VehicleType[] vehicleTypesData;
}
