using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Holds the galaxy free-roam (Galaxy Mode) flow:
// 1. Player picks a ship with cockpit under Start Game -> Galaxy Mode.
// 2. Player picks a start planet on the galaxy map.
// 3. A minimal free-roam scene is launched with that ship and planet.
public static class GalaxyModeFunctions
{
    public static string SelectedShipType = "xwing";
    public static string SelectedStartPlanet = "Tatooine";
    public static string SelectedFaction = "rebel";
    public static string SelectedLaserColor = "red";

    public static readonly string[] LaserColors = new string[] { "red", "green", "yellow" };

    // Curated start planets - all exist in StarSystems.json with region/faction data.
    public static readonly string[] StartPlanets = new string[]
    {
        "Tatooine",
        "Coruscant",
        "Corellia",
        "Naboo",
        "Hoth",
        "Endor",
        "Bespin",
        "Yavin",
        "Alderaan",
        "Dantooine",
        "Kashyyyk",
        "Mustafar",
        "Geonosis",
        "Kamino",
        "Jakku",
        "Scarif",
        "Sullust",
        "Dagobah",
        "Mon Calamari",
        "Wrea",
        "Smuggler's Run",
        "Ryloth",
        "Christophsis",
        "Arkanis",
        "Gorno",
        "Dalchon",
        "New Cov",
        "Doldur",
        "Druckenwell",
        "Kabray",
        "Algara",
        "Andosha II",
        "Mon Gazza",
        "Herdessa",
        "Radnor",
        "Habassa",
        "Andooweel",
        "Kemal Station",
        "New Ator",
        "Issor"
    };

    // Visual-only map offsets in galactic units (X = right, Y = down on screen).
    // Canon coordinates in StarSystems.json are never touched. Offsets are a
    // last resort, only for pairs so close that even max zoom cannot separate
    // them (at min distance 8, ~17 units fill one dot width).
    // Dense-but-separable chains (Triellus, Bespin/Hoth, Herdessa/Habassa)
    // are meant to be read by zooming in, atlas style.
    private static readonly Dictionary<string, Vector2> MapDisplayOffsets = new Dictionary<string, Vector2>
    {
        // Geonosis and Tatooine share almost the same canon position (~9 units):
        // Geonosis renders to the right of Tatooine, at the same height.
        { "Geonosis", new Vector2(300f, 0f) }
    };

    // Offset to add to a system's canon position when drawing the map.
    public static Vector2 GetMapDisplayOffset(string planetName)
    {
        Vector2 offset;

        if (!string.IsNullOrEmpty(planetName) && MapDisplayOffsets.TryGetValue(planetName, out offset))
        {
            return offset;
        }

        return Vector2.zero;
    }

    // Ships with cockpit that the player can fly.
    public static List<ShipType> GetFlyableShips()
    {
        List<ShipType> result = new List<ShipType>();

        TextAsset shipTypesFile = Resources.Load(OGGetAddress.files + "ShipTypes") as TextAsset;

        if (shipTypesFile == null)
        {
            return result;
        }

        ShipTypes shipTypes = JsonUtility.FromJson<ShipTypes>(shipTypesFile.text);

        if (shipTypes == null || shipTypes.shipTypeData == null)
        {
            return result;
        }

        foreach (ShipType shipType in shipTypes.shipTypeData)
        {
            if (shipType == null)
            {
                continue;
            }

            if (shipType.scriptType != "smallship")
            {
                continue;
            }

            if (string.IsNullOrEmpty(shipType.cockpitPrefab) || shipType.cockpitPrefab == "none")
            {
                continue;
            }

            if (string.IsNullOrEmpty(shipType.type) || string.IsNullOrEmpty(shipType.prefab))
            {
                continue;
            }

            // A ship can only be flown if its cockpit actually exists in Resources.
            // Otherwise it shows up in the menu but fails to load when the player tries to fly it.
            if (Resources.Load<GameObject>(OGGetAddress.cockpits + shipType.cockpitPrefab) == null)
            {
                continue;
            }

            result.Add(shipType);
        }

        result.Sort((a, b) => string.Compare(a.type, b.type));

        return result;
    }

