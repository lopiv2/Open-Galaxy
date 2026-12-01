using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// A ground vehicle that can be boarded from foot mode. Instances are created
// by PlanetNavigation when a prop is flagged as pilotable in the JSON data.
// The blue ring is the same terrain-hugging halo used by ship boarding, so the
// visual and the boarding test always agree on the radius.
[RequireComponent(typeof(Rigidbody))]
public class PilotableVehicle : MonoBehaviour
{
    private static readonly List<PilotableVehicle> vehicles = new List<PilotableVehicle>();

    [Header("Identity")]
    public string displayName = "Speeder X-34";

    [Header("Boarding")]
    [Tooltip("Radius (metres) of the blue ring around the vehicle.")]
    public float boardRadius = 5f;
    public Color boardRingColor = new Color(0.24f, 0.62f, 1f, 1f);

    [Header("Movement")]
    [Tooltip("Clearance between the hull underside and the terrain while hovering (metres).")]
    public float hoverHeight = 1f;
    [Tooltip("Hard ceiling above the terrain. Hover height is clamped to this.")]
    public float maxAltitude = 2f;
    // 250 km/h, kept in m/s because Drive works in world units per second.
    public float maxSpeed = 250f / 3.6f;
    public float reverseSpeed = 10f;
    public float acceleration = 22f;
    public float brakeStrength = 40f;
    public float turnSpeed = 100f;
    public float boostMultiplier = 1.6f;

    [Header("Audio")]
    public string[] ignitionSounds = { "X-34_ignition" };
    public string[] shutdownSounds = { "X-34_shutoff" };
    public string engineSound = "x34_engine";
    [Tooltip("3D audible radius of the vehicle sounds (metres).")]
    public float soundDistance = 100f;
    public float soundVolume = 0.7f;
    [Tooltip("Engine loop pitch at rest / at max speed.")]
    public float engineIdlePitch = 0.85f;
    public float engineMaxPitch = 1.8f;
    [Tooltip("Global playback multiplier for the engine clip. Set it to Animation speed to match the walk cycle.")]
    public float enginePlaybackSpeed = 1f;

    [Header("Ground FX")]
    [Tooltip("Effect left behind while driving, from VehiclesTypes.json.")]
    public string dustTrailEffect = "SandDustTrail";

    [Header("Vehicle type")]
    [Tooltip("hover = landspeeder-style flight, walker = ground vehicle with walk animation and reticle-aimed cannons.")]
    public string movementType = "hover";

    public bool Occupied { get; private set; }
    public float CurrentSpeed { get; protected set; }

    // Hover vehicles keep their engine loop alive the whole time they are
    // occupied. Walkers override this so the loop follows movement instead.
    protected virtual bool EngineLoopFollowsMovement { get { return false; } }

    protected LandingZone boardingZone;
    protected float heading;
    // bounds.min.y - transform.position.y, cached once after spawning so the
    // hover height is measured from the hull underside instead of the pivot.
    protected float bottomOffset;

    // Real physics body: MovePosition in FixedUpdate gives us collision
    // response against houses/props while keeping the scripted hover height.
    protected Rigidbody body;
    protected Collider[] ownColliders;
    protected Vector3 targetPosition;
    protected Quaternion targetRotation;
    protected bool hasTarget;

    // Terrain tiles are sampled for hover but must not block the hull; new
    // streamed tiles are ignored as soon as the ground raycast sees them.
    protected readonly HashSet<Collider> ignoredTerrain = new HashSet<Collider>();
    protected readonly HashSet<Collider> terrainHits = new HashSet<Collider>();

    protected AudioSource engineSource;
    protected bool engineRunning;
    protected VehicleDustTrail dustTrail;

