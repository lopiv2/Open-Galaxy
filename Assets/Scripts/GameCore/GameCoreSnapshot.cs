using System;

// H2 - Game Core. Opaque snapshot for save integration. The H2 guardado card
// will embed the JSON as one field of GalaxySaveData (like rpgJson), never a
// parallel save file. ApplyTo copies fields instead of replacing references so
// existing holders of GameState/GameClock stay valid.
[Serializable]
public class GameCoreSnapshot
{
    public const int CurrentVersion = 1;

    public int version = CurrentVersion;
    public GameState state;
    public float gameTimeSeconds;
    public int clockTick;
    public float timeScale = 1f;
    public bool paused;

    public static GameCoreSnapshot Capture(GameState state, GameClock clock)
    {
        GameCoreSnapshot snap = new GameCoreSnapshot();
        snap.state = state;
        snap.gameTimeSeconds = clock.gameTimeSeconds;
        snap.clockTick = clock.tick;
        snap.timeScale = clock.timeScale;
        snap.paused = clock.paused;
        return snap;
    }

    public void ApplyTo(GameState state, GameClock clock)
    {
        if (state == null || clock == null || version != CurrentVersion)
            return;

        if (this.state != null)
        {
            state.version = this.state.version;
            state.sessionId = this.state.sessionId ?? "";
            state.seed = this.state.seed;
            state.currentSystemId = this.state.currentSystemId ?? "";
            state.currentPlanetId = this.state.currentPlanetId ?? "";
            state.onFoot = this.state.onFoot;
            state.visitedSystems = this.state.visitedSystems ?? new string[0];
            state.flags = this.state.flags ?? new string[0];
            state.idRegistry = this.state.idRegistry ?? new GameIdRegistry();
        }

        state.Normalize();
        clock.Restore(gameTimeSeconds, clockTick, timeScale, paused);
    }
}
