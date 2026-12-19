using System;
using UnityEngine;

// H1 - Single facade for the vertical slice. Owns no static mutable game data:
// state lives in VerticalSliceSession, ticks come from GameCore, and RPG state
// is reached through the existing M01 APIs. Save integration uses one opaque
// string field in GalaxySaveData (no parallel file).
public static class VerticalSliceFunctions
{
    public const int SimulationIntervalTicks = 10;

    private static bool hooksInstalled;
    private static Action<GameEvent> tickHandler;
    private static Action<string> newGameHandler;
    private static Action<string> shipKilledHandler;

    public static VerticalSliceState State
    {
        get
        {
            VerticalSliceSession.Ensure();
            if (VerticalSliceSession.Instance == null)
                return null;
            VerticalSliceSession.Instance.State.Normalize();
            return VerticalSliceSession.Instance.State;
        }
    }

    public static void InstallHooks()
    {
        if (hooksInstalled)
            return;
        hooksInstalled = true;

        VerticalSliceSession.Ensure();
        tickHandler = OnTick;
        newGameHandler = OnNewGame;
        shipKilledHandler = OnShipKilled;

        GameSessionFunctions.Subscribe(GameEventId.Tick, tickHandler);
        RPGEventBus.Subscribe("new_game_started", newGameHandler);
        RPGEventBus.Subscribe("ship_killed", shipKilledHandler);
        InstallSaveHooks();

        // The market screen may be opened from the menu before launching a run,
        // so install the deterministic scenario once at bootstrap as well.
        ResetScenario(VerticalSliceState.DefaultSeed);
    }

    public static void InstallSaveHooks()
    {
        GalaxySaveManager.VerticalSliceSnapshotProvider = ExportSnapshotJson;
        GalaxySaveManager.VerticalSliceSnapshotConsumer = json => { ImportSnapshotJson(json); };
    }

    public static void ResetScenario(int seed = VerticalSliceState.DefaultSeed)
    {
        VerticalSliceState state = State;
        if (state == null)
            return;

        int safeSeed = seed == 0 ? VerticalSliceState.DefaultSeed : seed;
        state.scenarioId = VerticalSliceState.ScenarioId;
        state.seed = safeSeed;
        state.systemId = VerticalSliceState.DefaultSystemId;
        state.planetId = VerticalSliceState.DefaultPlanetId;
        state.stationId = VerticalSliceState.DefaultStationId;
        state.factionIds = new string[] { "rebel", "imperial" };
        state.simulationTicks = 0;
        state.lastEvent = "[ESCENARIO] Sistema minero de dos facciones listo (semilla " + safeSeed + ").";
        state.rng = new GameRng((uint)safeSeed);
        state.market = MarketFunctions.CreateInitialState(state.systemId, safeSeed);
        if (state.escort == null)
            state.escort = new EscortState();
        EscortFunctions.Generate(state.escort, safeSeed, state.rng);

        // Authored identities are seeded, so the scenario is byte-for-byte
        // reproducible without relying on random GUID generation.
        GameSessionFunctions.SeedStableId("system", state.systemId, "system:tatooine");
        GameSessionFunctions.SeedStableId("planet", state.planetId, "planet:tatooine");
        GameSessionFunctions.SeedStableId("station", state.stationId, "station:tosche_trade_post");
        GameSessionFunctions.SeedStableId("convoy", "mining_convoy", state.escort.convoyId);
        GameSessionFunctions.SeedStableId("threat", "pirate_interdiction", "threat:pirate:" + safeSeed);

        GameState core = GameSessionFunctions.State;
        core.seed = safeSeed;
        core.currentPlanetId = state.planetId;
        GameSessionFunctions.EnterSystem(state.systemId);
        GameSessionFunctions.SetFlag("vertical_slice_installed", true);
        GameSessionFunctions.Emit(GameEventId.MissionStateChanged, "offered|" + state.escort.questId);
        Log(state.lastEvent);
    }

    public static void OpenTradeScreen()
    {
        VerticalSliceScreen.Open();
    }

    public static void SetLastEvent(string message)
    {
        VerticalSliceState state = State;
        if (state != null)
            state.lastEvent = message ?? "";
    }

    public static string ExportSnapshotJson()
    {
        VerticalSliceState state = State;
        if (state == null)
            return "";
        return JsonUtility.ToJson(state, true);
    }

    public static bool ImportSnapshotJson(string json)
    {
        if (string.IsNullOrEmpty(json))
            return false;

        VerticalSliceState parsed;
        try { parsed = JsonUtility.FromJson<VerticalSliceState>(json); }
        catch (Exception) { return false; }

        if (parsed == null || parsed.version != VerticalSliceState.Version)
            return false;

        VerticalSliceSession.Ensure();
        if (VerticalSliceSession.Instance == null)
            return false;

        // Overwrite in place: holders of State keep the same root instance.
        try { JsonUtility.FromJsonOverwrite(json, VerticalSliceSession.Instance.State); }
        catch (Exception e)
        {
            Debug.LogWarning("[VerticalSlice] Load failed: " + e.Message);
            return false;
        }

        VerticalSliceSession.Instance.State.Normalize();
        return true;
    }

    private static void OnTick(GameEvent evt)
    {
        VerticalSliceState state = State;
        if (state == null || evt == null)
            return;

        state.simulationTicks++;
        if (state.simulationTicks % SimulationIntervalTicks != 0)
            return;

        if (state.market != null)
            state.market.SimulationStep();
        EscortFunctions.Tick();

        EscortState escort = state.escort;
        string status = escort == null ? "-" : escort.state;
        SetLastEvent("[CICLO " + state.simulationTicks + "] Seguridad " +
            (state.market == null ? 0 : state.market.safety) + "% — escolta: " + status);
    }

    private static void OnNewGame(string payload)
    {
        ResetScenario(VerticalSliceState.DefaultSeed);
    }

    private static void OnShipKilled(string payload)
    {
        EscortFunctions.OnShipKilled(payload);
    }

    private static void Log(string message)
    {
        try { HudFunctions.AddToMissionLog(message); }
        catch (Exception) { }
    }
}
