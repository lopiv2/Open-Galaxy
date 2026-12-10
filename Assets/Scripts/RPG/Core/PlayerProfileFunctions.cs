using System;
using System.Collections.Generic;
using UnityEngine;

// M01 - RPG Core. All PlayerProfile mutations live here (state holder +
// static Functions split, per ARCHITECTURE.md). Every mutation validates,
// clamps and emits an RPGEventBus event; gameplay code never touches the
// profile directly.
public static class PlayerProfileFunctions
{
    public static string[] AttributeIds = new string[]
    {
        PlayerProfile.AttrStrength,
        PlayerProfile.AttrEndurance,
        PlayerProfile.AttrAgility,
        PlayerProfile.AttrPerception,
        PlayerProfile.AttrIntelligence,
        PlayerProfile.AttrCharisma,
        PlayerProfile.AttrTechnique
    };

    private static readonly Dictionary<string, string> AttributeNames =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { PlayerProfile.AttrStrength, "Fuerza" },
        { PlayerProfile.AttrEndurance, "Resistencia" },
        { PlayerProfile.AttrAgility, "Agilidad" },
        { PlayerProfile.AttrPerception, "Percepci\u00f3n" },
        { PlayerProfile.AttrIntelligence, "Inteligencia" },
        { PlayerProfile.AttrCharisma, "Carisma" },
        { PlayerProfile.AttrTechnique, "T\u00e9cnica" }
    };

    public static string GetAttributeName(string id)
    {
        if (string.IsNullOrEmpty(id))
            return id;

        string name;
        if (AttributeNames.TryGetValue(id.Trim(), out name))
            return name;

        return id;
    }

    // First-run wiring: the Galaxy character screen stays the UI source of
    // truth in M01; the profile mirrors it (M02 makes species/professions
    // data-driven and this becomes a catalog lookup).
    public static void ApplyCharacterSelection(PlayerProfile profile)
    {
        if (profile == null)
            return;

        try
        {
            if (string.IsNullOrEmpty(GalaxyCharacterCreator.CharacterName) == false)
                profile.characterName = GalaxyCharacterCreator.CharacterName.Trim();

            if (string.IsNullOrEmpty(GalaxyCharacterCreator.SelectedSpeciesId) == false)
                profile.speciesId = GalaxyCharacterCreator.SelectedSpeciesId.Trim().ToLowerInvariant();

            if (string.IsNullOrEmpty(GalaxyCharacterCreator.SelectedProfessionId) == false)
                profile.professionId = GalaxyCharacterCreator.SelectedProfessionId.Trim().ToLowerInvariant();

            if (string.IsNullOrEmpty(GalaxyModeFunctions.SelectedFaction) == false)
                profile.factionId = GalaxyModeFunctions.SelectedFaction.Trim().ToLowerInvariant();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] Could not mirror character selection: " + e.Message);
        }
    }

    public static int GetAttribute(PlayerProfile profile, string id)
    {
        if (profile == null || string.IsNullOrEmpty(id))
            return PlayerProfile.AttributeBase;

        switch (id.Trim().ToLowerInvariant())
        {
            case PlayerProfile.AttrStrength: return profile.attrStrength;
            case PlayerProfile.AttrEndurance: return profile.attrEndurance;
            case PlayerProfile.AttrAgility: return profile.attrAgility;
            case PlayerProfile.AttrPerception: return profile.attrPerception;
            case PlayerProfile.AttrIntelligence: return profile.attrIntelligence;
            case PlayerProfile.AttrCharisma: return profile.attrCharisma;
            case PlayerProfile.AttrTechnique: return profile.attrTechnique;
            default: return PlayerProfile.AttributeBase;
        }
    }

    // Level-up points are spent here (spending UI arrives in M12; the API is
    // final so M03/M05 can grant build choices without changes).
    public static bool SpendAttributePoint(PlayerProfile profile, string id)
    {
        if (profile == null || string.IsNullOrEmpty(id))
            return false;

        string key = id.Trim().ToLowerInvariant();
        int current = GetAttribute(profile, key);

        if (profile.unspentAttributePoints <= 0 || current >= PlayerProfile.AttributeMax)
            return false;

        switch (key)
        {
            case PlayerProfile.AttrStrength: profile.attrStrength++; break;
            case PlayerProfile.AttrEndurance: profile.attrEndurance++; break;
            case PlayerProfile.AttrAgility: profile.attrAgility++; break;
            case PlayerProfile.AttrPerception: profile.attrPerception++; break;
            case PlayerProfile.AttrIntelligence: profile.attrIntelligence++; break;
            case PlayerProfile.AttrCharisma: profile.attrCharisma++; break;
            case PlayerProfile.AttrTechnique: profile.attrTechnique++; break;
            default: return false;
        }

        profile.unspentAttributePoints--;
        return true;
    }

    public static void EarnCredits(PlayerProfile profile, int amount, string reason)
    {
        if (profile == null || amount <= 0)
            return;

        profile.credits = Math.Min(PlayerProfile.MaxCredits, profile.credits + amount);
        RPGEventBus.Emit("credits_changed", profile.credits.ToString());
    }

    public static bool SpendCredits(PlayerProfile profile, int amount)
    {
        if (profile == null || amount <= 0)
            return false;

        if (profile.credits < amount)
            return false;

        profile.credits -= amount;
        RPGEventBus.Emit("credits_changed", profile.credits.ToString());
        return true;
    }

    public static void ResetNew(PlayerProfile profile)
    {
        if (profile == null)
            return;

        profile.level = 1;
        profile.xp = 0;
        profile.unspentAttributePoints = 0;
        profile.attrStrength = PlayerProfile.AttributeBase;
        profile.attrEndurance = PlayerProfile.AttributeBase;
        profile.attrAgility = PlayerProfile.AttributeBase;
        profile.attrPerception = PlayerProfile.AttributeBase;
        profile.attrIntelligence = PlayerProfile.AttributeBase;
        profile.attrCharisma = PlayerProfile.AttributeBase;
        profile.attrTechnique = PlayerProfile.AttributeBase;
        profile.credits = 0;
        profile.equippedWeapon = "dh17_blaster";
        profile.equippedArmor = "";
        profile.inventory = new ItemStackEntry[0];
        profile.reputation = new ReputationEntry[0];
        profile.quests = new QuestLogEntry[0];
        ApplyCharacterSelection(profile);
    }

    // ---- Save snapshot (stored as GalaxySaveData.rpgJson, no type coupling
    // between Galaxy and RPG: just a string field, see ARCHITECTURE.md). ----

    public static string ExportSnapshotJson()
    {
        try
        {
            PlayerProfile.Ensure();
            PlayerProfile profile = PlayerProfile.Instance;
            if (profile == null)
                return "";

            RPGProfileSnapshot snap = new RPGProfileSnapshot();
            snap.version = 2;
            snap.characterName = profile.characterName;
            snap.species = profile.speciesId;
            snap.profession = profile.professionId;
            snap.faction = profile.factionId;
            snap.level = profile.level;
            snap.xp = profile.xp;
            snap.unspentAttributePoints = profile.unspentAttributePoints;
            snap.attrStrength = profile.attrStrength;
            snap.attrEndurance = profile.attrEndurance;
            snap.attrAgility = profile.attrAgility;
            snap.attrPerception = profile.attrPerception;
            snap.attrIntelligence = profile.attrIntelligence;
            snap.attrCharisma = profile.attrCharisma;
            snap.attrTechnique = profile.attrTechnique;
            snap.credits = profile.credits;
            snap.equippedWeapon = profile.equippedWeapon;
            snap.equippedArmor = profile.equippedArmor;
            try
            {
                FootVitals.Ensure();
                if (FootVitals.Instance != null)
                {
                    snap.hp = FootVitals.Instance.hp;
                    snap.shield = FootVitals.Instance.shield;
                }
            }
            catch (Exception) { }
            snap.inventory = profile.inventory ?? new ItemStackEntry[0];
            snap.reputation = profile.reputation ?? new ReputationEntry[0];
            snap.quests = profile.quests ?? new QuestLogEntry[0];
            return JsonUtility.ToJson(snap);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] Snapshot export failed: " + e.Message);
            return "";
        }
    }

    public static void ImportSnapshotJson(string json)
    {
        try
        {
            PlayerProfile.Ensure();
            PlayerProfile profile = PlayerProfile.Instance;
            if (profile == null)
                return;

            if (string.IsNullOrEmpty(json))
            {
                ResetNew(profile);
                RPGEventBus.Emit("profile_loaded", profile.characterName ?? "");
                return;
            }

            RPGProfileSnapshot snap = JsonUtility.FromJson<RPGProfileSnapshot>(json);
            if (snap == null)
            {
                ResetNew(profile);
                return;
            }

            if (string.IsNullOrEmpty(snap.characterName) == false)
                profile.characterName = snap.characterName;
            if (string.IsNullOrEmpty(snap.species) == false)
                profile.speciesId = snap.species.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(snap.profession) == false)
                profile.professionId = snap.profession.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(snap.faction) == false)
                profile.factionId = snap.faction.Trim().ToLowerInvariant();

            profile.level = Math.Max(1, Math.Min(PlayerProfile.MaxLevel, snap.level));
            profile.xp = Math.Max(0, snap.xp);
            profile.unspentAttributePoints = Math.Max(0, snap.unspentAttributePoints);
            profile.attrStrength = ClampAttr(snap.attrStrength);
            profile.attrEndurance = ClampAttr(snap.attrEndurance);
            profile.attrAgility = ClampAttr(snap.attrAgility);
            profile.attrPerception = ClampAttr(snap.attrPerception);
            profile.attrIntelligence = ClampAttr(snap.attrIntelligence);
            profile.attrCharisma = ClampAttr(snap.attrCharisma);
            profile.attrTechnique = ClampAttr(snap.attrTechnique);
            profile.credits = Math.Max(0, Math.Min(PlayerProfile.MaxCredits, snap.credits));
            if (string.IsNullOrEmpty(snap.equippedWeapon) == false)
                profile.equippedWeapon = snap.equippedWeapon;
            profile.equippedArmor = snap.equippedArmor ?? "";
            ApplyVitalsSnapshot(snap);
            profile.inventory = InventoryFunctions.CleanStacks(snap.inventory);
            profile.reputation = ReputationFunctions.CleanEntries(snap.reputation);
            profile.quests = QuestLogFunctions.CleanQuests(snap.quests);

            // Push the saved character back into the Galaxy selectors so the
            // rest of the game (prefab, ship bonuses, faction) follows it.
            GalaxyCharacterCreator.CharacterName = profile.characterName;
            GalaxyCharacterCreator.SelectedSpeciesId = profile.speciesId;
            GalaxyCharacterCreator.SelectedProfessionId = profile.professionId;
            GalaxyModeFunctions.SelectedFaction = profile.factionId;
            try { GroundCharacterController.SelectPilotPrefab(GalaxyCharacterCreator.GetPilotPrefabResource()); }
            catch (Exception) { }
            try
            {
                if (FootWeaponCombat.Instance != null)
                    FootWeaponCombat.Instance.ImportAmmo(profile.equippedWeapon,
                        FootWeaponCombat.Instance.ExportAmmo(),
                        FootWeaponCombat.Instance.ExportUnlocked());
            }
            catch (Exception) { }

            RPGEventBus.Emit("profile_loaded", profile.characterName ?? "");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] Snapshot import failed, fresh profile: " + e.Message);
            try { ResetNew(PlayerProfile.Instance); } catch (Exception) { }
        }
    }

    private static int ClampAttr(int value)
    {
        return Math.Max(PlayerProfile.AttributeMin, Math.Min(PlayerProfile.AttributeMax, value));
    }

    // M03 snapshot v2: v1 saves (or -1) restore full vitals.
    private static void ApplyVitalsSnapshot(RPGProfileSnapshot snap)
    {
        try
        {
            FootVitals.Ensure();
            if (FootVitals.Instance == null)
                return;

            if (snap == null || snap.version < 2 || snap.hp < 0f)
            {
                FootVitals.HealFull();
                return;
            }

            FootVitals.Instance.hp = Math.Max(1f, Math.Min(FootVitals.Instance.MaxHP, snap.hp));
            FootVitals.Instance.shield = Math.Max(0f, Math.Min(FootVitals.Instance.MaxShield, snap.shield));
            FootVitals.Instance.dead = false;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] Vitals snapshot ignored: " + e.Message);
        }
    }
}

