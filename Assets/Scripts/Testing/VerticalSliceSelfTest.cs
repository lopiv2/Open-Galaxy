using UnityEngine;

// H1 - Dependency-free checks for the deterministic market, bounded price
// shocks and escort offer. No play mode and no scene required; follows the
// existing *TestTool convention while NUnit arrives in M12.
public static class VerticalSliceSelfTest
{
    private static int failures;

    public static bool RunAll()
    {
        failures = 0;
        TestDeterministicMarket();
        TestShockAndRecovery();
        TestStockTrades();
        TestEscortOffer();
        TestSnapshotRoundTrip();
        bool ok = failures == 0;
        Debug.Log("[VerticalSlice] H1 self-tests " + (ok ? "PASSED" : "FAILED (" + failures + ")"));
        return ok;
    }

    private static void Check(bool condition, string message)
    {
        if (condition)
            return;
        failures++;
        Debug.LogError("[VerticalSlice] FAIL: " + message);
    }

    private static void TestDeterministicMarket()
    {
        MarketState a = MarketFunctions.CreateInitialState(VerticalSliceState.DefaultSystemId, 1977);
        MarketState b = MarketFunctions.CreateInitialState(VerticalSliceState.DefaultSystemId, 1977);
        string jsonA = JsonUtility.ToJson(a, true);
        string jsonB = JsonUtility.ToJson(b, true);

        Check(a.resources.Length == 5, "MVP market must expose exactly five resources");
        Check(jsonA == jsonB, "same seed must produce a byte-identical market");
        Check(a.safety == 100 && a.ticks == 0, "fresh market must be safe and at tick zero");

        for (int i = 0; i < a.resources.Length; i++)
        {
            MarketResourceEntry entry = a.resources[i];
            Check(entry.price >= entry.minPrice && entry.price <= entry.maxPrice,
                "initial price must stay inside the catalog band: " + entry.itemId);
        }
    }

    private static void TestShockAndRecovery()
    {
        MarketState market = MarketFunctions.CreateInitialState(VerticalSliceState.DefaultSystemId, 1977);
        MarketResourceEntry ore = market.Find(EscortFunctions.ThreatResourceId);
        Check(ore != null, "escort threat resource must exist in the market");
        if (ore == null)
            return;

        int before = ore.price;
        market.ApplySupplyShock(EscortFunctions.ThreatResourceId, -20, -18);
        Check(ore.stock >= 0 && market.safety == 82, "pirate shock must reduce stock and safety");
        Check(ore.price >= before && ore.price <= ore.maxPrice, "price must rise but stay bounded");
        Check(ore.price <= ore.maxPrice && ore.price >= ore.minPrice, "shock must never escape the price band");

        for (int i = 0; i < 12; i++)
            market.SimulationStep();
        Check(market.safety == 100, "security must recover gradually");
        Check(ore.price >= ore.minPrice && ore.price <= ore.maxPrice, "recovered price must remain bounded");
    }

    private static void TestStockTrades()
    {
        MarketState market = MarketFunctions.CreateInitialState(VerticalSliceState.DefaultSystemId, 1977);
        MarketResourceEntry entry = market.Find("scrap_metal");
        Check(entry != null, "scrap_metal must exist in the MVP market");
        if (entry == null)
            return;

        int stockBefore = entry.stock;
        int priceBefore = entry.price;
        Check(market.TakeStock("scrap_metal", 2), "buying two units from stock must succeed");
        Check(entry.stock == stockBefore - 2, "buying must reduce market stock");
        Check(entry.price >= priceBefore && entry.price <= entry.maxPrice, "scarcity must raise price within band");
        Check(market.AddStock("scrap_metal", 2) == 2, "selling two units back must succeed");
        Check(entry.stock == stockBefore, "selling must restore market stock");
        Check(entry.price >= entry.minPrice && entry.price <= entry.maxPrice, "price after sale must stay bounded");
        Check(market.TakeStock("scrap_metal", entry.stock + 1) == false, "overselling stock must be rejected");
    }

    private static void TestSnapshotRoundTrip()
    {
        VerticalSliceState original = new VerticalSliceState();
        original.seed = 1977;
        original.lastEvent = "roundtrip";
        original.market = MarketFunctions.CreateInitialState(VerticalSliceState.DefaultSystemId, 1977);
        EscortState offer = new EscortState();
        EscortFunctions.Generate(offer, 1977, new GameRng(1977));
        original.escort = offer;

        string json = JsonUtility.ToJson(original, true);
        VerticalSliceState loaded = JsonUtility.FromJson<VerticalSliceState>(json);
        Check(loaded != null && loaded.version == VerticalSliceState.Version, "slice snapshot must load");
        Check(loaded != null && loaded.seed == 1977 && loaded.lastEvent == "roundtrip", "slice header must round-trip");
        Check(loaded != null && loaded.market != null && loaded.market.resources.Length == 5,
            "market resources must round-trip");
        Check(loaded != null && loaded.escort != null && loaded.escort.convoyId == original.escort.convoyId,
            "escort offer must round-trip");
        Check(JsonUtility.ToJson(loaded, true) == json, "slice snapshot must be stable across serialization");
    }

    private static void TestEscortOffer()
    {
        EscortState a = new EscortState();
        EscortState b = new EscortState();
        GameRng rngA = new GameRng(VerticalSliceState.DefaultSeed);
        GameRng rngB = new GameRng(VerticalSliceState.DefaultSeed);
        EscortFunctions.Generate(a, VerticalSliceState.DefaultSeed, rngA);
        EscortFunctions.Generate(b, VerticalSliceState.DefaultSeed, rngB);

        Check(a.IsValidOffer(), "generated escort must be a valid offer");
        Check(a.convoyId == b.convoyId && a.rewardCredits == b.rewardCredits,
            "escort offer must be reproducible from the seed");
        Check(a.clientFaction == "rebel" && a.rivalFaction == "imperial",
            "two disputing factions must be present in the offer");
    }
}