    // Curated start systems with full StarSystem data for the galaxy map.
    public static List<StarSystem> GetStartSystems()
    {
        List<StarSystem> result = new List<StarSystem>();

        TextAsset starSystemFile = Resources.Load(OGGetAddress.files + "StarSystems") as TextAsset;

        if (starSystemFile == null)
        {
            return result;
        }

        StarSystems starSystems = JsonUtility.FromJson<StarSystems>(starSystemFile.text);

        if (starSystems == null || starSystems.starSystemsData == null)
        {
            return result;
        }

        Dictionary<string, StarSystem> byPlanet = new Dictionary<string, StarSystem>();

        foreach (StarSystem system in starSystems.starSystemsData)
        {
            if (system == null || string.IsNullOrEmpty(system.Planet))
            {
                continue;
            }

            if (!byPlanet.ContainsKey(system.Planet))
            {
                byPlanet.Add(system.Planet, system);
            }
        }

        foreach (string planetName in StartPlanets)
        {
            if (byPlanet.ContainsKey(planetName))
            {
                result.Add(PlanetTerrainData.Merge(byPlanet[planetName]));
            }
        }

        return result;
    }

    // Called from the Galaxy Ships submenu.
    public static void SelectGalaxyShip(string shipType)
    {
        if (!string.IsNullOrEmpty(shipType))
        {
            SelectedShipType = shipType;

            // La facción ya NO se fuerza por nave: el jugador la elige libre
            // en la ficha de personaje. Solo se sugiere si aún no hay una.
            if (string.IsNullOrEmpty(SelectedFaction))
            {
                SelectedFaction = GetAllegianceForShip(SelectedShipType);
            }
        }

        string label = SelectedShipType;

        foreach (ShipType s in GetFlyableShips())
        {
            if (s != null && s.type == SelectedShipType)
            {
                label = GetShipDisplayName(s);
                break;
            }
        }

        MainMenuFunctions.OutputMenuMessage("Ship selected: " + label);
        RefreshCharacterUI();
    }

    // Called from the Galaxy Faction submenu.
    public static void SelectGalaxyFaction(string faction)
    {
        if (!string.IsNullOrEmpty(faction))
        {
            SelectedFaction = faction;
        }

        MainMenuFunctions.OutputMenuMessage("Faction selected: " + GetFactionDisplayName(SelectedFaction));
        RefreshCharacterUI();
    }

    // Called from the Galaxy Laser submenu.
    public static void SelectGalaxyLaser(string laserColor)
    {
        if (!string.IsNullOrEmpty(laserColor))
        {
            SelectedLaserColor = laserColor.ToLower();
        }

        MainMenuFunctions.OutputMenuMessage("Laser color selected: " + SelectedLaserColor);
        RefreshCharacterUI();
    }

    // ---- Ficha de personaje (Galaxy Character, pantalla dedicada) ----

    public static void SelectGalaxySpecies(string speciesId)
    {
        GalaxyCharacterCreator.SetSpecies(speciesId);
        MainMenuFunctions.OutputMenuMessage("Species: " + GalaxyCharacterCreator.GetSelectedSpecies().displayName);
        RefreshCharacterUI();
    }

    public static void SelectGalaxyProfession(string professionId)
    {
        GalaxyCharacterCreator.SetProfession(professionId);
        MainMenuFunctions.OutputMenuMessage("Profession: " + GalaxyCharacterCreator.GetSelectedProfession().displayName);
        RefreshCharacterUI();
    }

    // Called from the Galaxy Character screen gender dropdown.
    public static void SelectGalaxyGender(string gender)
    {
        GalaxyCharacterCreator.SetGender(gender);
        MainMenuFunctions.OutputMenuMessage("Gender: " + GalaxyCharacterCreator.SelectedGender);
        RefreshCharacterUI();
    }

    // Called from the Galaxy Character screen BODY dropdown.
    public static void SelectGalaxyBody(string bodyId)
    {
        GalaxyCharacterCreator.SetBody(bodyId);
        MainMenuFunctions.OutputMenuMessage("Body: " + GalaxyCharacterCreator.SelectedBodyId);
        RefreshCharacterUI();
    }

