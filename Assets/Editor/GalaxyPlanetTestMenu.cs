#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class GalaxyPlanetTestMenu
{
    private const string StartTestOnPlayKey = "OpenGalaxy.StartPlanetTestOnPlay";
    private const string StartFootTestOnPlayKey = "OpenGalaxy.StartFootTestOnPlay";
    private const string StartArenaTestOnPlayKey = "OpenGalaxy.StartArenaTestOnPlay";
    private const string StartArenaTimeKey = "OpenGalaxy.StartArenaTime";
    private const string StartPlanetKey = "OpenGalaxy.StartPlanetTestPlanet";
    private static int readyTicks;

    static GalaxyPlanetTestMenu()
    {
        EditorApplication.update -= RunWhenReady;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

        if (SessionState.GetBool(StartTestOnPlayKey, false) || SessionState.GetBool(StartFootTestOnPlayKey, false) || SessionState.GetBool(StartArenaTestOnPlayKey, false))
        {
            EditorApplication.update += RunWhenReady;
        }
    }

    [UnityEditor.MenuItem("Tools/Open Galaxy/Test X-Wing en Tatooine (planeta)")]
    private static void RunTest()
    {
        TestPlanetInEditor(GalaxyPlanetTestTool.TestPlanet, false);
    }

    [UnityEditor.MenuItem("Tools/Open Galaxy/Test a pie en Tatooine (aterrizado)")]
    private static void RunFootTest()
    {
        TestPlanetInEditor(GalaxyPlanetTestTool.TestPlanet, true);
    }

    [UnityEditor.MenuItem("Tools/Open Galaxy/Test X-Wing en Endor (planeta)")]
    private static void RunEndorTest()
    {
        TestPlanetInEditor("Endor", false);
    }

    [UnityEditor.MenuItem("Tools/Open Galaxy/Test a pie en Endor (aterrizado)")]
    private static void RunEndorFootTest()
    {
        TestPlanetInEditor("Endor", true);
    }

    [UnityEditor.MenuItem("Tools/Open Galaxy/Test combate a pie (arena)")]
    private static void RunArenaTest()
    {
        TestArenaInEditor();
    }

    // Entry point for other editor windows (e.g. terrain preview): tests the
    // descent on any planet, entering Play mode first if needed.
    public static void TestPlanetInEditor(string planet, bool footTest)
    {
        if (string.IsNullOrEmpty(planet))
            planet = GalaxyPlanetTestTool.TestPlanet;

        if (EditorApplication.isPlaying)
        {
            if (footTest)
                GalaxyPlanetTestTool.TestOnFootPlanet(planet);
            else
                GalaxyPlanetTestTool.TestAwingPlanet(planet);
            return;
        }

        SessionState.SetString(StartPlanetKey, planet);
        ArmAndPlay(footTest);
    }

    // Foot combat arena (no planet): enters Play mode first if needed.
    public static void TestArenaInEditor()
    {
        if (EditorApplication.isPlaying)
        {
            FootCombatArenaTool.TestFootArena();
            return;
        }

        SessionState.SetBool(StartArenaTestOnPlayKey, true);
        SessionState.SetFloat(StartArenaTimeKey, (float)EditorApplication.timeSinceStartup);
        ArmAndPlay(false);
        SessionState.SetBool(StartTestOnPlayKey, false);
        SessionState.SetBool(StartFootTestOnPlayKey, false);
    }

    private static void ArmAndPlay(bool footTest)
    {
        SessionState.SetBool(StartTestOnPlayKey, !footTest);
        SessionState.SetBool(StartFootTestOnPlayKey, footTest);
        readyTicks = 0;
        EditorApplication.update -= RunWhenReady;
        EditorApplication.update += RunWhenReady;
        EditorApplication.isPlaying = true;
    }

    private static void RunWhenReady()
    {
        bool startTest = SessionState.GetBool(StartTestOnPlayKey, false);
        bool startFootTest = SessionState.GetBool(StartFootTestOnPlayKey, false);
        bool startArenaTest = SessionState.GetBool(StartArenaTestOnPlayKey, false);

        if (startTest == false && startFootTest == false && startArenaTest == false)
        {
            EditorApplication.update -= RunWhenReady;
            return;
        }

        if (!EditorApplication.isPlaying)
        {
            return;
        }

        readyTicks++;
        if (readyTicks < 5) return;

        // Espera a que el menu principal exista antes de lanzar el test.
        MainMenu bootingMenu = Object.FindAnyObjectByType<MainMenu>();

        if (bootingMenu == null)
        {
            if (readyTicks > 600)
            {
                SessionState.SetBool(StartTestOnPlayKey, false);
                SessionState.SetBool(StartFootTestOnPlayKey, false);
                SessionState.SetBool(StartArenaTestOnPlayKey, false);
                EditorApplication.update -= RunWhenReady;
                Debug.LogWarning("[PlanetTest] MainMenu no encontrado, test cancelado.");
            }
            return;
        }

        // La arena se abre justo cuando el menu esta listo (tras la intro de
        // disclaimer/titulo), no al arrancar la app: si no, la intro la tapa.
        if (startArenaTest == true && MenuReadyForArena(bootingMenu) == false)
        {
            float armedAt = SessionState.GetFloat(StartArenaTimeKey, 0f);

            if (armedAt <= 0f)
            {
                SessionState.SetFloat(StartArenaTimeKey, (float)EditorApplication.timeSinceStartup);
                return;
            }

            if ((float)EditorApplication.timeSinceStartup - armedAt > 180f)
            {
                SessionState.SetBool(StartArenaTestOnPlayKey, false);
                SessionState.SetFloat(StartArenaTimeKey, 0f);
                EditorApplication.update -= RunWhenReady;
                Debug.LogWarning("[Arena] Menu no estuvo listo, test cancelado.");
            }

            return;
        }

        SessionState.SetBool(StartTestOnPlayKey, false);
        SessionState.SetBool(StartFootTestOnPlayKey, false);
        SessionState.SetBool(StartArenaTestOnPlayKey, false);
        SessionState.SetFloat(StartArenaTimeKey, 0f);
        EditorApplication.update -= RunWhenReady;

        if (startArenaTest == true)
        {
            FootCombatArenaTool.TestFootArena();
            return;
        }

        string planet = SessionState.GetString(StartPlanetKey, GalaxyPlanetTestTool.TestPlanet);
        if (string.IsNullOrEmpty(planet))
            planet = GalaxyPlanetTestTool.TestPlanet;

        if (startFootTest == true)
        {
            GalaxyPlanetTestTool.TestOnFootPlanet(planet);
        }
        else
        {
            GalaxyPlanetTestTool.TestAwingPlanet(planet);
        }
    }

    // El menu esta listo cuando su propio CanvasGroup ya es visible y la
    // intro (disclaimer/titulo) se ha desvanecido: la arena entra justo
    // antes de que el menu aparezca, nunca durante las letras iniciales.
    private static bool MenuReadyForArena(MainMenu mainMenu)
    {
        try
        {
            if (mainMenu == null || mainMenu.menu_cg == null)
                return false;

            if (mainMenu.menu_cg.alpha < 0.5f)
                return false;

            if (mainMenu.disclaimer_cg != null && mainMenu.disclaimer_cg.alpha > 0.5f)
                return false;

            if (mainMenu.title_cg != null && mainMenu.title_cg.alpha > 0.5f)
                return false;

            return true;
        }
        catch (System.Exception)
        {
            return false;
        }
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.SetBool(StartTestOnPlayKey, false);
            SessionState.SetBool(StartFootTestOnPlayKey, false);
            SessionState.SetBool(StartArenaTestOnPlayKey, false);
            SessionState.SetFloat(StartArenaTimeKey, 0f);
            SessionState.SetString(StartPlanetKey, GalaxyPlanetTestTool.TestPlanet);
            EditorApplication.update -= RunWhenReady;
        }
    }
}
#endif
