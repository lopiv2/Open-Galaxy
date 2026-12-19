using System;

// H2 - Game Core. Pure C# clock: no scene/UI/UnityEngine.Object references.
// Frame time and simulation time are separated: Update() feeds real frame
// deltas into Advance(), which accumulates game seconds and produces fixed-step
// ticks in a stable order. Pause and scale are explicit, so mission coroutines
// toggling Time.timeScale (messages/hyperspace) do not freeze the world clock.
// Offline advance is opt-in and capped; default policy is no offline simulation
// until balance is validated (see H2 guardado versionado).
[Serializable]
public class GameClock
{
    public const float DefaultTickIntervalSeconds = 1f;
    public const int MaxTicksPerAdvance = 64;
    public const float MaxOfflineAdvanceSeconds = 8f * 60f * 60f;

    public float gameTimeSeconds;
    public int tick;
    public float timeScale = 1f;
    public bool paused;

    // Not serialized: derived from the accumulated game time, reset on Restore.
    [NonSerialized] private float tickAccumulator;

    public void Configure(float scale)
    {
        timeScale = scale > 0f ? scale : 1f;
    }

    public void SetPaused(bool value)
    {
        paused = value;
    }

    // Returns how many fixed simulation ticks were produced this frame.
    public int Advance(float frameDeltaSeconds)
    {
        if (paused || frameDeltaSeconds <= 0f)
            return 0;

        float gameDelta = frameDeltaSeconds * timeScale;
        gameTimeSeconds += gameDelta;
        tickAccumulator += gameDelta;

        int produced = 0;
        while (tickAccumulator >= DefaultTickIntervalSeconds && produced < MaxTicksPerAdvance)
        {
            tickAccumulator -= DefaultTickIntervalSeconds;
            tick++;
            produced++;
        }

        // Do not carry a huge tick debt across frames after a long stall.
        if (tickAccumulator >= DefaultTickIntervalSeconds)
            tickAccumulator = 0f;

        return produced;
    }

    // Opt-in: default policy is NO offline simulation. Updates clock + tick
    // counter only; emits no per-tick gameplay events (systems reconcile later).
    public float AdvanceOffline(float seconds, bool allow)
    {
        if (allow == false || seconds <= 0f)
            return 0f;

        float advanced = seconds > MaxOfflineAdvanceSeconds ? MaxOfflineAdvanceSeconds : seconds;
        gameTimeSeconds += advanced;
        tick += (int)(advanced / DefaultTickIntervalSeconds);
        return advanced;
    }

    public void Restore(float savedGameTime, int savedTick, float savedScale, bool savedPaused)
    {
        gameTimeSeconds = savedGameTime;
        tick = savedTick;
        timeScale = savedScale > 0f ? savedScale : 1f;
        paused = savedPaused;
        tickAccumulator = 0f;
    }
}
