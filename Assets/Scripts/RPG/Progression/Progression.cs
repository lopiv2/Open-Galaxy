using System;
using UnityEngine;

// M01 - Progression. XP curve, level-ups and the two M01 sources:
// POI visits (via PlanetNavigation "poi_visited") and ship kills (via
// DamageSystem "ship_killed", only when the victim was fighting the player).
// Kill attribution without pipeline surgery: engaged-with-player check at the
// emit site. Precise last-hit tracking is an M03 follow-up (TECHNICAL_DEBT).
public static class Progression
{
    // M01 XP table (documented, tuned in M05 when quests grant XP).
    public const int PoiVisitXp = 50;
    public const int MaxLevel = PlayerProfile.MaxLevel;

    private static bool subscribed = false;

    public static void SubscribeEvents()
    {
        if (subscribed)
            return;

        subscribed = true;
        RPGEventBus.Subscribe("poi_visited", OnPoiVisited);
        RPGEventBus.Subscribe("ship_killed", OnShipKilled);
        RPGEventBus.Subscribe("foot_kill", OnFootKill);
    }

    // Cumulative XP required to REACH `level` (level 1 = 0).
    // Per-level cost(l -> l+1) = floor(80 * l^1.5): 80, 226, 415, 640, ...
    public static int XpForLevel(int level)
    {
        if (level <= 1)
            return 0;

        long total = 0;
        for (int l = 1; l < level && l < MaxLevel; l++)
            total += (long)Math.Floor(80.0 * Math.Pow(l, 1.5));

        return total > int.MaxValue ? int.MaxValue : (int)total;
    }

    public static int KillXpForShipClass(string shipClass)
    {
        if (string.IsNullOrEmpty(shipClass))
            return 25;

        switch (shipClass.Trim().ToLowerInvariant())
        {
            case "medium": return 60;
            case "large": return 150;
            case "superlarge":
            case "stationary": return 300;
            default: return 25; // small / fighter / unknown
        }
    }

    public static void AddXP(int amount, string reason)
    {
        if (amount <= 0)
            return;

        try
        {
            PlayerProfile.Ensure();
            PlayerProfile profile = PlayerProfile.Instance;
            if (profile == null)
                return;

            if (profile.level >= MaxLevel)
                return;

            profile.xp += amount;

            bool leveled = false;
            while (profile.level < MaxLevel && profile.xp >= XpForLevel(profile.level + 1))
            {
                profile.level++;
                profile.unspentAttributePoints++;
                leveled = true;
                try { HudFunctions.AddToMissionLog("LEVEL UP - Nivel " + profile.level + " (+1 punto de atributo)."); }
                catch (Exception) { }
                RPGEventBus.Emit("level_up", profile.level.ToString());
            }

            string label = string.IsNullOrEmpty(reason) ? "" : (" (" + reason + ")");
            try
            {
                if (leveled)
                    HudFunctions.AddToMissionLog("+" + amount + " XP" + label + " - Nivel " + profile.level + ".");
                else
                    HudFunctions.AddToMissionLog("+" + amount + " XP" + label + " (" + profile.xp + "/" + XpForLevel(profile.level + 1) + ").");
            }
            catch (Exception) { }

            RPGEventBus.Emit("xp_gained", amount + "|" + (reason ?? ""));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] AddXP failed: " + e.Message);
        }
    }

    private static void OnPoiVisited(string poiName)
    {
        AddXP(PoiVisitXp, "Explorado " + (string.IsNullOrEmpty(poiName) ? "POI" : poiName));
    }

    // Payload: "xpReward|enemyType". Emitted by FootEnemy on death.
    private static void OnFootKill(string detail)
    {
        if (string.IsNullOrEmpty(detail))
            return;

        int xp = 0;
        string enemyType = "enemigo";
        int sep = detail.IndexOf('|');

        if (sep >= 0)
        {
            int.TryParse(detail.Substring(0, sep), out xp);
            if (sep + 1 < detail.Length)
                enemyType = detail.Substring(sep + 1);
        }
        else
        {
            int.TryParse(detail, out xp);
        }

        if (xp > 0)
            AddXP(xp, "Enemigo abatido (" + enemyType + ")");
    }

    // Payload: "shipClass|shipType".
    private static void OnShipKilled(string detail)
    {
        if (string.IsNullOrEmpty(detail))
            return;

        string shipClass = detail;
        string shipType = "nave";
        int sep = detail.IndexOf('|');
        if (sep >= 0)
        {
            shipClass = detail.Substring(0, sep);
            if (sep + 1 < detail.Length)
                shipType = detail.Substring(sep + 1);
        }

        AddXP(KillXpForShipClass(shipClass), "Nave destruida (" + shipType + ")");
    }
}