    public static PilotableVehicle FindNearest(Vector3 worldPosition)
    {
        PilotableVehicle best = null;
        float bestDistance = float.MaxValue;

        foreach (PilotableVehicle vehicle in vehicles)
        {
            if (vehicle == null || vehicle.Occupied == true)
                continue;

            if (vehicle.Contains(worldPosition) == false)
                continue;

            float distance = (vehicle.transform.position - worldPosition).sqrMagnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = vehicle;
            }
        }

        return best;
    }

    public bool Contains(Vector3 worldPosition)
    {
        Vector3 delta = worldPosition - transform.position;
        delta.y = 0f;
        return delta.sqrMagnitude <= boardRadius * boardRadius;
    }

    protected virtual void Awake()
    {
        heading = transform.eulerAngles.y;
        bottomOffset = CalculateBottomOffset();
        ownColliders = GetComponentsInChildren<Collider>(true);

        body = GetComponent<Rigidbody>();
        if (body == null)
            body = gameObject.AddComponent<Rigidbody>();

        ConfigureRigidbody();

        targetPosition = body.position;
        targetRotation = body.rotation;
    }

    protected virtual void ConfigureRigidbody()
    {
        body.isKinematic = false;
        body.useGravity = false;
        body.mass = 100f;
        body.linearDamping = 0f;
        body.angularDamping = 7.5f;
        // Keep the speeder level; yaw is driven explicitly by MoveRotation.
        body.constraints = RigidbodyConstraints.FreezeRotationX
            | RigidbodyConstraints.FreezeRotationZ;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.detectCollisions = true;
    }

    // The JSON value is a clearance above ground, clamped by maxAltitude.
    protected virtual float GetHoverHeight()
    {
        float ceiling = Mathf.Max(0f, maxAltitude);
        return ceiling > 0f ? Mathf.Clamp(hoverHeight, 0f, ceiling) : Mathf.Max(0f, hoverHeight);
    }

    // Distance from the prefab pivot down to the lowest hull point. Only
    // visible geometry counts: boarding rings, particle FX and audio objects
    // must not change the hover clearance.
    protected virtual float CalculateBottomOffset()
    {
        Bounds bounds = new Bounds(transform.position, Vector3.zero);
        bool hasBounds = false;

        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || renderer is ParticleSystemRenderer
                || renderer is TrailRenderer || renderer is LineRenderer)
            {
                continue;
            }

            if (hasBounds == false)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return hasBounds ? bounds.min.y - transform.position.y : 0f;
    }

    // Terrain colliders are only used to sample the ground height. Ignoring
    // them pairwise stops the rigidbody snagging on tile seams while still
    // colliding with houses and other props.
    protected virtual void IgnoreTerrainColliders()
    {
        if (ownColliders == null || terrainHits.Count == 0)
            return;

        foreach (Collider tile in terrainHits)
        {
            if (tile == null || ignoredTerrain.Add(tile) == false)
                continue;

            foreach (Collider own in ownColliders)
            {
                if (own != null)
                    Physics.IgnoreCollision(own, tile, true);
            }
        }
    }

    // Schedules the hover pose; the rigidbody applies it in FixedUpdate.
    protected virtual void ScheduleHoverTarget()
    {
        Vector3 position = body != null ? body.position : transform.position;
        terrainHits.Clear();
        float ground = SampleGroundHeight(position, terrainHits);
        IgnoreTerrainColliders();

        if (float.IsNaN(ground) == false)
            position.y = ground + GetHoverHeight() - bottomOffset;

        targetPosition = position;
        targetRotation = body != null ? body.rotation : transform.rotation;
        hasTarget = true;
    }

    protected virtual void FixedUpdate()
    {
        if (body == null)
            return;

        // Collisions must never tip the speeder; yaw is fully scripted.
        body.angularVelocity = Vector3.zero;

        if (hasTarget == false)
            ScheduleHoverTarget();

        body.MovePosition(targetPosition);
        body.MoveRotation(targetRotation);
        hasTarget = false;

        if (engineRunning && engineSource != null)
            engineSource.transform.position = body.position;
    }

    protected virtual void Start()
    {
        if (vehicles.Contains(this) == false)
            vehicles.Add(this);

        ScheduleHoverTarget();
        CreateBoardingZone();
        RefreshBoardingZone();

        if (!string.IsNullOrEmpty(dustTrailEffect))
            EnsureDustTrail();
    }

    private void OnDestroy()
    {
        vehicles.Remove(this);
        StopEngineLoop();

        if (dustTrail != null)
        {
            Destroy(dustTrail.gameObject);
            dustTrail = null;
        }

        if (boardingZone != null)
        {
            Destroy(boardingZone.gameObject);
            boardingZone = null;
        }
    }

    protected virtual void Update()
    {
        // Only an empty vehicle invites the player to climb aboard.
        if (Occupied == false)
            RefreshBoardingZone();

        // Terrain streams in/out under the vehicle: re-sample every frame so
        // it stays one metre above the ground even with nobody driving.
        // Drive() may already have queued this frame's movement target.
        if (hasTarget == false)
            ScheduleHoverTarget();

        // A domain reload, source pool reset or interrupted Play session can
        // leave the loop object alive but silent. Keep it playing while the
        // vehicle is occupied.
        if (EngineLoopFollowsMovement == false
            && Occupied == true && engineRunning == true && engineSource != null
            && engineSource.clip != null && engineSource.isPlaying == false)
        {
            engineSource.UnPause();
            engineSource.Play();
        }
    }

    protected virtual void CreateBoardingZone()
    {
        GameObject zoneGO = new GameObject("VehicleBoardingZone_" + displayName);
        Scene scene = SceneFunctions.GetScene();

        if (scene != null)
            zoneGO.transform.SetParent(scene.transform, false);

        boardingZone = zoneGO.AddComponent<LandingZone>();
        boardingZone.radius = Mathf.Max(1f, boardRadius);
        boardingZone.color = boardRingColor;
    }

    protected virtual void RefreshBoardingZone()
    {
        if (boardingZone == null || Occupied == true)
            return;

        float ground = SampleGroundHeight(transform.position);

        if (float.IsNaN(ground) == true)
        {
            boardingZone.Hide();
            return;
        }

        boardingZone.radius = Mathf.Max(1f, boardRadius);
        boardingZone.Show(new Vector3(transform.position.x, ground, transform.position.z), ground);
    }

    protected virtual void EnsureDustTrail()
    {
        if (dustTrail != null)
            return;

        GameObject fxGO = new GameObject("VehicleDustTrail_" + gameObject.name);
        dustTrail = fxGO.AddComponent<VehicleDustTrail>();
        dustTrail.Initialize(dustTrailEffect, transform);
    }

    // Called by GroundCharacterController when the player boards / leaves.
    public virtual void SetOccupied(bool occupied)
    {
        Occupied = occupied;

        if (Occupied == true)
        {
            heading = transform.eulerAngles.y;
            CurrentSpeed = 0f;

            if (boardingZone != null)
                boardingZone.Hide();

            StartVehicleAudio();
            return;
        }

        StopVehicleAudio();
        CurrentSpeed = 0f;

        if (dustTrail != null)
            dustTrail.Stop();

        RefreshBoardingZone();
    }

    // Copies the handling data from VehiclesTypes.json. Only positive values
    // override the component defaults, so partial/legacy entries stay safe.
    public virtual void ApplyDefinition(VehicleType def)
    {
        if (def == null)
            return;

        if (!string.IsNullOrEmpty(def.movementType))
            movementType = def.movementType;
        if (!string.IsNullOrEmpty(def.displayName))
            displayName = def.displayName;
        if (def.boardRadius > 0f) boardRadius = def.boardRadius;
        if (def.hoverHeight > 0f) hoverHeight = def.hoverHeight;
        if (def.maxAltitude > 0f) maxAltitude = def.maxAltitude;
        // JSON stores the player-facing km/h value; Drive works in m/s.
        if (def.maxSpeedKmh > 0f) maxSpeed = def.maxSpeedKmh / 3.6f;
        else if (def.maxSpeed > 0f) maxSpeed = def.maxSpeed;
        if (def.reverseSpeed > 0f) reverseSpeed = def.reverseSpeed;
        if (def.acceleration > 0f) acceleration = def.acceleration;
        if (def.brakeStrength > 0f) brakeStrength = def.brakeStrength;
        if (def.turnSpeed > 0f) turnSpeed = def.turnSpeed;
        if (def.boostMultiplier > 0f) boostMultiplier = def.boostMultiplier;

        if (def.ignitionSounds != null && def.ignitionSounds.Length > 0) ignitionSounds = def.ignitionSounds;
        if (def.shutdownSounds != null && def.shutdownSounds.Length > 0) shutdownSounds = def.shutdownSounds;
        if (!string.IsNullOrEmpty(def.engineSound)) engineSound = def.engineSound;
        if (!string.IsNullOrEmpty(def.dustTrailEffect)) dustTrailEffect = def.dustTrailEffect;
        if (def.soundDistance > 0f) soundDistance = def.soundDistance;
        if (def.soundVolume > 0f) soundVolume = def.soundVolume;
        if (def.engineIdlePitch > 0f) engineIdlePitch = def.engineIdlePitch;
        if (def.engineMaxPitch > 0f) engineMaxPitch = def.engineMaxPitch;
        if (def.enginePlaybackSpeed > 0f) enginePlaybackSpeed = def.enginePlaybackSpeed;
    }

    // Applies the tunable playback multiplier to the idle/max pitch curve, so
    // the engine clip can be sped up or slowed down to match the walk cycle.
    protected float EnginePitch(float speedRatio)
    {
        float pitch = Mathf.Lerp(engineIdlePitch, engineMaxPitch, Mathf.Clamp01(speedRatio));
        return Mathf.Max(0.01f, pitch * Mathf.Max(0.01f, enginePlaybackSpeed));
    }

    private void StartVehicleAudio()
    {
        PlayRandomOneShot(ignitionSounds);

        if (string.IsNullOrEmpty(engineSound))
            return;

        AudioClip clip = LoadVehicleClip(engineSound);
        if (clip == null)
            return;

        if (engineSource == null)
        {
            GameObject audioGO = new GameObject("VehicleEngineAudio");
            audioGO.transform.SetParent(transform, false);
            engineSource = audioGO.AddComponent<AudioSource>();
            engineSource.playOnAwake = false;
            engineSource.loop = true;
            engineSource.spatialBlend = 1f;
            engineSource.rolloffMode = AudioRolloffMode.Linear;
            engineSource.minDistance = 1f;
            engineSource.dopplerLevel = 0f;
        }

        // Re-apply every time in case the manager was rebuilt during a scene
        // transition while this vehicle instance survived.
        Audio audioManager = AudioFunctions.GetAudioManager();
        if (audioManager != null)
            AudioFunctions.ConnectAudioMixerGroup(audioManager, engineSource, "External");

        engineSource.clip = clip;
        engineSource.maxDistance = Mathf.Max(1f, soundDistance);
        engineSource.volume = Mathf.Clamp01(soundVolume);
        engineSource.pitch = EnginePitch(0f);
        engineSource.transform.position = transform.position;

        if (EngineLoopFollowsMovement == false && engineSource.isPlaying == false)
            engineSource.Play();

        engineRunning = true;
        Debug.Log("[VehicleAudio] engine loop " + (EngineLoopFollowsMovement == true ? "armed" : "started")
            + ": " + engineSound + " (3D, volume " + engineSource.volume.ToString("F2")
            + ", playback x" + enginePlaybackSpeed.ToString("F2") + ")");
    }

    private void StopVehicleAudio()
    {
        StopEngineLoop();
        PlayRandomOneShot(shutdownSounds);
    }

    private void StopEngineLoop()
    {
        engineRunning = false;

        if (engineSource == null)
            return;

        engineSource.Stop();
        engineSource.clip = null;
    }

    private void PlayRandomOneShot(string[] clipNames)
    {
        if (clipNames == null || clipNames.Length == 0)
            return;

        string clipName = clipNames[UnityEngine.Random.Range(0, clipNames.Length)];
        AudioClip clip = LoadVehicleClip(clipName);
        if (clip == null)
            return;

        GameObject audioGO = new GameObject("VehicleOneShotAudio");
        audioGO.transform.SetParent(transform, false);
        audioGO.transform.position = transform.position;

        AudioSource source = audioGO.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 1f;
        source.maxDistance = Mathf.Max(1f, soundDistance);
        source.dopplerLevel = 0f;
        source.volume = Mathf.Clamp01(soundVolume);

        Audio audioManager = AudioFunctions.GetAudioManager();
        if (audioManager != null)
            AudioFunctions.ConnectAudioMixerGroup(audioManager, source, "External");

        source.PlayOneShot(clip);
        Destroy(audioGO, clip.length + 0.1f);
    }

    private static AudioClip[] cachedVehicleClips;

    private static AudioClip LoadVehicleClip(string clipName)
    {
        if (string.IsNullOrEmpty(clipName))
            return null;

        AudioClip clip = AudioFunctions.GetAudioClip(AudioFunctions.GetAudioManager(), clipName);
        if (clip != null)
            return clip;

        // Case-insensitive fallback: the files may use different capitalisation
        // (e.g. X-34_engine vs x34_engine) and a stale AudioManager clip list.
        if (cachedVehicleClips == null)
            cachedVehicleClips = Resources.LoadAll<AudioClip>(OGGetAddress.audioclips);

        foreach (AudioClip candidate in cachedVehicleClips)
        {
            if (candidate != null && string.Equals(candidate.name, clipName, System.StringComparison.OrdinalIgnoreCase))
                return candidate;
        }

        return null;
    }

    // Returns the right-seat anchor authored in the prefab. The fallback keeps
    // older prefabs usable if the anchor has not been added yet.
    public virtual Transform GetDriverSeat()
    {
        Transform seat = transform.Find("DriverSeatRight");

        if (seat == null)
        {
            GameObject fallback = new GameObject("DriverSeatRight_Fallback");
            fallback.transform.SetParent(transform, false);
            fallback.transform.localPosition = new Vector3(0.2f, -0.25f, -0.25f);
            fallback.transform.localRotation = Quaternion.identity;
            fallback.transform.localScale = Vector3.one;
            seat = fallback.transform;
        }

        return seat;
    }

    // Places the character beside the door, on the terrain, when dismounting.
    public virtual Vector3 GetDismountPosition()
    {
        Vector3 position = transform.position + transform.right * (boardRadius * 0.55f);
        float ground = SampleGroundHeight(position);

        if (float.IsNaN(ground) == false)
            position.y = ground;

        return position;
    }

    // Drives the vehicle from foot-mode input. The desired pose is queued here
    // and applied by FixedUpdate through Rigidbody.MovePosition, so houses and
    // other props can actually stop the speeder.
    public virtual void Drive(Keyboard keyboard, Gamepad gamepad, float deltaTime)
    {
        if (deltaTime <= 0f)
            return;

        // Spawned vehicles normally build the FX in Start(), but keep this
        // resilient if Drive() is reached first during a scene transition.
        if (dustTrail == null && !string.IsNullOrEmpty(dustTrailEffect))
            EnsureDustTrail();

        float throttle = 0f;
        float steer = 0f;
        bool braking = false;
        bool boosting = false;

        if (keyboard != null)
        {
            if (keyboard.wKey.isPressed == true || keyboard.upArrowKey.isPressed == true) throttle += 1f;
            if (keyboard.sKey.isPressed == true || keyboard.downArrowKey.isPressed == true) throttle -= 1f;
            if (keyboard.aKey.isPressed == true || keyboard.leftArrowKey.isPressed == true) steer -= 1f;
            if (keyboard.dKey.isPressed == true || keyboard.rightArrowKey.isPressed == true) steer += 1f;

            braking = keyboard.spaceKey.isPressed == true;
            boosting = keyboard.leftShiftKey.isPressed == true || keyboard.rightShiftKey.isPressed == true;
        }

        if (gamepad != null)
        {
            throttle += gamepad.rightTrigger.ReadValue() - gamepad.leftTrigger.ReadValue();
            steer += gamepad.leftStick.ReadValue().x;
            braking = braking || gamepad.buttonSouth.isPressed == true;
            boosting = boosting || gamepad.rightShoulder.isPressed == true;
        }

        throttle = Mathf.Clamp(throttle, -1f, 1f);
        steer = Mathf.Clamp(steer, -1f, 1f);

        float speedLimit = maxSpeed * (boosting == true ? boostMultiplier : 1f);

        if (braking == true)
        {
            CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, 0f, brakeStrength * deltaTime);
        }
        else if (Mathf.Abs(throttle) > 0.01f)
        {
            CurrentSpeed += throttle * acceleration * deltaTime;
        }
        else
        {
            CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, 0f, acceleration * 0.6f * deltaTime);
        }

        CurrentSpeed = Mathf.Clamp(CurrentSpeed, -reverseSpeed, speedLimit);

        float steeringAuthority = Mathf.Clamp01(0.25f + Mathf.Abs(CurrentSpeed) / Mathf.Max(maxSpeed, 1f));
        heading += steer * turnSpeed * steeringAuthority * deltaTime;

        Quaternion desiredRotation = Quaternion.Euler(0f, heading, 0f);
        Vector3 current = body != null ? body.position : transform.position;
        Vector3 position = current + (desiredRotation * Vector3.forward) * (CurrentSpeed * deltaTime);

        terrainHits.Clear();
        float ground = SampleGroundHeight(position, terrainHits);
        IgnoreTerrainColliders();

        if (float.IsNaN(ground) == false)
        {
            // Measure from the hull underside, not the pivot, so the visible
            // gap is the configured one metre at rest and at full speed.
            position.y = ground + GetHoverHeight() - bottomOffset;
        }

        targetPosition = position;
        targetRotation = desiredRotation;
        hasTarget = true;

        if (dustTrail != null)
            dustTrail.UpdateTrail(Mathf.Abs(CurrentSpeed), ground);

        if (engineRunning && engineSource != null)
        {
            // Loop pitch follows vehicle speed, from idle to the configured max.
            float ratio = Mathf.Clamp01(Mathf.Abs(CurrentSpeed) / Mathf.Max(1f, maxSpeed));
            engineSource.pitch = EnginePitch(ratio);
            engineSource.volume = Mathf.Clamp01(soundVolume);
            engineSource.transform.position = body != null ? body.position : transform.position;
        }
    }

    protected static float SampleGroundHeight(Vector3 worldPosition)
    {
        return SampleGroundHeight(worldPosition, null);
    }

    protected static float SampleGroundHeight(Vector3 worldPosition, HashSet<Collider> terrainColliders)
    {
        Vector3 origin = new Vector3(worldPosition.x, worldPosition.y + 400f, worldPosition.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, origin.y + 2000f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == null || hit.transform.name.StartsWith("Tile_") == false)
                continue;

            if (terrainColliders != null && hit.collider != null)
                terrainColliders.Add(hit.collider);

            if (hit.point.y > best)
                best = hit.point.y;
        }

        return float.IsNegativeInfinity(best) ? float.NaN : best;
    }
}
