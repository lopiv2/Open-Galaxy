using System;
using UnityEngine;
using UnityEngine.InputSystem;

// M03b - Fists with a fighting stance. V / gamepad East toggles melee mode
// (holstered only); while in stance every click / right trigger throws
// PunchLeft. Outside stance, clicking suggests the stance (throttled hint).
// Stance loop ("MeleeStance") and punch clips are guarded: the fists work
// with or without them.
public static class PlayerMelee
{
    public const float Range = 3.2f;
    public const float Cooldown = 1.05f;
    public const int BaseDamage = 6;
    // Punch clips are ~1.0 s non-looping: hold the full swing, never cut it.
    public const float PunchHold = 0.95f;
    // Impact lands on the contact frame, like NPC strikes (their
    // strikeDelay): gesture + whoosh now, raycast + damage + thud after
    // ImpactDelay, so a sidestepping target can dodge and the thud syncs
    // with the fist instead of sounding at the throw.
    public const float ImpactDelay = 0.45f;
    // Punch swing SFX (soft whoosh): always played on throw so the fists
    // feel responsive. The louder impact thud comes from FootEnemy
    // (TakeDamage with isMelee) only when something is actually hit, so a
    // landed punch thuds once and a miss just whooshes.
    public const float SwingVolume = 0.3f;

    public static bool StanceActive { get; private set; }

    private static float nextTime = 0f;
    private static bool rightSide = true;
    private static float hintTime = 0f;

    public static void HandleInput(GroundCharacterController walker)
    {
        if (walker == null || walker.CharacterObject == null || walker.CharacterAnimator == null)
            return;

        Keyboard keyboard = null;
        Gamepad pad = null;
        try { keyboard = Keyboard.current; }
        catch (Exception) { }
        try { pad = Gamepad.current; }
        catch (Exception) { }

        bool armed = false;
        try { armed = FootWeaponCombat.Instance != null && FootWeaponCombat.Instance.IsArmed; }
        catch (Exception) { }

        // Drawing always leaves the stance (the draw anim takes over).
        if (armed)
        {
            if (StanceActive)
                ExitStance(walker, true);
            return;
        }

        bool toggle = (keyboard != null && keyboard.vKey.wasPressedThisFrame)
            || (pad != null && pad.buttonEast.wasPressedThisFrame);

        if (toggle)
        {
            if (StanceActive)
                ExitStance(walker, false);
            else
                EnterStance(walker);
            return;
        }

        bool click = (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            || (pad != null && pad.rightTrigger.wasPressedThisFrame);

        if (StanceActive == false)
        {
            if (click && Time.time - hintTime > 5f)
            {
                hintTime = Time.time;
                try { HudFunctions.AddToMissionLog("Pulsa V para modo cuerpo a cuerpo."); }
                catch (Exception) { }
            }
            return;
        }

        if (click)
            TryPunch(walker, true);
    }

    public static void EnterStance(GroundCharacterController walker)
    {
        StanceActive = true;
        SetMeleeMode(walker, true);

        try
        {
            if (walker != null && walker.CharacterAnimator != null
                && CombatAnim.HasState(walker.CharacterAnimator, "MeleeStance"))
            {
                MonoBehaviour host = FootStatusHUD.Instance != null
                    ? (MonoBehaviour)FootStatusHUD.Instance
                    : (MonoBehaviour)walker;
                walker.CharacterAnimator.CrossFadeInFixedTime("MeleeStance", 0.15f, 0);
            }

            HudFunctions.AddToMissionLog("Modo cuerpo a cuerpo: click para golpear, V para salir.");
        }
        catch (Exception) { }
    }

    public static void ExitStance(GroundCharacterController walker, bool silent)
    {
        StanceActive = false;
        SetMeleeMode(walker, false);

        if (silent)
            return;

        try
        {
            if (walker != null && walker.CharacterAnimator != null
                && CombatAnim.HasState(walker.CharacterAnimator, "Idle"))
                walker.CharacterAnimator.CrossFadeInFixedTime("Idle", 0.15f, 0);
        }
        catch (Exception) { }
    }

    public static void ForceExitStance()
    {
        StanceActive = false;

        try
        {
            GroundCharacterController walker = GroundCharacterController.Instance;
            SetMeleeMode(walker, false);
        }
        catch (Exception) { }
    }

    private static void SetMeleeMode(GroundCharacterController walker, bool on)
    {
        try
        {
            if (walker != null && walker.CharacterAnimator != null)
            {
                Animator animator = walker.CharacterAnimator;
                foreach (AnimatorControllerParameter p in animator.parameters)
                {
                    if (p != null && p.name == "MeleeMode")
                    {
                        animator.SetBool("MeleeMode", on);
                        break;
                    }
                }
            }
        }
        catch (Exception) { }
    }

    // Returns true when a punch was thrown (hit or miss).
    public static bool TryPunch(GroundCharacterController walker, bool forceLeft = false)
    {
        if (walker == null || walker.CharacterObject == null || walker.CharacterAnimator == null)
            return false;

        try
        {
            if (FootVitals.Instance != null && FootVitals.Instance.dead)
                return false;
        }
        catch (Exception) { }

        if (Time.time < nextTime)
            return false;

        nextTime = Time.time + Cooldown;

        string state;
        if (forceLeft)
        {
            state = "PunchLeft";
        }
        else
        {
            rightSide = !rightSide;
            state = rightSide ? "PunchRight" : "PunchLeft";
        }

        try
        {
            MonoBehaviour host = FootStatusHUD.Instance != null
                ? (MonoBehaviour)FootStatusHUD.Instance
                : (MonoBehaviour)walker;

            string back = (StanceActive && CombatAnim.HasState(walker.CharacterAnimator, "MeleeStance"))
                ? "MeleeStance"
                : "Idle";

            CombatAnim.PlayOneShot(host,
                walker.CharacterAnimator, state, 0, PunchHold, back,
                () => FootVitals.Instance == null || FootVitals.Instance.dead == false);

            // Swing whoosh now (soft feedback); the impact thud lands with
            // the delayed contact inside FootEnemy.TakeDamage.
            try
            {
                Vector3 swingOrigin = walker.CharacterObject.transform.position + Vector3.up * 1.4f;
                CombatAudio.PlayPunch(swingOrigin, SwingVolume, 1.25f);
            }
            catch (Exception) { }

            // Impact resolves on the contact frame, not on the gesture:
            // the whoosh plays now, the raycast + damage + thud land after
            // ImpactDelay (same pattern as FootEnemyAI.StrikeAfterDelay).
            try { host.StartCoroutine(PunchImpactRoutine(host, walker)); }
            catch (Exception) { }
        }
        catch (Exception) { }

        return true;
    }

    // Delayed contact: re-aims at impact time so the target can dodge by
    // leaving range during the windup, exactly like NPC strikes.
    private static System.Collections.IEnumerator PunchImpactRoutine(
        MonoBehaviour host, GroundCharacterController walker)
    {
        yield return new WaitForSeconds(Math.Max(0.05f, ImpactDelay));

        try
        {
            if (walker == null || walker.CharacterObject == null || walker.CharacterAnimator == null)
                yield break;
            if (host == null)
                yield break;

            try
            {
                if (FootVitals.Instance != null && FootVitals.Instance.dead)
                    yield break;
            }
            catch (Exception) { }

            // Player-view camera first: Camera.main is ambiguous when the
            // menu scene and the arena both own a MainCamera-tagged camera.
            Camera camera = null;
            try { camera = walker.ViewCamera; }
            catch (Exception) { }
            if (camera == null)
                camera = Camera.main;
            if (camera == null)
            {
                OGCamera og = OGCameraFunctions.GetOGCamera();
                if (og != null && og.mainCamera != null)
                    camera = og.mainCamera.GetComponent<Camera>();
            }
            if (camera == null)
                yield break;

            Vector3 swingDir = walker.CharacterObject.transform.forward;
            swingDir.y = 0f;
            if (swingDir.sqrMagnitude < 0.001f)
                swingDir = Vector3.forward;
            swingDir.Normalize();

            Ray ray = camera.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(ray, Range, ~0, QueryTriggerInteraction.Ignore);

            FootEnemy best = null;
            float bestDist = float.PositiveInfinity;
            Vector3 bestPoint = ray.origin + ray.direction * Range;

            foreach (RaycastHit h in hits)
            {
                if (h.collider == null || h.transform == null)
                    continue;
                if (walker.CharacterObject != null
                    && (h.transform == walker.CharacterObject.transform
                        || h.transform.IsChildOf(walker.CharacterObject.transform)))
                    continue;

                FootEnemy enemy = h.collider.GetComponentInParent<FootEnemy>();
                if (enemy == null || enemy.dead)
                    continue;

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    best = enemy;
                    bestPoint = h.point;
                }
            }

            if (best == null)
            {
                float fallbackDist;
                Vector3 fallbackPoint;
                FootEnemy fallback = FindPunchFallback(walker, swingDir, out fallbackDist, out fallbackPoint);
                if (fallback != null)
                {
                    best = fallback;
                    bestDist = fallbackDist;
                    bestPoint = fallbackPoint;
                }
            }

            if (best != null)
            {
                int strength = 5;
                try
                {
                    if (PlayerProfile.Instance != null)
                        strength = PlayerProfile.Instance.attrStrength;
                }
                catch (Exception) { }

                float raw = Math.Max(1, BaseDamage + strength);
                best.TakeDamage(CombatCalc.EnemyDamageAfterArmor(raw, best.Armor), bestPoint, true, false);
            }
        }
        catch (Exception) { }
    }

