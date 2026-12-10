using System;
using System.Collections.Generic;

// M01 - RPG Core. Minimal static event bus so gameplay systems (Galaxy,
// Ships, Missions) can notify the RPG layer without depending on it.
// Direction is always gameplay -> RPG: emitters only need this one class,
// handlers (Progression, UI, saves) subscribe when the RPG bootstrap runs.
// If nobody subscribed, Emit is a harmless no-op. Main thread only.
public static class RPGEventBus
{
    // Gameplay -> RPG events (M01). Payloads are plain strings on purpose:
    // - "poi_visited"     -> poi display name
    // - "ship_killed"     -> "shipClass|shipType" (only when the victim was fighting the player)
    // - "xp_gained"       -> "amount|reason"
    // - "level_up"        -> new level as string
    // - "credits_changed" -> new balance as string
    // - "inventory_changed" -> item type id
    // - "quest_updated"   -> quest id
    // - "reputation_changed" -> faction id
    // - "profile_loaded"  -> character name
    private static readonly Dictionary<string, List<Action<string>>> handlers =
        new Dictionary<string, List<Action<string>>>(StringComparer.OrdinalIgnoreCase);

    public static void Subscribe(string eventName, Action<string> handler)
    {
        if (string.IsNullOrEmpty(eventName) || handler == null)
            return;

        List<Action<string>> list;
        if (handlers.TryGetValue(eventName, out list) == false)
        {
            list = new List<Action<string>>();
            handlers[eventName] = list;
        }

        if (list.Contains(handler) == false)
            list.Add(handler);
    }

    public static void Unsubscribe(string eventName, Action<string> handler)
    {
        if (string.IsNullOrEmpty(eventName) || handler == null)
            return;

        List<Action<string>> list;
        if (handlers.TryGetValue(eventName, out list))
            list.Remove(handler);
    }

    public static void Emit(string eventName, string detail)
    {
        if (string.IsNullOrEmpty(eventName))
            return;

        List<Action<string>> list;
        if (handlers.TryGetValue(eventName, out list) == false || list == null)
            return;

        // Copy: a handler may subscribe/unsubscribe while emitting.
        Action<string>[] snapshot = list.ToArray();
        foreach (Action<string> handler in snapshot)
        {
            try
            {
                if (handler != null)
                    handler(detail ?? "");
            }
            catch (Exception)
            {
                // RPG must never break gameplay. Handlers log themselves.
            }
        }
    }
}
