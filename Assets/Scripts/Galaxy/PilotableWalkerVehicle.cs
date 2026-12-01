using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Ground (walker) counterpart of PilotableVehicle. The landspeeder script
// keeps its rigidbody hovering a fixed clearance above the terrain; this one
// walks on the terrain surface, drives a walk/idle Animator and rotates the
// vehicle's cannon pivots towards the aiming reticle. Which pivot moves is
// chosen by the weapon the player currently has selected on the ship
// (WeaponManagement.weaponType), or by a local Q / gamepad-Y cycle when no
// ship weapon manager is available.
[RequireComponent(typeof(Rigidbody))]
public class PilotableWalkerVehicle : PilotableVehicle
{
    [Header("Walker animation")]
    public Animator walkerAnimator;
    public string idleAnimation;
    public string walkAnimation = "Walk";
    public float animationSpeed = 1f;

    [Header("Ground movement")]
    [Tooltip("Maximum vertical step the walker can climb in one frame. Larger cliffs stop it.")]
    public float stepHeight = 2f;

    [Header("Turret aiming")]
    public WeaponManagement weaponManagement;
    public string selectedWeapon = "lasers";
    public VehicleTurret[] turrets;
    [Tooltip("How far the reticle ray reaches when it hits no geometry.")]
    public float aimDistance = 400f;
    [Tooltip("Default seconds between shots when a turret has fireInterval <= 0.")]
    public float defaultFireInterval = 0.25f;

    // Must match the bolt particle startSpeed in EnsureVehicleLaserSystem.
    // Impact flashes are delayed by distance / speed so they land with the bolt.
    public const float VehicleBoltSpeed = 160f;

    [Header("Engine audio")]
    [Tooltip("Engine loop plays only above this speed (m/s) and stops below it.")]
    public float engineStopSpeed = 0.1f;

    // Unlike a hovering speeder, a walker is silent when standing still.
    protected override bool EngineLoopFollowsMovement { get { return true; } }

    private class TurretRuntime
    {
        public VehicleTurret definition;
        public Transform pivot;
        public Transform muzzle;
        public Transform bank;
        public Transform[] bankMuzzles = new Transform[0];
        public int muzzleIndex;
        public Quaternion restLocalRotation;
        public float nextFireTime;
    }

    private TurretRuntime[] turretStates = new TurretRuntime[0];
    private string lastPlayedAnimation;
    private Animator cachedSpeedCheckAnimator;
    private bool speedParameterAvailable;
    private float weaponCycleTime;
    private ParticleSystem vehicleLaserParticles;
    private ParticleSystemRenderer vehicleLaserRenderer;
    private readonly List<Vector4> vehicleLaserData = new List<Vector4>(1);
    private GameObject vehicleLaserRedLight;
    private GameObject vehicleLaserGreenLight;
    private GameObject vehicleLaserYellowLight;

    protected override void Awake()
    {
        base.Awake();

        if (walkerAnimator == null)
            walkerAnimator = GetComponentInChildren<Animator>(true);

        BuildTurretStates();
    }

    // The spawn path adds this component and then calls ApplyDefinition, so
    // animation/turret data from VehiclesTypes.json is authoritative.
    public override void ApplyDefinition(VehicleType def)
    {
        base.ApplyDefinition(def);

        if (def == null)
            return;

        if (!string.IsNullOrEmpty(def.idleAnimation))
            idleAnimation = def.idleAnimation;
        if (!string.IsNullOrEmpty(def.walkAnimation))
            walkAnimation = def.walkAnimation;
        if (def.animationSpeed > 0f)
            animationSpeed = def.animationSpeed;
        if (def.stepHeight > 0f)
            stepHeight = def.stepHeight;
        if (def.aimDistance > 0f)
            aimDistance = def.aimDistance;
        if (def.turrets != null && def.turrets.Length > 0)
            turrets = def.turrets;

        BuildTurretStates();
    }

    // A walker stands on the terrain instead of hovering above it. No hover
    // height, no ceiling: the model's lowest point is placed on the ground.
    protected override void ConfigureRigidbody()
    {
        body.isKinematic = false;
        body.useGravity = false; // ground pose is sampled and applied explicitly
        body.mass = 500f;
        body.linearDamping = 0f;
        body.angularDamping = 10f;
        body.constraints = RigidbodyConstraints.FreezeRotationX
            | RigidbodyConstraints.FreezeRotationZ;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.detectCollisions = true;
    }

