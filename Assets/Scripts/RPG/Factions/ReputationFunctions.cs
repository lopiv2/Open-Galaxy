using System;
using System.Collections.Generic;
using UnityEngine;

// M01 - Reputation shell (see Reputation.cs).
public static class ReputationFunctions
{
    public const int MinStanding = -100;
    public const int MaxStanding = 100;

    public static int GetStanding(PlayerProfile profile, string faction)
    {
        if (profile == null || string.IsNullOrEmpty(faction) || profile.reputation == null)
            return 0;

        string key = faction.Trim().ToLowerInvariant();
        foreach (ReputationEntry entry in profile.reputation)
        {
            if (entry != null && string.Equals(entry.faction, key, StringComparison.OrdinalIgnoreCase))
                return entry.standing;
        }

        return 0;
    }

    public static void AddStanding(PlayerProfile profile, string faction, int delta)
    {
        if (profile == null || string.IsNullOrEmpty(faction) || delta == 0)
            return;

        SetStanding(profile, faction, GetStanding(profile, faction) + delta);
    }

    public static void SetStanding(PlayerProfile profile, string faction, int standing)
    {
        if (profile == null || string.IsNullOrEmpty(faction))
            return;

        string key = faction.Trim().ToLowerInvariant();
        int clamped = Math.Max(MinStanding, Math.Min(MaxStanding, standing));

        List<ReputationEntry> entries = new List<ReputationEntry>(profile.reputation ?? new ReputationEntry[0]);
        ReputationEntry found = null;
        foreach (ReputationEntry entry in entries)
        {
            if (entry != null && string.Equals(entry.faction, key, StringComparison.OrdinalIgnoreCase))
            {
                found = entry;
                break;
            }
        }

        if (found == null)
        {
            found = new ReputationEntry();
            found.faction = key;
            entries.Add(found);
        }

        found.standing = clamped;
        profile.reputation = entries.ToArray();
        RPGEventBus.Emit("reputation_changed", key);

        try { HudFunctions.AddToMissionLog("Reputaci\u00f3n (" + key + "): " + clamped + "."); }
        catch (Exception) { }
    }

    // Save hygiene: drop blank factions, clamp.
    public static ReputationEntry[] CleanEntries(ReputationEntry[] entries)
    {
        if (entries == null)
            return new ReputationEntry[0];

        List<ReputationEntry> clean = new List<ReputationEntry>(entries.Length);
        foreach (ReputationEntry entry in entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.faction))
                continue;

            ReputationEntry copy = new ReputationEntry();
            copy.faction = entry.faction.Trim().ToLowerInvariant();
            copy.standing = Math.Max(MinStanding, Math.Min(MaxStanding, entry.standing));
            clean.Add(copy);
        }

        return clean.ToArray();
    }
}
