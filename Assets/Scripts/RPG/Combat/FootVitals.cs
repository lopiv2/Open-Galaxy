using System;
using UnityEngine;

// M03 - Player vitals on foot: HP, personal shield, stamina. DontDestroyOnLoad
// singleton; HP + shield persist via the RPG snapshot (v2), stamina is
// session-only. Death: no penalty (M03 decision) -> fade -> respawn at the
// landed ship with vitals restored, everything kept.
public class FootVitals : MonoBehaviour
{
    public static FootVitals Instance { get; private set; }

    public const float BaseMaxHP = 100f;
    public const float HPPerEndurance = 5f;
    public const float BaseMaxShield = 50f;
    public const float MaxStamina = 100f;
    public const float SprintDrainPerSecond = 18f;
    public const float StaminaRegenPerSecond = 25f;
    public const float JumpStaminaCost = 12f;
    public const float ShieldRegenPerSecond = 8f;
    public const float ShieldRegenDelay = 4f;

    public float hp = BaseMaxHP;
    public float shield = BaseMaxShield;
    public float stamina = MaxStamina;
    public bool exhausted;
    public bool dead;

    private float lastDamageTime = -100f;
    private float lastReactTime = -100f;

    public float MaxHP
    {
        get
        {
            int end = PlayerProfile.Instance != null ? PlayerProfile.Instance.attrEndurance : 5;
            return Math.Max(50f, BaseMaxHP + (end - PlayerProfile.AttributeBase) * HPPerEndurance);
        }
    }

    public float MaxShield
    {
        get
        {
            float bonus = 0f;
            try
            {
                ItemType armor = GetEquippedArmorDef();
                if (armor != null)
                    bonus = Math.Max(0f, armor.shieldBonus);
            }
            catch (Exception) { }
            return BaseMaxShield + bonus;
        }
    }

