using System;

// H1 - Authoritative vertical-slice state. Owned by VerticalSliceSession,
// serialized as one opaque field of GalaxySaveData. No Unity objects here.
[Serializable]
public class VerticalSliceState
{
    public const int Version = 1;
    public const string ScenarioId = "mining_two_factions";
    public const int DefaultSeed = 1977;
    public const string DefaultSystemId = "Tatooine System";
    public const string DefaultPlanetId = "Tatooine";
    public const string DefaultStationId = "tosche_trade_post";

    public int version = Version;
    public string scenarioId = ScenarioId;
    public int seed = DefaultSeed;
    public string systemId = DefaultSystemId;
    public string planetId = DefaultPlanetId;
    public string stationId = DefaultStationId;
    public string[] factionIds = new string[] { "rebel", "imperial" };

    public int simulationTicks;
    public string lastEvent = "";
    public GameRng rng = new GameRng(DefaultSeed);
    public MarketState market = new MarketState();
    public EscortState escort = new EscortState();

    public void Normalize()
    {
        if (version != Version)
            version = Version;
        if (string.IsNullOrEmpty(scenarioId)) scenarioId = ScenarioId;
        if (string.IsNullOrEmpty(systemId)) systemId = DefaultSystemId;
        if (string.IsNullOrEmpty(planetId)) planetId = DefaultPlanetId;
        if (string.IsNullOrEmpty(stationId)) stationId = DefaultStationId;
        if (string.IsNullOrEmpty(lastEvent)) lastEvent = "";
        if (factionIds == null || factionIds.Length < 2)
            factionIds = new string[] { "rebel", "imperial" };
        if (rng == null) rng = new GameRng(seed == 0 ? DefaultSeed : (uint)seed);
        if (market == null) market = new MarketState();
        if (escort == null) escort = new EscortState();

        market.Normalize();
        escort.Normalize();
    }
}
