using System;
using UnityEngine;

// M03 - Melee chaser AI. Wander around home -> chase the player on foot
// inside aggroRange -> contact attack with cooldown -> return when beyond
// leashRange. Terrain follow reuses the PlanetCreatures 4 Hz sampling rule
// (only Tile_* counts as ground). Silent by design (no anim clip required:
// the prefab walk cycle is driven through the Speed blend when available).
// M03d - Universal NPC: hostility comes from FootDiplomacy (data-driven, not
// per-prefab). Non-hostile instances skip chase/attack and just patrol the
// home area, drifting toward the pack (herdRadius) with separation so the
// group reads as a herd instead of a stack.
public class FootEnemyAI : MonoBehaviour
{
    private FootEnemy enemy;
    private Vector3 home;
    private Vector3 wanderTarget;
    private float attackTimer;
    private float groundY;
    private float groundTimer;
    private System.Random rng;
    private bool bouncing;
    private bool? hasBounce;
    private Animator cachedAnimator;
    private GroundFootprints footprints;
    private readonly System.Collections.Generic.List<FootEnemy> herdCache =
        new System.Collections.Generic.List<FootEnemy>();
    private float herdTimer;

    private void Awake()
    {
        enemy = GetComponent<FootEnemy>();
        home = transform.position;
        wanderTarget = home;
        groundY = transform.position.y;
        rng = new System.Random(GetHashCode() ^ Environment.TickCount);
        footprints = GetComponent<GroundFootprints>();
    }

    private void Update()
    {
        if (enemy == null || enemy.dead || enemy.def == null)
            return;

        if (GalaxyPlanetEntry.IsOnPlanet == false || GalaxyPlanetEntry.IsTransitioning)
            return;

        if (GalaxyMapController.IsMapOpen || GalaxyMapController.IsTraveling)
            return;

        GroundCharacterController walker = GroundCharacterController.Instance;
        bool playerOnFoot = walker != null && walker.IsActive && walker.CharacterObject != null;

        float dt = Time.deltaTime;
        attackTimer -= dt;

        Vector3 position = transform.position;

        bool hostile = true;
        try { hostile = enemy.HostileToPlayer; }
        catch (Exception) { }

        if (playerOnFoot && hostile)
        {
            Vector3 playerPos = walker.CharacterObject.transform.position;
            float flatDist = FlatDistance(position, playerPos);

            if (flatDist <= enemy.def.attackRange)
            {
                ManageBounce(true);
                Face(position, playerPos, dt);
                TryAttack(playerPos);
                FollowGround(ref position, dt, false);
                transform.position = position;
                return;
            }

            if (flatDist <= enemy.def.aggroRange)
            {
                ManageBounce(flatDist <= StanceRange());
                MoveTowards(position, playerPos, enemy.def.speed, dt, out position);
                FollowGround(ref position, dt, true);
                transform.position = position;
                return;
            }

            if (flatDist > enemy.def.leashRange)
            {
                ManageBounce(false);
                MoveTowards(position, home, enemy.def.speed, dt, out position);
                FollowGround(ref position, dt, true);
                transform.position = position;
                return;
            }
        }

        // Patrol the home area (data-driven radius), drifting toward the
        // pack so grouped spawns read as a herd instead of lone wanderers.
        ManageBounce(false);
        if (FlatDistance(position, wanderTarget) < 2f)
            wanderTarget = PickWanderTarget(position);

        MoveTowards(position, wanderTarget, enemy.def.speed * 0.4f, dt, out position);
        FollowGround(ref position, dt, true);
        transform.position = position;
    }

    private float StanceRange()
    {
        if (enemy != null && enemy.def != null && enemy.def.stanceRange > 0f)
            return enemy.def.stanceRange;
        return 8f;
    }

