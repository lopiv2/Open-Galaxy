using System;
using System.Collections.Generic;
using UnityEngine;

// M02 - Character catalogs. Single loader/validator for SpeciesTypes.json +
// ProfessionTypes.json (same Resources/JsonUtility idiom as the other
// catalogs). GalaxyCharacterCreator consumes the validated defs (with legacy
// fallback); RPGNewGame consumes the raw DTOs to build the new-game profile.
public static class CharacterCatalogFunctions
{
    public const string HumanFallbackPrefab = "objects/characters/rebel_pilot";

    private static Dictionary<string, SpeciesType> species;
    private static Dictionary<string, ProfessionType> professions;
    private static bool loaded = false;

    public static void EnsureLoaded()
    {
        if (loaded)
            return;

        loaded = true;
        LoadSpecies();
        LoadProfessions();
    }

    public static Dictionary<string, SpeciesType> GetSpeciesCatalog()
    {
        EnsureLoaded();
        return species;
    }

    public static Dictionary<string, ProfessionType> GetProfessionCatalog()
    {
        EnsureLoaded();
        return professions;
    }

    public static SpeciesType GetSpecies(string id)
    {
        EnsureLoaded();
        if (species == null || string.IsNullOrEmpty(id))
            return null;

        SpeciesType def;
        species.TryGetValue(id.Trim().ToLowerInvariant(), out def);
        return def;
    }

    public static ProfessionType GetProfession(string id)
    {
        EnsureLoaded();
        if (professions == null || string.IsNullOrEmpty(id))
            return null;

        ProfessionType def;
        professions.TryGetValue(id.Trim().ToLowerInvariant(), out def);
        return def;
    }

    private static void LoadSpecies()
    {
        species = new Dictionary<string, SpeciesType>(StringComparer.OrdinalIgnoreCase);

        TextAsset file = Resources.Load(OGGetAddress.files + "SpeciesTypes") as TextAsset;
        if (file == null)
        {
            Debug.LogWarning("[RPG] SpeciesTypes.json not found (Resources/files/). Legacy table applies.");
            return;
        }

        SpeciesTypes data = null;
        try { data = JsonUtility.FromJson<SpeciesTypes>(file.text); }
        catch (Exception e) { Debug.LogWarning("[RPG] SpeciesTypes.json invalid: " + e.Message); }

        if (data == null || data.speciesTypesData == null)
            return;

        foreach (SpeciesType s in data.speciesTypesData)
        {
            if (s == null || string.IsNullOrEmpty(s.type))
            {
                Debug.LogWarning("[RPG] Species row without id skipped.");
                continue;
            }

            string id = s.type.Trim().ToLowerInvariant();
            if (species.ContainsKey(id))
            {
                Debug.LogWarning("[RPG] Duplicate species id skipped: " + id);
                continue;
            }

            if (string.IsNullOrEmpty(s.prefabResource))
            {
                Debug.LogWarning("[RPG] Species without prefab skipped: " + id);
                continue;
            }

            s.type = id;
            s.walkMultiplier = ClampMultiplier(s.walkMultiplier, "species " + id + " walk");
            s.runMultiplier = ClampMultiplier(s.runMultiplier, "species " + id + " run");
            ClampAttrMods(s);

            if (s.isProxy == false)
            {
                UnityEngine.Object prefab = null;
                try { prefab = Resources.Load<GameObject>(s.prefabResource); }
                catch (Exception) { }

                if (prefab == null)
                {
                    Debug.LogWarning("[RPG] Species prefab missing, using proxy visual: " + id);
                    s.prefabResource = HumanFallbackPrefab;
                    s.isProxy = true;
                }
            }

            species[id] = s;
        }
    }

