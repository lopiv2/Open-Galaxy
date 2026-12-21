using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Foot mode prototype: press C near a landed ship to place the standalone
// rebel_pilot prefab on the terrain, move it with WASD (Shift to run) and
// follow it with the game camera.
// Press C again (or take off) to return to the ship.
public class GroundCharacterController : MonoBehaviour
{
    public static GroundCharacterController Instance { get; private set; }

    // The on-foot character is selected independently of this controller, so
    // future UI/mission code can swap pilots without touching movement logic.
    // Resource paths (relative to Resources/) keep the prefabs swappable.
    public static readonly string[] AvailablePilotPrefabs =
    {
        "objects/characters/rebel_pilot",
        "objects/characters/ithorian_rebel"
    };

    private static string selectedPilotPrefabResource;

    public static string SelectedPilotPrefabResource
    {
        get { return selectedPilotPrefabResource; }
    }

    public static void SelectPilotPrefab(string resourcePath)
    {
        selectedPilotPrefabResource = string.IsNullOrEmpty(resourcePath) ? null : resourcePath;
    }

    public static void SelectPilot(int index)
    {
        if (index < 0 || index >= AvailablePilotPrefabs.Length)
        {
            return;
        }

        SelectPilotPrefab(AvailablePilotPrefabs[index]);
    }

    [Header("Character")]
    [Tooltip("Standalone pilot prefab under Resources; no readyroom dependency.")]
    public string pilotPrefabResource = "objects/characters/rebel_pilot";
    public float spawnDistanceFromShip = 8f;
    public float groundOffset = 0.0f;

    [Header("Animator")]
    [Tooltip("Every character prefab must carry its own Animator Controller (see M03c: single home in Data/.../animations). A missing controller is a hard authoring error, never silently patched.")]

    [Header("Movement")]
    public float walkSpeed = 1.5f;
    public float runSpeed = 5f;
    public float rotationSpeed = 12f;

    [Header("Jump (M03)")]
    public float jumpSpeed = 4.5f;
    public float gravity = 12f;

    [Header("Pilotable vehicle")]
    public float vehicleCameraDistance = 6.5f;
    public float vehicleCameraHeight = 3.2f;

    [Header("Third-person camera")]
    public float cameraDistance = 2.2f;
    public float cameraHeight = 0.35f;
    public float cameraShoulder = 0.25f;
    public float cameraLookHeight = 1.15f;
    public float cameraSmooth = 12f;
    public float mouseSensitivity = 0.15f;
    public float minPitch = -10f;
    public float maxPitch = 50f;

    [Header("Shooter aim (weapon drawn)")]
    [Tooltip("Pitch limits while the foot weapon is drawn: free aim like a shooter (up to the sky).")]
    public float aimMinPitch = -80f;
    public float aimMaxPitch = 80f;
    [Tooltip("Extra mouse speed multiplier while aiming.")]
    public float aimMouseMultiplier = 1.5f;
    [Header("Shooter camera (Outlaws-style over-shoulder)")]
    [Tooltip("Camera distance behind the head while aiming.")]
    public float aimDistance = 2.6f;
    [Tooltip("Camera height above the head while aiming.")]
    public float aimHeight = 0.45f;
    [Tooltip("Lateral shoulder offset while aiming: frees the crosshair from the body.")]
    public float aimShoulder = 0.85f;

    private GameObject character;
    private Animator animator;
    private Transform cameraTransform;
    private FlightControlSystem_Small lockedFlight;
    private SoftLanding disabledLanding;
    private OGCamera disabledOGCamera;
    private AudioSource mutedEngine;
    private GroundFootprints footprints;
    private readonly List<Material> characterClonedMaterials = new List<Material>();
    private CharacterController body;
    private float verticalVelocity;
    private bool airborne;
    private float engineVolumeBefore;
    private Vector3 cameraLocalPosition;
    private Quaternion cameraLocalRotation;
    private bool ogCameraWasEnabled;
    private bool flightWasEnabled;
    private bool flightLockBefore;
    private bool active;
    private bool hintShown;
    private bool cameraSnap;
    private PilotableVehicle currentVehicle;
    private Transform driverSeat;
    private Scene testSceneOverride;
    private int landingResumeFrames;
    private float cameraYaw;
    private float cameraPitch = 12f;

