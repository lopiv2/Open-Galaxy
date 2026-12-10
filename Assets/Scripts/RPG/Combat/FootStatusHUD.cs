using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// M03 - On-foot status overlay: HP / shield / stamina bars, XP bar + level,
// damage flash, death fade. Code-built ScreenSpaceOverlay canvas (same idiom
// as GroundCompass/PlanetAltimeter). Visible only while on foot and not
// driving. Bar colors are HUD semantics (red/blue/green/gold), not menu
// selection markers, so the MainMenu color contract does not apply.
public class FootStatusHUD : MonoBehaviour
{
    public static FootStatusHUD Instance { get; private set; }

    private static Sprite defaultUISprite;

    private GameObject canvasRoot;
    private Image hpFill;
    private Image shieldFill;
    private Image staminaFill;
    private Image xpFill;
    private Text levelText;
    private Image damageFlash;
    private Image deathFade;

    private float flashAlpha;
    private float deathTimer = -1f;

    public static void Ensure()
    {
        if (Instance != null)
            return;

        GameObject go = new GameObject("RPGFootStatusHUD");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<FootStatusHUD>();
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
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        GroundCharacterController walker = GroundCharacterController.Instance;
        bool onFoot = walker != null && walker.IsActive
            && walker.CharacterObject != null && walker.CharacterAnimator != null;

        bool driving = false;
        if (onFoot)
        {
            try { driving = walker.CharacterAnimator.GetBool("Driving"); }
            catch (Exception) { driving = false; }
        }

        bool show = onFoot && driving == false;

        if (show && canvasRoot == null)
            BuildCanvas();

        if (canvasRoot == null)
            return;

        canvasRoot.SetActive(show);
        if (show == false)
        {
            deathTimer = -1f;
            return;
        }

        CheckArenaSpawnKey();
        RefreshBars();
    }

    // Test-tool shortcut (arena only): T spawns a tusken while fighting.
    // The arena hides the menu, so buttons are unreachable mid-fight.
    private void CheckArenaSpawnKey()
    {
        try
        {
            if (Keyboard.current == null || Keyboard.current.tKey.wasPressedThisFrame == false)
                return;

            if (GameObject.Find("FootCombatArena") == null)
                return;

            GroundCharacterController walker = GroundCharacterController.Instance;
            if (walker == null || walker.IsActive == false || walker.CharacterObject == null)
                return;

            FootCombatArenaTool.SpawnArenaTusken(12f);
        }
        catch (System.Exception) { }
    }

    public static void FlashDamage()
    {
        if (Instance != null)
            Instance.flashAlpha = 0.45f;
    }

    private void RefreshBars()
    {
        FootVitals.Ensure();
        FootVitals vitals = FootVitals.Instance;
        PlayerProfile.Ensure();
        PlayerProfile profile = PlayerProfile.Instance;

        if (vitals == null || profile == null)
            return;

        float maxHP = Math.Max(1f, vitals.MaxHP);
        float maxShield = Math.Max(1f, vitals.MaxShield);

        if (hpFill != null)
            hpFill.fillAmount = Mathf.Clamp01(vitals.hp / maxHP);
        if (shieldFill != null)
            shieldFill.fillAmount = Mathf.Clamp01(vitals.shield / maxShield);
        if (staminaFill != null)
            staminaFill.fillAmount = Mathf.Clamp01(vitals.stamina / FootVitals.MaxStamina);

        if (xpFill != null)
        {
            int cur = Progression.XpForLevel(profile.level);
            int next = Progression.XpForLevel(Math.Min(profile.level + 1, PlayerProfile.MaxLevel));
            float frac = next > cur ? (float)(profile.xp - cur) / (float)(next - cur) : 1f;
            xpFill.fillAmount = Mathf.Clamp01(frac);
        }

        if (levelText != null)
            levelText.text = "Nv " + profile.level;

        // Damage flash decay.
        if (damageFlash != null)
        {
            if (flashAlpha > 0f)
                flashAlpha = Math.Max(0f, flashAlpha - Time.unscaledDeltaTime * 1.5f);
            Color c = damageFlash.color;
            c.a = flashAlpha;
            damageFlash.color = c;
        }

        // Death fade -> respawn at the ship (no penalty, M03 decision).
        if (deathFade != null)
        {
            if (vitals.dead)
            {
                if (deathTimer < 0f)
                    deathTimer = 0f;

                deathTimer += Time.unscaledDeltaTime;
                Color c = deathFade.color;
                c.a = Mathf.Clamp01(deathTimer / 1.2f) * 0.85f;
                deathFade.color = c;

                if (deathTimer >= 2.5f)
                {
                    deathTimer = -1f;
                    c.a = 0f;
                    deathFade.color = c;
                    FootVitals.RespawnAtShip();
                }
            }
            else
            {
                deathTimer = -1f;
                Color c = deathFade.color;
                c.a = 0f;
                deathFade.color = c;
            }
        }
    }