    // Called from the Galaxy Character screen HEAD dropdown.
    public static void SelectGalaxyHead(string headId)
    {
        GalaxyCharacterCreator.SetHead(headId);
        MainMenuFunctions.OutputMenuMessage("Head: " + GalaxyCharacterCreator.SelectedHeadId);
        RefreshCharacterUI();
    }

    // Called from the Galaxy Character screen color dropdowns.
    public static void SelectGalaxyCharacterColor(string slot, string colorId)
    {
        GalaxyCharacterCreator.SetCharacterColor(slot, colorId);
        MainMenuFunctions.OutputMenuMessage("Color " + slot + ": " + GalaxyCharacterCreator.GetSelectedColorId(slot));
        RefreshCharacterUI();
    }

    public static void SetGalaxyCharacterName(string playerName)
    {
        GalaxyCharacterCreator.SetCharacterName(playerName);

        if (GalaxyModeScreen.IsOpen)
        {
            GalaxyModeScreen.Refresh();
            return;
        }

        RefreshGalaxyCharacterMenu();
    }

    public static void RandomizeGalaxyCharacterName()
    {
        GalaxyCharacterCreator.RandomizeName();
        MainMenuFunctions.OutputMenuMessage("Name: " + GalaxyCharacterCreator.CharacterName);
        RefreshCharacterUI();
    }

    // Refresca la UI de personaje donde esté visible: pantalla dedicada si
    // está abierta, o el antiguo submenú "Galaxy Character" en caso contrario.
    public static void RefreshCharacterUI()
    {
        if (GalaxyModeScreen.IsOpen)
        {
            GalaxyModeScreen.Refresh();
            return;
        }

        RefreshGalaxyCharacterMenu();
        MainMenuFunctions.ActivateSubMenu("Galaxy Character");
    }

    // Abre la ficha resumen (panel único) refrescando su contenido.
    public static void OpenGalaxyCharacter()
    {
        RefreshGalaxyCharacterMenu();
        MainMenuFunctions.ActivateSubMenu("Galaxy Character");
    }

