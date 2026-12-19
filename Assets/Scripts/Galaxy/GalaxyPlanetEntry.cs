using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.InputSystem;

// Galaxy Mode atmospheric entry. X near a descent beacon (or close to a
// planet surface): fade, hide the distant sphere, spawn a TerrainStreamer
// patch (seeded from StarSystems.json) and drop the ship to low altitude.
// Climb above the ceiling and press X to leave.
// Ground collision is a V1 hard clamp via downward raycast onto the tiles.
public class GalaxyPlanetEntry : MonoBehaviour
{
    public static GalaxyPlanetEntry Instance;
    public static bool IsOnPlanet = false;
    public static bool IsTransitioning = false;
    // Set by SoftLanding while the ship is descending to / resting on the
    // ground: the MinClearance clamp must not push it back up.
    public static bool IsLanded = false;

    // Any planet can be entered now. The descent beacon marks the entry
    // point: flying inside its sphere (or close to the planet surface) and
    // pressing X drops the ship to the atmosphere.
    private const float BeaconEntryRange = 150f;

    private enum EntryState { InSpace, Entering, OnPlanet, Exiting }

    private EntryState state = EntryState.InSpace;
    private GameObject terrainGO;
    private TerrainStreamer streamer;
    // Volumetric-look cloud band (hybrid Elite + Starfield): stacked
    // translucent shells for the deck seen from above, instanced billboard
    // puffs for parallax while crossing, and a fullscreen whiteout haze
    // while inside (Starfield-style cut hiding the shell pop). Profile
    // (coverage/density/tint/altitude) comes from PlanetTypes.json per
    // planetType so each climate gets its own roof.
    private GameObject[] cloudDeckGOs;
    private Material[] cloudMats;
    private GameObject[] cloudPuffGOs;
    private Material cloudPuffMat;
    private Vector3[] cloudPuffOffsets;
    private float[] cloudPuffScales;
    // Horizon wall: vertical quads in a ring around the ship so the cloud
    // band never ends at grazing angles (horizontal shells go invisible
    // edge-on). Same noise texture, tiled horizontally.
    private GameObject[] cloudHorizonGOs;
    private Material cloudHorizonMat;
    private const int CloudHorizonCount = 8;
    private const float CloudHorizonRadius = 5200f;
    private const float CloudHorizonWidth = 4600f;
    private float cloudDrift;
    private float cloudUvTimer;
    private static readonly Dictionary<string, Texture2D> cloudTextureCache = new Dictionary<string, Texture2D>();
    private GameObject fadeCanvasGO;
    private Image fadeImage;
    private GameObject cloudWhiteoutGO;
    private Image cloudWhiteoutImage;
    private CloudProfile activeCloud;
    private GameObject hiddenPlanet;
    private Vector3 planetCenter;
    private float planetRadius;
    private string cachedLocation;
    private Vector3 returnPosition;
    private bool entryPromptShown;
    private bool exitPromptShown;

    private const float PromptRange = 120f;
    private const float EntryAltitudeMargin = 300f;
    private const float MaxTerrainHeightTatooine = 250f;
    private const float ExitCeilingAGL = 1500f;
    private const float ExitArmAGL = 800f;
    public const float MinClearance = 25f;
    // Fallback deck when PlanetTypes.json has no cloud block for the planet.
    // Real values come from CloudProfile (JSON per planetType).
    private const float DefaultCloudAltitude = 1400f;
    private const float DefaultCloudThickness = 400f;
    private const float EntryAltitudeAboveClouds = 800f;
    // Cloud volume shape (runtime layer count derives from coverage: 3-6).
    private const int CloudLayerMax = 6;
    private const float CloudLayerFadeDistance = 150f;
    private static readonly Color DefaultCloudTint = new Color(1f, 0.98f, 0.95f);
    private const float EntryFadeColorR = 0.96f;
    private const float EntryFadeColorG = 0.85f;
    private const float EntryFadeColorB = 0.66f;

    // Per-planet roof resolved from PlanetTypes.json.
    private struct CloudProfile
    {
        public float coverage;
        public float opacity;
        public Color tint;
        public float altitude;
        public float thickness;
        public int puffs;
        public float whiteout;
    }

    // Floating-origin freeze for planet flight (plan B): the scene anchor is
    // reset to zero on entry and restored on exit, so RecenterScene never
    // fires mid-flight. Suspended below 50 km in SceneFunctions instead.
    // Wide turn-around radius while roaming: terrain streams endlessly, so
    // the 15 km limit must not bite. Finite (not infinite) to avoid
    // float-precision/physics issues far from the origin.
    private const float PlanetSceneRadius = 60000f;
    private float savedSceneRadius = 15000f;
    private Vector3 savedAnchorPosition = Vector3.zero;
    private bool savedAnchorValid = false;

    void Awake()
    {
        Instance = this;
        IsOnPlanet = false;
        IsTransitioning = false;
        IsLanded = false;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        IsOnPlanet = false;
        IsTransitioning = false;
        IsLanded = false;
        DestroyTerrain();
        DestroyFadeCanvas();
    }

    void Update()
    {
        MissionManager missionManager = GameObject.FindAnyObjectByType<MissionManager>();

        if (missionManager == null || missionManager.running == false)
        {
            return;
        }

        if (missionManager.missionName == null || !missionManager.missionName.StartsWith("Galaxy Mode"))
        {
            return;
        }

        if (GalaxyModeScreen.IsWorldOverlayOpen)
        {
            return;
        }

        if (GalaxyMapController.IsMapOpen || GalaxyMapController.IsTraveling || IsTransitioning)
        {
            return;
        }

        if (WasEntryKeyPressed() == false)
        {
            if (state == EntryState.InSpace)
            {
                UpdateEntryPrompt();
            }
            else if (state == EntryState.OnPlanet)
            {
                UpdateOnPlanet();
            }

            return;
        }

        if (state == EntryState.InSpace)
        {
            TryBeginEntry();
        }
        else if (state == EntryState.OnPlanet)
        {
            TryBeginExit();
        }
    }

    private bool WasEntryKeyPressed()
    {
        Keyboard keyboard = Keyboard.current;

        if (keyboard != null && keyboard.xKey.wasPressedThisFrame == true)
        {
            return true;
        }

        if (Input.GetKeyDown(KeyCode.X) == true)
        {
            return true;
        }

        Gamepad gamepad = Gamepad.current;

        if (gamepad != null && gamepad.buttonNorth.wasPressedThisFrame == true)
        {
            return true;
        }

        return false;
    }

    private void UpdateEntryPrompt()
    {
        Scene scene = SceneFunctions.GetScene();

        if (scene == null || scene.mainShip == null || string.IsNullOrEmpty(scene.currentLocation))
        {
            return;
        }

        if (GetActivePlanet(scene, out GameObject planet, out Vector3 center, out float radius) == false)
        {
            return;
        }

        if (IsWithinEntryRange(scene, center, radius) == true)
        {
            if (entryPromptShown == false)
            {
                entryPromptShown = true;
                HudFunctions.AddToMissionLog("Press X to enter " + scene.currentLocation + " atmosphere.");
            }
        }
        else
        {
            entryPromptShown = false;
        }
    }

    private void TryBeginEntry()
    {
        Scene scene = SceneFunctions.GetScene();

        if (scene == null || scene.mainShip == null || string.IsNullOrEmpty(scene.currentLocation))
        {
            return;
        }

        if (GetActivePlanet(scene, out GameObject planet, out Vector3 center, out float radius) == false)
        {
            return;
        }

        if (IsWithinEntryRange(scene, center, radius) == false)
        {
            GameObject beacon = GetDescentBeacon(scene);

            if (beacon != null)
            {
                float remaining = Vector3.Distance(scene.mainShip.transform.position, beacon.transform.position) - BeaconEntryRange;
                HudFunctions.AddToMissionLog("Too far - fly into the descent beacon (" + Mathf.Max(0f, remaining).ToString("0") + " m).");
            }
            else
            {
                HudFunctions.AddToMissionLog("Too far from " + scene.currentLocation + " - fly closer to enter.");
            }

            return;
        }

        hiddenPlanet = planet;
        planetCenter = center;
        planetRadius = radius;
        cachedLocation = scene.currentLocation;
        returnPosition = center + (scene.mainShip.transform.position - center).normalized * (radius + PromptRange);
        StartCoroutine(EnterAtmosphereRoutine(scene));
    }

    // The beacon marks the descent point: entering its sphere is enough to
    // press X, even if the planet bounds put the surface farther away.
    // Close surface approach still works for planets without a beacon.
    private static bool IsWithinEntryRange(Scene scene, Vector3 center, float radius)
    {
        GameObject beacon = GetDescentBeacon(scene);

        if (beacon != null)
        {
            float beaconDistance = Vector3.Distance(scene.mainShip.transform.position, beacon.transform.position);

            if (beaconDistance <= BeaconEntryRange)
            {
                return true;
            }
        }

        float surfaceDistance = Vector3.Distance(scene.mainShip.transform.position, center) - radius;
        return surfaceDistance <= PromptRange;
    }

