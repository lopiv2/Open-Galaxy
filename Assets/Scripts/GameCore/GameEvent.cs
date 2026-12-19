using System;

// H2 - Game Core. Minimal domain-event DTO. Plain fields only so JsonUtility
// can log/replay an event if needed; no UnityEngine.Object references.
[Serializable]
public class GameEvent
{
    public string eventId = "";
    public string detail = "";
    public float gameTime;
    public int tick;

    public GameEvent() { }

    public GameEvent(string eventId, string detail, float gameTime, int tick)
    {
        this.eventId = eventId ?? "";
        this.detail = detail ?? "";
        this.gameTime = gameTime;
        this.tick = tick;
    }
}
