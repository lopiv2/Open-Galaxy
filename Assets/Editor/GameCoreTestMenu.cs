// H2 - Game Core editor entry point for the dependency-free self test.
// Running it is a manual check; no play mode is required. Use the fully
// qualified attribute: the project has its own MenuItem DTO in Scripts/Menu.
public static class GameCoreTestMenu
{
    [UnityEditor.MenuItem("Tools/Open Galaxy/Test Game Core (H2)")]
    public static void RunSelfTests()
    {
        GameCoreSelfTest.RunAll();
    }

    [UnityEditor.MenuItem("Tools/Open Galaxy/Test Save Migration (H2)")]
    public static void RunSaveSelfTests()
    {
        GalaxySaveSelfTest.RunAll();
    }

    [UnityEditor.MenuItem("Tools/Open Galaxy/Test Vertical Slice (H1)")]
    public static void RunVerticalSliceSelfTests()
    {
        VerticalSliceSelfTest.RunAll();
    }
}