    // Melee stance: inside stance range the enemy drops locomotion for the
    // bouncing-fight loop (guarded: without the clip everything keeps
    // working exactly as before).
    private void ManageBounce(bool want)
    {
        if (cachedAnimator == null)
        {
            try { cachedAnimator = GetComponentInChildren<Animator>(true); }
            catch (Exception) { }
        }

        if (hasBounce == null)
            hasBounce = cachedAnimator != null && CombatAnim.HasState(cachedAnimator, "BouncingFight");

        if (want && hasBounce == true && bouncing == false)
        {
            bouncing = true;
            try { cachedAnimator.CrossFadeInFixedTime("BouncingFight", 0.2f, 0); }
            catch (Exception) { bouncing = false; }
            return;
        }

        if (want == false && bouncing)
        {
            bouncing = false;
            try
            {
                if (cachedAnimator != null && CombatAnim.HasState(cachedAnimator, "Idle"))
                    cachedAnimator.CrossFadeInFixedTime("Idle", 0.2f, 0);
            }
            catch (Exception) { }
        }
    }

    private void TryAttack(Vector3 playerPos)
    {
        if (attackTimer > 0f)
            return;

        attackTimer = Math.Max(0.5f, enemy.def.attackRange > 0f ? enemy.def.attackCooldown : 1.5f);

        // Claw gesture: Attack and PunchLeft alternate at random for variety
        // (Attack as legacy fallback), returning to the bouncing loop while
        // the fight is on.
        try
        {
            Animator animator = GetComponentInChildren<Animator>(true);
            string punch = "Attack";

            if (animator != null)
            {
                bool left = UnityEngine.Random.value < 0.5f;
                if (left && CombatAnim.HasState(animator, "PunchLeft"))
                    punch = "PunchLeft";
                else if (CombatAnim.HasState(animator, "Attack") == false
                    && CombatAnim.HasState(animator, "PunchLeft"))
                    punch = "PunchLeft";
            }

            if (animator != null && CombatAnim.HasState(animator, punch))
            {
                CombatAnim.PlayOneShot(this, animator, punch, 0, 0.95f,
                    (bouncing && hasBounce == true) ? "BouncingFight" : "Idle",
                    () => enemy != null && enemy.dead == false);
            }
        }
        catch (Exception) { }

        // Gesture now, damage on the impact frame (see StrikeAfterDelay).
        StartCoroutine(StrikeAfterDelay());
    }

    // Damage lands on the impact frame, not on the gesture start. Leaving
    // range during the windup dodges the hit (tolerance x1.3).
    private System.Collections.IEnumerator StrikeAfterDelay()
    {
        float delay = 0.45f;
        int rawDamage = 10;
        float reach = 2.2f * 1.3f;

        try
        {
            if (enemy == null || enemy.def == null)
                yield break;

            rawDamage = Math.Max(1, enemy.def.damage);
            if (enemy.def.strikeDelay > 0f)
                delay = enemy.def.strikeDelay;
            if (enemy.def.attackRange > 0f)
                reach = enemy.def.attackRange * 1.3f;
        }
        catch (Exception) { }

        yield return new WaitForSeconds(Math.Max(0.05f, delay));

        try
        {
            if (enemy == null || enemy.dead)
                yield break;

            GroundCharacterController walker = GroundCharacterController.Instance;
            if (walker == null || walker.IsActive == false || walker.CharacterObject == null)
                yield break;

            float flatDist = FlatDistance(transform.position, walker.CharacterObject.transform.position);

            if (flatDist <= reach)
            {
                FootVitals.DamagePlayer(rawDamage, true, false);
            }
        }
        catch (Exception) { }
    }

    private void MoveTowards(Vector3 from, Vector3 to, float speed, float dt, out Vector3 result)
    {
        Vector3 dir = to - from;
        dir.y = 0f;

        if (dir.sqrMagnitude < 0.01f)
        {
            result = from;
            return;
        }

        Face(from, to, dt);
        result = from + dir.normalized * Math.Min(speed * dt, dir.magnitude);
        ApplySeparation(ref result);
    }

    private void Face(Vector3 from, Vector3 to, float dt)
    {
        Vector3 dir = to - from;
        dir.y = 0f;

        if (dir.sqrMagnitude < 0.001f)
            return;

        Quaternion look = Quaternion.LookRotation(dir.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, 360f * dt);
    }