    // Reconstruye el submenú "Galaxy Character" con el resumen actual.
    // Se llama cada vez que cambia nave / especie / profesión / facción /
    // láser / nombre, porque los botones del menú se crean una sola vez en
    // LoadMenu y el resumen debe reflejar la selección vigente.
    public static void RefreshGalaxyCharacterMenu()
    {
        MainMenu mainMenu = MainMenuFunctions.GetMainMenu();

        if (mainMenu == null || mainMenu.SubMenus == null)
        {
            return;
        }

        GameObject subMenu = null;

        foreach (GameObject m in mainMenu.SubMenus)
        {
            if (m != null && m.name == "Galaxy Character_Settings")
            {
                subMenu = m;
                break;
            }
        }

        if (subMenu == null)
        {
            return;
        }

        // Limpia botones anteriores (el InputField de nombre también se recrea).
        for (int i = subMenu.transform.childCount - 1; i >= 0; i--)
        {
            UnityEngine.Object.Destroy(subMenu.transform.GetChild(i).gameObject);
        }

        float buttonDrop = 20;
        GalaxyCharacterCreator.SpeciesDef species = GalaxyCharacterCreator.GetSelectedSpecies();
        GalaxyCharacterCreator.ProfessionDef profession = GalaxyCharacterCreator.GetSelectedProfession();

        string shipLabel = SelectedShipType;

        foreach (ShipType s in GetFlyableShips())
        {
            if (s != null && s.type == SelectedShipType)
            {
                shipLabel = GetShipDisplayName(s);
                break;
            }
        }

        buttonDrop = MainMenuFunctions.CreateSubMenuButton(mainMenu, subMenu, buttonDrop,
            "Pilot file - " + GalaxyCharacterCreator.CharacterName, "GameButton02", "OpenGalaxyCharacter",
            "Summary of your Galaxy Mode character. Pick each section, then head to the map.", "none");

        buttonDrop = MainMenuFunctions.CreateSubMenuButton(mainMenu, subMenu, buttonDrop,
            "Name: " + GalaxyCharacterCreator.CharacterName + " (random)", "ContentButton02", "RandomizeGalaxyCharacterName",
            "Tap to roll another name. You can also type it in the field below.", "none");

        buttonDrop = MainMenuFunctions.CreateSubMenuButton(mainMenu, subMenu, buttonDrop,
            "1. Species: " + species.displayName, "ContentButton02", "ActivateSubMenu",
            species.description + " " + species.bonusText, "Galaxy Species");

        buttonDrop = MainMenuFunctions.CreateSubMenuButton(mainMenu, subMenu, buttonDrop,
            "2. Profession: " + profession.displayName, "ContentButton02", "ActivateSubMenu",
            profession.description + " " + profession.bonusText, "Galaxy Profession");

        buttonDrop = MainMenuFunctions.CreateSubMenuButton(mainMenu, subMenu, buttonDrop,
            "3. Faction: " + GetFactionDisplayName(SelectedFaction), "ContentButton02", "ActivateSubMenu",
            "Your side in the galaxy. Independent of the ship.", "Galaxy Faction");

        buttonDrop = MainMenuFunctions.CreateSubMenuButton(mainMenu, subMenu, buttonDrop,
            "4. Ship: " + shipLabel, "ContentButton02", "ActivateSubMenu",
            "Cockpit fighter for Galaxy Mode.", "Galaxy Ships");

        buttonDrop = MainMenuFunctions.CreateSubMenuButton(mainMenu, subMenu, buttonDrop,
            "5. Laser: " + SelectedLaserColor, "ContentButton02", "ActivateSubMenu",
            "Color of your shots.", "Galaxy Laser");

        buttonDrop = MainMenuFunctions.CreateSubMenuButton(mainMenu, subMenu, buttonDrop,
            "6. Pick planet and launch ->", "ContentButton02", "ActivateSubMenu",
            GalaxyCharacterCreator.GetSummaryText(), "Galaxy Map");

        buttonDrop = MainMenuFunctions.CreateSubMenuButton(mainMenu, subMenu, buttonDrop,
            "Back (Galaxy Mode)", "ContentButton02", "ActivateSubMenu", "", "Galaxy Mode");

        RectTransform rt = subMenu.GetComponent<RectTransform>();

        if (rt != null)
        {
            rt.sizeDelta = new Vector2(0, buttonDrop + 60f);
        }

        MainMenuFunctions.EnsureCharacterNameField(subMenu);
    }

    // Playable factions for the Galaxy Mode faction picker.
    public static List<Allegiance> GetPlayableFactions()
    {
        List<Allegiance> result = new List<Allegiance>();

        TextAsset allegiancesFile = Resources.Load(OGGetAddress.files + "Allegiances") as TextAsset;

        if (allegiancesFile == null)
        {
            return result;
        }

        Allegiances allegiances = JsonUtility.FromJson<Allegiances>(allegiancesFile.text);

        if (allegiances == null || allegiances.allegianceData == null)
        {
            return result;
        }

        foreach (Allegiance allegiance in allegiances.allegianceData)
        {
            if (allegiance == null || string.IsNullOrEmpty(allegiance.allegiance))
            {
                continue;
            }

            if (allegiance.allegiance == "none" || allegiance.allegiance == "hostile" || allegiance.allegiance == "independent")
            {
                continue;
            }

            result.Add(allegiance);
        }

        result.Sort((a, b) => string.Compare(GetFactionDisplayName(a.allegiance), GetFactionDisplayName(b.allegiance)));

        return result;
    }

    // Called from the Galaxy Map submenu. Launches free-roam.
    public static void StartGalaxyMode(string planetName)
    {
        if (!string.IsNullOrEmpty(planetName))
        {
            SelectedStartPlanet = planetName;
        }

        MainMenu mainMenu = GameObject.FindAnyObjectByType<MainMenu>();

        if (mainMenu != null)
        {
            if (mainMenu.missionRunning == true)
            {
                return;
            }

            mainMenu.missionRunning = true;

            Task t = new Task(RunGalaxyMode(SelectedShipType, SelectedStartPlanet));

            // M02 RPG hook: a fresh Galaxy Mode run starts a new RPG profile
            // (identity from the character screen + catalog modifiers and
            // starting kit). ContinueGalaxyMode (loads) never emits this.
            try { RPGEventBus.Emit("new_game_started", SelectedStartPlanet ?? ""); }
            catch (System.Exception) { }
        }
    }

