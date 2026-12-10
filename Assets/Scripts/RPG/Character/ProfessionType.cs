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
}

[Serializable]
public class ProfessionTypes
{
    public ProfessionType[] professionTypesData;
}
