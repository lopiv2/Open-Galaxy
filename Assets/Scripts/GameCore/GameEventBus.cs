using System;
using System.Collections.Generic;

// H2 - Game Core. Instance-owned event bus: the only owner is GameSession, so
// no new static global is introduced. Mirrors RPGEventBus semantics:
// snake_case ids, string detail, snapshot iteration, and handlers that can
// never break the emitter. Main thread only.
public sealed class GameEventBus
{
    private readonly Dictionary<string, List<Action<GameEvent>>> handlers =
        new Dictionary<string, List<Action<GameEvent>>>(StringComparer.OrdinalIgnoreCase);

    public void Subscribe(string eventName, Action<GameEvent> handler)
    {
        if (string.IsNullOrEmpty(eventName) || handler == null)
            return;

        List<Action<GameEvent>> list;
        if (handlers.TryGetValue(eventName, out list) == false)
        {
            list = new List<Action<GameEvent>>();
            handlers[eventName] = list;
        }

        if (list.Contains(handler) == false)
            list.Add(handler);
    }

    public void Unsubscribe(string eventName, Action<GameEvent> handler)
    {
        if (string.IsNullOrEmpty(eventName) || handler == null)
            return;

        List<Action<GameEvent>> list;
        if (handlers.TryGetValue(eventName, out list))
            list.Remove(handler);
    }

    public void Emit(string eventName, string detail, float gameTime, int tick)
    {
        if (string.IsNullOrEmpty(eventName))
            return;

        List<Action<GameEvent>> list;
        if (handlers.TryGetValue(eventName, out list) == false || list == null)
            return;

        // Snapshot: handlers may subscribe/unsubscribe while an event is emitted.
        GameEvent evt = new GameEvent(eventName, detail, gameTime, tick);
        Action<GameEvent>[] snapshot = list.ToArray();
        foreach (Action<GameEvent> handler in snapshot)
        {
            try
            {
                if (handler != null)
                    handler(evt);
            }
            catch (Exception)
            {
                // A bad handler must never break gameplay. Handlers log themselves.
            }
        }
    }

    public void Clear()
    {
        handlers.Clear();
    }
}
