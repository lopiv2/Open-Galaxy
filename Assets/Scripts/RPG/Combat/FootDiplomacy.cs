using System;

// M03d - Universal NPC roles. One prefab per creature type; the role comes
// from data (EnemyType disposition/faction), never from duplicate prefabs
// (no "tusken enemy" vs "tusken friend" copies). Missing disposition stays
// legacy-hostile so the existing catalog behaves exactly as before.
// Faction plugs into the Reputation standings: high standing pacifies a
// hostile type, very low standing angers a friendly/neutral one. Taking
// damage always provokes (self-defense), even for friendlies.
public static class FootDiplomacy
{
    public const int AllyStanding = 50;
    public const int EnemyStanding = -50;

    public static bool IsHostile(EnemyType def, bool provoked)
    {
        if (provoked)
            return true;
        if (def == null)
            return true;

        if (string.IsNullOrEmpty(def.faction) == false)
        {
            try
            {
                int standing = ReputationFunctions.GetStanding(PlayerProfile.Instance, def.faction);
                if (standing >= AllyStanding)
                    return false;
                if (standing <= EnemyStanding)
                    return true;
            }
            catch (Exception) { }
        }

        if (string.IsNullOrEmpty(def.disposition))
            return true;

        string d = def.disposition.Trim().ToLowerInvariant();
        return d != "friendly" && d != "neutral" && d != "ally";
    }
}