    // Read by the HUD compass (GroundCompass) to know when to show itself.
    public bool IsActive { get { return active; } }
    public GameObject CharacterObject { get { return character; } }
    public Animator CharacterAnimator { get { return animator; } }
    public float ViewYaw { get { return cameraYaw; } }
    // M03c: the camera actually following the player on foot (the borrowed
    // OGCamera transform). Camera.main is ambiguous when several cameras
    // exist (menu + arena), so aim rays and billboards must prefer this.
    public Camera ViewCamera
    {
        get
        {
            try
            {
                if (cameraTransform != null)
                {
                    Camera borrowed = cameraTransform.GetComponent<Camera>();
                    if (borrowed != null)
                        return borrowed;
                }
            }
            catch (System.Exception) { }
            try
            {
                OGCamera og = OGCameraFunctions.GetOGCamera();
                if (og != null && og.mainCamera != null)
                {
                    Camera ogCam = og.mainCamera.GetComponent<Camera>();
                    if (ogCam != null)
                        return ogCam;
                }
            }
            catch (System.Exception) { }
            try { return Camera.main; }
            catch (System.Exception) { return null; }
        }
    }
    public Vector3 CharacterPosition
    {
        get { return character != null ? character.transform.position : Vector3.zero; }
    }

    // Test hook: same path as pressing C (used by the foot test tool).
    public bool EnterFootModeForTest()
    {
        TryEnterFootMode();
        return active;
    }

    // Save/load hook: restore an on-foot save after the ship and terrain are
    // ready. Reuses the normal entry setup (camera, input lock, footprints)
    // and then places the character at the saved position/yaw.
    public bool RestoreOnFootForLoad(Vector3 position, float yaw)
    {
        if (EnterFootModeForTest() == false || character == null)
            return false;

        character.transform.position = position;
        character.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        cameraYaw = yaw;
        cameraPitch = 12f;
        cameraSnap = true;

        if (footprints != null)
            footprints.ResetTracking(position);

        return true;
    }

    // Test arena hook: avoid SceneFunctions.GetScene(), which can return a
    // stale scene stub when multiple Scene components exist during setup.
    public bool EnterFootModeForTest(Scene testScene)
    {
        testSceneOverride = testScene;
        TryEnterFootMode();

        if (active == false)
            testSceneOverride = null;

        return active;
    }

    private Scene GetCurrentScene()
    {
        return testSceneOverride != null ? testSceneOverride : SceneFunctions.GetScene();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null)
        {
            return;
        }

        new GameObject("GroundCharacterController").AddComponent<GroundCharacterController>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (currentVehicle != null)
        {
            currentVehicle.SetOccupied(false);
            currentVehicle = null;
        }

        driverSeat = null;

        // Never leave the ship locked if the scene unloads while on foot.
        OGInputFunctions.shipInputLocked = false;
        RestoreShipAudio();

        if (disabledLanding != null)
        {
            disabledLanding.suspended = false;
        }

