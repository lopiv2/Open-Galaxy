using System;

// H1 - Vertical slice economy catalog. One row per tradeable resource.
// The stable id is the existing ItemTypes.type, so InventoryFunctions can
// mutate the profile stack without a second item dialect. Catalog lives in
// Resources/files/MarketResourceTypes.json (JsonUtility, same as ItemTypes).
[Serializable]
public class MarketResourceType
{
    public string itemId = "";
    public string label = "";
    public int basePrice;
    public int minPrice;
    public int maxPrice;
    public int priceStep = 1;
    public int baseStock;
    public int production = 0;
    public int demand = 0;
}

[Serializable]
public class MarketResourceTypes
{
    public MarketResourceType[] marketResourceTypesData = new MarketResourceType[0];
}
