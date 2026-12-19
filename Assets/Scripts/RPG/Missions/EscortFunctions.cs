using System;
using UnityEngine;

// H1 - Escort mission facade. Uses the M01 quest/reputation shells and the
// existing ship-combat event; it does not rewrite MissionFunctions. The
// physical convoy/pirates are spawned by GalaxyMode/MissionFunctions, while
// this class owns the persistent result and consequences.
public static class EscortFunctions
{
    public const string QuestId = "escort_mining_convoy";
    public const string ThreatResourceId = "scrap_metal";
    public const int SimTicksToArrival = 12;
    public const int PirateAttackAtRemainingTicks = 10;

    public static void Generate(EscortState escort, int seed, GameRng rng)
    {
        if (escort == null)
            return;

        escort.version = EscortState.Version;
        escort.questId = QuestId;
        escort.convoyId = "convoy:mining:" + seed;
        escort.clientFaction = "rebel";
        escort.rivalFaction = "imperial";
        escort.state = EscortState.StateOffered;
        escort.threatLevel = 0;
        escort.ticksRemaining = 0;
        escort.rewardCredits = 200 + (rng == null ? 0 : rng.Range(0, 50));
        escort.rewardStanding = 8;
        escort.penaltyStanding = -8;
        escort.pirateActive = false;
        escort.convoyArrived = false;
        escort.Normalize();
    }

    public static bool Accept()
    {
        VerticalSliceState state = VerticalSliceFunctions.State;
        EscortState escort = state.escort;
        PlayerProfile.Ensure();
        PlayerProfile profile = PlayerProfile.Instance;
        if (profile == null || escort == null || escort.IsValidOffer() == false)
            return false;

        if (QuestLogFunctions.AddQuest(profile, escort.questId, "Escolta: convoy minero") == false &&
            QuestLogFunctions.FindQuest(profile, escort.questId) == null)
            return false;

        escort.state = EscortState.StateActive;
        escort.ticksRemaining = SimTicksToArrival;
        escort.pirateActive = false;
        escort.convoyArrived = false;
        QuestLogFunctions.AdvanceStage(profile, escort.questId, 1);

        GameSessionFunctions.Emit(GameEventId.MissionStateChanged, "accepted|" + escort.questId);
        VerticalSliceFunctions.SetLastEvent("[MISIÓN] Escolta aceptada: " + escort.convoyId);
        Log("[MISIÓN] Escolta aceptada. El convoy llega en " + SimTicksToArrival + " ciclos; protege la ruta.");
        return true;
    }

    // Called from the simulation tick (and by combat via OnShipKilled).
    public static void Tick()
    {
        VerticalSliceState state = VerticalSliceFunctions.State;
        EscortState escort = state.escort;
        if (escort == null || escort.IsActive() == false)
            return;

        escort.ticksRemaining = Math.Max(0, escort.ticksRemaining - 1);

        if (escort.pirateActive == false && escort.ticksRemaining <= PirateAttackAtRemainingTicks)
            StartPirateAttack(state, escort);

        if (escort.ticksRemaining <= 0 && escort.IsActive())
            Fail(escort);
    }

    // RPGEventBus "ship_killed" hook. Any combat kill while the interdiction is
    // active counts as driving the pirates off in this small slice; the ship
    // type check is deliberately broad because the ambient hostile uses
    // "tiefighter"/"hostile01" rather than a dedicated pirate class id.
    public static bool OnShipKilled(string payload)
    {
        EscortState escort = VerticalSliceFunctions.State.escort;
        if (escort == null || escort.IsActive() == false || escort.pirateActive == false)
            return false;

        Log("[COMBATE] Amenaza neutralizada (" + (payload ?? "destroyed") + ").");
        return ResolveSuccess(escort);
    }

    public static bool ResolveSuccess(EscortState escort)
    {
        if (escort == null || escort.IsActive() == false || escort.pirateActive == false)
            return false;

        escort.pirateActive = false;
        escort.convoyArrived = true;
        escort.state = EscortState.StateCompleted;
        escort.threatLevel = 0;

        PlayerProfile profile = PlayerProfile.Instance;
        if (profile != null)
        {
            QuestLogFunctions.CompleteQuest(profile, escort.questId);
            PlayerProfileFunctions.EarnCredits(profile, escort.rewardCredits, "escort reward");
            ReputationFunctions.AddStanding(profile, escort.clientFaction, escort.rewardStanding);
            ReputationFunctions.AddStanding(profile, escort.rivalFaction, -(escort.rewardStanding / 2));
        }

        MarketState market = VerticalSliceFunctions.State.market;
        if (market != null)
        {
            market.safety = Math.Min(100, market.safety + 12);
            market.ApplySupplyShock(ThreatResourceId, 6, 0);
        }

        GameSessionFunctions.Emit(GameEventId.MissionStateChanged, "completed|" + escort.questId);
        GameSessionFunctions.Emit(GameEventId.FactionRelationChanged,
            escort.clientFaction + "|" + escort.rivalFaction + "|" + escort.rewardStanding);
        VerticalSliceFunctions.SetLastEvent("[MISIÓN] Convoy a salvo. Seguridad y precios en recuperación.");
        Log("[MISIÓN] Escolta completada: +" + escort.rewardCredits + " créditos, +" +
            escort.rewardStanding + " con " + escort.clientFaction + ".");
        return true;
    }

    private static void StartPirateAttack(VerticalSliceState state, EscortState escort)
    {
        escort.pirateActive = true;
        escort.threatLevel = state.rng == null ? 2 : state.rng.Range(2, 3);

        MarketState market = state.market;
        if (market != null)
        {
            market.ApplySupplyShock(ThreatResourceId, -(6 + escort.threatLevel * 2), -18);
        }

        GameSessionFunctions.Emit(GameEventId.FactionRelationChanged,
            escort.clientFaction + "|" + escort.rivalFaction + "|-3");
        VerticalSliceFunctions.SetLastEvent("[PIRATAS] Interdicción del convoy " + escort.convoyId +
            ". Oferta de mineral caída, precio al alza y ruta insegura.");
        Log("[PIRATAS] Convoy atacado. Riesgo " + escort.threatLevel +
            ", seguridad " + (market == null ? 0 : market.safety) + "%.");
    }

    private static void Fail(EscortState escort)
    {
        escort.state = EscortState.StateFailed;
        escort.pirateActive = false;
        escort.convoyArrived = false;

        PlayerProfile profile = PlayerProfile.Instance;
        if (profile != null)
        {
            QuestLogFunctions.FailQuest(profile, escort.questId);
            ReputationFunctions.AddStanding(profile, escort.clientFaction, escort.penaltyStanding);
        }

        MarketState market = VerticalSliceFunctions.State.market;
        if (market != null)
            market.safety = Math.Max(0, market.safety - 10);

        GameSessionFunctions.Emit(GameEventId.MissionStateChanged, "failed|" + escort.questId);
        GameSessionFunctions.Emit(GameEventId.FactionRelationChanged,
            escort.clientFaction + "|" + escort.rivalFaction + "|" + escort.penaltyStanding);
        VerticalSliceFunctions.SetLastEvent("[MISIÓN] Convoy perdido. Reputación y seguridad reducidas.");
        Log("[MISIÓN] Escolta fallida: " + escort.penaltyStanding + " reputación con " + escort.clientFaction + ".");
    }

    private static void Log(string message)
    {
        try { HudFunctions.AddToMissionLog(message); }
        catch (Exception) { }
    }
}
