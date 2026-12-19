using System;

// H2 - Game Core. Authoritative, scene-independent game state. Plain fields +
// arrays only (JsonUtility-friendly): no GameObject/UI references, no
// dictionaries. Live state belongs to GameSession; logic lives in
// GameSessionFunctions.
[Serializable]
public class GameState
{
    public const int CurrentVersion = 1;

    public int version = CurrentVersion;
    public string sessionId = "";
    public int seed;
    public string currentSystemId = "";
    public string currentPlanetId = "";
    public bool onFoot;
    public string[] visitedSystems = new string[0];
    public string[] flags = new string[0];

    // H2: persistent entity identities. Stored here (not in a static registry)
    // so they survive scene changes and are saved with the run.
    public GameIdRegistry idRegistry = new GameIdRegistry();

    public string ResolveStableId(string kind, string key)
    {
        if (idRegistry == null)
            idRegistry = new GameIdRegistry();
        return idRegistry.Resolve(kind, key);
    }

    public string SeedStableId(string kind, string key, string id)
    {
        if (idRegistry == null)
            idRegistry = new GameIdRegistry();
        return idRegistry.Seed(kind, key, id);
    }

    public string FindStableId(string kind, string key)
    {
        if (idRegistry == null)
            return "";
        return idRegistry.Find(kind, key);
    }

    public void Normalize()
    {
        if (visitedSystems == null) visitedSystems = new string[0];
        if (flags == null) flags = new string[0];
        if (idRegistry == null) idRegistry = new GameIdRegistry();
        idRegistry.Normalize();
    }

    public bool HasFlag(string flag)
    {
        if (string.IsNullOrEmpty(flag))
            return false;

        for (int i = 0; i < flags.Length; i++)
        {
            if (string.Equals(flags[i], flag, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public void SetFlag(string flag, bool value)
    {
        if (string.IsNullOrEmpty(flag))
            return;

        int index = -1;
        for (int i = 0; i < flags.Length; i++)
        {
            if (string.Equals(flags[i], flag, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (value && index < 0)
        {
            string[] next = new string[flags.Length + 1];
            Array.Copy(flags, next, flags.Length);
            next[flags.Length] = flag;
            flags = next;
        }
        else if (!value && index >= 0)
        {
            string[] next = new string[flags.Length - 1];
            Array.Copy(flags, 0, next, 0, index);
            Array.Copy(flags, index + 1, next, index, flags.Length - index - 1);
            flags = next;
        }
    }

    public bool HasVisitedSystem(string systemId)
    {
        if (string.IsNullOrEmpty(systemId))
            return false;

        for (int i = 0; i < visitedSystems.Length; i++)
        {
            if (string.Equals(visitedSystems[i], systemId, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public void MarkSystemVisited(string systemId)
    {
        if (string.IsNullOrEmpty(systemId) || HasVisitedSystem(systemId))
            return;

        string[] next = new string[visitedSystems.Length + 1];
        Array.Copy(visitedSystems, next, visitedSystems.Length);
        next[visitedSystems.Length] = systemId;
        visitedSystems = next;
    }
}
