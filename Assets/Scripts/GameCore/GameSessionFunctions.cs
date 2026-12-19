using System;
using UnityEngine;

// H2 - Game Core facade. This is the only new global entry point: systems call
// these helpers and never cache static references to state. Save integration
// uses ExportSnapshotJson/ImportSnapshotJson (called by the H2 guardado card),
// so GameCore does not reference GalaxySaveData or the RPG layer.
public static class GameSessionFunctions
{
    public static void Ensure()
    {
        GameSession.Ensure();
    }

    public static void Shutdown()
    {
        GameSession.Shutdown();
    }

    public static GameSession Session
    {
        get
        {
            GameSession.Ensure();
            return GameSession.Current;
        }
    }

    public static GameState State
    {
        get { return Session.State; }
    }

    public static GameClock Clock
    {
        get { return Session.Clock; }
    }

    public static void Subscribe(string eventId, Action<GameEvent> handler)
    {
        Session.Events.Subscribe(eventId, handler);
    }

    public static void Unsubscribe(string eventId, Action<GameEvent> handler)
    {
        Session.Events.Unsubscribe(eventId, handler);
    }

    public static void Emit(string eventId, string detail = "")
    {
        GameSession session = Session;
        session.Events.Emit(eventId, detail, session.Clock.gameTimeSeconds, session.Clock.tick);
    }

    public static void SetPaused(bool paused)
    {
        GameSession session = Session;
        bool wasPaused = session.Clock.paused;
        session.Clock.SetPaused(paused);
        if (wasPaused == paused)
            return;

        session.Events.Emit(paused ? GameEventId.ClockPaused : GameEventId.ClockResumed,
            "", session.Clock.gameTimeSeconds, session.Clock.tick);
    }

    public static float AdvanceOffline(float seconds, bool allow)
    {
        GameSession session = Session;
        float advanced = session.Clock.AdvanceOffline(seconds, allow);
        if (advanced > 0f)
        {
            session.Events.Emit(GameEventId.OfflineAdvanced, advanced.ToString("0.##"),
                session.Clock.gameTimeSeconds, session.Clock.tick);
        }
        return advanced;
    }

    public static void EnterSystem(string systemId)
    {
        if (string.IsNullOrEmpty(systemId))
            return;

        GameState state = State;
        state.currentSystemId = systemId;
        state.MarkSystemVisited(systemId);
        Emit(GameEventId.PlayerEnteredSystem, systemId);
    }

    public static void SetFlag(string flag, bool value)
    {
        State.SetFlag(flag, value);
    }

    public static bool HasFlag(string flag)
    {
        return State.HasFlag(flag);
    }

    // H2: stable identity facade. Persistent gameplay data stores the returned
    // string id, never a direct UnityEngine.Object reference.
    public static string ResolveStableId(string kind, string key)
    {
        return State.ResolveStableId(kind, key);
    }

    public static string SeedStableId(string kind, string key, string id)
    {
        return State.SeedStableId(kind, key, id);
    }

    public static string FindStableId(string kind, string key)
    {
        return State.FindStableId(kind, key);
    }

    public static string ExportSnapshotJson()
    {
        GameSession session = Session;
        GameCoreSnapshot snap = GameCoreSnapshot.Capture(session.State, session.Clock);
        return JsonUtility.ToJson(snap, true);
    }

    public static bool ImportSnapshotJson(string json)
    {
        if (string.IsNullOrEmpty(json))
            return false;

        GameCoreSnapshot snap;
        try
        {
            snap = JsonUtility.FromJson<GameCoreSnapshot>(json);
        }
        catch (Exception)
        {
            return false;
        }

        if (snap == null || snap.version != GameCoreSnapshot.CurrentVersion)
            return false;

        GameSession session = Session;
        snap.ApplyTo(session.State, session.Clock);
        session.Events.Emit(GameEventId.StateRestored, "", session.Clock.gameTimeSeconds, session.Clock.tick);
        return true;
    }
}