    public static void Ensure()
    {
        if (Instance != null)
            return;

        GameObject go = new GameObject("RPGFootVitals");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<FootVitals>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        hp = MaxHP;
        shield = MaxShield;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public static bool CanSprint()
    {
        if (Instance == null)
            return true;

        return Instance.exhausted == false && Instance.stamina > 0f && Instance.dead == false;
    }

    public static void NotifySprinting(bool sprinting, float dt)
    {
        if (Instance == null || dt <= 0f)
            return;

        if (sprinting && Instance.dead == false)
        {
            Instance.stamina -= SprintDrainPerSecond * dt;
            if (Instance.stamina <= 0f)
            {
                Instance.stamina = 0f;
                Instance.exhausted = true;
            }
        }
        else
        {
            Instance.stamina += StaminaRegenPerSecond * dt;
            if (Instance.stamina > MaxStamina)
                Instance.stamina = MaxStamina;
            if (Instance.exhausted && Instance.stamina >= 25f)
                Instance.exhausted = false;
        }
    }

    public static bool TryJump()
    {
        if (Instance == null)
            return true;

        if (Instance.stamina < JumpStaminaCost || Instance.dead)
            return false;

        Instance.stamina -= JumpStaminaCost;
        if (Instance.stamina <= 0f)
        {
            Instance.stamina = 0f;
            Instance.exhausted = true;
        }
        return true;
    }

    // isMelee: tusken claws/fists. isHeavy: high-power lasers (ship guns,
    // heavy repeaters). Selects the death/hit animation set.
    public static void DamagePlayer(float rawAmount, bool isMelee = false, bool isHeavy = false)
    {
        if (Instance == null || Instance.dead || rawAmount <= 0f)
            return;

        Instance.lastDamageTime = Time.time;

        try
        {
            GroundCharacterController walker = GroundCharacterController.Instance;
            Vector3 hitPosition = walker != null && walker.CharacterObject != null
                ? walker.CharacterObject.transform.position
                : Instance.transform.position;
            CombatAudio.PlayPunch(hitPosition, 0.7f);
        }
        catch (Exception) { }

        float remaining = rawAmount;

        if (Instance.shield > 0f)
        {
            float absorbed = Math.Min(Instance.shield, remaining);
            Instance.shield -= absorbed;
            remaining -= absorbed;
        }

        if (remaining > 0f)
        {
            float protection = 0f;
            int endurance = 5;

            try
            {
                ItemType armor = GetEquippedArmorDef();
                if (armor != null)
                    protection = armor.protection;
                if (PlayerProfile.Instance != null)
                    endurance = PlayerProfile.Instance.attrEndurance;
            }
            catch (Exception) { }

            Instance.hp -= CombatCalc.PlayerHitThroughShield(remaining, protection, endurance);
        }

        try { FootStatusHUD.FlashDamage(); }
        catch (Exception) { }

        if (Instance.hp <= 0f)
        {
            Instance.hp = 0f;
            Instance.dead = true;
            try { PlayerMelee.ForceExitStance(); }
            catch (Exception) { }
            PlayDeathAnim(isMelee, isHeavy);
            try { HudFunctions.AddToMissionLog("Has caido. Reapareciendo en tu nave..."); }
            catch (Exception) { }
            return;
        }

        PlayHitReaction();
    }

    private static void PlayHitReaction()
    {
        try
        {
            if (Instance == null || Time.time - Instance.lastReactTime < 0.6f)
                return;

            GroundCharacterController walker = GroundCharacterController.Instance;
            if (walker == null || walker.CharacterAnimator == null)
                return;

            Instance.lastReactTime = Time.time;
            Animator animator = walker.CharacterAnimator;

            bool aiming = FootWeaponCombat.Instance != null && FootWeaponCombat.Instance.IsArmed;
            int aimLayer = CombatAnim.GetAimLayer(animator);

            MonoBehaviour host = FootStatusHUD.Instance != null
                ? (MonoBehaviour)FootStatusHUD.Instance
                : (MonoBehaviour)walker;

            string baseBack = (PlayerMelee.StanceActive && CombatAnim.HasState(animator, "MeleeStance"))
                ? "MeleeStance"
                : "Idle";

            if (aiming && aimLayer >= 0 && CombatAnim.HasStateOnLayer(animator, aimLayer, "HitAim"))
            {
                CombatAnim.PlayOneShot(host, animator, "HitAim", aimLayer, 1.2f, "AimHold",
                    () => FootVitals.Instance == null || FootVitals.Instance.dead == false);
                return;
            }

            if (CombatAnim.HasState(animator, "HitBody"))
                CombatAnim.PlayOneShot(host, animator, "HitBody", 0, 0.9f, baseBack,
                    () => FootVitals.Instance == null || FootVitals.Instance.dead == false);
        }
        catch (Exception) { }
    }

    private static void PlayDeathAnim(bool isMelee, bool isHeavy)
    {
        try
        {
            GroundCharacterController walker = GroundCharacterController.Instance;
            if (walker == null || walker.CharacterAnimator == null)
                return;

            Animator animator = walker.CharacterAnimator;
            string state = isMelee ? "DyingMelee" : (isHeavy ? "FlyingBack" : "FallingBack");

            if (CombatAnim.HasState(animator, state))
                animator.CrossFadeInFixedTime(state, 0.1f, 0);
        }
        catch (Exception) { }
    }

    public static void HealFull()
    {
        if (Instance == null)
            return;

        Instance.hp = Instance.MaxHP;
        Instance.shield = Instance.MaxShield;
        Instance.stamina = MaxStamina;
        Instance.exhausted = false;
        Instance.dead = false;
    }

    // Respawn at the landed ship: exit + re-enter foot mode (reuses the
    // tested placement path), vitals restored, nothing lost (M03 decision).
    public static void RespawnAtShip()
    {
        try
        {
            GroundCharacterController walker = GroundCharacterController.Instance;
            if (walker != null && walker.IsActive)
            {
                walker.ExitFootMode();
                walker.EnterFootModeForTest();
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] Respawn placement failed: " + e.Message);
        }

        HealFull();
    }

    private void Update()
    {
        if (Time.time - lastDamageTime >= ShieldRegenDelay && shield < MaxShield && dead == false)
        {
            shield += ShieldRegenPerSecond * Time.deltaTime;
            if (shield > MaxShield)
                shield = MaxShield;
        }
    }

    private static ItemType GetEquippedArmorDef()
    {
        if (PlayerProfile.Instance == null)
            return null;

        string armorId = EquipmentFunctions.GetEquippedArmor(PlayerProfile.Instance);
        if (string.IsNullOrEmpty(armorId))
            return null;

        return InventoryFunctions.GetItemDef(armorId);
    }
}
