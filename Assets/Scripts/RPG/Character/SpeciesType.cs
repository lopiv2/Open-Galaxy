using System;

// M02 - Species catalog DTO. Lives in Resources/files/SpeciesTypes.json
// (same JsonUtility idiom as ShipTypes/WeaponTypes). `type` is the stable
// id. Attribute fields are modifiers applied on top of the M01 base (5).
[Serializable]
public class SpeciesType
{
    public string type;
    public string displayName;
    public string description;
    public string prefabResource;
    public float walkMultiplier;
    public float runMultiplier;
    public int attrStrength;
    public int attrEndurance;
    public int attrAgility;
    public int attrPerception;
    public int attrIntelligence;
    public int attrCharisma;
    public int attrTechnique;
    public string bonusText;
    public bool isProxy;
}

[Serializable]
public class SpeciesTypes
{
    public SpeciesType[] speciesTypesData;
}