    private void FollowGround(ref Vector3 position, float dt, bool moving)
    {
        groundTimer -= dt;

        if (groundTimer <= 0f)
        {
            groundTimer = 0.25f;
            float ground = SampleGroundHeight(position);
            if (float.IsNaN(ground) == false)
                groundY = ground;
        }

        position.y = Mathf.Lerp(position.y, groundY, 1f - Mathf.Exp(-10f * dt));
        DriveWalkAnim(moving);

        // Universal prefab: footprints + terrain footstep audio come from
        // the GroundFootprints component on the same prefab (silent without
        // a TerrainStreamer, visuals still spawn on Tile_* ground).
        try
        {
            if (footprints != null)
                footprints.NotifyMove(position, transform.forward, moving);
        }
        catch (Exception) { }
    }

    private void DriveWalkAnim(bool moving)
    {
        try
        {
            Animator animator = GetComponentInChildren<Animator>(true);
            if (animator == null)
                return;

            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                if (p != null && p.name == "Speed")
                {
                    animator.SetFloat("Speed", moving ? enemy.def.speed : 0f);
                    break;
                }
            }
        }
        catch (Exception) { }
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // Patrol target: random point in the data-driven radius around home,
    // blended toward the pack centroid so grouped NPCs drift as a herd.
    private Vector3 PickWanderTarget(Vector3 position)
    {
        float radius = 15f;
        float herdRadius = 0f;
        try
        {
            if (enemy != null && enemy.def != null)
            {
                if (enemy.def.patrolRadius > 0f)
                    radius = enemy.def.patrolRadius;
                herdRadius = enemy.def.herdRadius;
            }
        }
        catch (Exception) { }

        Vector3 target = home + new Vector3(
            (float)(rng.NextDouble() - 0.5) * 2f * radius, 0f,
            (float)(rng.NextDouble() - 0.5) * 2f * radius);

        try
        {
            RefreshHerdCache(position, herdRadius);
            if (herdRadius > 0f && herdCache.Count > 0)
            {
                Vector3 centroid = Vector3.zero;
                foreach (FootEnemy ally in herdCache)
                {
                    if (ally != null)
                        centroid += ally.transform.position;
                }
                centroid /= Math.Max(1, herdCache.Count);
                target = Vector3.Lerp(target, centroid, 0.5f);
            }
        }
        catch (Exception) { }

        return target;
    }

    // Separation so the pack surrounds instead of stacking on one point.
    private void ApplySeparation(ref Vector3 result)
    {
        try
        {
            if (herdCache == null || herdCache.Count == 0)
                return;

            foreach (FootEnemy ally in herdCache)
            {
                if (ally == null || ally.gameObject == null)
                    continue;
                Vector3 away = new Vector3(
                    result.x - ally.transform.position.x, 0f,
                    result.z - ally.transform.position.z);
                float d = away.magnitude;
                if (d < 1.6f && d > 0.001f)
                    result += away.normalized * (1.6f - d) * 0.7f;
            }
        }
        catch (Exception) { }
    }

    private void RefreshHerdCache(Vector3 position, float herdRadius)
    {
        try
        {
            if (Time.time - herdTimer < 0.5f && herdCache.Count > 0)
                return;
            herdTimer = Time.time;
            herdCache.Clear();

            float scan = Math.Max(herdRadius * 2f, 20f);
            FootEnemy[] all = UnityEngine.Object.FindObjectsOfType<FootEnemy>();
            if (all == null)
                return;

            foreach (FootEnemy other in all)
            {
                if (other == null || other == enemy || other.dead)
                    continue;
                if (FlatDistance(position, other.transform.position) <= scan)
                    herdCache.Add(other);
            }
        }
        catch (Exception) { }
    }

    // Same rule as the planet systems: only terrain tiles count.
    private static float SampleGroundHeight(Vector3 worldPosition)
    {
        float probeY = Mathf.Max(worldPosition.y + 400f, 2000f);
        Vector3 origin = new Vector3(worldPosition.x, probeY, worldPosition.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, probeY + 2000f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == null || hit.transform.name.StartsWith("Tile_") == false)
                continue;
            if (hit.point.y > best)
                best = hit.point.y;
        }

        return float.IsNegativeInfinity(best) ? float.NaN : best;
    }
}
