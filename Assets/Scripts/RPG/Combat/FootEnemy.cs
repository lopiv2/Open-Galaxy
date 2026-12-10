using System;
using System.Collections;
using UnityEngine;

// M03 - One hostile on foot. Holds HP/shield from its EnemyType def,
// resolves hits from the player's foot weapon (FootWeaponCombat checks
// GetComponentInParent<FootEnemy> on the aim collider). On death: falls,
// fades via destroy timer, emits "foot_kill" ("xpReward|type").
// Prefab-first: creature prefabs already carry FootEnemy + FootEnemyAI +
// hit collider + OverheadHealth child. Setup only binds catalog data
// (def/hp/shield); Ensure* calls below are legacy fallback for instances
// spawned before the prefab migration.
[RequireComponent(typeof(FootEnemyAI))]
[RequireComponent(typeof(CapsuleCollider))]
public class FootEnemy : MonoBehaviour
{
    public EnemyType def;
    public float hp;
    public float shield;
    public bool dead;
    // Set on any damage taken: neutral/friendly NPCs fight back in
    // self-defense (see FootDiplomacy).
    public bool provoked;
    private float lastReactTime = -100f;

    public float Armor
    {
        get { return def != null ? Mathf.Clamp01(def.armor) : 0f; }
    }

    public bool HostileToPlayer
    {
        get { return FootDiplomacy.IsHostile(def, provoked); }
    }

    public static FootEnemy Setup(GameObject go, EnemyType enemyDef)
    {
        if (go == null || enemyDef == null)
            return null;

        // Legacy fallback: prefab-first instances already carry these.
        EnsureCollider(go);
        EnsureAI(go);

        FootEnemy enemy = go.GetComponent<FootEnemy>();
        if (enemy == null)
            enemy = go.AddComponent<FootEnemy>();

        enemy.def = enemyDef;
        enemy.hp = Math.Max(1, enemyDef.maxHP);
        enemy.shield = Math.Max(0, enemyDef.shield);
        enemy.dead = false;

        float scale = enemyDef.scale > 0f ? enemyDef.scale : 1f;
        if (Math.Abs(scale - 1f) > 0.001f)
            go.transform.localScale = go.transform.localScale * scale;

        // Build after applying the catalog scale so the bar's counter-scale
        // and head offset are calculated from the final model dimensions.
        try { FootEnemyHealthBar.Ensure(go, enemy); }
        catch (Exception) { }

        return enemy;
    }

    // Creature prefabs ship visuals + logic; combat needs a hit volume.
    // Prefab roots may carry import scale (Tusken x30): size the capsule in
    // world units by compensating the lossy scale, or it becomes a giant.
    // Prefab-first instances already carry it; this only patches legacy
    // spawns.
    private static void EnsureCollider(GameObject go)
    {
        if (go.GetComponentInChildren<Collider>(true) != null)
            return;

        Vector3 ls = go.transform.lossyScale;
        float sx = Mathf.Abs(ls.x) > 0.001f ? Mathf.Abs(ls.x) : 1f;
        float sy = Mathf.Abs(ls.y) > 0.001f ? Mathf.Abs(ls.y) : 1f;
        float sz = Mathf.Abs(ls.z) > 0.001f ? Mathf.Abs(ls.z) : 1f;

        CapsuleCollider capsule = go.AddComponent<CapsuleCollider>();
        capsule.height = 1.8f / sy;
        capsule.radius = 0.4f / Math.Min(sx, sz);
        capsule.center = new Vector3(0f, 0.9f / sy, 0f);
    }

    // Legacy fallback: prefab-first instances already carry the AI.
    private static void EnsureAI(GameObject go)
    {
        if (go.GetComponent<FootEnemyAI>() == null)
            go.AddComponent<FootEnemyAI>();
    }

    // Returns true when this hit killed the enemy. isMelee: fists/claws.
    // isHeavy: high-power lasers (dl44+). Selects the death animation.
    // Melee hits always thud (punch SFX) so fists feel like they connect.
    public bool TakeDamage(float amount, Vector3 hitPoint, bool isMelee = false, bool isHeavy = false)
    {
        if (dead || amount <= 0f)
            return false;

        // Any hit provokes: neutral/friendly instances defend themselves.
        provoked = true;

        float remaining = amount;

        if (shield > 0f)
        {
            float absorbed = Math.Min(shield, remaining);
            shield -= absorbed;
            remaining -= absorbed;
        }

        if (remaining > 0f)
            hp -= remaining;

        if (isMelee)
        {
            try { CombatAudio.PlayPunch(hitPoint); }
            catch (Exception) { }
        }

        if (hp <= 0f)
        {
            dead = true;
            hp = 0f;
            string deathState = isMelee ? "DyingMelee" : (isHeavy ? "FlyingBack" : "FallingBack");
            StartCoroutine(DeathRoutine(deathState));
            RPGEventBus.Emit("foot_kill", (def != null ? def.xpReward : 0) + "|" + (def != null ? def.type : "unknown"));
            return true;
        }

        PlayHitReaction();
        return false;
    }

    private void PlayHitReaction()
    {
        try
        {
            if (Time.time - lastReactTime < 0.5f)
                return;

            Animator animator = GetComponentInChildren<Animator>(true);
            if (animator == null || CombatAnim.HasState(animator, "HitBody") == false)
                return;

            lastReactTime = Time.time;
            CombatAnim.PlayOneShot(this, animator, "HitBody", 0, 0.9f, "Idle",
                () => dead == false);
        }
        catch (Exception) { }
    }

    private IEnumerator DeathRoutine(string deathState)
    {
        try
        {
            FootEnemyAI ai = GetComponent<FootEnemyAI>();
            if (ai != null)
                ai.enabled = false;
        }
        catch (Exception) { }

        // Cause-based death clip when the controller has it; otherwise the
        // legacy fall-over + sink. Either way the corpse is gone in ~2.6 s.
        bool animated = false;

        try
        {
            Animator animator = GetComponentInChildren<Animator>(true);
            if (animator != null && string.IsNullOrEmpty(deathState) == false
                && CombatAnim.HasState(animator, deathState))
            {
                animator.CrossFadeInFixedTime(deathState, 0.1f, 0);
                animated = true;
            }
        }
        catch (Exception) { }

        if (animated == false)
        {
            float t = 0f;
            Quaternion fallen = transform.rotation * Quaternion.Euler(-90f, 0f, 0f);
            Vector3 start = transform.position;

            while (t < 0.45f)
            {
                t += Time.deltaTime;
                try { transform.rotation = Quaternion.Slerp(transform.rotation, fallen, Math.Min(1f, t * 4f)); }
                catch (Exception) { break; }
                yield return null;
            }

            float wait = 0f;
            while (wait < 2.1f)
            {
                wait += Time.deltaTime;
                try { transform.position = start + Vector3.down * (wait * 0.15f); }
                catch (Exception) { break; }
                yield return null;
            }
        }
        else
        {
            yield return new WaitForSeconds(2.6f);
        }

        Destroy(gameObject);
    }
}
