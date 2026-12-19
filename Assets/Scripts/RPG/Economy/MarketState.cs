using System;
using System.Collections.Generic;

// H1 - Pure market state. No Unity/RPG references: it can be unit-tested and
// serialized inside VerticalSliceState. Prices are bounded functions of stock
// against the catalog baseline, so a pirate shock moves them but can never
// escape the configured min/max band.
[Serializable]
public class MarketResourceEntry
{
    public string itemId = "";
    public string label = "";
    public int basePrice;
    public int minPrice;
    public int maxPrice;
    public int priceStep = 1;
    public int baseStock;
    public int production;
    public int demand;
    public int stock;
    public int price;
}

[Serializable]
public class MarketState
{
    public const int Version = 1;

    public int version = Version;
    public string systemId = "";
    public int safety = 100;
    public int ticks;
    public MarketResourceEntry[] resources = new MarketResourceEntry[0];

    public MarketResourceEntry Find(string itemId)
    {
        if (string.IsNullOrEmpty(itemId) || resources == null)
            return null;

        string key = itemId.Trim().ToLowerInvariant();
        for (int i = 0; i < resources.Length; i++)
        {
            MarketResourceEntry entry = resources[i];
            if (entry != null && string.Equals(entry.itemId, key, StringComparison.OrdinalIgnoreCase))
                return entry;
        }
        return null;
    }

    public int GetPrice(string itemId)
    {
        MarketResourceEntry entry = Find(itemId);
        return entry == null ? 0 : entry.price;
    }

    public int GetStock(string itemId)
    {
        MarketResourceEntry entry = Find(itemId);
        return entry == null ? 0 : entry.stock;
    }

    // Market -> player. Returns false when the station has no stock.
    public bool TakeStock(string itemId, int count)
    {
        MarketResourceEntry entry = Find(itemId);
        if (entry == null || count <= 0 || entry.stock < count)
            return false;

        entry.stock -= count;
        RecalculatePrice(entry);
        return true;
    }

    // Player -> market. Merchant stock is capped at twice the baseline.
    public int AddStock(string itemId, int count)
    {
        MarketResourceEntry entry = Find(itemId);
        if (entry == null || count <= 0)
            return 0;

        int cap = Math.Max(1, entry.baseStock * 2);
        int accepted = Math.Min(count, Math.Max(0, cap - entry.stock));
        entry.stock += accepted;
        if (accepted > 0)
            RecalculatePrice(entry);
        return accepted;
    }

    // Deterministic consequence of a pirate attack: supply drops, safety
    // drops, and the resulting price stays inside the catalog band.
    public void ApplySupplyShock(string itemId, int stockDelta, int safetyDelta)
    {
        MarketResourceEntry entry = Find(itemId);
        if (entry != null)
        {
            entry.stock = Math.Max(0, entry.stock + stockDelta);
            RecalculatePrice(entry);
        }

        safety = Math.Max(0, Math.Min(100, safety + safetyDelta));
    }

    // One abstract simulation step: mining planet production, station demand
    // and gradual security recovery. Called from GameClock ticks.
    public void SimulationStep()
    {
        ticks++;
        if (resources != null)
        {
            for (int i = 0; i < resources.Length; i++)
            {
                MarketResourceEntry entry = resources[i];
                if (entry == null)
                    continue;

                int cap = Math.Max(1, entry.baseStock * 2);
                entry.stock = Math.Max(0, Math.Min(cap, entry.stock + entry.production - entry.demand));
                RecalculatePrice(entry);
            }
        }

        if (safety < 100)
            safety = Math.Min(100, safety + 2);
    }

    public void Normalize()
    {
        if (version != Version)
            version = Version;
        if (resources == null)
            resources = new MarketResourceEntry[0];
        safety = Math.Max(0, Math.Min(100, safety));
        if (string.IsNullOrEmpty(systemId))
            systemId = "";

        List<MarketResourceEntry> clean = new List<MarketResourceEntry>(resources.Length);
        for (int i = 0; i < resources.Length; i++)
        {
            MarketResourceEntry entry = resources[i];
            if (entry == null)
                continue;
            clean.Add(entry);
        }
        resources = clean.ToArray();

        for (int i = 0; i < resources.Length; i++)
        {
            MarketResourceEntry entry = resources[i];
            if (entry.itemId == null) entry.itemId = "";
            if (entry.label == null) entry.label = "";
            entry.minPrice = Math.Max(1, entry.minPrice);
            entry.maxPrice = Math.Max(entry.minPrice, entry.maxPrice);
            entry.stock = Math.Max(0, entry.stock);
            RecalculatePrice(entry);
        }
    }

    private static void RecalculatePrice(MarketResourceEntry entry)
    {
        int baseline = Math.Max(1, entry.baseStock);
        int deviationPercent = ((entry.baseStock - entry.stock) * 100) / baseline;
        int step = Math.Max(0, entry.priceStep);
        int price = entry.basePrice + (deviationPercent * step) / 10;
        int min = Math.Max(1, entry.minPrice);
        int max = Math.Max(min, entry.maxPrice);
        entry.price = Math.Max(min, Math.Min(max, price));
    }
}