    // Finds the neutral navbuoy spawned by GalaxyModeFunctions.SpawnDescentBeacon.
    public static GameObject GetDescentBeacon(Scene scene)
    {
        if (scene == null || scene.largeShips == null)
        {
            return null;
        }

        foreach (Ship largeShip in scene.largeShips)
        {
            if (largeShip == null || largeShip.gameObject == null)
            {
                continue;
            }

            if (largeShip.gameObject.activeInHierarchy == false)
            {
                continue;
            }

            if (largeShip.type == "navbuoy" || largeShip.shipClass == "buoy")
            {
                return largeShip.gameObject;
            }
        }

        return null;
    }

    // Test hook: entra directo sin comprobar distancia (para la herramienta de prueba).
    public void ForceEnterForTest()
    {
        if (state != EntryState.InSpace || IsTransitioning)
        {
            return;
        }

        Scene scene = SceneFunctions.GetScene();

        if (scene == null || scene.mainShip == null || string.IsNullOrEmpty(scene.currentLocation))
        {
            return;
        }

        if (GetActivePlanet(scene, out GameObject planet, out Vector3 center, out float radius) == false)
        {
            return;
        }

        hiddenPlanet = planet;
        planetCenter = center;
        planetRadius = radius;
        cachedLocation = scene.currentLocation;
        returnPosition = scene.mainShip.transform.position;
        StartCoroutine(EnterAtmosphereRoutine(scene));
    }

    private IEnumerator EnterAtmosphereRoutine(Scene scene)
    {
        state = EntryState.Entering;
        IsTransitioning = true;
        IsLanded = false;
        entryPromptShown = false;
        exitPromptShown = false;

        GameObject mainShip = scene.mainShip;
        Ship ship = mainShip.GetComponent<Ship>();
        FlightControlSystem_Small flight = mainShip.GetComponent<FlightControlSystem_Small>();

        bool previousControlLock = flight != null && flight.controlLock;
        bool previousInvincible = ship != null && ship.damageSystem != null && ship.damageSystem.invincible;

        if (flight != null)
        {
            flight.controlLock = true;
        }

        if (ship != null && ship.damageSystem != null)
        {
            ship.damageSystem.invincible = true;
        }

        yield return FadeTo(new Color(EntryFadeColorR, EntryFadeColorG, EntryFadeColorB, 1f), 0.8f);

        if (hiddenPlanet != null)
        {
            hiddenPlanet.SetActive(false);
        }

        // Freeze the floating origin for planet flight: reset the scene anchor
        // once (ship/terrain/clouds are rebuilt around the origin below), so
        // RecenterScene can't snap the ship mid-flight. Restored on exit.
        savedAnchorPosition = scene.transform.position;
        savedAnchorValid = true;
        scene.transform.position = Vector3.zero;

        // Wide turn-around limit for planet roaming (restored on exit).
        savedSceneRadius = scene.sceneRadius;
        SceneFunctions.SetSceneRadius(PlanetSceneRadius);

        // Low-orbit sky matching the planet climate, with the old desert
        // look as fallback. The binary suns stay where they are (their
        // flares still glow through the haze from the ground).
        TrySetSkybox(GetSkyboxNamesForPlanet(cachedLocation));
        activeCloud = GetCloudProfile(cachedLocation);
        SceneFunctions.SetFogDistanceAndColor(800f, 7000f, ColorToHex(activeCloud.tint));

        SpawnTerrain(scene);
        SpawnCloudDeck(mainShip.transform.position, activeCloud);
        ApplyPlanetWeatherAndTime(scene);
        ApplyPlanetOcean(scene);
        PlanetClockHud.Ensure();

        // Let TerrainStreamer build tiles and physics cook their colliders
        // before sampling the ground below the spawn point.
        yield return null;
        yield return new WaitForFixedUpdate();

        // Planet frame: deterministic gate spawn so POIs are persistent.
        Vector2 gate = PlanetNavigation.GetEntryGate(cachedLocation);
        float entryAltitude = scene.transform.position.y + activeCloud.altitude + EntryAltitudeAboveClouds;
        float groundAtSpawn = SampleGroundHeight(new Vector3(gate.x, entryAltitude + 1000f, gate.y));

        // Ocean worlds: look for dry land near the gate so entry, POIs and
        // landing start on solid ground instead of open water.
        if (PlanetOceanController.HasWater
            && (float.IsNaN(groundAtSpawn) || groundAtSpawn < PlanetOceanController.CurrentLevel + 5f))
        {
            Vector2 dryGate;
            float dryGround;
            if (TryFindDryLand(scene, gate, entryAltitude, out dryGate, out dryGround))
            {
                gate = dryGate;
                groundAtSpawn = dryGround;
            }
            else
            {
                HudFunctions.AddToMissionLog("Warning: no dry land near entry gate.");
            }
        }

        float safeAltitude = float.IsNaN(groundAtSpawn)
            ? entryAltitude
            : Mathf.Max(entryAltitude, groundAtSpawn + EntryAltitudeMargin);
        mainShip.transform.position = new Vector3(gate.x, safeAltitude, gate.y);

        PlanetNavigation.BeginForPlanet(scene, cachedLocation);

        yield return FadeTo(new Color(EntryFadeColorR, EntryFadeColorG, EntryFadeColorB, 0f), 0.8f);

        if (flight != null)
        {
            flight.controlLock = previousControlLock;
        }

        if (ship != null && ship.damageSystem != null)
        {
            ship.damageSystem.invincible = previousInvincible;
        }

        state = EntryState.OnPlanet;
        IsOnPlanet = true;
        IsTransitioning = false;
        HudFunctions.AddToMissionLog("Entered " + cachedLocation + " atmosphere - climb above " + ExitCeilingAGL + " and press X to leave.");
    }

