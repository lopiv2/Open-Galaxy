using System;
using UnityEngine;

// H1 - Market facade. Catalog rows are data-driven (Resources/files/
// MarketResourceTypes.json) with a hardcoded fallback matching the five-resource
// MVP. Currency/inventory mutations always go through the M01 RPG functions;
// market state itself stays a plain DTO owned by VerticalSliceSession.
public static class MarketFunctions
{
    private const string CatalogPath = "files/MarketResourceTypes";

    private static MarketResourceTypes catalog;
    private static bool catalogLoaded;

    public static MarketResourceTypes GetCatalog()
    {
        if (catalogLoaded)
            return catalog;
        catalogLoaded = true;

        try
        {
            TextAsset asset = Resources.Load<TextAsset>(CatalogPath);
            if (asset != null && string.IsNullOrEmpty(asset.text) == false)
            {
                catalog = JsonUtility.FromJson<MarketResourceTypes>(asset.text);
                if (catalog != null && catalog.marketResourceTypesData != null &&
                    catalog.marketResourceTypesData.Length > 0)
                    return catalog;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Market] Catalog load failed, using MVP fallback: " + e.Message);
        }

        catalog = FallbackCatalog();
        return catalog;
    }

    // Deterministic initial stock: same seed + same catalog => same market.
    public static MarketState CreateInitialState(string systemId, int seed)
    {
        MarketState state = new MarketState();
        state.systemId = string.IsNullOrEmpty(systemId) ? VerticalSliceState.DefaultSystemId : systemId;
        state.safety = 100;
        state.ticks = 0;

        MarketResourceTypes data = GetCatalog();
        MarketResourceType[] defs = data == null ? new MarketResourceType[0] : data.marketResourceTypesData;
        GameRng rng = new GameRng(seed == 0 ? (uint)VerticalSliceState.DefaultSeed : (uint)seed);
        state.resources = new MarketResourceEntry[defs == null ? 0 : defs.Length];

        for (int i = 0; i < state.resources.Length; i++)
        {
            MarketResourceType def = defs[i];
            if (def == null)
                continue;

            MarketResourceEntry entry = new MarketResourceEntry();
            entry.itemId = def.itemId;
            entry.label = string.IsNullOrEmpty(def.label) ? def.itemId : def.label;
            entry.basePrice = def.basePrice;
            entry.minPrice = def.minPrice;
            entry.maxPrice = def.maxPrice;
            entry.priceStep = def.priceStep;
            entry.baseStock = def.baseStock;
            entry.production = def.production;
            entry.demand = def.demand;
            entry.stock = Math.Max(0, def.baseStock + rng.Range(-2, 2));
            state.resources[i] = entry;
        }

        state.Normalize();
        return state;
    }

    public static bool Buy(string itemId, int count)
    {
        PlayerProfile.Ensure();
        MarketState market = VerticalSliceFunctions.State.market;
        MarketResourceEntry entry = market.Find(itemId);
        PlayerProfile profile = PlayerProfile.Instance;
        if (entry == null || count <= 0 || profile == null)
            return false;

        ItemType def = InventoryFunctions.GetItemDef(itemId);
        if (def == null)
            return false;

        int room = Math.Max(0, def.maxStack - InventoryFunctions.GetCount(profile, itemId));
        int quantity = Math.Min(count, Math.Min(room, entry.stock));
        if (quantity <= 0)
            return false;

        int unitPrice = entry.price;
        int total = unitPrice * quantity;
        if (profile.credits < total || PlayerProfileFunctions.SpendCredits(profile, total) == false)
            return false;
        if (market.TakeStock(itemId, quantity) == false)
        {
            PlayerProfileFunctions.EarnCredits(profile, total, "market rollback");
            return false;
        }

        int added = InventoryFunctions.Add(profile, itemId, quantity);
        if (added < quantity)
        {
            // Defensive rollback: the stack cap changed between the check and Add.
            int missing = quantity - added;
            int refund = unitPrice * missing;
            market.AddStock(itemId, missing);
            PlayerProfileFunctions.EarnCredits(profile, refund, "market rollback");
            total = unitPrice * added;
            quantity = added;
            if (quantity <= 0)
                return false;
        }

        GameSessionFunctions.Emit(GameEventId.TradeCompleted,
            "buy|" + entry.itemId + "|" + quantity + "|" + total);
        Log(entry.label + ": compradas " + quantity + " por " + total + " créditos.");
        return true;
    }

    public static bool Sell(string itemId, int count)
    {
        PlayerProfile.Ensure();
        MarketState market = VerticalSliceFunctions.State.market;
        MarketResourceEntry entry = market.Find(itemId);
        PlayerProfile profile = PlayerProfile.Instance;
        if (entry == null || count <= 0 || profile == null)
            return false;

        int quantity = Math.Min(count, InventoryFunctions.GetCount(profile, itemId));
        if (quantity <= 0)
            return false;

        // Value the sale at the pre-sale price; adding our cargo to the market
        // must not lower the price retroactively.
        int unitPrice = entry.price;
        int accepted = market.AddStock(itemId, quantity);
        if (accepted <= 0)
            return false;

        int sellPrice = Math.Max(1, (unitPrice * 80) / 100);
        int total = sellPrice * accepted;
        if (InventoryFunctions.Remove(profile, itemId, accepted) == false)
        {
            market.ApplySupplyShock(itemId, -accepted, 0);
            return false;
        }

        PlayerProfileFunctions.EarnCredits(profile, total, "market sale");
        GameSessionFunctions.Emit(GameEventId.TradeCompleted,
            "sell|" + entry.itemId + "|" + accepted + "|" + total);
        Log(entry.label + ": vendidas " + accepted + " por " + total + " créditos.");
        return true;
    }

    private static void Log(string message)
    {
        VerticalSliceFunctions.SetLastEvent("[MERCADO] " + message);
        try { HudFunctions.AddToMissionLog("[MERCADO] " + message); }
        catch (Exception) { }
    }

    private static MarketResourceTypes FallbackCatalog()
    {
        MarketResourceTypes data = new MarketResourceTypes();
        data.marketResourceTypesData = new MarketResourceType[]
        {
            Def("scrap_metal", "Mineral", 5, 3, 14, 1, 40, 8, 3),
            Def("power_cell", "Celdas de energía", 30, 20, 60, 3, 16, 1, 5),
            Def("bantha_hide", "Piel de bantha", 25, 15, 50, 2, 20, 4, 2),
            Def("water_ration", "Raciones de agua", 10, 6, 22, 1, 24, 2, 4),
            Def("data_spike", "Componentes de nave", 120, 80, 200, 6, 8, 0, 3),
        };
        return data;
    }

    private static MarketResourceType Def(string itemId, string label, int basePrice,
        int min, int max, int step, int stock, int production, int demand)
    {
        return new MarketResourceType
        {
            itemId = itemId,
            label = label,
            basePrice = basePrice,
            minPrice = min,
            maxPrice = max,
            priceStep = step,
            baseStock = stock,
            production = production,
            demand = demand
        };
    }
}
