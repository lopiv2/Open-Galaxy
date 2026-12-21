using System;

// M02 - Profession catalog DTO. Lives in Resources/files/ProfessionTypes.json.
// `type` is the stable id. startingItems reuses ItemStackEntry, equipment
// references FootWeaponType ids (WeaponTypes.json) and armor item ids
// (ItemTypes.json), standing reuses ReputationEntry.
[Serializable]
public class ProfessionType
{
    public string type;
    public string displayName;
    public string description;
    public float shipSpeedMultiplier;
    public float footWalkMultiplier;
    public float footRunMultiplier;
    public int attrStrength;
    public int attrEndurance;
    public int attrAgility;
    public int attrPerception;
    public int attrIntelligence;
    public int attrCharisma;
    public int attrTechnique;
    public string bonusText;
    public int startingCredits;
    public ItemStackEntry[] startingItems;
    public string[] startingWeapons;
    public string startingArmor;
    public ReputationEntry[] startingStanding;
    // Body prefab for this profession (headless shell with a CharacterHeadSlot
    // when available). Empty = fall back to the species body.
    public string bodyPrefabResource;
    // Optional selectable bodies for this profession (BODY dropdown). The
    // head still comes from the species, never from the body choice.
    public BodyOptionType[] bodyOptions;
}

[Serializable]
public class BodyOptionType
{
    public string id;
    public string label;
    public string prefabResource;
    // Optional: "male"/"female"; empty = valid for any gender.
    public string gender;
}

[Serializable]
public class ProfessionTypes
{
    public ProfessionType[] professionTypesData;
}
