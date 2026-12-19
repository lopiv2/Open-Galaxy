using UnityEngine;

// H2/H1 - Guardado versionado. Dependency-free checks for the v1 -> v5 migration
// and for the opaque snapshots embedded in GalaxySaveData. No disk access and
// no play mode required; follows the existing *TestTool convention.
public static class GalaxySaveSelfTest
{
    private static int failures;

    public static bool RunAll()
    {
        failures = 0;
        TestV1Migration();
        TestContextMigration();
        TestSnapshotInSave();
        TestSaveContextRoundTrip();
        TestBackupChain();
        bool ok = failures == 0;
        Debug.Log("[GalaxySave] H2 self-tests " + (ok ? "PASSED" : "FAILED (" + failures + ")"));
        return ok;
    }

    private static void Check(bool condition, string message)
    {
        if (condition)
            return;
        failures++;
        Debug.LogError("[GalaxySave] FAIL: " + message);
    }

    private static void TestV1Migration()
    {
        GalaxySaveData old = new GalaxySaveData();
        old.version = 1;
        old.rpgJson = null;
        old.gameCoreJson = null;
        old.verticalSliceJson = null;
        old.weapons = null;
        old.unlockedWeapons = null;
        old.visitedPois = null;
        old.vehicles = null;

        GalaxySaveManager.MigrateForTest(old);

        Check(old.version == GalaxySaveManager.CurrentVersion, "migration must reach the current version");
        Check(old.rpgJson == "" && old.gameCoreJson == "" && old.verticalSliceJson == "",
            "missing opaque sections must normalize to empty strings");
        Check(old.weapons != null && old.unlockedWeapons != null && old.visitedPois != null && old.vehicles != null,
            "missing arrays must normalize to empty arrays");
        Check(!string.IsNullOrEmpty(old.savedAt), "migration must stamp savedAt");
    }

    private static void TestContextMigration()
    {
        GalaxySaveData landed = new GalaxySaveData();
        landed.version = 4;
        landed.shipLanded = true;
        landed.onFoot = false;
        GalaxySaveManager.MigrateForTest(landed);
        Check(landed.version == GalaxySaveManager.CurrentVersion && landed.onPlanet,
            "v4 landed-ship save must migrate to onPlanet");

        GalaxySaveData foot = new GalaxySaveData();
        foot.version = 4;
        foot.shipLanded = false;
        foot.onFoot = true;
        GalaxySaveManager.MigrateForTest(foot);
        Check(foot.onPlanet, "v4 on-foot save must migrate to onPlanet");

        GalaxySaveData space = new GalaxySaveData();
        space.version = 4;
        space.shipLanded = false;
        space.onFoot = false;
        GalaxySaveManager.MigrateForTest(space);
        Check(space.version == GalaxySaveManager.CurrentVersion && space.onPlanet == false,
            "v4 space save must stay out of the planet atmosphere");
    }

    private static void TestSaveContextRoundTrip()
    {
        GalaxySaveData data = new GalaxySaveData();
        data.onPlanet = true;
        data.onFoot = true;
        data.shipLanded = true;
        data.characterPosition = new Vector3(12f, 3f, -4f);
        data.characterYaw = 45f;

        GalaxySaveData loaded = JsonUtility.FromJson<GalaxySaveData>(JsonUtility.ToJson(data, true));
        Check(loaded.onPlanet && loaded.onFoot && loaded.shipLanded,
            "save context flags must survive JSON round-trip");
        Check(loaded.characterPosition == data.characterPosition && Mathf.Approximately(loaded.characterYaw, 45f),
            "on-foot position/yaw must survive JSON round-trip");
    }

    private static void TestSnapshotInSave()
    {
        GameState state = new GameState();
        state.currentSystemId = "sector-1";
        state.SetFlag("convoy_saved", true);
        string stableId = state.ResolveStableId("fleet", "convoy-1");
        GameClock clock = new GameClock();
        clock.Advance(2f);

        VerticalSliceState slice = new VerticalSliceState();
        slice.seed = 4242;
        slice.lastEvent = "escort saved";

        GalaxySaveData data = new GalaxySaveData();
        data.gameCoreJson = JsonUtility.ToJson(GameCoreSnapshot.Capture(state, clock), true);
        data.verticalSliceJson = JsonUtility.ToJson(slice, true);
        GalaxySaveData loaded = JsonUtility.FromJson<GalaxySaveData>(JsonUtility.ToJson(data, true));
        GameCoreSnapshot snap = JsonUtility.FromJson<GameCoreSnapshot>(loaded.gameCoreJson);

        GameState restoredState = new GameState();
        GameClock restoredClock = new GameClock();
        snap.ApplyTo(restoredState, restoredClock);

        Check(restoredState.currentSystemId == "sector-1" && restoredState.HasFlag("convoy_saved") && restoredClock.tick == 2,
            "GameCore snapshot must survive the GalaxySaveData JSON round-trip");
        Check(restoredState.FindStableId("fleet", "convoy-1") == stableId,
            "stable entity ids must survive the GalaxySaveData JSON round-trip");

        VerticalSliceState loadedSlice = JsonUtility.FromJson<VerticalSliceState>(loaded.verticalSliceJson);
        Check(loadedSlice != null && loadedSlice.seed == 4242 && loadedSlice.lastEvent == "escort saved",
            "vertical slice snapshot must survive the GalaxySaveData JSON round-trip");
    }

    private static void TestBackupChain()
    {
        string[] files = GalaxySaveManager.SaveFileChain("slot1.json");
        Check(files.Length == 3 &&
              files[0] == "slot1.json" &&
              files[1] == "slot1.json" + GalaxySaveManager.BackupSuffix &&
              files[2] == "slot1.json" + GalaxySaveManager.Backup2Suffix,
            "backup rotation must expose main + two ordered fallbacks");
    }
}