    // Minimal free-roam loader reusing the normal scene pipeline.
    public static IEnumerator RunGalaxyMode(string shipType, string planetName)
    {
        float startTime = Time.unscaledTime;

        Scene scene = SceneFunctions.CreateScene();
        SceneFunctions.LoadScenePrefabs();

        GameObject missionManagerGO = new GameObject();
        missionManagerGO.name = "MissionManager";
        MissionManager missionManager = missionManagerGO.AddComponent<MissionManager>();
        ExitMenuFunctions.DestroyAllExitMenus();
        missionManagerGO.AddComponent<GalaxyMapController>();
        missionManagerGO.AddComponent<GalaxyPlanetEntry>();
        missionManager.missionName = "Galaxy Mode - " + planetName;
        missionManager.missionAddress = OGGetAddress.missions_internal;
        missionManager.missionData = "{\"missionEventData\":[]}";
        missionManager.scene = SceneFunctions.GetScene();
        missionManager.audioLoaded = true;
        missionManager.running = false;

        Time.timeScale = 0;

        MissionFunctions.DisplayLoadingScreen(missionManager.missionName, true);
        MainMenuFunctions.AddLogToLoadingScreen("Start loading Galaxy Mode - " + planetName + ".", startTime);

        // HUD + audio/music (no mission-specific audio folder).
        HudFunctions.CreateHud();
        AudioFunctions.CreateAudioManager();
        OGVideoPlayerFunctions.CreateOGVideoPlayer();
        MusicFunctions.CreateMusicManager();

        SceneFunctions.SetSkybox("space", true);
        SceneFunctions.SetFogDistanceAndColor(30000, 40000, "#000000");
        SceneFunctions.SetLighting("#E2EAF4", false, 1, 1, 0, 0, 0, 60, 0, 0);
        SceneFunctions.SetSceneRadius(15000);

        if (scene != null)
        {
            scene.currentLocation = planetName;
            scene.availibleLocations = new List<string>();
            scene.availibleLocations.Add(planetName);
        }

        // Planet for the selected start system.
        string planetPrefab = GetPlanetPrefabForSystem(planetName);
        SceneFunctions.GeneratePlanet(planetPrefab, "none", true, GetPlanetDistanceForSystem(planetName), 0, 0, 0, 0, 0, 0);
        MainMenuFunctions.AddLogToLoadingScreen("Planet " + planetName + " (" + planetPrefab + ") loaded.", startTime);

        // Suns declared in StarSystems.json (e.g. Tatooine's binary suns).
        GalaxySunFunctions.SpawnSunsForSystem(planetName);

        // Player ship (faction and laser color chosen in the Galaxy Mode flow).
        string allegiance = string.IsNullOrEmpty(SelectedFaction) ? GetAllegianceForShip(shipType) : SelectedFaction;
        string playerLaser = string.IsNullOrEmpty(SelectedLaserColor) ? "red" : SelectedLaserColor;
        Vector3 playerPos = new Vector3(0, 0, -200);
        Quaternion playerRot = Quaternion.identity;
        SceneFunctions.LoadSingleShip(playerPos, playerRot, shipType, "player01", allegiance, "no cargo", false, false, false, playerLaser, true);
        Scene sceneRef = SceneFunctions.GetScene();

        if (sceneRef != null && sceneRef.mainShip != null)
        {
            // Bonus de profesión (Piloto/Ingeniero) a la velocidad de la nave.
            GalaxyCharacterCreator.ApplyShipBonuses(sceneRef.mainShip);
        }

        MainMenuFunctions.AddLogToLoadingScreen("Player ship " + shipType + " loaded.", startTime);

        // A couple of ambient ships so the scene is not empty.
        SceneFunctions.LoadSingleShip(new Vector3(500, 100, 500), Quaternion.Euler(0, 180, 0), shipType, "escort01", allegiance, "no cargo", false, true, false, playerLaser, true);
        SceneFunctions.LoadSingleShip(new Vector3(-600, -50, 800), Quaternion.Euler(0, 180, 0), "tiefighter", "hostile01", "hostile", "no cargo", false, true, false, "red", true);

        // Neutral targetable beacon marking the planet descent point.
        SpawnDescentBeacon();

        yield return null;

        OGCameraFunctions.ActivateOGCamera();

        MainMenuFunctions.AddLogToLoadingScreen("Galaxy Mode loaded.", startTime);

        Time.timeScale = 1;
        Cursor.lockState = CursorLockMode.Confined;
        Cursor.visible = false;

        MissionFunctions.DisplayLoadingScreen(missionManager.missionName, false);

        missionManager.running = true;
        missionManager.eventNo = new List<int>();
        missionManager.missionTasks = new List<Task>();

        HudFunctions.AddToMissionLog("Galaxy Mode: " + planetName + " - free roam");
        HudFunctions.AddToMissionLog(GalaxyCharacterCreator.CharacterName + " (" + GalaxyCharacterCreator.GetSelectedSpecies().displayName + " / " + GalaxyCharacterCreator.GetSelectedProfession().displayName + ")");
        HudFunctions.AddToMissionLog("Press M to open the galaxy map and jump to another system.");
    }

