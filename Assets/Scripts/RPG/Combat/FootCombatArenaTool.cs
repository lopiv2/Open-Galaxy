using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// M03b - Foot combat sandbox. Builds a walled 80x80 m arena (floor tiles are
// named Tile_* so every ground sampler works unchanged), a stub Scene with a
// fake ship, a camera + OGCamera + audio manager, then enters foot mode and
// spawns a tusken ahead of the player. Menu-only: refuses while a mission or
// galaxy run owns the scene. No planet entry, no terrain streaming.
// Meant for animation/combat iteration (user request), not gameplay.
public static class FootCombatArenaTool
{
    public const string ArenaRootName = "FootCombatArena";
    public const float ArenaHalfSize = 40f;
    public const float TileSize = 20f;
    public const float WallHeight = 6f;

    private static readonly Vector3 ArenaCenter = new Vector3(1500f, 0f, 1500f);

    private static bool savedIsOnPlanet;
    private static bool savedIsTransitioning;
    private static bool savedIsLanded;
    private static float savedMenuAlpha = 1f;
    private static float savedBlackAlpha = 1f;
    private static float savedImageAlpha = 1f;
    private static float savedDisclaimerAlpha = 0f;
    private static float savedTitleAlpha = 0f;
    private static float savedLoadingAlpha = 0f;
    private static bool savedMenuBarActive = true;
    private static bool savedMenuContentActive = true;
    private static bool savedMusicPlaying = false;
    private static bool menuHidden = false;
    private static GameObject arenaRoot;
    private static Scene arenaScene;
    private static Scene savedAudioScene;
    private static bool audioSceneWasSaved;
    private static readonly List<AudioListener> savedAudioListeners = new List<AudioListener>();
    private static AudioListener arenaAudioListener;