        if (active == true)
        {
            SyncGameStateOnFoot(false);
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private static void SyncGameStateOnFoot(bool onFoot)
    {
        try { GameSessionFunctions.State.onFoot = onFoot; }
        catch (System.Exception) { }
    }

    private void Update()
    {
        // In-game trade/mission overlay owns input while open.
        if (GalaxyModeScreen.IsWorldOverlayOpen)
            return;

        // Let a frame pass before SoftLanding listens again, so the Z that
        // returned us to the ship is not reused as a takeoff command.
        if (disabledLanding != null && landingResumeFrames > 0)
        {
            landingResumeFrames--;

            if (landingResumeFrames == 0)
            {
                disabledLanding.suspended = false;
                disabledLanding = null;
            }
        }

        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
        {
            return;
        }

        // Ctrl+C belongs to the mission editor.
        if (keyboard.ctrlKey.isPressed == true)
        {
            return;
        }

        // Driving a parked speeder: WASD/arrows steer, Shift boosts, Space
        // brakes, C leaves the vehicle next to it.
        if (currentVehicle != null)
        {
            if (keyboard.cKey.wasPressedThisFrame == true)
            {
                ExitVehicle();
                return;
            }

            // Ship weapon input is locked in foot mode. Forward the same keys
            // to a walker so its cannons follow the selected weapon and the
            // ship HUD stays in sync with the ground vehicle.
            if (keyboard.tabKey.wasPressedThisFrame == true || keyboard.capsLockKey.wasPressedThisFrame == true)
            {
                PilotableWalkerVehicle walker = currentVehicle as PilotableWalkerVehicle;
                if (walker != null)
                    walker.CycleSelectedWeapon();
            }

            currentVehicle.Drive(keyboard, Gamepad.current, Time.deltaTime);

            // Same free orbit as on foot (right-drag / right stick). The
            // chase cam re-aligns behind the hull when released (see below).
            UpdateCameraInput();
            return;
        }

        if (keyboard.cKey.wasPressedThisFrame == true)
        {
            if (active == true)
            {
                // A blue ring around a parked speeder means it can be boarded
                // instead of the landed ship.
                PilotableVehicle vehicle = PilotableVehicle.FindNearest(character.transform.position);

                if (vehicle != null)
                {
                    EnterVehicle(vehicle);
                    return;
                }

                // Boarding the ship only works inside its own blue ring.
                if (IsInsideBoardingZone() == true)
                {
                    ExitFootMode();
                }
                else
                {
                    Log("Too far from the ship - step inside the blue ring to board.");
                }
            }
            else
            {
                TryEnterFootMode();
            }

            return;
        }

        if (active == false)
        {
            ShowHintIfNeeded();
            return;
        }

        // The on-foot compass replaces the ship radar while walking.
        GroundCompass.Ensure();

        // SoftLanding is disabled while on foot, so release it first. The next
        // Z press belongs to the ship and performs the actual takeoff.
        if (keyboard.zKey.wasPressedThisFrame == true)
        {
            ExitFootMode();
            Log("Press Z again to take off.");
            return;
        }

        Scene scene = GetCurrentScene();

        if (GalaxyPlanetEntry.IsOnPlanet == false || scene == null || scene.mainShip == null)
        {
            ExitFootMode();
            return;
        }

        UpdateCameraInput();
        MoveCharacter(keyboard);
    }

    private void LateUpdate()
    {
        if (currentVehicle != null)
        {
            // Follow the seat in world space instead of parenting to it. This
            // keeps the pilot's scale identical on every vehicle, regardless
            // of the ship/root scale or how the seat anchor was authored.
            if (character != null && driverSeat != null)
            {
                character.transform.position = driverSeat.position;
                character.transform.rotation = driverSeat.rotation;
            }

            FollowVehicleCamera(currentVehicle);
            return;
        }

        if (active == true && character != null)
        {
            FollowCamera();
        }
    }

    private void TryEnterFootMode()
    {
        if (GalaxyPlanetEntry.IsOnPlanet == false)
        {
            Log("Foot mode is only available on a planet surface.");
            return;
        }

        Scene scene = GetCurrentScene();

        if (scene == null || scene.mainShip == null)
        {
            return;
        }

        Vector3 shipPos = scene.mainShip.transform.position;
        float shipGround = SampleGroundHeight(shipPos);

        if (float.IsNaN(shipGround) == true)
        {
            Log("No terrain below the ship.");
            return;
        }

        if (GalaxyPlanetEntry.IsLanded == false && IsNearGround(shipPos) == false)
        {
            Log("Land with Z before going on foot.");
            return;
        }

        string resource = string.IsNullOrEmpty(selectedPilotPrefabResource)
            ? pilotPrefabResource
            : selectedPilotPrefabResource;

        GameObject pilotPrefab = Resources.Load<GameObject>(resource);

        if (pilotPrefab == null && resource != pilotPrefabResource)
        {
            // Invalid selection must never leave the player stuck on foot.
            resource = pilotPrefabResource;
            pilotPrefab = Resources.Load<GameObject>(resource);
        }

        if (pilotPrefab == null)
        {
            Log("Could not load the pilot prefab.");
            return;
        }

        Vector3 spawn = shipPos + scene.mainShip.transform.right * spawnDistanceFromShip;
        float ground = SampleGroundHeight(spawn);

        if (float.IsNaN(ground) == true)
        {
            ground = shipGround;
        }

        character = Instantiate(pilotPrefab, new Vector3(spawn.x, ground + groundOffset, spawn.z), Quaternion.identity);
        character.name = "GroundCharacter_" + pilotPrefab.name;
        character.SetActive(true);
        GalaxyCharacterCreator.ApplySelectedHead(character);
        GalaxyCharacterCreator.ApplyCharacterColors(character, characterClonedMaterials);

        animator = character.GetComponent<Animator>();

        // M03c: every character prefab carries its own controller (single
        // home: Data/.../readyrooms/characters/animations). A missing
        // controller is an authoring error - surface it, never T-pose.
        if (animator != null && animator.runtimeAnimatorController == null)
        {
            Log("Character prefab '" + character.name + "' has no Animator Controller assigned.");
        }

        body = character.GetComponent<CharacterController>();

        if (body == null)
        {
            body = character.AddComponent<CharacterController>();
            // Generic fallback capsule when a prefab does not ship one.
            // Authored prefabs keep their own dimensions.
            body.height = 1.8f;
            body.radius = 0.3f;
            body.center = new Vector3(0f, 0.9f, 0f);
            body.slopeLimit = 45f;
            body.stepOffset = 0.35f;
            body.skinWidth = 0.08f;
            body.minMoveDistance = 0f;
        }

        body.enabled = true;
        footprints = character.GetComponent<GroundFootprints>();

        if (footprints == null)
        {
            footprints = character.AddComponent<GroundFootprints>();
        }

        footprints.ResetTracking(character.transform.position);
        cameraYaw = scene.mainShip.transform.eulerAngles.y;
        cameraPitch = 12f;
        cameraSnap = true;
        character.transform.rotation = Quaternion.Euler(0f, cameraYaw, 0f);

        // controlLock only stops rotation: disable flight so WASD cannot thrust.
        lockedFlight = scene.mainShip.GetComponent<FlightControlSystem_Small>();

        if (lockedFlight != null)
        {
            flightWasEnabled = lockedFlight.enabled;
            flightLockBefore = lockedFlight.controlLock;
            lockedFlight.enabled = false;
            lockedFlight.controlLock = true;
            lockedFlight.thrustSpeed = 0f;
            lockedFlight.thrustInput = 0f;
        }

        Rigidbody shipBody = scene.mainShip.GetComponent<Rigidbody>();

        if (shipBody != null)
        {
            shipBody.linearVelocity = Vector3.zero;
            shipBody.angularVelocity = Vector3.zero;
        }

        // Keep the ship landed. Disabling SoftLanding would run OnDisable() and
        // clear IsLanded, so suspend it instead.
        disabledLanding = scene.mainShip.GetComponent<SoftLanding>();
        landingResumeFrames = 0;

        if (disabledLanding != null)
        {
            disabledLanding.suspended = true;
        }

        // OGInput is shared by weapons, power, targeting and countermeasures.
        // Lock it so none of those ship controls work while on foot.
        Ship playerShip = scene.mainShip.GetComponent<Ship>();
        OGInputFunctions.shipInputLocked = true;
        OGInputFunctions.ClearShipInput(playerShip != null && playerShip.ogInput != null
            ? playerShip.ogInput
            : OGInputFunctions.GetOGInput());
        SilenceShipAudio(playerShip);

        // Stop OGCamera while on foot: its FixedUpdate keeps moving the camera
        // root towards the ship, which fought with this script's LateUpdate.
        disabledOGCamera = OGCameraFunctions.GetOGCamera();

        if (disabledOGCamera != null)
        {
            ogCameraWasEnabled = disabledOGCamera.enabled;
            disabledOGCamera.enabled = false;
        }

        cameraTransform = disabledOGCamera == null || disabledOGCamera.mainCamera == null
            ? null
            : disabledOGCamera.mainCamera.transform;

        if (cameraTransform != null)
        {
            cameraLocalPosition = cameraTransform.localPosition;
            cameraLocalRotation = cameraTransform.localRotation;
        }

        active = true;
        hintShown = false;
        SyncGameStateOnFoot(true);
        Log("On foot: WASD to move, Shift to run, C inside the blue ring to board.");
    }

    // Boarding is only allowed inside the blue landing-zone ring around the
    // landed ship. SoftLanding owns that radius so the visual matches the rule.
    private bool IsInsideBoardingZone()
    {
        if (character == null)
        {
            return false;
        }

        Vector3 position = character.transform.position;
        Scene scene = GetCurrentScene();
        SoftLanding landing = disabledLanding;

        if (landing == null && scene != null && scene.mainShip != null)
        {
            landing = scene.mainShip.GetComponent<SoftLanding>();
        }

        if (landing != null)
        {
            return landing.IsInsideLandingZone(position);
        }

        // Fallback if SoftLanding is missing for some reason.
        if (scene == null || scene.mainShip == null)
        {
            return false;
        }

        Vector3 delta = position - scene.mainShip.transform.position;
        delta.y = 0f;
        return delta.sqrMagnitude <= 14f * 14f;
    }

    // Boards a flagged prop (X-34). The pilot stays visible, following the
    // right-seat anchor in world space, and the shared Animator controller
    // switches to its Driving state so third person shows the character
    // sitting and steering without inheriting the vehicle's scale.
    private void EnterVehicle(PilotableVehicle vehicle)
    {
        if (vehicle == null || character == null || active == false)
        {
            return;
        }

        currentVehicle = vehicle;
        vehicle.SetOccupied(true);

        driverSeat = vehicle.GetDriverSeat();
        character.transform.SetParent(null, false);
        character.transform.position = driverSeat.position;
        character.transform.rotation = driverSeat.rotation;

        if (body != null)
        {
            body.enabled = false;
        }

        if (footprints != null)
        {
            footprints.enabled = false;
        }

        // The prefab's single controller owns Idle/Walk/Run/Driving;
        // switching state is just a bool, so it works for any pilot rig.
        if (animator != null)
        {
            animator.SetBool("Driving", true);
            animator.SetFloat("Speed", 0f);
            animator.SetBool("IsRunning", false);
            animator.Update(0f);
        }

        cameraYaw = vehicle.transform.eulerAngles.y;
        cameraPitch = 10f;
        cameraSnap = true;

        Log("Driving " + vehicle.displayName + ": WASD to drive, Shift to boost, Space to brake, C to get off.");
    }

    private void ExitVehicle()
    {
        if (currentVehicle == null)
        {
            return;
        }

        PilotableVehicle vehicle = currentVehicle;
        currentVehicle = null;
        driverSeat = null;
        vehicle.SetOccupied(false);

        Vector3 exit = vehicle.GetDismountPosition();

        if (character != null)
        {
            character.transform.SetParent(null, false);

            if (animator != null)
            {
                animator.SetBool("Driving", false);
                animator.SetFloat("Speed", 0f);
                animator.SetBool("IsRunning", false);
                animator.Update(0f);
            }

            character.transform.position = exit;
            character.transform.rotation = vehicle.transform.rotation;

            if (body != null)
            {
                body.enabled = true;
            }

            if (footprints != null)
            {
                footprints.enabled = true;
                footprints.ResetTracking(exit);
            }

            character.SetActive(true);
            cameraYaw = character.transform.eulerAngles.y;
            cameraPitch = 12f;
            cameraSnap = true;
        }

        Log("Got off the " + vehicle.displayName + ".");
    }

    // Chase camera used while piloting a ground vehicle. OGCamera stays
    // disabled in foot mode, but we borrow its camera transform like the
    // walking camera does.
    private void FollowVehicleCamera(PilotableVehicle vehicle)
    {
        Transform cameraTransformHere = disabledOGCamera != null && disabledOGCamera.mainCamera != null
            ? disabledOGCamera.mainCamera.transform
            : null;

        if (cameraTransformHere == null)
        {
            OGCamera ogCamera = OGCameraFunctions.GetOGCamera();
            cameraTransformHere = ogCamera == null || ogCamera.mainCamera == null
                ? null
                : ogCamera.mainCamera.transform;

            if (cameraTransformHere == null)
            {
                return;
            }
        }

        // Frame the seated pilot rather than the centre of the speeder, so the
        // right-hand seat and the Driving pose stay visible in third person.
        Vector3 focus = character != null
            ? character.transform.position + Vector3.up * 1.15f
            : vehicle.transform.position + Vector3.up * 1.4f;

        // Free orbit like on foot while right-dragging; otherwise ease back
        // behind the hull so turning the vehicle never loses it from view.
        float vehicleYaw = vehicle.transform.eulerAngles.y;
        if (IsOrbitHeld() == false)
            cameraYaw = Mathf.LerpAngle(cameraYaw, vehicleYaw, Mathf.Min(1f, 3.5f * Time.deltaTime));

        Quaternion orbit = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
        Vector3 desired = focus + orbit * new Vector3(0f, vehicleCameraHeight, -vehicleCameraDistance);

        float ground = SampleGroundHeight(desired);

        if (float.IsNaN(ground) == false && desired.y < ground + 0.3f)
        {
            desired.y = ground + 0.3f;
        }

        if (cameraSnap == true)
        {
            cameraTransformHere.position = desired;
            cameraSnap = false;
        }
        else
        {
            float t = 1f - Mathf.Exp(-cameraSmooth * Time.deltaTime);
            cameraTransformHere.position = Vector3.Lerp(cameraTransformHere.position, desired, t);
        }

        cameraTransformHere.rotation = Quaternion.LookRotation(focus - cameraTransformHere.position, Vector3.up);
    }

    // M03: public for death respawn (FootVitals.RespawnAtShip).
    public void ExitFootMode()
    {
        if (active == false)
        {
            return;
        }

        if (currentVehicle != null)
        {
            ExitVehicle();
        }

        active = false;
        testSceneOverride = null;
        SyncGameStateOnFoot(false);

        for (int i = 0; i < characterClonedMaterials.Count; i++)
        {
            if (characterClonedMaterials[i] != null)
            {
                Destroy(characterClonedMaterials[i]);
            }
        }

        characterClonedMaterials.Clear();

        if (character != null)
        {
            Destroy(character);
        }

        character = null;
        animator = null;
        driverSeat = null;
        footprints = null;
        body = null;

        // Put the camera back where OGCamera left it before re-enabling it.
        if (cameraTransform != null)
        {
            cameraTransform.localPosition = cameraLocalPosition;
            cameraTransform.localRotation = cameraLocalRotation;
        }

        if (disabledOGCamera != null)
        {
            disabledOGCamera.enabled = ogCameraWasEnabled;
        }

        cameraTransform = null;
        disabledOGCamera = null;

        if (lockedFlight != null)
        {
            lockedFlight.controlLock = flightLockBefore;
            lockedFlight.enabled = flightWasEnabled;
        }

        if (disabledLanding != null)
        {
            landingResumeFrames = 2;
        }

        OGInputFunctions.shipInputLocked = false;
        RestoreShipAudio();

        lockedFlight = null;
        Log("Back in the ship.");
    }

    // The ship's engine loop keeps playing while its flight script is disabled,
    // and a wings_close one-shot can still be fading out when the player gets
    // out. Silence both while walking and restore the engine volume on return.
    private void SilenceShipAudio(Ship ship)
    {
        mutedEngine = ship != null && ship.flightControlSystem_Small != null
            ? ship.flightControlSystem_Small.engineAudioSource
            : null;

        if (mutedEngine != null)
        {
            engineVolumeBefore = mutedEngine.volume;
            mutedEngine.volume = 0f;
        }

        Audio audioManager = AudioFunctions.GetAudioManager();

        if (audioManager == null || audioManager.audioSources == null)
        {
            return;
        }

        foreach (AudioSource source in audioManager.audioSources)
        {
            if (source == null || source.isPlaying == false || source.clip == null)
            {
                continue;
            }

            if (source.clip.name == "wings_close" || source.clip.name == "wings_open")
            {
                source.Stop();
            }
        }
    }

    private void RestoreShipAudio()
    {
        if (mutedEngine != null)
        {
            mutedEngine.volume = engineVolumeBefore;
        }

        mutedEngine = null;
    }

    // True while the player holds the orbit input (right-drag / right stick).
    private bool IsOrbitHeld()
    {
        // Aiming with the weapon drawn is free like a shooter: the mouse
        // always steers the camera (cursor is hidden in galaxy mode).
        if (IsAiming() == true)
            return true;

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.rightButton.isPressed == true)
            return true;

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null && gamepad.rightStick.ReadValue().sqrMagnitude > 0.04f)
            return true;