    private void SpawnTerrain(Scene scene)
    {
        DestroyTerrain();

        int seed = GetSeedForSystem(scene.currentLocation);
        terrainGO = new GameObject("PlanetTerrain");
        // Child of the scene anchor: recenters move terrain rigidly with the
        // ship instead of leaving it behind.
        terrainGO.transform.SetParent(scene.transform, false);
        terrainGO.transform.localPosition = Vector3.zero;
        terrainGO.transform.rotation = Quaternion.identity;
        streamer = terrainGO.AddComponent<TerrainStreamer>();
        streamer.seed = seed;
        streamer.planetName = scene.currentLocation;
        streamer.ship = scene.mainShip.transform;
        streamer.tileParent = terrainGO.transform;
        // Ground textures from JSON: per-planet override wins, then the
        // planetType climate default, then the legacy "sandy" fallback so
        // Tatooine looks identical until new textures are added.
        streamer.terrainTextureType = GetTerrainTextureKeywords(scene.currentLocation);
        streamer.tileRadiusInKilometres = 3;
        // Distant ring to the horizon: fogged out, hides the terrain edge.
        streamer.outerTileRadiusInKilometres = 8;
        streamer.maxTerrainHeight = MaxTerrainHeightTatooine;
        // Per-planet relief profile ("relief" block). Missing block keeps the
        // historical Tatooine constants, exactly like before.
        StarSystem reliefSystem = GetStarSystem(scene.currentLocation);
        ReliefSettings relief = reliefSystem != null ? reliefSystem.relief : null;
        streamer.plainsAmp = relief != null && relief.plainsAmp > 0f ? relief.plainsAmp : 25f;
        streamer.desertAmp = relief != null && relief.desertAmp > 0f ? relief.desertAmp : 90f;
        streamer.hillsAmp = relief != null && relief.hillsAmp > 0f ? relief.hillsAmp : 120f;
        streamer.mountAmp = relief != null && relief.mountAmp > 0f ? relief.mountAmp : 220f;
        streamer.plainsShare = relief != null && relief.plainsShare > 0f ? relief.plainsShare : 0.25f;
        streamer.desertShare = relief != null && relief.desertShare > 0f ? relief.desertShare : 0.25f;
        streamer.hillsShare = relief != null && relief.hillsShare > 0f ? relief.hillsShare : 0.25f;
        streamer.baseHeight = relief != null ? relief.baseHeight : 0f;
        // Per-planet ocean ("water" block). Missing/disabled = dry planet.
        WaterSettings water = reliefSystem != null ? reliefSystem.water : null;
        bool hasWater = water != null && water.enabled;
        streamer.waterEnabled = hasWater;
        streamer.waterLevel = hasWater ? water.level : float.NegativeInfinity;
        streamer.waterColor = hasWater && !string.IsNullOrEmpty(water.color) ? water.color : "#2E6F8E";
        streamer.waterOpacity = hasWater && water.opacity > 0f ? water.opacity : 0.78f;

        // Cliffs / mesas / canyons are configured per planet in
        // StarSystems.json ("cliffs" block). Planets without that block keep
        // exactly the original terrain.
        StarSystem system = GetStarSystem(scene.currentLocation);
        CliffSettings cliffs = system != null ? system.cliffs : null;

        if (cliffs != null && cliffs.enabled)
        {
            // Mesh resolution: close tiles keep the risers steep, and the
            // distant ring needs enough vertices or mesas smooth out into
            // ramps as soon as the ship leaves the landing area.
            streamer.verticesPerSide = cliffs.verticesPerSide > 0
                ? cliffs.verticesPerSide : 48;
            streamer.outerVerticesPerSide = cliffs.outerVerticesPerSide > 0
                ? cliffs.outerVerticesPerSide : 32;
            streamer.tileRadiusInKilometres = cliffs.highDetailRadiusKm > 0f
                ? cliffs.highDetailRadiusKm : 5f;
            streamer.cliffsEnabled = true;
            streamer.cliffMesaHeight = cliffs.mesaHeight > 0f ? cliffs.mesaHeight : 60f;
            streamer.cliffMesaRoughness = cliffs.mesaRoughness > 0f ? cliffs.mesaRoughness : 25f;
            streamer.cliffEdgeWidth = cliffs.edgeWidth > 0f ? cliffs.edgeWidth : 0.02f;
            streamer.cliffCanyonDepth = cliffs.canyonDepth > 0f ? cliffs.canyonDepth : 55f;
            streamer.cliffCanyonWidth = cliffs.canyonWidth > 0f ? cliffs.canyonWidth : 0.06f;
            streamer.cliffStrength = cliffs.strength > 0f ? cliffs.strength : 1f;
            streamer.cliffCoverage = cliffs.coverage > 0f ? cliffs.coverage : 1f;
            streamer.cliffRegionFrequency = cliffs.regionFrequency > 0f
                ? cliffs.regionFrequency : 0.00012f;
            streamer.cliffRegionFeather = cliffs.regionFeather > 0f
                ? cliffs.regionFeather : 0.06f;
            streamer.cliffMaskThreshold = cliffs.maskThreshold > 0f ? cliffs.maskThreshold : 0.45f;
            streamer.cliffMaskFrequency = cliffs.maskFrequency > 0f ? cliffs.maskFrequency : 0.00045f;
            streamer.cliffSlopeStart = cliffs.slopeStart > 0f ? cliffs.slopeStart : 0.72f;
            streamer.cliffSlopeSoftness = cliffs.slopeSoftness > 0f ? cliffs.slopeSoftness : 0.15f;
            streamer.cliffTextureType = string.IsNullOrEmpty(cliffs.textureType)
                ? "cliff" : cliffs.textureType;
        }

        // Optional close-up detail set (<name>_d/_n/_h/_ao) from JSON.
        streamer.detailTextureType = system != null
            ? system.detailTexture : null;
        if (system != null)
        {
            if (system.detailTiling > 0f) streamer.detailTiling = system.detailTiling;
            if (system.detailStrength > 0f) streamer.detailStrength = system.detailStrength;
            if (system.detailNormalStrength > 0f) streamer.detailNormalStrength = system.detailNormalStrength;
            if (system.detailHeightScale > 0f) streamer.detailHeightScale = system.detailHeightScale;
            if (system.detailAOStrength > 0f) streamer.detailAOStrength = system.detailAOStrength;
            if (system.detailFadeDistance > 0f) streamer.detailFadeDistance = system.detailFadeDistance;
        }

        // Per-planet overlays (cliff-foot sand, paths, city patches...).
        // Missing block leaves the terrain exactly as before.
        streamer.overlayConfig = system != null ? system.overlays : null;

        // Per-planet footstep surfaces (texture keyword -> audioclip).
        // Missing block means no footstep audio on this planet.
        streamer.footstepConfig = system != null ? system.footsteps : null;

        // Per-planet landing dust tuning (tint, amount, audio). The dust
        // colour family still comes from each tile's ground texture.
        streamer.landingDust = system != null ? system.landingDust : null;

        // Per-planet vegetation (trees, bushes, dry shrubs...). Missing block
        // means the planet has no instanced vegetation at all.
        streamer.vegetationConfig = system != null ? system.vegetation : null;
        streamer.grassConfig = system != null ? system.grass : null;
    }

    private void UpdateOnPlanet()
    {
        Scene scene = SceneFunctions.GetScene();

        if (scene == null || scene.mainShip == null)
        {
            return;
        }

        UpdateCloudDeck(scene.mainShip.transform.position);

        float groundHeight = SampleGroundHeight(scene.mainShip.transform.position);
        // Ocean worlds: the floor is the higher of seabed and sea level, so
        // the ship never dips underwater following the seabed down.
        float floorHeight = groundHeight;
        if (PlanetOceanController.HasWater
            && (float.IsNaN(floorHeight) == false && PlanetOceanController.CurrentLevel > floorHeight))
        {
            floorHeight = PlanetOceanController.CurrentLevel;
        }
        // No tile below (flying high): treat as infinite clearance so the
        // MinClearance clamp below can't push the ship upward.
        float agl = float.IsNaN(floorHeight) ? float.PositiveInfinity : scene.mainShip.transform.position.y - floorHeight;

        if (float.IsNaN(floorHeight) == false && agl < MinClearance && IsLanded == false)
        {
            Vector3 shipPos = scene.mainShip.transform.position;
            shipPos.y = floorHeight + MinClearance;
            scene.mainShip.transform.position = shipPos;
            agl = MinClearance;
        }

        if (agl >= ExitCeilingAGL && exitPromptShown == false)
        {
            exitPromptShown = true;
            HudFunctions.AddToMissionLog("Press X to leave " + cachedLocation + " atmosphere.");
        }
        else if (agl < ExitArmAGL)
        {
            exitPromptShown = false;
        }
    }

    private void TryBeginExit()
    {
        Scene scene = SceneFunctions.GetScene();

        if (scene == null || scene.mainShip == null)
        {
            return;
        }

        float groundHeight = SampleGroundHeight(scene.mainShip.transform.position);
        float floorHeight = groundHeight;
        if (PlanetOceanController.HasWater
            && (float.IsNaN(floorHeight) == false && PlanetOceanController.CurrentLevel > floorHeight))
        {
            floorHeight = PlanetOceanController.CurrentLevel;
        }
        float agl = float.IsNaN(floorHeight) ? float.PositiveInfinity : scene.mainShip.transform.position.y - floorHeight;

        if (agl < ExitCeilingAGL)
        {
            HudFunctions.AddToMissionLog("Too low - climb above " + ExitCeilingAGL + " to leave.");
            return;
        }

        StartCoroutine(ExitAtmosphereRoutine(scene, false));
    }

    // Called by the hyperspace jump so no terrain tiles are left behind.
    // The ship is NOT repositioned: the jump routine places it afterwards.
    public IEnumerator ExitForHyperspace()
    {
        if (state != EntryState.OnPlanet)
        {
            yield break;
        }

        Scene scene = SceneFunctions.GetScene();

        if (scene == null)
        {
            ForceCleanupToSpace();
            yield break;
        }

        yield return ExitAtmosphereRoutine(scene, true);
    }

    private IEnumerator ExitAtmosphereRoutine(Scene scene, bool keepPosition)
    {
        state = EntryState.Exiting;
        IsTransitioning = true;
        IsLanded = false;

        GameObject mainShip = scene.mainShip;
        Ship ship = mainShip != null ? mainShip.GetComponent<Ship>() : null;
        FlightControlSystem_Small flight = mainShip != null ? mainShip.GetComponent<FlightControlSystem_Small>() : null;

        bool previousControlLock = flight != null && flight.controlLock;
        bool previousInvincible = ship != null && ship.damageSystem != null && ship.damageSystem.invincible;

        if (flight != null)
        {
            flight.controlLock = true;
        }

        if (ship != null && ship.damageSystem != null)
        {
            ship.damageSystem.invincible = true;
        }

        yield return FadeTo(new Color(0f, 0f, 0f, 1f), 0.8f);

        DestroyTerrain();

        if (savedAnchorValid)
        {
            scene.transform.position = savedAnchorPosition;
            savedAnchorValid = false;
        }

        SceneFunctions.SetSceneRadius(savedSceneRadius);

        if (hiddenPlanet != null)
        {
            hiddenPlanet.SetActive(true);
            hiddenPlanet = null;
        }

        // Back to space visuals (also on hyperspace exits: the jump expects
        // the starfield skybox and deep fog).
        SceneFunctions.SetSkybox("space", true);
        SceneFunctions.SetFogDistanceAndColor(30000f, 40000f, "#000000");
        SceneFunctions.SetLighting("#E2EAF4", false, 1, 1, 0, 0, 0, 60, 0, 0);

        if (keepPosition == false && mainShip != null)
        {
            mainShip.transform.position = returnPosition;
        }

        yield return FadeTo(new Color(0f, 0f, 0f, 0f), 0.8f);

        if (flight != null)
        {
            flight.controlLock = previousControlLock;
        }

        if (ship != null && ship.damageSystem != null)
        {
            ship.damageSystem.invincible = previousInvincible;
        }

        state = EntryState.InSpace;
        IsOnPlanet = false;
        IsTransitioning = false;
        exitPromptShown = false;

        if (keepPosition == false)
        {
            HudFunctions.AddToMissionLog("Left " + cachedLocation + " atmosphere.");
        }
    }