    // Open (or rebuild) the arena and drop a tusken in front of the player.
    public static void TestFootArena()
    {
        try
        {
            Scene live = SceneFunctions.GetScene();
            if (live != null && live.mainShip != null && GameObject.Find(ArenaRootName) == null)
            {
                Debug.LogWarning("[Arena] Close the running mission/galaxy run before opening the combat arena.");
                return;
            }

            CloseFootArena();
            BuildArena();
            SpoofPlanetFlags(true);

            EnsureAudioManager(live);

            GroundCharacterController walker = GroundCharacterController.Instance;
            if (walker != null && walker.EnterFootModeForTest(arenaScene) == false)
            {
                Debug.LogWarning("[Arena] Could not enter foot mode.");
                return;
            }

            FootEnemyDirector.SuppressWildSpawns = true;
            HideMenu(true);
            SpawnArenaTusken(12f);
            Debug.Log("[Arena] Combat arena ready: WASD + Shift + Espacio, F desenfundar, V modo cuerpo a cuerpo (click = puño, T = traer tusken), rueda/1-2 armas.");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Arena] Setup failed: " + e.Message);
        }
    }

    // Stale arena stubs (e.g. from an interrupted session) break
    // SceneFunctions.GetScene, which returns an arbitrary match. Sweep by
    // marker (currentLocation "Arena"), never touching real runs.
    private static void SweepArenaLeftovers()
    {
        try
        {
            // Normal cleanup uses the root we created (or a name lookup after
            // a domain reload), avoiding a full-scene GameObject enumeration.
            if (arenaRoot == null)
                arenaRoot = GameObject.Find(ArenaRootName);

            if (arenaRoot != null)
                GameObject.Destroy(arenaRoot);

            arenaRoot = null;
            arenaScene = null;

            // Keep compatibility with arena stubs created by older versions,
            // which were not parented to the arena root. Scene components are
            // much rarer than GameObjects, so this stays a narrow scan.
            foreach (Scene sc in GameObject.FindObjectsByType<Scene>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (sc != null && sc.gameObject != null && sc.currentLocation == "Arena")
                    GameObject.Destroy(sc.gameObject);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Arena] Sweep failed: " + e.Message);
        }
    }

    public static void CloseFootArena()
    {
        try
        {
            GroundCharacterController walker = GroundCharacterController.Instance;
            if (walker != null && walker.IsActive)
            {
                try { walker.ExitFootMode(); }
                catch (Exception) { }
            }

            SweepArenaLeftovers();

            RestoreAudioListeners();
            RestoreAudioManagerScene();
            SpoofPlanetFlags(false);
            FootEnemyDirector.SuppressWildSpawns = false;
            HideMenu(false);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Arena] Close failed: " + e.Message);
        }
    }

    // Spawn one catalog tusken ahead of the player (repeatable for waves).
    public static void SpawnArenaTusken(float distance = 12f)
    {
        try
        {
            GroundCharacterController walker = GroundCharacterController.Instance;
            if (walker == null || walker.IsActive == false || walker.CharacterObject == null)
            {
                Debug.LogWarning("[Arena] Enter foot mode first (TestFootArena).");
                return;
            }

            Dictionary<string, EnemyType> defs = FootEnemyDirector.GetCatalog();
            if (defs == null || defs.ContainsKey("tusken_raider") == false)
            {
                Debug.LogWarning("[Arena] No tusken_raider in EnemyTypes.json.");
                return;
            }

            EnemyType def = defs["tusken_raider"];
            GameObject prefab = Resources.Load<GameObject>("objects/creatures/" + def.prefab);
            if (prefab == null)
            {
                Debug.LogWarning("[Arena] Tusken prefab missing: " + def.prefab);
                return;
            }

            Vector3 playerPos = walker.CharacterObject.transform.position;
            Vector3 facing = walker.CharacterObject.transform.forward;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.001f)
                facing = Vector3.forward;
            facing.Normalize();

            Vector3 spot = playerPos + facing * Math.Max(4f, distance);
            spot.y = playerPos.y + 0.5f;

            GameObject go = GameObject.Instantiate(prefab, spot, Quaternion.identity);
            go.name = "FootEnemy_TEST";

            Scene scene = arenaScene;
            if (scene != null)
                go.transform.SetParent(scene.transform, true);

            try { PlanetCreatures.SnapToGround(go, spot.y); }
            catch (Exception) { }

            FootEnemy enemy = FootEnemy.Setup(go, def);
            if (enemy == null)
            {
                GameObject.Destroy(go);
                return;
            }

            // Prefab-first: TuskenRaider already carries FootEnemyAI.
            // Setup keeps an EnsureAI legacy fallback, no AddComponent here.
            Debug.Log("[Arena] Tusken instanciado a " + distance + " m.");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Arena] Spawn failed: " + e.Message);
        }
    }

    private static void BuildArena()
    {
        GameObject root = new GameObject(ArenaRootName);
        arenaRoot = root;

        // Floor: Tile_-named planes so every Tile_* ground sampler works.
        for (int ix = -2; ix < 2; ix++)
        {
            for (int iz = -2; iz < 2; iz++)
            {
                GameObject tile = GameObject.CreatePrimitive(PrimitiveType.Plane);
                tile.name = "Tile_Arena_" + ix + "_" + iz;
                tile.transform.SetParent(root.transform, false);
                tile.transform.position = ArenaCenter + new Vector3(ix * TileSize + TileSize / 2f - TileSize, 0f, iz * TileSize + TileSize / 2f - TileSize);
                tile.transform.localScale = new Vector3(TileSize / 10f, 1f, TileSize / 10f);
            }
        }
        // Recenters the 4x4 grid exactly on ArenaCenter.
        foreach (Transform child in root.transform)
        {
            if (child != null && child.name.StartsWith("Tile_Arena_"))
                child.position += new Vector3(TileSize / 2f, 0f, TileSize / 2f);
        }

        // Invisible walls (colliders only) so nobody walks out sideways.
        AddWall(root, new Vector3(0f, WallHeight / 2f, -ArenaHalfSize), new Vector3(ArenaHalfSize * 2f + 2f, WallHeight, 1f));
        AddWall(root, new Vector3(0f, WallHeight / 2f, ArenaHalfSize), new Vector3(ArenaHalfSize * 2f + 2f, WallHeight, 1f));
        AddWall(root, new Vector3(-ArenaHalfSize, WallHeight / 2f, 0f), new Vector3(1f, WallHeight, ArenaHalfSize * 2f + 2f));
        AddWall(root, new Vector3(ArenaHalfSize, WallHeight / 2f, 0f), new Vector3(1f, WallHeight, ArenaHalfSize * 2f + 2f));

        // Stub scene + fake ship (foot entry only reads position/right).
        GameObject sceneGO = new GameObject("scene");
        sceneGO.transform.SetParent(root.transform, false);
        Scene scene = sceneGO.AddComponent<Scene>();
        arenaScene = scene;
        scene.currentLocation = "Arena";

        GameObject ship = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        ship.name = "ArenaShip";
        ship.transform.SetParent(root.transform, false);
        ship.transform.position = ArenaCenter + new Vector3(-20f, 1f, 0f);
        UnityEngine.Object.Destroy(ship.GetComponent<Collider>());
        scene.mainShip = ship;

        // Camera + OGCamera shell so the follow cam and the aim ray work.
        GameObject camGO = new GameObject("ArenaCamera");
        camGO.tag = "MainCamera";
        camGO.transform.SetParent(root.transform, false);
        Camera camera = camGO.AddComponent<Camera>();
        arenaAudioListener = camGO.AddComponent<AudioListener>();
        DisableOtherAudioListeners(arenaAudioListener);
        camera.farClipPlane = 5000f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.12f, 0.14f, 0.2f, 1f);
        camGO.transform.position = ArenaCenter + new Vector3(0f, 30f, -30f);
        camGO.transform.LookAt(ArenaCenter);

        OGCamera ogCamera = camGO.AddComponent<OGCamera>();
        ogCamera.mainCamera = camGO;

        // Plain daylight.
        GameObject sun = new GameObject("ArenaSun");
        sun.transform.SetParent(root.transform, false);
        Light light = sun.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
    }

    private static void AddWall(GameObject root, Vector3 localPos, Vector3 size)
    {
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "ArenaWall";
        wall.transform.SetParent(root.transform, false);
        wall.transform.position = ArenaCenter + localPos;
        wall.transform.localScale = size;

        Renderer renderer = wall.GetComponent<Renderer>();
        if (renderer != null)
            renderer.enabled = false;
    }

    // The arena runs on top of the menu scene. The button lists live under
    // MenuBar/MenuContent (NOT under menu_cg, which stays at alpha 1), so
    // they are deactivated directly; the fullscreen backdrops are faded via
    // their CanvasGroups. Menu music pauses while fighting. Everything is
    // restored on close.
    private static void EnsureAudioManager(Scene sceneToRestore)
    {
        try
        {
            // Reuse the game's manager instead of scanning all GameObjects,
            // destroying it, and synchronously reloading every audio asset.
            Audio manager = AudioFunctions.GetAudioManager();
            bool createdForArena = manager == null;
            if (manager == null)
            {
                // The arena uses lazy clip loading; creating it must not load
                // the full audio library in this frame.
                AudioFunctions.CreateAudioManager("none", false, false);
                manager = AudioFunctions.GetAudioManager();
            }

            if (manager != null)
            {
                if (audioSceneWasSaved == false)
                {
                    savedAudioScene = createdForArena ? sceneToRestore : manager.scene;
                    audioSceneWasSaved = true;
                }

                if (arenaScene != null)
                    manager.scene = arenaScene;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Arena] Audio manager failed: " + e.Message);
        }
    }

    private static void RestoreAudioManagerScene()
    {
        if (audioSceneWasSaved == false)
            return;

        try
        {
            Audio manager = AudioFunctions.GetAudioManager();
            if (manager != null)
                manager.scene = savedAudioScene;
        }
        catch (Exception) { }
        finally
        {
            savedAudioScene = null;
            audioSceneWasSaved = false;
        }
    }

    private static void DisableOtherAudioListeners(AudioListener keepEnabled)
    {
        savedAudioListeners.Clear();

        foreach (AudioListener listener in GameObject.FindObjectsByType<AudioListener>(
            FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (listener == null || listener == keepEnabled || listener.enabled == false)
                continue;

            savedAudioListeners.Add(listener);
            listener.enabled = false;
        }
    }

    private static void RestoreAudioListeners()
    {
        if (arenaAudioListener != null)
            arenaAudioListener.enabled = false;

        foreach (AudioListener listener in savedAudioListeners)
        {
            if (listener != null)
                listener.enabled = true;
        }

        savedAudioListeners.Clear();
        arenaAudioListener = null;
    }

    private static void HideMenu(bool hide)
    {
        try
        {
            MainMenu menu = MainMenuFunctions.GetMainMenu();
            if (menu == null)
                return;

            if (hide)
            {
                if (menuHidden)
                    return;

                savedMenuAlpha = AlphaOf(menu.menu_cg);
                savedBlackAlpha = AlphaOf(menu.background_black_cg);
                savedImageAlpha = AlphaOf(menu.background_image_cg);
                savedDisclaimerAlpha = AlphaOf(menu.disclaimer_cg);
                savedTitleAlpha = AlphaOf(menu.title_cg);
                savedLoadingAlpha = AlphaOf(menu.loadingScreen_cg);
                savedMenuBarActive = menu.MenuBar != null ? menu.MenuBar.activeSelf : true;
                savedMenuContentActive = menu.MenuContent != null ? menu.MenuContent.activeSelf : true;
                savedMusicPlaying = menu.musicAudioSoure != null && menu.musicAudioSoure.isPlaying;

                SetGroup(menu.menu_cg, 0f);
                SetGroup(menu.background_black_cg, 0f);
                SetGroup(menu.background_image_cg, 0f);
                SetGroup(menu.disclaimer_cg, 0f);
                SetGroup(menu.title_cg, 0f);
                SetGroup(menu.loadingScreen_cg, 0f);

                if (menu.MenuBar != null)
                    menu.MenuBar.SetActive(false);
                if (menu.MenuContent != null)
                    menu.MenuContent.SetActive(false);

                if (menu.musicAudioSoure != null && menu.musicAudioSoure.isPlaying)
                {
                    try { menu.musicAudioSoure.Pause(); }
                    catch (Exception) { }
                }

                menuHidden = true;
            }
            else if (menuHidden)
            {
                SetGroup(menu.menu_cg, savedMenuAlpha);
                SetGroup(menu.background_black_cg, savedBlackAlpha);
                SetGroup(menu.background_image_cg, savedImageAlpha);
                SetGroup(menu.disclaimer_cg, savedDisclaimerAlpha);
                SetGroup(menu.title_cg, savedTitleAlpha);
                SetGroup(menu.loadingScreen_cg, savedLoadingAlpha);

                if (menu.MenuBar != null)
                    menu.MenuBar.SetActive(savedMenuBarActive);
                if (menu.MenuContent != null)
                    menu.MenuContent.SetActive(savedMenuContentActive);

                if (menu.musicAudioSoure != null && savedMusicPlaying)
                {
                    try { menu.musicAudioSoure.UnPause(); }
                    catch (Exception) { }
                }

                menuHidden = false;
            }
        }
        catch (Exception) { }
    }

    private static float AlphaOf(CanvasGroup group)
    {
        return group != null ? group.alpha : 1f;
    }

    private static void SetGroup(CanvasGroup group, float alpha)
    {
        if (group == null)
            return;

        group.alpha = alpha;
        group.interactable = alpha > 0f;
        group.blocksRaycasts = alpha > 0f;
    }

    private static void SpoofPlanetFlags(bool on)
    {
        if (on)
        {
            savedIsOnPlanet = GalaxyPlanetEntry.IsOnPlanet;
            savedIsTransitioning = GalaxyPlanetEntry.IsTransitioning;
            savedIsLanded = GalaxyPlanetEntry.IsLanded;
            GalaxyPlanetEntry.IsOnPlanet = true;
            GalaxyPlanetEntry.IsTransitioning = false;
            GalaxyPlanetEntry.IsLanded = true;
        }
        else
        {
            GalaxyPlanetEntry.IsOnPlanet = savedIsOnPlanet;
            GalaxyPlanetEntry.IsTransitioning = savedIsTransitioning;
            GalaxyPlanetEntry.IsLanded = savedIsLanded;
        }
    }
}