    protected override void ScheduleHoverTarget()
    {
        Vector3 position = body != null ? body.position : transform.position;
        terrainHits.Clear();

        float ground = SampleGroundHeight(position, terrainHits);
        IgnoreTerrainColliders();

        if (float.IsNaN(ground) == false)
            position.y = ground - bottomOffset;

        targetPosition = position;
        targetRotation = body != null ? body.rotation : transform.rotation;
        hasTarget = true;
    }

    protected override void Update()
    {
        base.Update();
        UpdateAnimation();
        UpdateEngineLoop();
        UpdateVehicleFiring();
        UpdateVehicleCrosshair();
    }

    // Aim after the Animator has evaluated the walk pose, otherwise a walk
    // clip that animates the head/cannon bones would immediately overwrite
    // the reticle-driven rotation.
    private void LateUpdate()
    {
        UpdateTurretAiming();
    }

    // Same controls as the landspeeder, but movement is clamped to the ground
    // instead of being pushed up to a hover height.
    public override void Drive(Keyboard keyboard, Gamepad gamepad, float deltaTime)
    {
        if (deltaTime <= 0f)
            return;

        if (dustTrail == null && !string.IsNullOrEmpty(dustTrailEffect))
            EnsureDustTrail();

        float throttle = 0f;
        float steer = 0f;
        bool braking = false;
        bool boosting = false;

        if (keyboard != null)
        {
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) throttle += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) throttle -= 1f;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) steer -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) steer += 1f;

            braking = keyboard.spaceKey.isPressed;
            boosting = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
        }

        if (gamepad != null)
        {
            throttle += gamepad.rightTrigger.ReadValue() - gamepad.leftTrigger.ReadValue();
            steer += gamepad.leftStick.ReadValue().x;
            braking = braking || gamepad.buttonSouth.isPressed;
            boosting = boosting || gamepad.rightShoulder.isPressed;
        }

        throttle = Mathf.Clamp(throttle, -1f, 1f);
        steer = Mathf.Clamp(steer, -1f, 1f);

        float speedLimit = maxSpeed * (boosting ? boostMultiplier : 1f);

        if (braking)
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
            float currentFootY = current.y + bottomOffset;
            if (Mathf.Abs(ground - currentFootY) <= stepHeight)
            {
                position.y = ground - bottomOffset;
            }
            else
            {
                // Cliff or a hole: do not teleport the walker across it.
                position.y = current.y;
                CurrentSpeed = 0f;
            }
        }
        else
        {
            position.y = current.y;
        }

        targetPosition = position;
        targetRotation = desiredRotation;
        hasTarget = true;

        if (dustTrail != null)
            dustTrail.UpdateTrail(Mathf.Abs(CurrentSpeed), ground);
    }

    // The engine source is created by PilotableVehicle when the player boards.
    // Play it only while the walker is actually moving, then stop it again so
    // there is no idle loop and no one-frame Play/Stop thrash while parked.
    private void UpdateEngineLoop()
    {
        if (engineSource == null || engineRunning == false)
            return;

        bool moving = Occupied == true && Mathf.Abs(CurrentSpeed) > engineStopSpeed;

        if (moving == false)
        {
            if (engineSource.isPlaying == true)
            {
                engineSource.Stop();
                engineSource.pitch = EnginePitch(0f);
            }
            return;
        }

        engineSource.transform.position = body != null ? body.position : transform.position;
        float ratio = Mathf.Clamp01(Mathf.Abs(CurrentSpeed) / Mathf.Max(1f, maxSpeed));
        engineSource.pitch = EnginePitch(ratio);
        engineSource.volume = Mathf.Clamp01(soundVolume);

        if (engineSource.clip != null && engineSource.isPlaying == false)
            engineSource.Play();
    }

    private void UpdateAnimation()
    {
        if (walkerAnimator == null)
            return;

        bool moving = Occupied == true && Mathf.Abs(CurrentSpeed) > 0.1f;
        string wanted = moving ? walkAnimation : idleAnimation;

        // The editor tool authors a controller with Idle/Walk states and a
        // Speed parameter. Falling back to Play keeps hand-made FBX clips usable.
        if (!string.IsNullOrEmpty(wanted) && wanted != lastPlayedAnimation)
        {
            if (walkerAnimator.HasState(0, Animator.StringToHash(wanted)))
                walkerAnimator.CrossFadeInFixedTime(wanted, 0.15f);
            else
                walkerAnimator.Play(wanted);

            lastPlayedAnimation = wanted;
        }

        if (cachedSpeedCheckAnimator != walkerAnimator)
        {
            cachedSpeedCheckAnimator = walkerAnimator;
            speedParameterAvailable = false;
            foreach (AnimatorControllerParameter parameter in walkerAnimator.parameters)
            {
                if (parameter != null && parameter.name == "Speed" && parameter.type == AnimatorControllerParameterType.Float)
                {
                    speedParameterAvailable = true;
                    break;
                }
            }
        }

        if (speedParameterAvailable == true)
            walkerAnimator.SetFloat("Speed", moving ? 1f : 0f);
        walkerAnimator.speed = moving
            ? Mathf.Max(0.01f, animationSpeed)
            : (string.IsNullOrEmpty(idleAnimation) ? 0f : 1f);
    }

    private void BuildTurretStates()
    {
        List<TurretRuntime> states = new List<TurretRuntime>();

        if (turrets != null)
        {
            foreach (VehicleTurret turret in turrets)
            {
                if (turret == null || string.IsNullOrEmpty(turret.boneName))
                    continue;

                Transform pivot = FindDeepChild(transform, turret.boneName);
                if (pivot == null)
                    continue;

                Transform muzzle = null;
                if (!string.IsNullOrEmpty(turret.muzzleName))
                    muzzle = FindDeepChild(transform, turret.muzzleName);

                Transform bank = null;
                if (!string.IsNullOrEmpty(turret.bankName))
                    bank = FindDeepChild(transform, turret.bankName);

                Transform[] bankMuzzles = CollectBankMuzzles(bank, pivot);

                states.Add(new TurretRuntime
                {
                    definition = turret,
                    pivot = pivot,
                    muzzle = muzzle,
                    bank = bank,
                    bankMuzzles = bankMuzzles,
                    muzzleIndex = 0,
                    restLocalRotation = pivot.localRotation,
                    nextFireTime = 0f
                });
            }
        }

        turretStates = states.ToArray();
    }

    // Ship-style banks: children named "<bank>-01", "<bank>-02"... fire in
    // rotation. Without an explicit bank, the pivot's own children act as
    // muzzles (AT-ST Cannon Pivot -> Cannon.L / Cannon.R).
    private static Transform[] CollectBankMuzzles(Transform bank, Transform pivot)
    {
        if (bank != null)
        {
            List<Transform> slots = new List<Transform>();
            string prefix = bank.name + "-";
            foreach (Transform child in bank)
            {
                if (child != null && child.name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
                    slots.Add(child);
            }
            if (slots.Count == 0)
            {
                foreach (Transform child in bank)
                {
                    if (child != null)
                        slots.Add(child);
                }
            }
            slots.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
            if (slots.Count > 0)
                return slots.ToArray();
            return new Transform[] { bank };
        }

        if (pivot != null && pivot.childCount > 0)
        {
            List<Transform> children = new List<Transform>();
            foreach (Transform child in pivot)
            {
                if (child != null)
                    children.Add(child);
            }
            children.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
            if (children.Count > 0)
                return children.ToArray();
        }

        return new Transform[0];
    }

    private static Transform GetNextMuzzle(TurretRuntime state)
    {
        if (state.bankMuzzles != null && state.bankMuzzles.Length > 0)
        {
            Transform muzzle = state.bankMuzzles[state.muzzleIndex % state.bankMuzzles.Length];
            state.muzzleIndex = (state.muzzleIndex + 1) % state.bankMuzzles.Length;
            if (muzzle != null)
                return muzzle;
        }
        if (state.muzzle != null)
            return state.muzzle;
        return state.pivot;
    }

    private void UpdateTurretAiming()
    {
        if (turretStates == null || turretStates.Length == 0)
            return;

        // Aiming (and hull drag) only exists while driving. Parked vehicles
        // relax back to their rest pose so the mouse never moves them alone.
        if (Occupied == false)
        {
            for (int i = 0; i < turretStates.Length; i++)
            {
                TurretRuntime rest = turretStates[i];
                if (rest == null || rest.pivot == null || rest.definition == null)
                    continue;
                Quaternion home = rest.pivot.parent != null
                    ? rest.pivot.parent.rotation * rest.restLocalRotation
                    : rest.restLocalRotation;
                float speed = Mathf.Max(1f, rest.definition.aimSpeed) * Time.deltaTime;
                rest.pivot.rotation = Quaternion.RotateTowards(rest.pivot.rotation, home, speed);
            }
            return;
        }

        ResolveSelectedWeapon();
        Vector3 aimPoint = GetAimPoint();

        // First pass: hull follow. A yaw-limited turret flagged with
        // turnHullWithTurret (AT-ST Neck ±45°) drags the whole vehicle when
        // the mouse asks for more yaw than the bone allows. yawLimit >= 180
        // means free spin (tank 360°) and never drags the hull.
        for (int i = 0; i < turretStates.Length; i++)
        {
            TurretRuntime state = turretStates[i];
            VehicleTurret def = state.definition;
            if (def == null || def.turnHullWithTurret == false)
                continue;

            float limit = Mathf.Max(0f, def.yawLimit);
            if (limit >= 180f)
                continue;

            float rawYaw = ComputeRawYaw(state, aimPoint);
            float excess = rawYaw - Mathf.Clamp(rawYaw, -limit, limit);
            if (Mathf.Abs(excess) < 0.01f)
                continue;

            float hullRate = Mathf.Max(1f, turnSpeed);
            float step = Mathf.Clamp(excess, -hullRate * Time.deltaTime, hullRate * Time.deltaTime);
            heading += step;
            targetRotation = Quaternion.Euler(0f, heading, 0f);
            hasTarget = true;
        }

        for (int i = 0; i < turretStates.Length; i++)
        {
            TurretRuntime state = turretStates[i];
            VehicleTurret def = state.definition;

            bool active = string.IsNullOrEmpty(def.weaponType)
                || string.Equals(def.weaponType, selectedWeapon, System.StringComparison.OrdinalIgnoreCase);

            Quaternion desired = active
                ? ComputeTurretRotation(state, aimPoint, def)
                : state.pivot.parent != null
                    ? state.pivot.parent.rotation * state.restLocalRotation
                    : state.restLocalRotation;

            float speed = Mathf.Max(1f, def.aimSpeed) * Time.deltaTime;
            state.pivot.rotation = Quaternion.RotateTowards(state.pivot.rotation, desired, speed);
        }
    }

    private float ComputeRawYaw(TurretRuntime state, Vector3 aimPoint)
    {
        Vector3 toAim = aimPoint - state.pivot.position;
        Vector3 flat = Vector3.ProjectOnPlane(toAim, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f)
            return 0f;
        return Vector3.SignedAngle(transform.forward, flat.normalized, Vector3.up);
    }

    private Quaternion ComputeTurretRotation(TurretRuntime state, Vector3 aimPoint, VehicleTurret def)
    {
        Vector3 toAim = aimPoint - state.pivot.position;
        Vector3 flat = Vector3.ProjectOnPlane(toAim, Vector3.up);

        if (flat.sqrMagnitude < 0.0001f)
            return state.pivot.rotation;

        float yaw = Vector3.SignedAngle(transform.forward, flat.normalized, Vector3.up);
        // yawLimit >= 180 means free spin (tank 360°): no clamp, no hull drag.
        float limit = Mathf.Max(0f, def.yawLimit);
        if (limit < 180f)
            yaw = Mathf.Clamp(yaw, -limit, limit);

        if (def.restrictForward == true && Mathf.Abs(yaw) > 90f)
            yaw = Mathf.Sign(yaw) * 90f;

        float pitch = Mathf.Atan2(toAim.y, flat.magnitude) * Mathf.Rad2Deg;
        pitch = Mathf.Clamp(pitch, def.pitchMin, def.pitchMax);

        float pitchRad = pitch * Mathf.Deg2Rad;
        Vector3 direction = Quaternion.AngleAxis(yaw, Vector3.up) * transform.forward;
        direction = direction * Mathf.Cos(pitchRad) + Vector3.up * Mathf.Sin(pitchRad);

        return Quaternion.LookRotation(direction.normalized, Vector3.up);
    }

    private void ResolveSelectedWeapon()
    {
        if (weaponManagement == null)
            weaponManagement = FindPlayerWeaponManagement();

        // The ship input is locked on foot, so its weaponType can be stale
        // ("", "---"). Only adopt it when it matches a configured turret,
        // otherwise keep the local selection so firing never goes silent.
        if (weaponManagement != null && string.IsNullOrEmpty(weaponManagement.weaponType) == false)
        {
            List<string> configured = GetConfiguredWeapons();
            for (int i = 0; i < configured.Count; i++)
            {
                if (string.Equals(configured[i], weaponManagement.weaponType, System.StringComparison.OrdinalIgnoreCase) == true)
                {
                    selectedWeapon = configured[i];
                    break;
                }
            }
        }

        Keyboard keyboard = Keyboard.current;
        Gamepad gamepad = Gamepad.current;
        bool cycle = (keyboard != null && keyboard.qKey.wasPressedThisFrame)
            || (gamepad != null && gamepad.buttonNorth.wasPressedThisFrame);

        if (cycle == true)
            CycleSelectedWeapon();
    }

    // Tab/CapsLock are ship weapon controls, but ship input is locked while on
    // foot. GroundCharacterController forwards them here so the turret choice
    // still follows the player's selected weapon (and the ship HUD stays in sync).
    public void CycleSelectedWeapon()
    {
        if (Time.time < weaponCycleTime)
            return;

        List<string> weapons = GetConfiguredWeapons();
        if (weapons.Count == 0)
            return;

        int index = weapons.IndexOf(selectedWeapon);
        selectedWeapon = weapons[(index + 1) % weapons.Count];

        if (weaponManagement != null)
        {
            weaponManagement.weaponType = selectedWeapon;
            weaponManagement.weaponMode = "single";
        }

        weaponCycleTime = Time.time + 0.2f;
    }

    private List<string> GetConfiguredWeapons()
    {
        List<string> weapons = new List<string>();

        if (turrets != null)
        {
            foreach (VehicleTurret turret in turrets)
            {
                if (turret != null && !string.IsNullOrEmpty(turret.weaponType)
                    && weapons.Contains(turret.weaponType) == false)
                {
                    weapons.Add(turret.weaponType);
                }
            }
        }

        return weapons;
    }

    private static WeaponManagement FindPlayerWeaponManagement()
    {
        Scene scene = SceneFunctions.GetScene();
        if (scene == null || scene.mainShip == null)
            return null;

        Ship ship = scene.mainShip.GetComponent<Ship>();
        return ship == null ? null : ship.weaponManagement;
    }

    private Vector3 GetAimPoint()
    {
        Vector3 point;
        Vector3 normal;
        Collider collider;
        if (GetAimHit(out point, out normal, out collider) == true)
            return point;
        return point;
    }

    // Camera-ray hit behind the reticle. The impact FX uses this (not a
    // second muzzle ray) so the flash lands exactly where the player aims.
    private bool GetAimHit(out Vector3 point, out Vector3 normal, out Collider collider)
    {
        Camera camera = Camera.main;

        if (camera == null)
        {
            OGCamera ogCamera = OGCameraFunctions.GetOGCamera();
            if (ogCamera != null && ogCamera.mainCamera != null)
                camera = ogCamera.mainCamera.GetComponent<Camera>();
        }

        if (camera == null)
        {
            point = transform.position + transform.forward * aimDistance;
            normal = Vector3.up;
            collider = null;
            return false;
        }

        Vector2 screen = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        if (Mouse.current != null)
            screen = Mouse.current.position.ReadValue();

        Ray ray = camera.ScreenPointToRay(screen);
        RaycastHit[] hits = Physics.RaycastAll(ray, aimDistance, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.PositiveInfinity;
        RaycastHit best = new RaycastHit();
        bool found = false;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.transform == null)
                continue;
            if (hit.transform == transform || hit.transform.IsChildOf(transform))
                continue;
            if (hit.distance < bestDist)
            {
                bestDist = hit.distance;
                best = hit;
                found = true;
            }
        }

        if (found == true)
        {
            point = best.point;
            normal = best.normal;
            collider = best.collider;
            return true;
        }

        point = ray.origin + ray.direction * aimDistance;
        normal = Vector3.up;
        collider = null;
        return false;
    }

    // Fires the turrets matching the selected weapon, reusing the ship laser
    // particle pipeline (mesh/materials/lights) so impacts and damage behave
    // like the ship's own energy weapons.
    private void UpdateVehicleFiring()
    {
        if (Occupied == false || turretStates == null || turretStates.Length == 0)
            return;

        bool trigger = false;
        if (Mouse.current != null && Mouse.current.leftButton.isPressed == true)
            trigger = true;
        Gamepad pad = Gamepad.current;
        if (pad != null && pad.rightTrigger.isPressed == true)
            trigger = true;

        if (trigger == false)
            return;

        ResolveSelectedWeapon();
        EnsureVehicleLaserSystem();
        if (vehicleLaserParticles == null)
            return;

        Vector3 aimPoint;
        Vector3 aimNormal;
        Collider aimCollider;
        GetAimHit(out aimPoint, out aimNormal, out aimCollider);

        for (int i = 0; i < turretStates.Length; i++)
        {
            TurretRuntime state = turretStates[i];
            VehicleTurret def = state.definition;
            if (def == null || state.pivot == null)
                continue;

            if (string.IsNullOrEmpty(def.weaponType)
                || string.Equals(def.weaponType, selectedWeapon, System.StringComparison.OrdinalIgnoreCase) == false)
                continue;

            // Neck-style yaw-only pivots still fire from their own muzzle so
            // side weapons keep working when their weapon is selected.
            if (Time.time < state.nextFireTime)
                continue;

            if (def.canFire == false)
                continue;

            float interval = def.fireInterval > 0f ? def.fireInterval : Mathf.Max(0.05f, defaultFireInterval);
            state.nextFireTime = Time.time + interval;

            Transform origin = GetNextMuzzle(state);
            FireVehicleLaser(origin, aimPoint, aimNormal, aimCollider, def.weaponType);
        }
    }

    private void FireVehicleLaser(Transform origin, Vector3 aimPoint, Vector3 aimNormal, Collider aimCollider, string weaponType)
    {
        Vector3 from = origin.position;
        Vector3 dir = aimPoint - from;
        if (dir.sqrMagnitude < 0.01f)
            dir = origin.forward;
        dir.Normalize();

        ApplyVehicleLaserLook(weaponType);

        vehicleLaserParticles.transform.position = from;
        vehicleLaserParticles.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

        // Same order as the ship (FireSingleEnergyWeapon): Emit first, then
        // attach custom data. Size the array to the live count so a bolt
        // that died instantly never makes the array larger than the pool.
        vehicleLaserParticles.Emit(1);
        int alive = vehicleLaserParticles.particleCount;
        if (alive <= 0)
            return;
        vehicleLaserData.Clear();
        Vector4 payload = new Vector4(1f, 100f, WeaponTypeToInt(weaponType), 0f);
        for (int i = 0; i < alive; i++)
            vehicleLaserData.Add(payload);
        vehicleLaserParticles.SetCustomParticleData(vehicleLaserData, ParticleSystemCustomData.Custom1);

        Audio audioManager = AudioFunctions.GetAudioManager();
        if (audioManager != null)
        {
            string clip = WeaponAudioClip(weaponType);
            AudioFunctions.PlayAudioClip(audioManager, clip, "External", from, 0, 1, 500, 0.7f);
        }

        ScheduleBoltImpact(from, aimPoint, aimNormal, aimCollider, weaponType);
    }

    // Impact FX lands on the reticle hit (camera ray), so the flash matches
    // what the player aims at. Falls back to the muzzle ray when the camera
    // ray hits the sky.
    private void ScheduleBoltImpact(Vector3 from, Vector3 aimPoint, Vector3 aimNormal, Collider aimCollider, string weaponType)
    {
        if (aimCollider != null)
        {
            float dist = Vector3.Distance(from, aimPoint);
            VehicleLaserImpact.Schedule(aimPoint, aimNormal, aimCollider, dist / VehicleBoltSpeed, WeaponImpactTint(weaponType));
            return;
        }

        Vector3 dir = aimPoint - from;
        if (dir.sqrMagnitude < 0.01f)
            dir = transform.forward;
        dir.Normalize();

        RaycastHit[] hits = Physics.RaycastAll(from, dir, aimDistance, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.PositiveInfinity;
        RaycastHit best = new RaycastHit();
        bool found = false;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.transform == null)
                continue;
            if (hit.transform == transform || hit.transform.IsChildOf(transform))
                continue;
            if (hit.distance < bestDist)
            {
                bestDist = hit.distance;
                best = hit;
                found = true;
            }
        }

        if (found == false)
            return;

        VehicleLaserImpact.Schedule(best.point, best.normal, best.collider, bestDist / VehicleBoltSpeed, WeaponImpactTint(weaponType));
    }

    private static Color WeaponImpactTint(string weaponType)
    {
        if (string.Equals(weaponType, "ion", System.StringComparison.OrdinalIgnoreCase))
            return new Color(0.5f, 1f, 0.65f, 1f);
        if (string.Equals(weaponType, "plasma", System.StringComparison.OrdinalIgnoreCase))
            return new Color(1f, 0.8f, 0.35f, 1f);
        return new Color(1f, 0.45f, 0.4f, 1f);
    }

    private static int WeaponTypeToInt(string weaponType)
    {
        if (string.Equals(weaponType, "ion", System.StringComparison.OrdinalIgnoreCase))
            return 1;
        if (string.Equals(weaponType, "plasma", System.StringComparison.OrdinalIgnoreCase))
            return 2;
        return 0;
    }

    private static string WeaponAudioClip(string weaponType)
    {
        if (string.Equals(weaponType, "ion", System.StringComparison.OrdinalIgnoreCase))
            return "weapon_ioncannon";
        if (string.Equals(weaponType, "plasma", System.StringComparison.OrdinalIgnoreCase))
            return "weapon_plasma";
        Ship playerShip = SceneFunctions.GetScene() != null && SceneFunctions.GetScene().mainShip != null
            ? SceneFunctions.GetScene().mainShip.GetComponent<Ship>()
            : null;
        if (playerShip != null && string.IsNullOrEmpty(playerShip.laserAudio) == false)
            return playerShip.laserAudio;
        return "weapon02_xwinglaser";
    }

    private static UnityEngine.Color WeaponReticleColor(string weaponType)
    {
        if (string.Equals(weaponType, "ion", System.StringComparison.OrdinalIgnoreCase))
            return new UnityEngine.Color(0.35f, 1f, 0.6f, 1f);
        if (string.Equals(weaponType, "plasma", System.StringComparison.OrdinalIgnoreCase))
            return new UnityEngine.Color(1f, 0.75f, 0.2f, 1f);
        if (string.Equals(weaponType, "torpedos", System.StringComparison.OrdinalIgnoreCase))
            return new UnityEngine.Color(1f, 0.25f, 0.2f, 1f);
        return UnityEngine.Color.white;
    }

    // Reuses the ship Crosshair while driving: unhides it (GroundCompass hides
    // all ship HUD on foot), tints it by selected weapon and follows the mouse
    // so the reticle matches the turret aim point.
    private void UpdateVehicleCrosshair()
    {
        Hud hud = GameObject.FindAnyObjectByType<Hud>();
        if (hud == null)
            return;

        if (hud.crosshair == null)
            hud.crosshair = HudFunctions.FindCanvasGroupExact(hud, "Crosshair");
        if (hud.crosshair == null)
            return;

        if (Occupied == false)
        {
            // Parked walkers must never touch the ship reticle: while the
            // player flies the ship (on foot == false) Hud.DisplayCrosshair
            // owns it. Only keep it hidden while actually on foot, where
            // GroundCompass hid it and Hud skips redraws.
            bool onFoot = GroundCharacterController.Instance != null
                && GroundCharacterController.Instance.IsActive == true;

            if (onFoot == true)
            {
                if (hud.crosshair != null && hud.crosshair.alpha != 0f)
                    hud.crosshair.alpha = 0f;
            }

            return;
        }

        ResolveSelectedWeapon();

        GameObject go = hud.crosshair.gameObject;
        if (go.activeSelf == false)
            go.SetActive(true);
        hud.crosshair.alpha = 1f;

        if (hud.crosshairImage == null)
            hud.crosshairImage = hud.crosshair.GetComponent<UnityEngine.UI.Image>();
        if (hud.crosshairImage != null)
            hud.crosshairImage.color = WeaponReticleColor(selectedWeapon);

        // Follow the mouse cursor: the turrets aim at the mouse ray, not the
        // screen centre, while driving.
        if (Mouse.current != null && go.transform is RectTransform rect)
        {
            Vector2 mouse = Mouse.current.position.ReadValue();
            rect.position = mouse;
        }

        if (hud.crosshairLocked != null && hud.crosshairLocked.alpha != 0f)
            hud.crosshairLocked.alpha = 0f;
    }

    private void EnsureVehicleLaserSystem()
    {
        if (vehicleLaserParticles != null)
            return;

        GameObject laserGO = Resources.Load(OGGetAddress.particles + "models/laser") as GameObject;
        if (laserGO == null || laserGO.GetComponent<MeshFilter>() == null)
            return;

        Mesh laserMesh = laserGO.GetComponent<MeshFilter>().sharedMesh;
        Material redMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_red") as Material;
        Material greenMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_green") as Material;
        Material yellowMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_yellow") as Material;
        vehicleLaserRedLight = Resources.Load(OGGetAddress.particles + "lights/laser_light_red") as GameObject;
        vehicleLaserGreenLight = Resources.Load(OGGetAddress.particles + "lights/laser_light_green") as GameObject;
        vehicleLaserYellowLight = Resources.Load(OGGetAddress.particles + "lights/laser_light_yellow") as GameObject;

        Scene scene = SceneFunctions.GetScene();
        Transform sceneRoot = scene != null ? scene.transform : null;

        GameObject anchor = GameObject.Find("laserparticleanchor");
        if (anchor == null)
        {
            anchor = new GameObject("laserparticleanchor");
            if (sceneRoot != null)
                anchor.transform.SetParent(sceneRoot);
        }

        GameObject psGO = new GameObject("vehiclelaser_" + gameObject.name);
        psGO.transform.SetParent(anchor.transform);
        ParticleSystem ps = psGO.AddComponent<ParticleSystem>();
        ParticleSystemRenderer renderer = psGO.GetComponent<ParticleSystemRenderer>();
        vehicleLaserParticles = ps;
        vehicleLaserRenderer = renderer;

        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Custom;
        if (sceneRoot != null)
            main.customSimulationSpace = sceneRoot;
        // Ground scale: ships use 750 m/s + 10 m bolts for space ranges.
        // An 8 m walker with a 6.5 m chase camera would see those spawn ~12 m
        // ahead on the first frame. Slower + shorter reads as leaving the barrel.
        main.startLifetime = 3f;
        main.startSize3D = true;
        main.startSizeX = 0.25f;
        main.startSizeY = 0.25f;
        main.startSizeZ = 2.5f;
        main.startSpeed = 160f;
        main.loop = false;
        main.playOnAwake = false;

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 1) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.scale = new Vector3(0, 0, 0);
        shape.shapeType = ParticleSystemShapeType.Rectangle;

        var velocity = ps.inheritVelocity;
        velocity.enabled = true;
        velocity.mode = ParticleSystemInheritVelocityMode.Initial;
        velocity.curveMultiplier = 0.0001f;

        var lights = ps.lights;
        lights.enabled = true;

        var collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.bounce = 0;
        collision.lifetimeLoss = 1;
        collision.sendCollisionMessages = true;
        // Same bolt mask as the ships so bolts hit ships/props/terrain
        // instead of dying on the walker's own trigger colliders.
        try
        {
            collision.collidesWith = LayerMask.GetMask("collision_player", "collision_asteroid",
                "collision01", "collision02", "collision03", "collision04", "collision05",
                "collision06", "collision07", "collision08", "collision09", "collision10",
                "collision11", "collision12", "collision13", "collision14", "collision15",
                "collision16", "invisible");
        }
        catch (System.Exception)
        {
        }

        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.alignment = ParticleSystemRenderSpace.Velocity;
        renderer.mesh = laserMesh;
        renderer.material = redMat != null ? redMat : greenMat != null ? greenMat : yellowMat;

        if (scene != null)
        {
            if (scene.lasersPool == null)
                scene.lasersPool = new System.Collections.Generic.List<GameObject>();
            scene.lasersPool.Add(psGO);
        }

        ps.Stop();
    }

    private void ApplyVehicleLaserLook(string weaponType)
    {
        if (vehicleLaserRenderer == null || vehicleLaserParticles == null)
            return;

        Material redMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_red") as Material;
        Material greenMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_green") as Material;
        Material yellowMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_yellow") as Material;

        var lights = vehicleLaserParticles.lights;
        if (string.Equals(weaponType, "ion", System.StringComparison.OrdinalIgnoreCase))
        {
            if (greenMat != null)
                vehicleLaserRenderer.material = greenMat;
            if (vehicleLaserGreenLight != null && vehicleLaserGreenLight.GetComponent<Light>() != null)
                lights.light = vehicleLaserGreenLight.GetComponent<Light>();
        }
        else if (string.Equals(weaponType, "plasma", System.StringComparison.OrdinalIgnoreCase))
        {
            if (yellowMat != null)
                vehicleLaserRenderer.material = yellowMat;
            if (vehicleLaserYellowLight != null && vehicleLaserYellowLight.GetComponent<Light>() != null)
                lights.light = vehicleLaserYellowLight.GetComponent<Light>();
        }
        else
        {
            if (redMat != null)
                vehicleLaserRenderer.material = redMat;
            if (vehicleLaserRedLight != null && vehicleLaserRedLight.GetComponent<Light>() != null)
                lights.light = vehicleLaserRedLight.GetComponent<Light>();
        }
    }

    private static Transform FindDeepChild(Transform parent, string name)
    {
        if (parent == null)
            return null;

        foreach (Transform child in parent)
        {
            if (string.Equals(child.name, name, System.StringComparison.OrdinalIgnoreCase))
                return child;
        }

        foreach (Transform child in parent)
        {
            if (string.Compare(child.name, name, System.StringComparison.OrdinalIgnoreCase) == 0)
                return child;
            if (child.name.IndexOf(name, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return child;

            Transform found = FindDeepChild(child, name);
            if (found != null)
                return found;
        }

        return null;
    }
}
