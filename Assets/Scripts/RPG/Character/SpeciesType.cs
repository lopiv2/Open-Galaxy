using System;
using UnityEngine;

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
    // Optional tint selector slots (e.g. twi'lek skin/jacket/clothes).
    // Null/empty = species has no colorable materials.
    public ColorSlotType[] colorSlots;
    // Optional profession -> prefab variants (e.g. twi'lek explorer).
    // "*" profession = wildcard fallback for every profession.
    public ProfessionPrefabType[] professionPrefabs;
    // Optional interchangeable heads hung from the Head bone at runtime
    // (e.g. twi'lek). Empty = species body already includes its head.
    public HeadOptionType[] headOptions;
}

[Serializable]
public class HeadOptionType
{
    public string id;
    public string label;
    // Resources path of the head prefab (root transform = bone-local offset).
    public string prefabResource;
    // Optional: "male"/"female"; empty = valid for any gender.
    public string gender;
}

[Serializable]
public class ProfessionPrefabType
{
    public string profession;
    public string gender;
    public string prefabResource;
}

[Serializable]
public class ColorOptionType
{
    public string id;
    public string label;
    public Color tint;
}

[Serializable]
public class ColorSlotType
{
    public string slot;
    public string label;
    public ColorOptionType[] options;
}

[Serializable]
public class SpeciesTypes
{
    public SpeciesType[] speciesTypesData;
}
