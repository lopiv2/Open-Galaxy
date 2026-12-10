using System;

// M03 - Enemy catalog DTO. Lives in Resources/files/EnemyTypes.json
// (same JsonUtility idiom as the other catalogs). `type` is the stable id,
// `prefab` resolves under Resources/objects/creatures/.
[Serializable]
public class EnemyType
{
    public string type;
    public string displayName;
    public string prefab;
    public int maxHP;
    public int shield;
    public float armor;
    public float speed;
    public int damage;
    public float attackRange;
    public float attackCooldown;
    public float aggroRange;
    public float leashRange;
    public int xpReward;
    public float scale;
    // Melee stance: at or inside this distance the enemy drops locomotion
    // for the bouncing-fight loop (guarded: needs the state to exist).
    public float stanceRange;
    // Impact delay: seconds from gesture start to damage (matches the punch
    // contact frame; stepping out of range during the windup dodges it).
    public float strikeDelay;
}

[Serializable]
public class EnemyTypes
{
    public EnemyType[] enemyTypesData;
}
