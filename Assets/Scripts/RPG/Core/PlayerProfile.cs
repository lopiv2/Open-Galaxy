using System;
using UnityEngine;

// M01 - RPG Core. Runtime player profile (state holder; logic lives in
// PlayerProfileFunctions). DontDestroyOnLoad singleton, same bootstrap idiom
// as FootWeaponCombat / GroundCharacterController.
// Arrays (not Dictionaries) so Unity + JsonUtility serialize the profile.
public class PlayerProfile : MonoBehaviour
{
    public static PlayerProfile Instance { get; private set; }

    // Stable attribute ids (M01 decision: 7 attributes, Spanish display).
    public const string AttrStrength = "strength";
    public const string AttrEndurance = "endurance";
    public const string AttrAgility = "agility";
    public const string AttrPerception = "perception";
    public const string AttrIntelligence = "intelligence";
    public const string AttrCharisma = "charisma";
    public const string AttrTechnique = "technique";

    public const int AttributeBase = 5;
    public const int AttributeMin = 1;
    public const int AttributeMax = 15;
    public const int MaxLevel = 50;
    public const int MaxCredits = 9999999;

    [Header("Identity")]
    public string characterName = "Rookie";
    public string speciesId = "human";
    public string professionId = "pilot";
    public string factionId = "rebel";

    [Header("Progression")]
    public int level = 1;
    public int xp = 0;
    public int unspentAttributePoints = 0;
    public int attrStrength = AttributeBase;
    public int attrEndurance = AttributeBase;
    public int attrAgility = AttributeBase;
    public int attrPerception = AttributeBase;
    public int attrIntelligence = AttributeBase;
    public int attrCharisma = AttributeBase;
    public int attrTechnique = AttributeBase;

    [Header("Economy & Loadout")]
    public int credits = 0;
    public string equippedWeapon = "dh17_blaster";
    public string equippedArmor = "";

    [Header("Collections (persisted)")]
    public ItemStackEntry[] inventory = new ItemStackEntry[0];
    public ReputationEntry[] reputation = new ReputationEntry[0];
    public QuestLogEntry[] quests = new QuestLogEntry[0];

    public static void Ensure()
    {
        if (Instance != null)
            return;

        GameObject go = new GameObject("RPGPlayerProfile");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<PlayerProfile>();
        PlayerProfileFunctions.ApplyCharacterSelection(Instance);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}