    // Neutral targetable descent beacon (independent navbuoy) marking where to
    // fly to descend onto the current planet. Respawned per system; the
    // hyperspace jump clears the old one via ClearLocation.
    public static void SpawnDescentBeacon()
    {
        Scene scene = SceneFunctions.GetScene();

        if (scene == null || scene.mainShip == null)
        {
            return;
        }

        GameObject planet;
        Vector3 center;
        float radius;

        if (GalaxyPlanetEntry.GetActivePlanet(scene, out planet, out center, out radius) == false || radius <= 0f)
        {
            return;
        }

        Vector3 dir = scene.mainShip.transform.position - center;

        if (dir.sqrMagnitude < 0.001f)
        {
            dir = new Vector3(0f, 0f, -1f);
        }

        dir.Normalize();

        // Inside the 120 m entry prompt range so reaching it always shows "Press X".
        Vector3 beaconPos = center + dir * (radius + 60f);

        string beaconName = string.IsNullOrEmpty(scene.currentLocation) ? "Beacon" : scene.currentLocation + " Beacon";

        SceneFunctions.LoadSingleShip(beaconPos, Quaternion.identity, "navbuoy", beaconName, "independent", "no cargo", false, true, true, "red", true);

        GameObject beacon = SceneFunctions.FindShip("nav-" + beaconName);

        if (beacon != null)
        {
            Ship beaconShip = beacon.GetComponent<Ship>();
            FlightControlSystem_Large beaconFlight = beacon.GetComponent<FlightControlSystem_Large>();

            if (beaconShip != null)
            {
                // Neutral marker: no drift, no AI, cannot be destroyed.
                beaconShip.shipClass = "buoy";
                if (beaconFlight != null)
                    beaconFlight.invincible = true;
                else if (beaconShip.damageSystem != null)
                    beaconShip.damageSystem.invincible = true;
            }

            HudFunctions.AddToMissionLog("Descent beacon deployed - target it with R");
        }
    }

    private static Dictionary<string, string> factionDisplayNames;

    // Display helpers: prefer the explicit displayName from the JSON files,
    // falling back to a formatted identifier so older entries still read well.
    public static string GetShipDisplayName(ShipType shipType)
    {
        if (shipType == null)
        {
            return "Unknown";
        }

        if (!string.IsNullOrEmpty(shipType.displayName))
        {
            return shipType.displayName;
        }

        return FormatIdAsName(shipType.type);
    }

    public static string GetFactionDisplayName(string faction)
    {
        if (string.IsNullOrEmpty(faction))
        {
            return faction;
        }

        if (factionDisplayNames == null)
        {
            LoadFactionDisplayNames();
        }

        string displayName;

        if (factionDisplayNames.TryGetValue(faction, out displayName) && !string.IsNullOrEmpty(displayName))
        {
            return displayName;
        }

        return FormatIdAsName(faction);
    }