    // Forgiving cone search: closest living enemy roughly in front of the
    // player within fist reach. Returns the enemy via bestPoint context.
    private static FootEnemy FindPunchFallback(GroundCharacterController walker,
        Vector3 swingDir, out float bestDist, out Vector3 bestPoint)
    {
        bestDist = float.PositiveInfinity;
        bestPoint = walker.CharacterObject.transform.position + swingDir * Range;
        FootEnemy best = null;

        try
        {
            Vector3 origin = walker.CharacterObject.transform.position + Vector3.up * 1.2f;
            float reach = Range + 1.2f;

            FootEnemy[] enemies = UnityEngine.Object.FindObjectsOfType<FootEnemy>();
            if (enemies == null)
                return null;

            foreach (FootEnemy enemy in enemies)
            {
                if (enemy == null || enemy.dead || enemy.gameObject == null)
                    continue;

                Vector3 toEnemy = enemy.transform.position + Vector3.up * 1.2f - origin;
                float dist = toEnemy.magnitude;
                if (dist > reach)
                    continue;

                Vector3 flat = new Vector3(toEnemy.x, 0f, toEnemy.z);
                if (flat.sqrMagnitude < 0.04f)
                {
                    best = enemy;
                    bestDist = dist;
                    bestPoint = enemy.transform.position + Vector3.up * 1.2f;
                    break;
                }

                float angle = Vector3.Angle(swingDir, flat.normalized);
                if (angle > 55f)
                    continue;

                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = enemy;
                    bestPoint = enemy.transform.position + Vector3.up * 1.2f;
                }
            }
        }
        catch (Exception) { }

        return best;
    }
}
