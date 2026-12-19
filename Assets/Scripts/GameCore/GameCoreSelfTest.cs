using UnityEngine;

// H2 - Game Core dependency-free self test. The repo has no test assembly yet
// (NUnit coverage is scheduled for M12), so this follows the existing
// *TestTool convention: pure logic checks, no scene/play-mode requirements.
// Run from Tools/Open Galaxy/Test Game Core (H2) or call RunAll() directly.
public static class GameCoreSelfTest
{
    private static int failures;

    public static bool RunAll()
    {
        failures = 0;
        TestClockPause();
        TestClockScaleAndTicks();
        TestClockOfflinePolicy();
        TestStateArrays();
        TestStableIds();
        TestEventBusOrderAndIsolation();
        TestSnapshotRoundTrip();

        bool ok = failures == 0;
        Debug.Log("[GameCore] H2 self-tests " + (ok ? "PASSED" : "FAILED (" + failures + ")"));
        return ok;
    }

    private static void Check(bool condition, string message)
    {
        if (condition)
            return;
        failures++;
        Debug.LogError("[GameCore] FAIL: " + message);
    }

    private static void TestClockPause()
    {
        GameClock clock = new GameClock();
        clock.SetPaused(true);
        Check(clock.Advance(10f) == 0, "paused clock must not produce ticks");
        Check(Mathf.Approximately(clock.gameTimeSeconds, 0f), "paused clock must not advance game time");
        clock.SetPaused(false);
        Check(Mathf.Approximately(clock.gameTimeSeconds, 0f), "unpausing must not replay lost time");
    }

    private static void TestClockScaleAndTicks()
    {
        GameClock clock = new GameClock();
        clock.Configure(2f);
        Check(clock.Advance(0.5f) == 1, "0.5s at x2 must produce one tick");
        Check(Mathf.Approximately(clock.gameTimeSeconds, 1f), "0.5s at x2 must add 1 game second");
        Check(clock.Advance(0.5f) == 1 && clock.tick == 2, "ticks must accumulate in stable order");
        clock.Configure(0f);
        Check(Mathf.Approximately(clock.timeScale, 1f), "non-positive scale must fall back to 1");
    }

    private static void TestClockOfflinePolicy()
    {
        GameClock clock = new GameClock();
        Check(Mathf.Approximately(clock.AdvanceOffline(100f, false), 0f), "offline advance must be opt-in");
        float advanced = clock.AdvanceOffline(100000f, true);
        Check(Mathf.Approximately(advanced, GameClock.MaxOfflineAdvanceSeconds), "offline advance must be capped");
        Check(clock.tick == (int)(GameClock.MaxOfflineAdvanceSeconds / GameClock.DefaultTickIntervalSeconds),
            "offline ticks must match the capped advance");
    }

    private static void TestStateArrays()
    {
        GameState state = new GameState();
        state.SetFlag("scouted", true);
        state.SetFlag("SCOUTED", true);
        Check(state.HasFlag("scouted") && state.flags.Length == 1, "flags must be unique and case-insensitive");
        state.SetFlag("scouted", false);
        Check(!state.HasFlag("scouted") && state.flags.Length == 0, "clearing a flag must remove it");
        state.MarkSystemVisited("sector-1");
        state.MarkSystemVisited("sector-1");
        Check(state.HasVisitedSystem("SECTOR-1") && state.visitedSystems.Length == 1,
            "visited systems must be unique and case-insensitive");
    }

    private static void TestStableIds()
    {
        GameState state = new GameState();
        string first = state.ResolveStableId("fleet", "convoy-alpha");
        string again = state.ResolveStableId("fleet", "CONVOY-ALPHA");
        string other = state.ResolveStableId("fleet", "convoy-beta");

        Check(first == again && string.IsNullOrEmpty(first) == false,
            "stable ids must be idempotent and case-insensitive");
        Check(first != other, "different entities must get different stable ids");
        Check(state.FindStableId("fleet", "convoy-alpha") == first,
            "stable ids must be discoverable without creating a new one");

        const string seededId = "station:trade-hub";
        Check(state.SeedStableId("station", "trade-hub", seededId) == seededId &&
              state.ResolveStableId("station", "trade-hub") == seededId,
            "authored ids must be seedable and idempotent");

        string json = JsonUtility.ToJson(state, true);
        GameState loaded = JsonUtility.FromJson<GameState>(json);
        loaded.Normalize();
        Check(loaded.FindStableId("fleet", "convoy-alpha") == first,
            "stable ids must survive the GameState JSON round-trip");
    }

    private static void TestEventBusOrderAndIsolation()
    {
        GameEventBus bus = new GameEventBus();
        string order = "";
        System.Action<GameEvent> a = e => order += "a" + e.tick + ";";
        System.Action<GameEvent> b = e => order += "b;";
        bus.Subscribe(GameEventId.TradeCompleted, a);
        bus.Subscribe(GameEventId.TradeCompleted, b);
        bus.Subscribe(GameEventId.TradeCompleted, a);
        bus.Emit(GameEventId.TradeCompleted, "mineral", 12.5f, 7);
        Check(order == "a7;b;", "handlers must run once, in subscription order");

        bus.Unsubscribe(GameEventId.TradeCompleted, a);
        order = "";
        bus.Emit(GameEventId.TradeCompleted, "mineral", 12.5f, 8);
        Check(order == "b;", "unsubscribe must remove the handler");

        bus.Clear();
        order = "";
        bus.Emit(GameEventId.TradeCompleted, "mineral", 12.5f, 9);
        Check(order == "", "Clear must drop every handler");
    }

    private static void TestSnapshotRoundTrip()
    {
        GameState state = new GameState();
        state.sessionId = "test";
        state.seed = 42;
        state.SetFlag("trade_open", true);
        GameClock clock = new GameClock();
        clock.Configure(3f);
        clock.Advance(2f);

        string json = JsonUtility.ToJson(GameCoreSnapshot.Capture(state, clock), true);
        GameCoreSnapshot loaded = JsonUtility.FromJson<GameCoreSnapshot>(json);
        GameState restoredState = new GameState();
        GameClock restoredClock = new GameClock();
        loaded.ApplyTo(restoredState, restoredClock);

        Check(restoredState.sessionId == "test" && restoredState.seed == 42 && restoredState.HasFlag("trade_open"),
            "snapshot must restore all state fields");
        Check(Mathf.Approximately(restoredClock.gameTimeSeconds, 6f) && restoredClock.tick == 6 &&
              Mathf.Approximately(restoredClock.timeScale, 3f), "snapshot must restore clock fields");
    }
}
