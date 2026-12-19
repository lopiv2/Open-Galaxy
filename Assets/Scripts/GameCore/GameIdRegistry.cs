using System;
using System.Collections.Generic;

// H2 - Stable identity for persistent entities (ships, fleets, convoys,
// missions). Plain [Serializable] DTOs so the registry travels inside
// GameState/GameCoreSnapshot with JsonUtility; no GameObject references and
// no new static global. Resolve() is idempotent: the same kind+key always
// returns the same generated id, and that mapping is saved with the run.
[Serializable]
public class GameIdEntry
{
    public string kind = "";
    public string key = "";
    public string id = "";
}

[Serializable]
public class GameIdRegistry
{
    public GameIdEntry[] entries = new GameIdEntry[0];

    public string Find(string kind, string key)
    {
        if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(key) || entries == null)
            return "";

        for (int i = 0; i < entries.Length; i++)
        {
            GameIdEntry entry = entries[i];
            if (entry == null)
                continue;
            if (string.Equals(entry.kind, kind, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(entry.key, key, StringComparison.OrdinalIgnoreCase))
                return entry.id ?? "";
        }
        return "";
    }

    // Registers an explicit id for authored/fixed-seed entities (scenario
    // systems, stations, convoys). Idempotent: an existing mapping always wins
    // so loading a save never rewrites identity.
    public string Seed(string kind, string key, string id)
    {
        if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(id))
            return "";

        string existing = Find(kind, key);
        if (string.IsNullOrEmpty(existing) == false)
            return existing;

        Normalize();
        GameIdEntry[] next = new GameIdEntry[entries.Length + 1];
        Array.Copy(entries, next, entries.Length);
        next[entries.Length] = new GameIdEntry { kind = kind, key = key, id = id };
        entries = next;
        return id;
    }

    // Returns the persisted id for this logical entity, creating one on first
    // use. Callers store the returned string in their own save DTOs; they must
    // never cache the GameObject/Component itself.
    public string Resolve(string kind, string key)
    {
        if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(key))
            return "";

        string existing = Find(kind, key);
        if (string.IsNullOrEmpty(existing) == false)
            return existing;

        Normalize();
        string id = kind + ":" + Guid.NewGuid().ToString("N");
        GameIdEntry[] next = new GameIdEntry[entries.Length + 1];
        Array.Copy(entries, next, entries.Length);
        next[entries.Length] = new GameIdEntry { kind = kind, key = key, id = id };
        entries = next;
        return id;
    }

    // JsonUtility can restore null arrays / null items from older or edited
    // saves. Keep the registry clean without losing known mappings.
    public void Normalize()
    {
        if (entries == null)
        {
            entries = new GameIdEntry[0];
            return;
        }

        List<GameIdEntry> valid = new List<GameIdEntry>(entries.Length);
        for (int i = 0; i < entries.Length; i++)
        {
            GameIdEntry entry = entries[i];
            if (entry != null && string.IsNullOrEmpty(entry.id) == false)
                valid.Add(entry);
        }
        entries = valid.ToArray();
    }
}
