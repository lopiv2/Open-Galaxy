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
        }
        catch (Exception) { }

        // Short center-ray from the camera: whatever is in front of the
        // crosshair at fist range takes the hit.
        try
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                OGCamera og = OGCameraFunctions.GetOGCamera();
                if (og != null && og.mainCamera != null)
                    camera = og.mainCamera.GetComponent<Camera>();
            }
            if (camera == null)
                return true;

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

            if (best != null)
            {
                int strength = 5;
                try
                {
                    if (PlayerProfile.Instance != null)
                        strength = PlayerProfile.Instance.attrStrength;
                }
                catch (Exception) { }

                best.TakeDamage(Math.Max(1, BaseDamage + strength), bestPoint, true, false);
                CombatAudio.PlayPunch(bestPoint);
            }
        }
        catch (Exception) { }

        return true;
    }
}
