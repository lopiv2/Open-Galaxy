using System;
using UnityEngine;

// M01 - Equipment (two slots; real stat effects land in M03).
// - weapon: foot weapon type id, two-way synced with FootWeaponCombat so the
//   save snapshot and the live shooter never disagree.
// - armor: item id with category "armor" in ItemTypes.json. Stored and
//   validated in M01; damage/resistance math consumes it in M03.
public static class EquipmentFunctions
{
    public static string GetEquippedWeapon(PlayerProfile profile)
    {
        if (profile == null || string.IsNullOrEmpty(profile.equippedWeapon))
            return "dh17_blaster";

        return profile.equippedWeapon;
    }

    public static bool SetEquippedWeapon(PlayerProfile profile, string weaponId)
    {
        if (profile == null || string.IsNullOrEmpty(weaponId))
            return false;

        string key = weaponId.Trim().ToLowerInvariant();
        profile.equippedWeapon = key;

        // Push into the live shooter via its own public API (no privates).
        try
        {
            if (FootWeaponCombat.Instance != null)
                FootWeaponCombat.Instance.ImportAmmo(key,
                    FootWeaponCombat.Instance.ExportAmmo(),
                    FootWeaponCombat.Instance.ExportUnlocked());
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] Weapon sync failed (stored anyway): " + e.Message);
        }

        RPGEventBus.Emit("inventory_changed", key);
        return true;
    }

    public static string GetEquippedArmor(PlayerProfile profile)
    {
        if (profile == null)
            return "";

        return profile.equippedArmor ?? "";
    }

    public static bool SetEquippedArmor(PlayerProfile profile, string itemId)
    {
        if (profile == null)
            return false;

        if (string.IsNullOrEmpty(itemId))
        {
            profile.equippedArmor = "";
            RPGEventBus.Emit("inventory_changed", "armor");
            return true;
        }

        ItemType def = InventoryFunctions.GetItemDef(itemId);
        if (def == null || string.Equals(def.category, "armor", StringComparison.OrdinalIgnoreCase) == false)
        {
            Debug.LogWarning("[RPG] Not an armor item: " + itemId);
            return false;
        }

        if (InventoryFunctions.Has(profile, def.type, 1) == false)
        {
            Debug.LogWarning("[RPG] Armor not owned: " + def.type);
            return false;
        }

        profile.equippedArmor = def.type.Trim().ToLowerInvariant();
        RPGEventBus.Emit("inventory_changed", profile.equippedArmor);
        return true;
    }
}
