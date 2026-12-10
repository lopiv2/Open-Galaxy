using System;

// M01 - Inventory data. Catalog lives in Resources/files/ItemTypes.json
// (same JsonUtility DTO idiom as WeaponTypes.json). `type` is the stable id,
// matching the codebase convention (ShipType.type, FootWeaponType.type).
// Categories: consumable, resource, material, quest, armor, misc.
[Serializable]
public class ItemType
{
    public string type;
    public string displayName;
    public string description;
    public string category;
    public int maxStack;
    public int basePrice;
    // M03: armor use only (other categories ignore them).
    public float protection;
    public float shieldBonus;
}

[Serializable]
public class ItemTypes
{
    public ItemType[] itemTypesData;
}

[Serializable]
public class ItemStackEntry
{
    public string itemId;
    public int count;
}