    private static void LoadProfessions()
    {
        professions = new Dictionary<string, ProfessionType>(StringComparer.OrdinalIgnoreCase);

        TextAsset file = Resources.Load(OGGetAddress.files + "ProfessionTypes") as TextAsset;
        if (file == null)
        {
            Debug.LogWarning("[RPG] ProfessionTypes.json not found (Resources/files/). Legacy table applies.");
            return;
        }

        ProfessionTypes data = null;
        try { data = JsonUtility.FromJson<ProfessionTypes>(file.text); }
        catch (Exception e) { Debug.LogWarning("[RPG] ProfessionTypes.json invalid: " + e.Message); }

        if (data == null || data.professionTypesData == null)
            return;

        foreach (ProfessionType p in data.professionTypesData)
        {
            if (p == null || string.IsNullOrEmpty(p.type))
            {
                Debug.LogWarning("[RPG] Profession row without id skipped.");
                continue;
            }

            string id = p.type.Trim().ToLowerInvariant();
            if (professions.ContainsKey(id))
            {
                Debug.LogWarning("[RPG] Duplicate profession id skipped: " + id);
                continue;
            }

            p.type = id;
            p.shipSpeedMultiplier = ClampMultiplier(p.shipSpeedMultiplier, "profession " + id + " ship");
            p.footWalkMultiplier = ClampMultiplier(p.footWalkMultiplier, "profession " + id + " walk");
            p.footRunMultiplier = ClampMultiplier(p.footRunMultiplier, "profession " + id + " run");
            ClampAttrMods(p);
            p.startingCredits = Math.Max(0, p.startingCredits);

            if (p.startingItems != null)
            {
                List<ItemStackEntry> clean = new List<ItemStackEntry>();
                foreach (ItemStackEntry stack in p.startingItems)
                {
                    if (stack == null || string.IsNullOrEmpty(stack.itemId) || stack.count <= 0)
                        continue;
                    if (InventoryFunctions.GetItemDef(stack.itemId) == null)
                    {
                        Debug.LogWarning("[RPG] Profession " + id + ": unknown starter item skipped: " + stack.itemId);
                        continue;
                    }
                    ItemStackEntry copy = new ItemStackEntry();
                    copy.itemId = stack.itemId.Trim().ToLowerInvariant();
                    copy.count = stack.count;
                    clean.Add(copy);
                }
                p.startingItems = clean.ToArray();
            }

            if (string.IsNullOrEmpty(p.startingArmor) == false)
            {
                ItemType armor = InventoryFunctions.GetItemDef(p.startingArmor);
                if (armor == null || string.Equals(armor.category, "armor", StringComparison.OrdinalIgnoreCase) == false)
                {
                    Debug.LogWarning("[RPG] Profession " + id + ": invalid starter armor ignored: " + p.startingArmor);
                    p.startingArmor = "";
                }
                else
                {
                    p.startingArmor = armor.type.Trim().ToLowerInvariant();
                }
            }

            professions[id] = p;
        }
    }

    private static float ClampMultiplier(float value, string label)
    {
        if (value < 0.5f || value > 2.0f)
        {
            Debug.LogWarning("[RPG] Multiplier out of range, clamped: " + label);
            return Math.Max(0.5f, Math.Min(2.0f, value));
        }
        return value;
    }

    private static void ClampAttrMods(SpeciesType s)
    {
        s.attrStrength = ClampMod(s.attrStrength);
        s.attrEndurance = ClampMod(s.attrEndurance);
        s.attrAgility = ClampMod(s.attrAgility);
        s.attrPerception = ClampMod(s.attrPerception);
        s.attrIntelligence = ClampMod(s.attrIntelligence);
        s.attrCharisma = ClampMod(s.attrCharisma);
        s.attrTechnique = ClampMod(s.attrTechnique);
    }

    private static void ClampAttrMods(ProfessionType p)
    {
        p.attrStrength = ClampMod(p.attrStrength);
        p.attrEndurance = ClampMod(p.attrEndurance);
        p.attrAgility = ClampMod(p.attrAgility);
        p.attrPerception = ClampMod(p.attrPerception);
        p.attrIntelligence = ClampMod(p.attrIntelligence);
        p.attrCharisma = ClampMod(p.attrCharisma);
        p.attrTechnique = ClampMod(p.attrTechnique);
    }

    private static int ClampMod(int value)
    {
        return Math.Max(-3, Math.Min(3, value));
    }

    // ---- Application to the profile (new game) ----