    private void ForceCleanupToSpace()
    {
        DestroyTerrain();

        Scene scene = SceneFunctions.GetScene();

        if (scene != null && savedAnchorValid)
        {
            scene.transform.position = savedAnchorPosition;
            savedAnchorValid = false;
        }

        if (scene != null)
        {
            SceneFunctions.SetSceneRadius(savedSceneRadius);
        }

        if (hiddenPlanet != null)
        {
            hiddenPlanet.SetActive(true);
            hiddenPlanet = null;
        }

        // Back to space visuals (also on hyperspace exits: the jump expects
        // the starfield skybox and deep fog).
        SceneFunctions.SetSkybox("space", true);
        SceneFunctions.SetFogDistanceAndColor(30000f, 40000f, "#000000");
        SceneFunctions.SetLighting("#E2EAF4", false, 1, 1, 0, 0, 0, 60, 0, 0);

        state = EntryState.InSpace;
        IsOnPlanet = false;
        IsTransitioning = false;
        IsLanded = false;
    }

    private void DestroyTerrain()
    {
        PlanetNavigation.EndAll();

        if (PlanetWeatherController.Instance != null)
        {
            GameObject.Destroy(PlanetWeatherController.Instance.gameObject);
        }
        if (PlanetDayNightController.Instance != null)
        {
            GameObject.Destroy(PlanetDayNightController.Instance.gameObject);
        }

        PlanetClockHud clock = GameObject.FindAnyObjectByType<PlanetClockHud>();
        if (clock != null)
        {
            GameObject.Destroy(clock.gameObject);
        }

        if (PlanetOceanController.Instance != null)
        {
            GameObject.Destroy(PlanetOceanController.Instance.gameObject);
        }

        if (streamer != null)
        {
            streamer.enabled = false;
            streamer = null;
        }

        if (terrainGO != null)
        {
            GameObject.Destroy(terrainGO);
            terrainGO = null;
        }

        DestroyCloudDeck();
    }

    // Hybrid Elite + Starfield deck. Deck shells (seen from above) + billboard
    // puffs (parallax while crossing) + whiteout haze (hides shell pop).
    // Layer count and alpha derive from the per-planet coverage so a desert
    // roof reads broken and a tropical roof reads overcast.
    private void SpawnCloudDeck(Vector3 shipPosition, CloudProfile profile)
    {
        DestroyCloudDeck();

        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");

        if (unlit == null)
        {
            unlit = Shader.Find("Unlit/Color");
        }

        int layerCount = Mathf.Clamp(3 + Mathf.RoundToInt(profile.coverage * 3f), 3, CloudLayerMax);
        float halfThickness = profile.thickness * 0.5f;
        Texture2D tex = GetCloudTexture(profile.coverage);

        cloudDeckGOs = new GameObject[layerCount];
        cloudMats = new Material[layerCount];

        for (int i = 0; i < layerCount; i++)
        {
            float layerT = layerCount == 1 ? 0.5f : (float)i / (layerCount - 1);
            float layerY = profile.altitude - halfThickness + layerT * halfThickness * 2f;
            float tiling = 10f - layerT * 5f;

            Material mat = new Material(unlit);
            mat.mainTexture = tex;
            mat.SetTexture("_BaseMap", tex);
            mat.SetTexture("_MainTex", tex);
            mat.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
            mat.SetTextureScale("_MainTex", new Vector2(tiling, tiling));
            // Decorrelate the noise pattern between shells.
            Vector2 seedOffset = new Vector2(i * 0.37f, i * 0.61f);
            mat.SetTextureOffset("_BaseMap", seedOffset);
            mat.SetTextureOffset("_MainTex", seedOffset);
            Color tint = profile.tint;
            tint.a = profile.opacity;
            mat.color = tint;
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.SetFloat("_Cull", 0f);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            cloudMats[i] = mat;

            GameObject deck = GameObject.CreatePrimitive(PrimitiveType.Plane);
            deck.name = "PlanetCloudShell_L" + i;
            Scene cloudScene = SceneFunctions.GetScene();
            if (cloudScene != null)
            {
                deck.transform.SetParent(cloudScene.transform, true);
            }
            float shellAnchorY = cloudScene != null ? cloudScene.transform.position.y : 0f;
            deck.transform.position = new Vector3(shipPosition.x, shellAnchorY + layerY, shipPosition.z);
            deck.transform.localScale = Vector3.one * 2600f;
            Collider deckCollider = deck.GetComponent<Collider>();

            if (deckCollider != null)
            {
                GameObject.Destroy(deckCollider);
            }

            Renderer deckRenderer = deck.GetComponent<Renderer>();
            deckRenderer.sharedMaterial = mat;
            cloudDeckGOs[i] = deck;
        }

        // Puffs: camera-facing quads scattered through the band for parallax.
        // One shared material = N cheap draw calls, no per-puff allocation.
        // Puff texture has baked radial falloff so quad borders never show.
        Texture2D puffTex = GetCloudPuffTexture(profile.coverage);
        cloudPuffMat = new Material(unlit);
        cloudPuffMat.mainTexture = puffTex;
        cloudPuffMat.SetTexture("_BaseMap", puffTex);
        cloudPuffMat.SetTexture("_MainTex", puffTex);
        Color puffTint = profile.tint;
        puffTint.a = Mathf.Clamp01(profile.opacity * 0.85f);
        cloudPuffMat.color = puffTint;
        cloudPuffMat.SetFloat("_Surface", 1f);
        cloudPuffMat.SetFloat("_Blend", 0f);
        cloudPuffMat.SetOverrideTag("RenderType", "Transparent");
        cloudPuffMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        cloudPuffMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        cloudPuffMat.SetInt("_ZWrite", 0);
        cloudPuffMat.SetFloat("_Cull", 0f);
        cloudPuffMat.DisableKeyword("_ALPHATEST_ON");
        cloudPuffMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        cloudPuffMat.renderQueue = (int)RenderQueue.Transparent;

        int puffCount = Mathf.Clamp(profile.puffs, 0, 80);
        cloudPuffGOs = new GameObject[puffCount];
        cloudPuffOffsets = new Vector3[puffCount];
        cloudPuffScales = new float[puffCount];
        System.Random rng = new System.Random(GetSeedForSystem(cachedLocation) ^ unchecked((int)0x9E3779B9));
        for (int i = 0; i < puffCount; i++)
        {
            float ang = (float)(rng.NextDouble() * Mathf.PI * 2f);
            float rad = 150f + (float)rng.NextDouble() * 1200f;
            float yOff = ((float)rng.NextDouble() * 2f - 1f) * halfThickness;
            cloudPuffOffsets[i] = new Vector3(Mathf.Cos(ang) * rad, yOff, Mathf.Sin(ang) * rad);
            cloudPuffScales[i] = (150f + (float)rng.NextDouble() * 200f) * (0.7f + profile.coverage * 0.6f);

            GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Quad);
            puff.name = "PlanetCloudPuff_" + i;
            Scene puffScene = SceneFunctions.GetScene();
            if (puffScene != null)
            {
                puff.transform.SetParent(puffScene.transform, true);
            }
            Collider puffCollider = puff.GetComponent<Collider>();
            if (puffCollider != null)
            {
                GameObject.Destroy(puffCollider);
            }
            Renderer puffRenderer = puff.GetComponent<Renderer>();
            puffRenderer.sharedMaterial = cloudPuffMat;
            // Per-puff UV variation without extra materials: offset via texture
            // is shared, so vary rotation/scale instead to break repetition.
            puff.transform.localRotation = Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
            cloudPuffGOs[i] = puff;
        }

        // Horizon wall: ring of vertical quads facing the ship. Horizontal
        // shells go edge-on (invisible) at the horizon, so without this the
        // band visibly ends mid-sky. One shared material, 8 draw calls.
        cloudHorizonMat = new Material(unlit);
        cloudHorizonMat.mainTexture = tex;
        cloudHorizonMat.SetTexture("_BaseMap", tex);
        cloudHorizonMat.SetTexture("_MainTex", tex);
        cloudHorizonMat.SetTextureScale("_BaseMap", new Vector2(4f, 1f));
        cloudHorizonMat.SetTextureScale("_MainTex", new Vector2(4f, 1f));
        Color horizonTint = profile.tint;
        horizonTint.a = Mathf.Clamp01(profile.opacity * 0.75f);
        cloudHorizonMat.color = horizonTint;
        cloudHorizonMat.SetFloat("_Surface", 1f);
        cloudHorizonMat.SetFloat("_Blend", 0f);
        cloudHorizonMat.SetOverrideTag("RenderType", "Transparent");
        cloudHorizonMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        cloudHorizonMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        cloudHorizonMat.SetInt("_ZWrite", 0);
        cloudHorizonMat.SetFloat("_Cull", 0f);
        cloudHorizonMat.DisableKeyword("_ALPHATEST_ON");
        cloudHorizonMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        cloudHorizonMat.renderQueue = (int)RenderQueue.Transparent;

