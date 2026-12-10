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
    // Universal NPC role (one prefab per type, no enemy/friend duplicates):
    // empty or "hostile" = legacy hostile; "neutral" only fights back when
    // provoked; "friendly" never attacks unless provoked. Faction plugs into
    // the Reputation standings (high standing pacifies, low standing angers).
    public string disposition;
    public string faction;
    // Patrol: wander radius around home (<= 0 = legacy 15 m). Herd: bias the
    // wander target toward nearby allies within this radius (<= 0 = off).
    public float patrolRadius;
    public float herdRadius;
}

[Serializable]
public class EnemyTypes
{
    public EnemyType[] enemyTypesData;
}
