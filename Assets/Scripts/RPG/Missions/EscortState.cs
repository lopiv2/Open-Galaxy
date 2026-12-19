using System;

// H1 - Escort mission state. Pure DTO so it survives save/load without any
// GameObject reference. The physical ships are spawned by the existing
// MissionFunctions/SceneFunctions; this record is the authoritative result.
[Serializable]
public class EscortState
{
    public const string StateOffered = "offered";
    public const string StateActive = "active";
    public const string StateCompleted = "completed";
    public const string StateFailed = "failed";

    public const int Version = 1;

    public int version = Version;
    public string questId = "escort_mining_convoy";
    public string convoyId = "";
    public string clientFaction = "rebel";
    public string rivalFaction = "imperial";
    public string state = StateOffered;
    public int threatLevel;
    public int ticksRemaining;
    public int rewardCredits = 250;
    public int rewardStanding = 8;
    public int penaltyStanding = -6;
    public bool pirateActive;
    public bool convoyArrived;

    public bool IsValidOffer()
    {
        return string.IsNullOrEmpty(convoyId) == false &&
               rewardCredits > 0 &&
               string.Equals(state, StateOffered, StringComparison.OrdinalIgnoreCase);
    }

    public bool IsActive()
    {
        return string.Equals(state, StateActive, StringComparison.OrdinalIgnoreCase);
    }

    public void Normalize()
    {
        if (version != Version)
            version = Version;
        if (string.IsNullOrEmpty(questId)) questId = "escort_mining_convoy";
        if (string.IsNullOrEmpty(clientFaction)) clientFaction = "rebel";
        if (string.IsNullOrEmpty(rivalFaction)) rivalFaction = "imperial";
        if (string.IsNullOrEmpty(state)) state = StateOffered;
        threatLevel = Math.Max(0, Math.Min(10, threatLevel));
        ticksRemaining = Math.Max(0, ticksRemaining);
    }
}