        cloudHorizonGOs = new GameObject[CloudHorizonCount];
        for (int i = 0; i < CloudHorizonCount; i++)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
            wall.name = "PlanetCloudHorizon_" + i;
            Scene wallScene = SceneFunctions.GetScene();
            if (wallScene != null)
            {
                wall.transform.SetParent(wallScene.transform, true);
            }
            Collider wallCollider = wall.GetComponent<Collider>();
            if (wallCollider != null)
            {
                GameObject.Destroy(wallCollider);
            }
            Renderer wallRenderer = wall.GetComponent<Renderer>();
            wallRenderer.sharedMaterial = cloudHorizonMat;
            // Alternate walls are flipped 180° so the ring doesn't read as
            // one repeated tile (cheap decorrelation, no extra materials).
            wall.transform.localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0) ? 0f : 180f);
            cloudHorizonGOs[i] = wall;
        }

        EnsureCloudWhiteout(profile.tint);
        cloudDrift = 0f;
        cloudUvTimer = 0f;
    }

    private void UpdateCloudDeck(Vector3 shipPosition)
    {
        if (cloudDeckGOs == null || cloudMats == null)
        {
            return;
        }

        CloudProfile profile = activeCloud;
        float halfThickness = profile.thickness * 0.5f;

        cloudDrift += Time.deltaTime * 2.5f;
        // Scroll UVs at ~15 Hz: same look, fewer material updates.
        cloudUvTimer += Time.deltaTime;
        bool pushUv = cloudUvTimer >= 0.066f;
        if (pushUv)
        {
            cloudUvTimer = 0f;
        }

        float deckAnchorY = 0f;
        float camY = shipPosition.y;
        Vector3 camPos = shipPosition;
        Scene deckSceneInit = SceneFunctions.GetScene();
        if (deckSceneInit != null)
        {
            deckAnchorY = deckSceneInit.transform.position.y;

            if (deckSceneInit.ogCamera != null && deckSceneInit.ogCamera.mainCamera != null)
            {
                camY = deckSceneInit.ogCamera.mainCamera.transform.position.y;
                camPos = deckSceneInit.ogCamera.mainCamera.transform.position;
            }
        }

        // LOD: far above/below the band the deck is a distant lid; hide puffs
        // entirely and (below) let fog carry the look to save overdraw.
        float distToBand = Mathf.Abs(camY - (deckAnchorY + profile.altitude));
        float bandRange = halfThickness + 1200f;
        float deckGlobalFade = 1f - Mathf.Clamp01((distToBand - bandRange) / 800f);
        bool puffsVisible = distToBand < halfThickness + 900f;

        for (int i = 0; i < cloudDeckGOs.Length; i++)
        {
            if (cloudDeckGOs[i] == null || cloudMats[i] == null)
            {
                continue;
            }

            int layerCount = cloudDeckGOs.Length;
            float layerT = layerCount == 1 ? 0.5f : (float)i / (layerCount - 1);
            float layerY = profile.altitude - halfThickness + layerT * halfThickness * 2f;
            float layerDrift = cloudDrift * (1f + layerT * 0.6f);
            Scene deckScene = SceneFunctions.GetScene();
            if (deckScene != null)
            {
                deckAnchorY = deckScene.transform.position.y;
            }
            cloudDeckGOs[i].transform.position = new Vector3(
                shipPosition.x + layerDrift,
                deckAnchorY + layerY,
                shipPosition.z + layerDrift * 0.6f);
            if (pushUv)
            {
                Vector2 uvOffset = new Vector2(
                    i * 0.37f + layerDrift * 0.0004f,
                    i * 0.61f + layerDrift * 0.00025f);
                cloudMats[i].SetTextureOffset("_BaseMap", uvOffset);
                cloudMats[i].SetTextureOffset("_MainTex", uvOffset);
            }

            // Fade shells out as the camera approaches them: the pop happens
            // at the camera plane, not at the ship, so fade by camera height.
            float distToCam = Mathf.Abs(camY - (deckAnchorY + layerY));
            float fade = Mathf.Clamp01(distToCam / CloudLayerFadeDistance);
            Color tint = cloudMats[i].color;
            tint.a = profile.opacity * fade * deckGlobalFade;
            cloudMats[i].color = tint;
        }

        if (cloudPuffGOs != null)
        {
            for (int i = 0; i < cloudPuffGOs.Length; i++)
            {
                GameObject puff = cloudPuffGOs[i];
                if (puff == null)
                {
                    continue;
                }
                if (puffsVisible == false)
                {
                    puff.SetActive(false);
                    continue;
                }
                puff.SetActive(true);
                Vector3 basePos = new Vector3(
                    shipPosition.x + cloudPuffOffsets[i].x + cloudDrift * 0.8f,
                    deckAnchorY + profile.altitude + cloudPuffOffsets[i].y,
                    shipPosition.z + cloudPuffOffsets[i].z + cloudDrift * 0.5f);
                puff.transform.position = basePos;
                puff.transform.localScale = Vector3.one * cloudPuffScales[i];
                // Billboard: face the camera, keep the baked roll variation.
                Vector3 toCam = camPos - basePos;
                if (toCam.sqrMagnitude > 0.01f)
                {
                    puff.transform.rotation = Quaternion.LookRotation(toCam.normalized);
                }
            }
        }

        if (cloudHorizonGOs != null)
        {
            // Ring follows the ship in XZ; each wall faces the ship so the
            // band reads continuous around the full 360° horizon.
            bool horizonVisible = distToBand < halfThickness + 2500f;
            for (int i = 0; i < cloudHorizonGOs.Length; i++)
            {
                GameObject wall = cloudHorizonGOs[i];
                if (wall == null)
                {
                    continue;
                }
                if (horizonVisible == false)
                {
                    wall.SetActive(false);
                    continue;
                }
                wall.SetActive(true);
                float ang = (float)i / cloudHorizonGOs.Length * Mathf.PI * 2f;
                Vector3 wallPos = new Vector3(
                    shipPosition.x + Mathf.Cos(ang) * CloudHorizonRadius,
                    deckAnchorY + profile.altitude,
                    shipPosition.z + Mathf.Sin(ang) * CloudHorizonRadius);
                wall.transform.position = wallPos;
                wall.transform.localScale = new Vector3(CloudHorizonWidth, halfThickness * 2f + 500f, 1f);
                Vector3 toShip = new Vector3(shipPosition.x - wallPos.x, 0f, shipPosition.z - wallPos.z);
                if (toShip.sqrMagnitude > 0.01f)
                {
                    Quaternion face = Quaternion.LookRotation(toShip.normalized);
                    // Keep the baked 180° flip on odd walls, then face ship.
                    wall.transform.rotation = face * Quaternion.Euler(0f, 0f, (i % 2 == 0) ? 0f : 180f);
                }
            }
            if (cloudHorizonMat != null)
            {
                if (pushUv)
                {
                    Vector2 huv = cloudHorizonMat.GetTextureOffset("_BaseMap");
                    huv.x += Time.deltaTime * 0.0015f;
                    cloudHorizonMat.SetTextureOffset("_BaseMap", huv);
                    cloudHorizonMat.SetTextureOffset("_MainTex", huv);
                }
                Color htint = cloudHorizonMat.color;
                htint.a = Mathf.Clamp01(profile.opacity * 0.75f) * deckGlobalFade;
                cloudHorizonMat.color = htint;
            }
        }

        // Dense haze while the camera is inside the volume: sells being
        // wrapped in cloud. Driven by camera height, not ship height.
        // Starfield-style whiteout overlay hides the shell pop at crossing.
        float inside = Mathf.Clamp01(1f - distToBand / (halfThickness + 200f));
        float fogNear = Mathf.Lerp(800f, 60f, inside);
        float fogFar = Mathf.Lerp(7000f, 1800f, inside);
        SceneFunctions.SetFogDistanceAndColor(fogNear, fogFar, ColorToHex(profile.tint));
        if (cloudWhiteoutImage != null)
        {
            Color wc = cloudWhiteoutImage.color;
            wc.a = inside * profile.whiteout * 0.85f;
            cloudWhiteoutImage.color = wc;
            if (cloudWhiteoutGO != null && cloudWhiteoutGO.activeSelf == false && wc.a > 0.001f)
            {
                cloudWhiteoutGO.SetActive(true);
            }
        }
    }

    private void DestroyCloudDeck()
    {
        if (cloudDeckGOs != null)
        {
            foreach (GameObject deck in cloudDeckGOs)
            {
                if (deck != null)
                {
                    GameObject.Destroy(deck);
                }
            }

            cloudDeckGOs = null;
        }

        if (cloudMats != null)
        {
            foreach (Material mat in cloudMats)
            {
                if (mat != null)
                {
                    GameObject.Destroy(mat);
                }
            }

            cloudMats = null;
        }

        if (cloudPuffGOs != null)
        {
            foreach (GameObject puff in cloudPuffGOs)
            {
                if (puff != null)
                {
                    GameObject.Destroy(puff);
                }
            }

            cloudPuffGOs = null;
        }

        cloudPuffOffsets = null;
        cloudPuffScales = null;

        if (cloudPuffMat != null)
        {
            GameObject.Destroy(cloudPuffMat);
            cloudPuffMat = null;
        }

        if (cloudHorizonGOs != null)
        {
            foreach (GameObject wall in cloudHorizonGOs)
            {
                if (wall != null)
                {
                    GameObject.Destroy(wall);
                }
            }

            cloudHorizonGOs = null;
        }

        if (cloudHorizonMat != null)
        {
            GameObject.Destroy(cloudHorizonMat);
            cloudHorizonMat = null;
        }

        if (cloudWhiteoutGO != null)
        {
            cloudWhiteoutGO.SetActive(false);
        }
    }

    private void EnsureCloudWhiteout(Color tint)
    {
        if (cloudWhiteoutGO != null && cloudWhiteoutImage != null)
        {
            cloudWhiteoutImage.color = new Color(tint.r, tint.g, tint.b, 0f);
            cloudWhiteoutGO.SetActive(false);
            return;
        }

        cloudWhiteoutGO = new GameObject("PlanetCloudWhiteout");
        Canvas canvas = cloudWhiteoutGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 110;
        cloudWhiteoutGO.AddComponent<CanvasScaler>();
        cloudWhiteoutGO.AddComponent<GraphicRaycaster>();

        GameObject imageGO = new GameObject("WhiteoutImage");
        imageGO.transform.SetParent(cloudWhiteoutGO.transform, false);
        RectTransform imageRT = imageGO.AddComponent<RectTransform>();
        imageRT.anchorMin = Vector2.zero;
        imageRT.anchorMax = Vector2.one;
        imageRT.offsetMin = Vector2.zero;
        imageRT.offsetMax = Vector2.zero;
        cloudWhiteoutImage = imageGO.AddComponent<Image>();
        cloudWhiteoutImage.color = new Color(tint.r, tint.g, tint.b, 0f);
        cloudWhiteoutImage.raycastTarget = false;
        cloudWhiteoutGO.SetActive(false);
    }

    // Low-orbit sky per planet climate. The first material found in the
    // scene skybox list wins, so each entry is a fallback chain.
    private static string[] GetSkyboxNamesForPlanet(string planetName)
    {
        StarSystem system = GetStarSystem(planetName);
        string customSkybox = system != null ? (system.skybox ?? "").Trim() : "";
        if (!string.IsNullOrEmpty(customSkybox))
            return new string[] { customSkybox };

        string planetType = system != null ? system.planetType : string.Empty;

        switch ((planetType ?? string.Empty).ToLower())
        {
            case "city":
                return new string[] { "loworbit_coruscant01", "loworbit_terran01", "loworbit_desert_png01" };

            case "ice":
                return new string[] { "loworbit_snow01", "loworbit_terran01", "loworbit_desert_png01" };

            case "water":
                return new string[] { "loworbit_oceanic01", "loworbit_terran01", "loworbit_desert_png01" };

            case "volcanic":
                return new string[] { "loworbit_volcanic01", "loworbit_desert_png01", "loworbit_desert01" };

            case "forest":
            case "grasslands":
            case "tropical":
            case "terran":
            case "redplanet":
            case "barren":
                return new string[] { "loworbit_terran01", "loworbit_desert_png01", "loworbit_desert01" };

            default:
                return new string[] { "loworbit_desert_png01", "loworbit_desert01", "sky_clouds01" };
        }
    }

    // Ground texture keywords from JSON. Priority: StarSystems per-planet
    // override > PlanetTypes climate default > legacy "sandy" fallback.
    private static string GetTerrainTextureKeywords(string planetName)
    {
        StarSystem system = GetStarSystem(planetName);

        if (system != null && string.IsNullOrEmpty(system.terrainTexture) == false)
        {
            return system.terrainTexture;
        }

        string planetType = system != null ? system.planetType : null;
        PlanetType def = GetPlanetTypeDef(planetType);

        if (def != null && string.IsNullOrEmpty(def.terrainTexture) == false)
        {
            return def.terrainTexture;
        }

        return "sandy";
    }

    // Roof per planetType from PlanetTypes.json. Unknown/missing fields fall
    // back to the old Tatooine look so existing saves keep working.
    private static int s_WeatherVisitCount = 0;

    private void ApplyPlanetWeatherAndTime(Scene scene)
    {
        StarSystem system = GetStarSystem(scene.currentLocation);
        PlanetType def = GetPlanetTypeDef(system != null ? system.planetType : null);

        // Weather pool: weatherOptions when present, else the single fallback.
        string fallbackType = system != null && !string.IsNullOrEmpty(system.weatherType) ? system.weatherType : (def != null ? def.defaultWeather : "clear");
        float fallbackInt = system != null && system.weatherIntensity > 0f ? system.weatherIntensity : (def != null && def.defaultWeatherIntensity > 0f ? def.defaultWeatherIntensity : 0.5f);
        int baseSeed = system != null && system.weatherSeed != 0 ? system.weatherSeed : (system != null ? system.seed : 0);

        List<WeatherOption> pool = new List<WeatherOption>();
        if (system != null && system.weatherOptions != null)
        {
            foreach (WeatherOption o in system.weatherOptions)
            {
                if (o != null && !string.IsNullOrEmpty(o.type) && o.weight > 0f)
                    pool.Add(o);
            }
        }
        if (pool.Count == 0)
            pool.Add(new WeatherOption { type = fallbackType, weight = 1f, intensity = fallbackInt });

        bool deterministic = system != null && system.weatherDeterministic;
        s_WeatherVisitCount++;
        System.Random rng;
        if (deterministic)
        {
            rng = new System.Random(baseSeed == 0 ? 12345 : baseSeed);
        }
        else
        {
            int mixed = (baseSeed == 0 ? 12345 : baseSeed)
                ^ System.Environment.TickCount
                ^ (s_WeatherVisitCount * 7919);
            rng = new System.Random(mixed);
        }

        WeatherOption picked = RollWeatherOption(pool, rng, null);
        string wType = picked != null ? picked.type : fallbackType;
        float wInt = picked != null && picked.intensity > 0f ? Mathf.Clamp01(picked.intensity) : fallbackInt;

        PlanetWeatherController.WeatherSettings ws = new PlanetWeatherController.WeatherSettings();
        ws.intensity = wInt;
        // Fresh seed per entry so wind/gusts vary too (unless deterministic).
        ws.seed = deterministic ? (baseSeed == 0 ? 12345 : baseSeed) : rng.Next(int.MinValue, int.MaxValue);
        ws.auto = system != null && system.weatherAuto;

        string wt = (wType ?? "clear").Trim().ToLowerInvariant();
        switch (wt)
        {
            case "sunny": ws.type = PlanetWeatherController.WeatherType.Sunny; break;
            case "cloudy": ws.type = PlanetWeatherController.WeatherType.Cloudy; break;
            case "rain": ws.type = PlanetWeatherController.WeatherType.Rain; break;
            case "snow": ws.type = PlanetWeatherController.WeatherType.Snow; break;
            case "sandstorm":
            case "tormenta":
            case "tormenta de arena":
                ws.type = PlanetWeatherController.WeatherType.Sandstorm; break;
            default: ws.type = PlanetWeatherController.WeatherType.Clear; break;
        }

        PlanetWeatherController weather = PlanetWeatherController.Ensure(scene);
        weather.ApplySettings(ws, scene);
        // weatherAuto es el interruptor: solo hay rotación si está activado
        // Y hay intervalo + al menos 2 opciones con peso. Si está apagado
        // (o Change Seconds es 0), el clima queda fijo en el sorteado al entrar.
        float changeEvery = (system != null && system.weatherAuto) ? Mathf.Max(0f, system.weatherChangeSeconds) : 0f;
        weather.ConfigureRotation(pool.ToArray(), changeEvery, baseSeed, !deterministic, scene.currentLocation);

        // Time
        string mode = system != null && !string.IsNullOrEmpty(system.timeOfDayMode) ? system.timeOfDayMode : (def != null ? def.defaultTimeOfDayMode : "fixed");
        float tod = system != null && system.timeOfDay > 0f ? Mathf.Repeat(system.timeOfDay, 1f) : (def != null && def.defaultTimeOfDay > 0f ? Mathf.Repeat(def.defaultTimeOfDay, 1f) : 0.5f);
        float dayLen = system != null && system.dayLengthSeconds > 0f ? system.dayLengthSeconds : (def != null && def.defaultDayLengthSeconds > 0f ? def.defaultDayLengthSeconds : 600f);
        int tSeed = system != null && system.timeSeed != 0 ? system.timeSeed : (system != null ? system.seed : 0);

        PlanetDayNightController.TimeSettings ts = new PlanetDayNightController.TimeSettings();
        ts.isCycle = string.Equals(mode, "cycle", System.StringComparison.OrdinalIgnoreCase);
        ts.timeOfDay = tod;
        ts.dayLengthSeconds = dayLen;
        ts.timeSeed = tSeed;

        PlanetDayNightController dn = PlanetDayNightController.Ensure(scene);
        dn.ApplySettings(ts, scene);
    }

    private void ApplyPlanetOcean(Scene scene)
    {
        StarSystem system = GetStarSystem(scene.currentLocation);
        WaterSettings water = system != null ? system.water : null;

        if (water != null && water.enabled)
        {
            PlanetOceanController ocean = PlanetOceanController.Ensure(scene);
            ocean.ApplySettings(water.level,
                string.IsNullOrEmpty(water.color) ? "#2E6F8E" : water.color,
                water.opacity > 0f ? water.opacity : 0.78f,
                scene);
        }
        else if (PlanetOceanController.Instance != null)
        {
            GameObject.Destroy(PlanetOceanController.Instance.gameObject);
        }
    }

    // Spiral search for ground above the waterline around the entry gate.
    private bool TryFindDryLand(Scene scene, Vector2 gate, float entryAltitude,
        out Vector2 dryGate, out float dryGround)
    {
        dryGate = gate;
        dryGround = float.NaN;
        float[] radii = { 250f, 500f, 1000f, 2000f, 4000f };

        foreach (float radius in radii)
        {
            for (int i = 0; i < 8; i++)
            {
                float ang = (float)i / 8f * Mathf.PI * 2f;
                Vector2 candidate = new Vector2(
                    gate.x + Mathf.Cos(ang) * radius,
                    gate.y + Mathf.Sin(ang) * radius);
                float ground = SampleGroundHeight(new Vector3(
                    candidate.x, entryAltitude + 1000f, candidate.y));
                if (!float.IsNaN(ground) && ground >= PlanetOceanController.CurrentLevel + 5f)
                {
                    dryGate = candidate;
                    dryGround = ground;
                    return true;
                }
            }
        }

        return false;
    }

    // Weighted pick from the pool. When avoidType is set and the pool has
    // other types, re-rolls so the weather visibly changes.
    internal static WeatherOption RollWeatherOption(List<WeatherOption> pool, System.Random rng, string avoidType)
    {
        if (pool == null || pool.Count == 0 || rng == null)
            return null;
        float total = 0f;
        foreach (WeatherOption o in pool)
        {
            if (o != null) total += Mathf.Max(0f, o.weight);
        }
        if (total <= 0f)
            return pool[0];

        for (int attempt = 0; attempt < 5; attempt++)
        {
            float r = (float)(rng.NextDouble() * total);
            float acc = 0f;
            foreach (WeatherOption o in pool)
            {
                if (o == null) continue;
                acc += Mathf.Max(0f, o.weight);
                if (r <= acc)
                {
                    if (!string.IsNullOrEmpty(avoidType)
                        && pool.Count > 1
                        && string.Equals(o.type, avoidType, System.StringComparison.OrdinalIgnoreCase))
                    {
                        break; // try again for a different type
                    }
                    return o;
                }
            }
        }
        return pool[0];
    }

    private static CloudProfile GetCloudProfile(string planetName)
    {
        CloudProfile fallback = new CloudProfile
        {
            coverage = 0.32f,
            opacity = 0.34f,
            tint = DefaultCloudTint,
            altitude = DefaultCloudAltitude,
            thickness = DefaultCloudThickness,
            puffs = 24,
            whiteout = 0.5f
        };

        StarSystem system = GetStarSystem(planetName);
        string planetType = system != null ? system.planetType : null;
        PlanetType def = GetPlanetTypeDef(planetType);

        CloudProfile profile = fallback;
        if (def != null)
        {
            if (def.cloudCoverage > 0f)
            {
                profile.coverage = Mathf.Clamp01(def.cloudCoverage);
            }
            if (def.cloudOpacity > 0f)
            {
                profile.opacity = Mathf.Clamp01(def.cloudOpacity);
            }
            if (string.IsNullOrEmpty(def.cloudTint) == false)
            {
                Color tint;
                if (ColorUtility.TryParseHtmlString(def.cloudTint, out tint))
                {
                    profile.tint = tint;
                }
            }
            if (def.cloudAltitude > 0f)
            {
                profile.altitude = def.cloudAltitude;
            }
            if (def.cloudThickness > 0f)
            {
                profile.thickness = def.cloudThickness;
            }
            if (def.cloudPuffs > 0)
            {
                profile.puffs = Mathf.Clamp(def.cloudPuffs, 0, 80);
            }
            if (def.cloudWhiteout > 0f)
            {
                profile.whiteout = Mathf.Clamp01(def.cloudWhiteout);
            }
        }

        // Per-planet override wins over the climate defaults: set any of
        // these in StarSystems.json to tune a single planet (e.g. Tatooine).
        if (system != null)
        {
            if (system.cloudCoverage > 0f)
            {
                profile.coverage = Mathf.Clamp01(system.cloudCoverage);
            }
            if (system.cloudOpacity > 0f)
            {
                profile.opacity = Mathf.Clamp01(system.cloudOpacity);
            }
            if (string.IsNullOrEmpty(system.cloudTint) == false)
            {
                Color tint;
                if (ColorUtility.TryParseHtmlString(system.cloudTint, out tint))
                {
                    profile.tint = tint;
                }
            }
            if (system.cloudAltitude > 0f)
            {
                profile.altitude = system.cloudAltitude;
            }
            if (system.cloudThickness > 0f)
            {
                profile.thickness = system.cloudThickness;
            }
            if (system.cloudPuffs > 0)
            {
                profile.puffs = Mathf.Clamp(system.cloudPuffs, 0, 80);
            }
            if (system.cloudWhiteout > 0f)
            {
                profile.whiteout = Mathf.Clamp01(system.cloudWhiteout);
            }
        }
        return profile;
    }

    private static StarSystem GetStarSystem(string planetName)
    {
        TextAsset starSystemFile = Resources.Load(OGGetAddress.files + "StarSystems") as TextAsset;

        if (starSystemFile != null)
        {
            StarSystems starSystems = JsonUtility.FromJson<StarSystems>(starSystemFile.text);

            if (starSystems != null && starSystems.starSystemsData != null)
            {
                foreach (StarSystem candidate in starSystems.starSystemsData)
                {
                    if (candidate != null && candidate.Planet == planetName)
                    {
                        // Terrain overrides (relief, water, vegetation, suns,
                        // hyperroutes...) live in terrainData/<Planet>.json.
                        return PlanetTerrainData.Merge(candidate);
                    }
                }
            }
        }

        return null;
    }

    private static string GetPlanetTypeName(string planetName)
    {
        StarSystem system = GetStarSystem(planetName);
        return system != null ? system.planetType : null;
    }

    private static PlanetType GetPlanetTypeDef(string planetType)
    {
        if (string.IsNullOrEmpty(planetType))
        {
            return null;
        }

        TextAsset planetTypesFile = Resources.Load(OGGetAddress.files + "PlanetTypes") as TextAsset;

        if (planetTypesFile == null)
        {
            return null;
        }

        PlanetTypes planetTypes = JsonUtility.FromJson<PlanetTypes>(planetTypesFile.text);

        if (planetTypes == null || planetTypes.planetTypesData == null)
        {
            return null;
        }

        foreach (PlanetType def in planetTypes.planetTypesData)
        {
            if (def != null && string.Equals(def.planetType, planetType, System.StringComparison.OrdinalIgnoreCase))
            {
                return def;
            }
        }

        return null;
    }

    private static string ColorToHex(Color color)
    {
        Color32 c32 = color;
        return string.Format("#{0:X2}{1:X2}{2:X2}", c32.r, c32.g, c32.b);
    }

    private static Texture2D GetCloudTexture(float coverage)
    {
        // Bucket the cache so desert/tropical/etc share a handful of textures
        // instead of one per exact slider value.
        float bucket = Mathf.Round(coverage * 20f) / 20f;
        string key = "cloud_" + bucket.ToString("F2");
        Texture2D cached;
        if (cloudTextureCache.TryGetValue(key, out cached) && cached != null)
        {
            return cached;
        }

        // Higher coverage -> lower threshold -> more texels survive as cloud.
        // Lattice periods are integers (4/8/16) so the noise wraps: the
        // texture tiles seamlessly with RepeatWrapping, no square borders.
        float threshold = 0.68f - Mathf.Clamp01(bucket) * 0.35f;
        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size * 4f;
                float v = (float)y / size * 4f;
                float fbm = CloudNoiseTiled(u, v, 4) * 0.65f + CloudNoiseTiled(u * 2f + 11f, v * 2f + 5f, 8) * 0.35f;
                float alpha = Mathf.Clamp01((fbm - threshold) / 0.25f);
                float shade = 0.9f + 0.1f * CloudNoiseTiled(u * 4f, v * 4f, 16);
                pixels[y * size + x] = new Color(shade, shade * 0.99f, shade * 0.97f, alpha * 0.88f);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(false, true);
        cloudTextureCache[key] = tex;
        return tex;
    }

    private static Texture2D GetCloudPuffTexture(float coverage)
    {
        // Same seamless noise as the deck, plus a baked radial falloff so
        // billboard quad borders fade to zero instead of cutting a square.
        float bucket = Mathf.Round(coverage * 20f) / 20f;
        string key = "puff_" + bucket.ToString("F2");
        Texture2D cached;
        if (cloudTextureCache.TryGetValue(key, out cached) && cached != null)
        {
            return cached;
        }

        float threshold = 0.68f - Mathf.Clamp01(bucket) * 0.35f;
        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size * 4f;
                float v = (float)y / size * 4f;
                float fbm = CloudNoiseTiled(u, v, 4) * 0.65f + CloudNoiseTiled(u * 2f + 11f, v * 2f + 5f, 8) * 0.35f;
                float alpha = Mathf.Clamp01((fbm - threshold) / 0.25f);
                float shade = 0.9f + 0.1f * CloudNoiseTiled(u * 4f, v * 4f, 16);
                float nx = ((float)x / size - 0.5f) * 2f;
                float ny = ((float)y / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float falloff = Mathf.Clamp01((1f - r) / 0.45f);
                falloff = falloff * falloff * (3f - 2f * falloff);
                pixels[y * size + x] = new Color(shade, shade * 0.99f, shade * 0.97f, alpha * 0.88f * falloff);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(false, true);
        cloudTextureCache[key] = tex;
        return tex;
    }

    private static float CloudNoise(float x, float y)
    {
        return CloudNoiseTiled(x, y, 0);
    }

    private static float CloudNoiseTiled(float x, float y, int period)
    {
        int xi = Mathf.FloorToInt(x);
        int yi = Mathf.FloorToInt(y);
        float xf = x - xi;
        float yf = y - yi;
        float a = CloudHashTiled(xi, yi, period);
        float b = CloudHashTiled(xi + 1, yi, period);
        float c = CloudHashTiled(xi, yi + 1, period);
        float d = CloudHashTiled(xi + 1, yi + 1, period);
        float u = xf * xf * (3f - 2f * xf);
        float v = yf * yf * (3f - 2f * yf);
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }

    private static float CloudHashTiled(int x, int y, int period)
    {
        // Wrap the lattice so noise(x) == noise(x + period): seamless tiling.
        if (period > 0)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
        }
        return CloudHash(x, y);
    }

    private static float CloudHash(int x, int y)
    {
        int h = x * 374761393 + y * 668265263;
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) & 0x7fffffff) / (float)0x7fffffff;
    }

    // Only terrain tiles count ("Tile_x_z"): the ray starts above the ship
    // and could otherwise hit the ship itself or nearby traffic.
    // Returns NaN when no tile is below (ship too high or tiles not ready):
    // callers must NOT treat that as ground level, or the MinClearance
    // clamp feeds back into a runaway climb.
    private float SampleGroundHeight(Vector3 shipPosition)
    {
        RaycastHit[] hits;
        Vector3 origin = new Vector3(shipPosition.x, shipPosition.y + 400f, shipPosition.z);
        // Long enough to reach the terrain (~0-250) from entry altitude.
        float rayLength = origin.y + 1000f;
        hits = Physics.RaycastAll(origin, Vector3.down, rayLength, 1 << 0);

        float bestHeight = float.NegativeInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == null || hit.transform.name.StartsWith("Tile_") == false)
            {
                continue;
            }

            if (hit.point.y > bestHeight)
            {
                bestHeight = hit.point.y;
            }
        }

        if (float.IsNegativeInfinity(bestHeight))
        {
            return float.NaN;
        }

        return bestHeight;
    }

    public static bool GetActivePlanet(Scene scene, out GameObject planet, out Vector3 center, out float radius)
    {
        planet = null;
        center = Vector3.zero;
        radius = 0f;

        if (scene.planetsPool == null)
        {
            return false;
        }

        float bestDistance = float.MaxValue;
        GameObject bestPlanet = null;
        Vector3 bestCenter = Vector3.zero;
        float bestRadius = 0f;

        foreach (GameObject candidate in scene.planetsPool)
        {
            if (candidate == null || candidate.activeSelf == false)
            {
                continue;
            }

            if (GetPlanetBounds(candidate, out Vector3 candidateCenter, out float candidateRadius) == false)
            {
                continue;
            }

            float distance = Vector3.Distance(scene.mainShip.transform.position, candidateCenter);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestPlanet = candidate;
                bestCenter = candidateCenter;
                bestRadius = candidateRadius;
            }
        }

        if (bestPlanet == null)
        {
            return false;
        }

        planet = bestPlanet;
        center = bestCenter;
        radius = bestRadius;
        return true;
    }

    // Planet pivot holds the visual sphere; rings/atmosphere shells are
    // excluded so the radius matches the solid surface.
    private static bool GetPlanetBounds(GameObject planet, out Vector3 center, out float radius)
    {
        center = planet.transform.position;
        radius = 0f;

        Renderer[] renderers = planet.GetComponentsInChildren<Renderer>(true);
        bool found = false;
        Bounds bounds = new Bounds();

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null)
            {
                continue;
            }

            string objectName = renderer.gameObject.name.ToLowerInvariant();

            if (objectName.Contains("ring") || objectName.Contains("atmosphere"))
            {
                continue;
            }

            if (found == false)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (found == false)
        {
            return false;
        }

        center = bounds.center;
        radius = bounds.extents.magnitude;
        return true;
    }

    private static int GetSeedForSystem(string planetName)
    {
        TextAsset starSystemFile = Resources.Load(OGGetAddress.files + "StarSystems") as TextAsset;

        if (starSystemFile != null)
        {
            StarSystems starSystems = JsonUtility.FromJson<StarSystems>(starSystemFile.text);

            if (starSystems != null && starSystems.starSystemsData != null)
            {
                foreach (StarSystem system in starSystems.starSystemsData)
                {
                    if (system != null && system.Planet == planetName)
                    {
                        return system.seed;
                    }
                }
            }
        }

        return 1138;
    }

    private static void TrySetSkybox(params string[] names)
    {
        Scene scene = SceneFunctions.GetScene();

        if (scene == null || scene.skyboxes == null)
        {
            return;
        }

        foreach (string name in names)
        {
            foreach (Material skybox in scene.skyboxes)
            {
                if (skybox != null && skybox.name == name)
                {
                    SceneFunctions.SetSkybox(name, false);
                    return;
                }
            }
        }

        Debug.LogWarning("[PlanetEntry] None of the skyboxes found: " + string.Join(" / ", names));
    }

    private IEnumerator FadeTo(Color target, float duration)
    {
        EnsureFadeCanvas();

        if (fadeImage == null)
        {
            yield break;
        }

        fadeCanvasGO.SetActive(true);
        Color start = fadeImage.color;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            fadeImage.color = Color.Lerp(start, target, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        fadeImage.color = target;

        if (Mathf.Approximately(target.a, 0f))
        {
            fadeCanvasGO.SetActive(false);
        }
    }

    private void EnsureFadeCanvas()
    {
        if (fadeCanvasGO != null)
        {
            return;
        }

        fadeCanvasGO = new GameObject("PlanetEntryFade");
        Canvas canvas = fadeCanvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 120;
        fadeCanvasGO.AddComponent<CanvasScaler>();
        fadeCanvasGO.AddComponent<GraphicRaycaster>();

        GameObject imageGO = new GameObject("FadeImage");
        imageGO.transform.SetParent(fadeCanvasGO.transform, false);
        RectTransform imageRT = imageGO.AddComponent<RectTransform>();
        imageRT.anchorMin = Vector2.zero;
        imageRT.anchorMax = Vector2.one;
        imageRT.offsetMin = Vector2.zero;
        imageRT.offsetMax = Vector2.zero;
        fadeImage = imageGO.AddComponent<Image>();
        fadeImage.color = new Color(EntryFadeColorR, EntryFadeColorG, EntryFadeColorB, 0f);
        fadeImage.raycastTarget = false;
        fadeCanvasGO.SetActive(false);
    }

    private void DestroyFadeCanvas()
    {
        if (fadeCanvasGO != null)
        {
            GameObject.Destroy(fadeCanvasGO);
            fadeCanvasGO = null;
            fadeImage = null;
        }
    }
}