    public static void ApplyStartingAttributes(PlayerProfile profile, string speciesId, string professionId)
    {
        if (profile == null)
            return;

        int[] mods = new int[7];
        SpeciesType s = GetSpecies(speciesId);
        ProfessionType p = GetProfession(professionId);

        if (s != null)
        {
            mods[0] += s.attrStrength;
            mods[1] += s.attrEndurance;
            mods[2] += s.attrAgility;
            mods[3] += s.attrPerception;
            mods[4] += s.attrIntelligence;
            mods[5] += s.attrCharisma;
            mods[6] += s.attrTechnique;
        }

        if (p != null)
        {
            mods[0] += p.attrStrength;
            mods[1] += p.attrEndurance;
            mods[2] += p.attrAgility;
            mods[3] += p.attrPerception;
            mods[4] += p.attrIntelligence;
            mods[5] += p.attrCharisma;
            mods[6] += p.attrTechnique;
        }

        profile.attrStrength = ClampAttr(PlayerProfile.AttributeBase + mods[0]);
        profile.attrEndurance = ClampAttr(PlayerProfile.AttributeBase + mods[1]);
        profile.attrAgility = ClampAttr(PlayerProfile.AttributeBase + mods[2]);
        profile.attrPerception = ClampAttr(PlayerProfile.AttributeBase + mods[3]);
        profile.attrIntelligence = ClampAttr(PlayerProfile.AttributeBase + mods[4]);
        profile.attrCharisma = ClampAttr(PlayerProfile.AttributeBase + mods[5]);
        profile.attrTechnique = ClampAttr(PlayerProfile.AttributeBase + mods[6]);
    }

    private static int ClampAttr(int value)
    {
        return Math.Max(PlayerProfile.AttributeMin, Math.Min(PlayerProfile.AttributeMax, value));
    }

    public static void ApplyStartingKit(PlayerProfile profile, string professionId)
    {
        if (profile == null)
            return;

        ProfessionType p = GetProfession(professionId);
        if (p == null)
        {
            Debug.LogWarning("[RPG] Unknown profession kit: " + professionId);
            return;
        }

        if (p.startingCredits > 0)
            PlayerProfileFunctions.EarnCredits(profile, p.startingCredits, "Profession kit");

        if (p.startingItems != null)
        {
            foreach (ItemStackEntry stack in p.startingItems)
            {
                if (stack == null)
                    continue;
                InventoryFunctions.Add(profile, stack.itemId, stack.count);
            }
        }

        if (p.startingWeapons != null && p.startingWeapons.Length > 0)
            UnlockStarterWeapons(profile, p.startingWeapons);

        if (string.IsNullOrEmpty(p.startingArmor) == false)
        {
            if (InventoryFunctions.Add(profile, p.startingArmor, 1) > 0)
            {
                if (EquipmentFunctions.SetEquippedArmor(profile, p.startingArmor) == false)
                    Debug.LogWarning("[RPG] Starter armor could not be equipped: " + p.startingArmor);
            }
        }

        if (p.startingStanding != null)
        {
            foreach (ReputationEntry entry in p.startingStanding)
            {
                if (entry == null || string.IsNullOrEmpty(entry.faction))
                    continue;
                ReputationFunctions.SetStanding(profile, entry.faction, entry.standing);
            }
        }
    }

    // Foot arsenal unlocks live in FootWeaponCombat (persisted by the v1 save
    // fields). Merge-only: never removes player unlocks. Unknown ids are
    // filtered by ImportAmmo itself.
    private static void UnlockStarterWeapons(PlayerProfile profile, string[] weaponIds)
    {
        string first = null;
        foreach (string id in weaponIds)
        {
            if (string.IsNullOrEmpty(id) == false)
            {
                first = id.Trim().ToLowerInvariant();
                break;
            }
        }

        if (string.IsNullOrEmpty(first) == false)
            profile.equippedWeapon = first;

        try
        {
            if (FootWeaponCombat.Instance == null)
            {
                Debug.LogWarning("[RPG] FootWeaponCombat unavailable; starter weapons stored, unlock on next sync.");
                return;
            }

            List<string> merged = new List<string>(FootWeaponCombat.Instance.ExportUnlocked() ?? new string[0]);
            foreach (string id in weaponIds)
            {
                if (string.IsNullOrEmpty(id))
                    continue;
                string key = id.Trim().ToLowerInvariant();
                bool found = false;
                foreach (string owned in merged)
                {
                    if (string.Equals(owned, key, StringComparison.OrdinalIgnoreCase))
                    {
                        found = true;
                        break;
                    }
                }
                if (found == false)
                    merged.Add(key);
            }

            FootWeaponCombat.Instance.ImportAmmo(
                string.IsNullOrEmpty(first) ? FootWeaponCombat.Instance.EquippedWeaponId : first,
                FootWeaponCombat.Instance.ExportAmmo(),
                merged.ToArray());
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] Starter weapon unlock failed: " + e.Message);
        }
    }
}
