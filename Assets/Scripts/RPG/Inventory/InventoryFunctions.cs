using System;
using System.Collections.Generic;
using UnityEngine;

// M01 - Generic inventory. Stacks live on PlayerProfile (persisted via the
// save snapshot); this class is the only writer (same Export/ImportAmmo
// pattern as FootWeaponCombat). Unknown ids are rejected: content must come
// from ItemTypes.json, never from free strings.
public static class InventoryFunctions
{
    private static Dictionary<string, ItemType> catalog;
    private static bool catalogFailed = false;

    public static Dictionary<string, ItemType> GetCatalog()
    {
        if (catalog != null)
            return catalog;

        catalog = new Dictionary<string, ItemType>(StringComparer.OrdinalIgnoreCase);
        if (catalogFailed)
            return catalog;

        try
        {
            TextAsset file = Resources.Load(OGGetAddress.files + "ItemTypes") as TextAsset;
            if (file == null)
            {
                catalogFailed = true;
                Debug.LogWarning("[RPG] ItemTypes.json not found (Resources/files/).");
                return catalog;
            }

            ItemTypes data = JsonUtility.FromJson<ItemTypes>(file.text);
            if (data == null || data.itemTypesData == null)
            {
                catalogFailed = true;
                Debug.LogWarning("[RPG] ItemTypes.json is empty or invalid.");
                return catalog;
            }

            foreach (ItemType entry in data.itemTypesData)
            {
                if (entry == null || string.IsNullOrEmpty(entry.type))
                    continue;
                catalog[entry.type.Trim().ToLowerInvariant()] = entry;
            }
        }
        catch (Exception e)
        {
            catalogFailed = true;
            Debug.LogWarning("[RPG] ItemTypes catalog failed: " + e.Message);
        }

        return catalog;
    }

    public static ItemType GetItemDef(string itemId)
    {
        if (string.IsNullOrEmpty(itemId))
            return null;

        Dictionary<string, ItemType> defs = GetCatalog();
        ItemType def;
        defs.TryGetValue(itemId.Trim().ToLowerInvariant(), out def);
        return def;
    }

    public static int GetCount(PlayerProfile profile, string itemId)
    {
        if (profile == null || string.IsNullOrEmpty(itemId))
            return 0;

        string key = itemId.Trim().ToLowerInvariant();
        if (profile.inventory == null)
            return 0;

        foreach (ItemStackEntry stack in profile.inventory)
        {
            if (stack != null && string.Equals(stack.itemId, key, StringComparison.OrdinalIgnoreCase))
                return Math.Max(0, stack.count);
        }

        return 0;
    }

    public static bool Has(PlayerProfile profile, string itemId, int count)
    {
        return GetCount(profile, itemId) >= Math.Max(1, count);
    }

    // Adds up to maxStack per stack id (single stack per id in M01; true
    // multi-stack splitting is M07 scope). Returns the amount accepted.
    public static int Add(PlayerProfile profile, string itemId, int count)
    {
        if (profile == null || string.IsNullOrEmpty(itemId) || count <= 0)
            return 0;

        ItemType def = GetItemDef(itemId);
        if (def == null)
        {
            Debug.LogWarning("[RPG] Unknown item rejected: " + itemId);
            return 0;
        }

        string key = def.type.Trim().ToLowerInvariant();
        List<ItemStackEntry> stacks = new List<ItemStackEntry>(profile.inventory ?? new ItemStackEntry[0]);

        ItemStackEntry found = null;
        foreach (ItemStackEntry stack in stacks)
        {
            if (stack != null && string.Equals(stack.itemId, key, StringComparison.OrdinalIgnoreCase))
            {
                found = stack;
                break;
            }
        }

        int cap = Math.Max(1, def.maxStack);
        if (found == null)
        {
            found = new ItemStackEntry();
            found.itemId = key;
            found.count = 0;
            stacks.Add(found);
        }

        int room = Math.Max(0, cap - found.count);
        int accepted = Math.Min(room, count);
        if (accepted <= 0)
            return 0;

        found.count += accepted;
        profile.inventory = stacks.ToArray();
        RPGEventBus.Emit("inventory_changed", key);
        return accepted;
    }

    public static bool Remove(PlayerProfile profile, string itemId, int count)
    {
        if (profile == null || string.IsNullOrEmpty(itemId) || count <= 0)
            return false;

        string key = itemId.Trim().ToLowerInvariant();
        List<ItemStackEntry> stacks = new List<ItemStackEntry>(profile.inventory ?? new ItemStackEntry[0]);

        for (int i = 0; i < stacks.Count; i++)
        {
            ItemStackEntry stack = stacks[i];
            if (stack == null || string.Equals(stack.itemId, key, StringComparison.OrdinalIgnoreCase) == false)
                continue;

            if (stack.count < count)
                return false;

            stack.count -= count;
            if (stack.count <= 0)
                stacks.RemoveAt(i);

            profile.inventory = stacks.ToArray();
            RPGEventBus.Emit("inventory_changed", key);
            return true;
        }

        return false;
    }

    // Save hygiene: drop empties / blank ids (never reject unknown ids here;
    // the catalog may legitimately grow between versions).
    public static ItemStackEntry[] CleanStacks(ItemStackEntry[] stacks)
    {
        if (stacks == null)
            return new ItemStackEntry[0];

        List<ItemStackEntry> clean = new List<ItemStackEntry>(stacks.Length);
        foreach (ItemStackEntry stack in stacks)
        {
            if (stack == null || string.IsNullOrEmpty(stack.itemId) || stack.count <= 0)
                continue;

            ItemStackEntry copy = new ItemStackEntry();
            copy.itemId = stack.itemId.Trim().ToLowerInvariant();
            copy.count = Math.Max(0, stack.count);
            clean.Add(copy);
        }

        return clean.ToArray();
    }
}