// Stored inside GalaxySaveData.rpgJson (v2). Own version so the RPG section
// can migrate independently of the world section.
[Serializable]
public class RPGProfileSnapshot
{
    public int version = 2;
    public string characterName = "Rookie";
    public string species = "human";
    public string profession = "pilot";
    public string faction = "rebel";
    public int level = 1;
    public int xp = 0;
    public int unspentAttributePoints = 0;
    public int attrStrength = PlayerProfile.AttributeBase;
    public int attrEndurance = PlayerProfile.AttributeBase;
    public int attrAgility = PlayerProfile.AttributeBase;
    public int attrPerception = PlayerProfile.AttributeBase;
    public int attrIntelligence = PlayerProfile.AttributeBase;
    public int attrCharisma = PlayerProfile.AttributeBase;
    public int attrTechnique = PlayerProfile.AttributeBase;
    public int credits = 0;
    public string equippedWeapon = "dh17_blaster";
    public string equippedArmor = "";
    // M03 snapshot v2: vitals (-1 = legacy save -> restore full).
    public float hp = -1f;
    public float shield = -1f;
    public ItemStackEntry[] inventory = new ItemStackEntry[0];
    public ReputationEntry[] reputation = new ReputationEntry[0];
    public QuestLogEntry[] quests = new QuestLogEntry[0];
}
