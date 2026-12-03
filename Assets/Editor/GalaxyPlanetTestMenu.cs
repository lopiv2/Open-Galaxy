#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class GalaxyPlanetTestMenu
{
    private const string StartTestOnPlayKey = "OpenGalaxy.StartPlanetTestOnPlay";
    private const string StartFootTestOnPlayKey = "OpenGalaxy.StartFootTestOnPlay";
    private const string StartPlanetKey = "OpenGalaxy.StartPlanetTestPlanet";
    private static int readyTicks;

    static GalaxyPlanetTestMenu()
    {
        EditorApplication.update -= RunWhenReady;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

        if (SessionState.GetBool(StartTestOnPlayKey, false) || SessionState.GetBool(StartFootTestOnPlayKey, false))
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

        if (startTest == false && startFootTest == false)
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
        if (Object.FindAnyObjectByType<MainMenu>() == null)
        {
            if (readyTicks > 600)
            {
                SessionState.SetBool(StartTestOnPlayKey, false);
                SessionState.SetBool(StartFootTestOnPlayKey, false);
                EditorApplication.update -= RunWhenReady;
                Debug.LogWarning("[PlanetTest] MainMenu no encontrado, test cancelado.");
            }
            return;
        }

        SessionState.SetBool(StartTestOnPlayKey, false);
        SessionState.SetBool(StartFootTestOnPlayKey, false);
        EditorApplication.update -= RunWhenReady;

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

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.SetBool(StartTestOnPlayKey, false);
            SessionState.SetBool(StartFootTestOnPlayKey, false);
            SessionState.SetString(StartPlanetKey, GalaxyPlanetTestTool.TestPlanet);
            EditorApplication.update -= RunWhenReady;
        }
    }
}
#endif