    private void BuildCanvas()
    {
        canvasRoot = new GameObject("FootStatusCanvas");
        canvasRoot.transform.SetParent(transform, false);

        Canvas canvas = canvasRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        canvasRoot.AddComponent<CanvasScaler>();
        canvasRoot.AddComponent<GraphicRaycaster>();

        // Bottom-left bar stack.
        GameObject stack = new GameObject("Bars");
        stack.transform.SetParent(canvasRoot.transform, false);
        RectTransform stackRT = stack.AddComponent<RectTransform>();
        stackRT.anchorMin = new Vector2(0f, 0f);
        stackRT.anchorMax = new Vector2(0f, 0f);
        stackRT.pivot = new Vector2(0f, 0f);
        stackRT.anchoredPosition = new Vector2(24f, 90f);
        stackRT.sizeDelta = new Vector2(240f, 76f);
        VerticalLayoutGroup layout = stack.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 5f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;

        hpFill = AddBar(stack.transform, new Color(0.85f, 0.2f, 0.2f, 0.9f));
        shieldFill = AddBar(stack.transform, new Color(0.25f, 0.55f, 0.95f, 0.9f));
        staminaFill = AddBar(stack.transform, new Color(0.3f, 0.8f, 0.35f, 0.9f));

        // Bottom-center XP bar + level.
        GameObject xpGO = new GameObject("XPBar");
        xpGO.transform.SetParent(canvasRoot.transform, false);
        RectTransform xpRT = xpGO.AddComponent<RectTransform>();
        xpRT.anchorMin = new Vector2(0.5f, 0f);
        xpRT.anchorMax = new Vector2(0.5f, 0f);
        xpRT.pivot = new Vector2(0.5f, 0f);
        xpRT.anchoredPosition = new Vector2(0f, 26f);
        xpRT.sizeDelta = new Vector2(320f, 10f);
        Image xpBg = xpGO.AddComponent<Image>();
        xpBg.sprite = GetDefaultUISprite();
        xpBg.color = new Color(0f, 0f, 0f, 0.55f);
        GameObject xpFillGO = new GameObject("Fill");
        xpFillGO.transform.SetParent(xpGO.transform, false);
        xpFill = xpFillGO.AddComponent<Image>();
        xpFill.sprite = GetDefaultUISprite();
        xpFill.color = new Color(0.95f, 0.75f, 0.25f, 0.95f);
        xpFill.type = Image.Type.Filled;
        xpFill.fillMethod = Image.FillMethod.Horizontal;
        RectTransform xpFillRT = xpFillGO.GetComponent<RectTransform>();
        xpFillRT.anchorMin = Vector2.zero;
        xpFillRT.anchorMax = Vector2.one;
        xpFillRT.offsetMin = Vector2.zero;
        xpFillRT.offsetMax = Vector2.zero;

        GameObject levelGO = DefaultControls.CreateText(new DefaultControls.Resources());
        levelGO.name = "LevelText";
        levelGO.transform.SetParent(canvasRoot.transform, false);
        RectTransform levelRT = levelGO.GetComponent<RectTransform>();
        levelRT.anchorMin = new Vector2(0.5f, 0f);
        levelRT.anchorMax = new Vector2(0.5f, 0f);
        levelRT.pivot = new Vector2(0.5f, 0f);
        levelRT.anchoredPosition = new Vector2(0f, 40f);
        levelRT.sizeDelta = new Vector2(200f, 22f);
        levelText = levelGO.GetComponent<Text>();
        levelText.text = "Nv 1";
        levelText.fontSize = 15;
        levelText.color = Color.white;
        levelText.alignment = TextAnchor.MiddleCenter;

        // Fullscreen flashes (damage red, death black), hit-test off.
        damageFlash = AddFullscreen("DamageFlash", new Color(0.8f, 0f, 0f, 0f));
        deathFade = AddFullscreen("DeathFade", new Color(0f, 0f, 0f, 0f));
    }

    private Image AddBar(Transform parent, Color color)
    {
        GameObject bgGO = new GameObject("Bar");
        bgGO.transform.SetParent(parent, false);
        RectTransform bgRT = bgGO.AddComponent<RectTransform>();
        bgRT.sizeDelta = new Vector2(240f, 14f);
        Image bg = bgGO.AddComponent<Image>();
        bg.sprite = GetDefaultUISprite();
        bg.color = new Color(0f, 0f, 0f, 0.55f);

        GameObject fillGO = new GameObject("Fill");
        fillGO.transform.SetParent(bgGO.transform, false);
        Image fill = fillGO.AddComponent<Image>();
        fill.sprite = GetDefaultUISprite();
        fill.color = color;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        RectTransform fillRT = fillGO.GetComponent<RectTransform>();
        fillRT.anchorMin = Vector2.zero;
        fillRT.anchorMax = Vector2.one;
        fillRT.offsetMin = Vector2.zero;
        fillRT.offsetMax = Vector2.zero;
        return fill;
    }

    private Image AddFullscreen(string objectName, Color color)
    {
        GameObject go = new GameObject(objectName);
        go.transform.SetParent(canvasRoot.transform, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image image = go.AddComponent<Image>();
        image.sprite = GetDefaultUISprite();
        image.color = color;
        image.raycastTarget = false;
        go.transform.SetAsFirstSibling();
        return image;
    }

    private static Sprite GetDefaultUISprite()
    {
        if (defaultUISprite == null)
        {
            Texture2D whiteTexture = Texture2D.whiteTexture;
            defaultUISprite = Sprite.Create(
                whiteTexture,
                new Rect(0f, 0f, whiteTexture.width, whiteTexture.height),
                new Vector2(0.5f, 0.5f),
                100f);
            defaultUISprite.name = "RuntimeWhiteUISprite";
        }

        return defaultUISprite;
    }
}