    private static void LoadFactionDisplayNames()
    {
        factionDisplayNames = new Dictionary<string, string>();

        TextAsset allegiancesFile = Resources.Load(OGGetAddress.files + "Allegiances") as TextAsset;

        if (allegiancesFile == null)
        {
            return;
        }

        Allegiances allegiances = JsonUtility.FromJson<Allegiances>(allegiancesFile.text);

        if (allegiances == null || allegiances.allegianceData == null)
        {
            return;
        }

        foreach (Allegiance allegiance in allegiances.allegianceData)
        {
            if (allegiance != null && !string.IsNullOrEmpty(allegiance.allegiance) && !factionDisplayNames.ContainsKey(allegiance.allegiance))
            {
                factionDisplayNames.Add(allegiance.allegiance, allegiance.displayName);
            }
        }
    }

    public static string FormatIdAsName(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return id;
        }

        string[] parts = id.Replace('-', '_').Split('_');

        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length > 0)
            {
                parts[i] = char.ToUpper(parts[i][0]) + parts[i].Substring(1);
            }
        }

        return string.Join(" ", parts);
    }

    public static string GetAllegianceForShip(string shipType)
    {
        TextAsset shipTypesFile = Resources.Load(OGGetAddress.files + "ShipTypes") as TextAsset;

        if (shipTypesFile != null)
        {
            ShipTypes shipTypes = JsonUtility.FromJson<ShipTypes>(shipTypesFile.text);

            if (shipTypes != null && shipTypes.shipTypeData != null)
            {
                foreach (ShipType s in shipTypes.shipTypeData)
                {
                    if (s != null && s.type == shipType && !string.IsNullOrEmpty(s.allegiance))
                    {
                        return s.allegiance;
                    }
                }
            }
        }

        return "rebel";
    }

    private static string GetPlanetPrefabForSystem(string planetName)
    {
        return GetPlanetPrefabForSystemPublic(planetName);
    }

    public static string GetPlanetPrefabForSystemPublic(string planetName)
    {
        string planetType = "terran01";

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
                        if (!string.IsNullOrEmpty(system.planetPrefab))
                        {
                            return system.planetPrefab;
                        }

                        // Strict split: prefab moved to terrainData/<Planet>.json.
                        StarSystem terrain = PlanetTerrainData.TryLoadTerrain(planetName);

                        if (terrain != null && !string.IsNullOrEmpty(terrain.planetPrefab))
                        {
                            return terrain.planetPrefab;
                        }

                        if (!string.IsNullOrEmpty(system.planetType))
                        {
                            planetType = system.planetType;
                        }

                        break;
                    }
                }
            }
        }

        return MapPlanetTypeToPrefab(planetType);
    }

    // Optional per-system planet distance (StarSystems.json "planetDistance").
    // Falls back to the historical default so other systems render unchanged.
    public static float GetPlanetDistanceForSystem(string planetName)
    {
        TextAsset starSystemFile = Resources.Load(OGGetAddress.files + "StarSystems") as TextAsset;

        if (starSystemFile != null)
        {
            StarSystems starSystems = JsonUtility.FromJson<StarSystems>(starSystemFile.text);

            if (starSystems != null && starSystems.starSystemsData != null)
            {
                foreach (StarSystem system in starSystems.starSystemsData)
                {
                    if (system != null && system.Planet == planetName && system.planetDistance > 0f)
                    {
                        return system.planetDistance;
                    }
                }

                // Strict split: distance moved to terrainData/<Planet>.json.
                StarSystem terrain = PlanetTerrainData.TryLoadTerrain(planetName);

                if (terrain != null && terrain.planetDistance > 0f)
                {
                    return terrain.planetDistance;
                }
            }
        }

        return 150f;
    }

    private static string MapPlanetTypeToPrefab(string planetType)
    {
        if (string.IsNullOrEmpty(planetType))
        {
            return "terran01";
        }

        string t = planetType.ToLower();

        if (t == "water") return "oceanic01";
        if (t == "forest") return "terran03";
        if (t == "desert") return "desert01";
        if (t == "ice") return "snow01";
        if (t == "city") return "coruscant";
        if (t == "volcanic") return "volcanic01";
        if (t == "barren") return "moon01";
        if (t == "grasslands") return "terran01";
        if (t == "tropical") return "terran02";
        if (t == "redplanet") return "korriban";

        return "terran01";
    }
}