        return false;
    }

    // Shooter mode: weapon drawn and walking (never while driving).
    private bool IsAiming()
    {
        if (active == false || currentVehicle != null)
            return false;

        try
        {
            return FootWeaponCombat.Instance != null && FootWeaponCombat.Instance.IsArmed;
        }
        catch (System.Exception)
        {
            return false;
        }
    }

    private void UpdateCameraInput()
    {
        bool aiming = IsAiming();

        // Right mouse drag orbits the camera; the right stick does the same on a pad.
        // While aiming the mouse orbits freely (no button needed), shooter-style.
        Mouse mouse = Mouse.current;
        if (mouse != null && (mouse.rightButton.isPressed == true || aiming == true))
        {
            Vector2 delta = mouse.delta.ReadValue();
            float sensitivity = mouseSensitivity * (aiming == true ? aimMouseMultiplier : 1f);
            cameraYaw += delta.x * sensitivity;
            cameraPitch -= delta.y * sensitivity;
        }

        Gamepad gamepad = Gamepad.current;

        if (gamepad != null)
        {
            Vector2 look = gamepad.rightStick.ReadValue();

            if (look.sqrMagnitude > 0.04f)
            {
                cameraYaw += look.x * 120f * Time.deltaTime;
                cameraPitch -= look.y * 90f * Time.deltaTime;
            }
        }

        if (aiming == true)
            cameraPitch = Mathf.Clamp(cameraPitch, aimMinPitch, aimMaxPitch);
        else
            cameraPitch = Mathf.Clamp(cameraPitch, minPitch, maxPitch);
    }

    private void MoveCharacter(Keyboard keyboard)
    {
        float horizontal = 0f;
        float vertical = 0f;

        if (keyboard.dKey.isPressed == true) horizontal += 1f;
        if (keyboard.aKey.isPressed == true) horizontal -= 1f;
        if (keyboard.wKey.isPressed == true) vertical += 1f;
        if (keyboard.sKey.isPressed == true) vertical -= 1f;

        Gamepad gamepad = Gamepad.current;

        if (gamepad != null)
        {
            Vector2 stick = gamepad.leftStick.ReadValue();

            if (stick.sqrMagnitude > 0.04f)
            {
                horizontal += stick.x;
                vertical += stick.y;
            }
        }

        Vector3 localMove = new Vector3(horizontal, 0f, vertical);
        float input = Mathf.Clamp01(localMove.magnitude);
        bool isMoving = input > 0.01f;

        // M03: sprint needs stamina (FootVitals gates + drains; exhausted
        // forces a walk until stamina recovers).
        bool wantRun = keyboard.leftShiftKey.isPressed == true || keyboard.rightShiftKey.isPressed == true;
        bool running = false;

        try
        {
            running = wantRun && isMoving && FootVitals.CanSprint();
            FootVitals.NotifySprinting(running && isMoving, Time.deltaTime);
        }
        catch (System.Exception)
        {
            running = wantRun;
        }

        Vector3 moveForward = character.transform.forward;

        if (isMoving)
        {
            Vector3 worldMove = Quaternion.Euler(0f, cameraYaw, 0f) * localMove.normalized;
            float speed = running == true ? runSpeed : walkSpeed;

            try { speed *= GalaxyCharacterCreator.GetFootSpeedMultiplier(running); }
            catch (System.Exception) { }

            if (body != null && body.enabled)
            {
                // Collides with props/rocks/ships; terrain stickiness is
                // still handled by StickToGround right after.
                body.Move(worldMove * speed * Time.deltaTime);
            }
            else
            {
                character.transform.position += worldMove * speed * Time.deltaTime;
            }

            float targetYaw = Mathf.Atan2(worldMove.x, worldMove.z) * Mathf.Rad2Deg;
            Quaternion targetRotation = Quaternion.Euler(0f, targetYaw, 0f);
            character.transform.rotation = Quaternion.RotateTowards(
                character.transform.rotation,
                targetRotation,
                rotationSpeed * 100f * Time.deltaTime);

            // M03 jump: Space / gamepad South, stamina-gated. While airborne
            // StickToGround is suspended and gravity applies instead.
            bool jumpPressed = (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
                || (gamepad != null && gamepad.buttonSouth.wasPressedThisFrame);

            if (jumpPressed && airborne == false)
            {
                bool jumped = true;

                try { jumped = FootVitals.TryJump(); }
                catch (System.Exception) { }

                if (jumped)
                {
                    verticalVelocity = jumpSpeed;
                    airborne = true;

                    try
                    {
                        if (animator != null && CombatAnim.HasState(animator, "Jump"))
                            animator.CrossFadeInFixedTime("Jump", 0.1f, 0);
                    }
                    catch (System.Exception) { }
                }
            }

            if (airborne)
            {
                verticalVelocity -= gravity * Time.deltaTime;
                Vector3 verticalMove = new Vector3(0f, verticalVelocity * Time.deltaTime, 0f);

                if (body != null && body.enabled)
                {
                    body.Move(verticalMove);
                }
                else
                {
                    character.transform.position += verticalMove;
                }

                float groundNow = SampleGroundHeight(character.transform.position);

                if (float.IsNaN(groundNow) == false
                    && character.transform.position.y <= groundNow + groundOffset + 0.05f
                    && verticalVelocity <= 0f)
                {
                    airborne = false;
                    verticalVelocity = 0f;
                    StickToGround();

                    try
                    {
                        if (animator != null && CombatAnim.HasState(animator, "Idle"))
                            animator.CrossFadeInFixedTime("Idle", 0.12f, 0);
                    }
                    catch (System.Exception) { }
                }
            }
            else
            {
                StickToGround();
            }

            moveForward = worldMove;
        }

        // Shooter aim: with the weapon drawn the character always faces the
        // camera (strafe movement), so the crosshair matches the body.
        if (IsAiming() == true && character != null)
        {
            Quaternion faceCam = Quaternion.Euler(0f, cameraYaw, 0f);
            character.transform.rotation = Quaternion.RotateTowards(
                character.transform.rotation,
                faceCam,
                rotationSpeed * 100f * Time.deltaTime);
        }

        if (animator != null)
        {
            animator.SetFloat("Speed", input, 0.15f, Time.deltaTime);
            animator.SetBool("IsRunning", running == true && isMoving);
        }

        if (footprints != null)
        {
            footprints.NotifyMove(character.transform.position, moveForward, isMoving, running);
        }
    }

    private void StickToGround()
    {
        float ground = SampleGroundHeight(character.transform.position);

        if (float.IsNaN(ground) == true)
        {
            return;
        }

        Vector3 pos = character.transform.position;
        pos.y = ground + groundOffset;
        character.transform.position = pos;
    }

    private void FollowCamera()
    {
        if (cameraTransform == null)
        {
            OGCamera ogCamera = OGCameraFunctions.GetOGCamera();
            cameraTransform = ogCamera == null || ogCamera.mainCamera == null ? null : ogCamera.mainCamera.transform;

            if (cameraTransform == null)
            {
                return;
            }
        }

        Vector3 focus;
        Quaternion lookRotation;
        bool aiming = IsAiming();

        if (aiming == true)
        {
            // Outlaws-style over-shoulder: the camera sits behind/above the
            // head and looks along the aim direction, NOT at the character.
            // This keeps the body down-left and the center crosshair free,
            // so the laser from the hand to the aim point stays visible.
            Quaternion aimRot = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
            Vector3 aimDir = aimRot * Vector3.forward;
            Vector3 head = character.transform.position + Vector3.up * cameraLookHeight;
            focus = head;
            Vector3 desiredAim = head
                - aimDir * aimDistance
                + (aimRot * Vector3.right) * aimShoulder
                + Vector3.up * aimHeight;

            float aimGround = SampleGroundHeight(desiredAim);

            if (float.IsNaN(aimGround) == false && desiredAim.y < aimGround + 0.3f)
            {
                desiredAim.y = aimGround + 0.3f;
            }

            if (cameraSnap == true)
            {
                cameraTransform.position = desiredAim;
                cameraSnap = false;
            }
            else
            {
                float t = 1f - Mathf.Exp(-cameraSmooth * Time.deltaTime);
                cameraTransform.position = Vector3.Lerp(cameraTransform.position, desiredAim, t);
            }

            lookRotation = Quaternion.LookRotation(aimDir, Vector3.up);
            cameraTransform.rotation = lookRotation;
            return;
        }

        focus = character.transform.position + Vector3.up * cameraLookHeight;
        Vector3 offset = Quaternion.Euler(cameraPitch, cameraYaw, 0f) * new Vector3(cameraShoulder, cameraHeight, -cameraDistance);
        Vector3 desired = focus + offset;

        // Never let the camera sink below the terrain when orbiting downwards.
        float ground = SampleGroundHeight(desired);

        if (float.IsNaN(ground) == false && desired.y < ground + 0.3f)
        {
            desired.y = ground + 0.3f;
        }

        if (cameraSnap == true)
        {
            cameraTransform.position = desired;
            cameraSnap = false;
        }
        else
        {
            float t = 1f - Mathf.Exp(-cameraSmooth * Time.deltaTime);
            cameraTransform.position = Vector3.Lerp(cameraTransform.position, desired, t);
        }

        cameraTransform.rotation = Quaternion.LookRotation(focus - cameraTransform.position, Vector3.up);
    }

    private bool IsNearGround(Vector3 worldPosition)
    {
        float ground = SampleGroundHeight(worldPosition);

        return float.IsNaN(ground) == false && worldPosition.y - ground <= 20f;
    }

    private void ShowHintIfNeeded()
    {
        if (hintShown == true || GalaxyPlanetEntry.IsOnPlanet == false || GalaxyPlanetEntry.IsLanded == false)
        {
            return;
        }

        hintShown = true;
        Log("Press C to get out of the ship.");
    }

    private static void Log(string message)
    {
        try
        {
            HudFunctions.AddToMissionLog(message);
        }
        catch (System.Exception)
        {
            // The HUD does not exist in every scene (menus, tests).
            Debug.Log("[GroundCharacterController] " + message);
        }
    }

    // Same rule as SoftLanding: only terrain tiles count as walkable ground.
    private static float SampleGroundHeight(Vector3 worldPosition)
    {
        Vector3 origin = new Vector3(worldPosition.x, worldPosition.y + 400f, worldPosition.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, origin.y + 2000f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == null || hit.transform.name.StartsWith("Tile_") == false)
            {
                continue;
            }

            if (hit.point.y > best)
            {
                best = hit.point.y;
            }
        }

        return float.IsNegativeInfinity(best) ? float.NaN : best;
    }
}
