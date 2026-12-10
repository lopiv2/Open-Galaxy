using System;
using UnityEngine;
using UnityEngine.UI;

// M03c - Overhead NPC plate: world-space name + HP/shield bars floating
// above each FootEnemy. Code-built (no prefab edits), billboarded toward
// the camera, HUD-semantics colors (green->red HP, blue shield).
// Created from FootEnemy.Setup so wild + arena spawns all get one.
// NOTE: lives on a child object of the enemy, so no RequireComponent here.
public class FootEnemyHealthBar : MonoBehaviour
{
    private FootEnemy enemy;
    private Canvas canvas;
    private Text nameText;
    private Image hpFill;
    private Image shieldFill;
    private GameObject shieldRow;
    private float topOffset = 2.3f;
    private bool built;
    private static Font menuFont;
    private static Sprite whiteSprite;

    // The plate is a world-space canvas: its 170x55 canvas units must always
    // measure the same in meters, whatever import scale the creature prefab
    // carries (Tusken roots are 30x). Without the counter-scale the canvas
    // ends up tens of meters wide and the player camera slides inside it.
    private const float PlateScale = 0.01f;

    public static void Ensure(GameObject go, FootEnemy target)
    {
        if (go == null || target == null)
            return;

        try
        {
            FootEnemyHealthBar existing = go.GetComponentInChildren<FootEnemyHealthBar>(true);
            if (existing != null)
            {
                existing.enemy = target;
                // Prefab-first: the prefab already carries the component but
                // not the code-built UI (Canvas/Text/Images are runtime
                // objects, never serialized). Build on first bind.
                if (existing.built == false || existing.canvas == null)
                {
                    existing.topOffset = ComputeTopOffset(go);
                    existing.Build();
                    existing.ApplyWorldPlateScale();
                }
                existing.Refresh(true);
                return;
            }

            GameObject root = new GameObject("OverheadHealth");
            root.transform.SetParent(go.transform, false);
            root.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            FootEnemyHealthBar bar = root.AddComponent<FootEnemyHealthBar>();
            bar.enemy = target;
            bar.topOffset = ComputeTopOffset(go);
            // The offset is in world meters: divide it by the parent's lossy
            // scale so it lands above the head of scaled creature roots.
            try
            {
                float sy = Mathf.Abs(go.transform.lossyScale.y);
                if (sy < 0.001f)
                    sy = 1f;
                root.transform.localPosition = new Vector3(0f, bar.topOffset / sy, 0f);
            }
            catch (Exception)
            {
                root.transform.localPosition = new Vector3(0f, bar.topOffset, 0f);
            }
            bar.Build();
            bar.ApplyWorldPlateScale();
            bar.Refresh(true);
        }
        catch (Exception) { }
    }

    private static float ComputeTopOffset(GameObject go)
    {
        try
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            float top = float.NegativeInfinity;
            foreach (Renderer r in renderers)
            {
                if (r == null)
                    continue;
                try
                {
                    float y = r.bounds.max.y;
                    if (y > top)
                        top = y;
                }
                catch (Exception) { }
            }

            if (float.IsNegativeInfinity(top) == false)
            {
                float offset = top - go.transform.position.y + 0.35f;
                return Mathf.Clamp(offset, 1.6f, 4.5f);
            }
        }
        catch (Exception) { }
        return 2.3f;
    }

    private void Build()
    {
        if (built && canvas != null)
            return;
        try
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform canvasRT = canvas.GetComponent<RectTransform>();
            canvasRT.sizeDelta = new Vector2(170f, 55f);
            canvasRT.localScale = new Vector3(PlateScale, PlateScale, PlateScale);

            // Name on top, shield row + hp row below.
            GameObject nameGO = new GameObject("Name");
            nameGO.transform.SetParent(transform, false);
            nameText = nameGO.AddComponent<Text>();
            nameText.alignment = TextAnchor.MiddleCenter;
            nameText.color = Color.white;
            nameText.fontSize = 14;
            nameText.font = ResolveFont();
            nameText.raycastTarget = false;
            RectTransform nameRT = nameGO.GetComponent<RectTransform>();
            nameRT.anchorMin = new Vector2(0f, 0.55f);
            nameRT.anchorMax = new Vector2(1f, 1f);
            nameRT.offsetMin = Vector2.zero;
            nameRT.offsetMax = Vector2.zero;
            Outline outline = nameGO.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(1f, 1f);

            shieldRow = BuildBar("ShieldBar", new Vector2(0f, 0.32f), new Vector2(1f, 0.52f),
                new Color(0f, 0f, 0f, 0.55f), new Color(0.25f, 0.55f, 0.95f, 0.95f), out shieldFill);
            BuildBar("HpBar", new Vector2(0f, 0f), new Vector2(1f, 0.3f),
                new Color(0f, 0f, 0f, 0.55f), new Color(0.3f, 0.8f, 0.35f, 0.95f), out hpFill);
            built = canvas != null;
        }
        catch (Exception) { }
    }

    // Keeps the plate the same world size on every creature, whatever import
    // scale its prefab root carries.
    private void ApplyWorldPlateScale()
    {
        float sx = 1f;
        float sy = 1f;
        float sz = 1f;

        try
        {
            Transform parent = transform.parent;
            if (parent != null)
            {
                Vector3 ps = parent.lossyScale;
                if (Mathf.Abs(ps.x) > 0.001f) sx = Mathf.Abs(ps.x);
                if (Mathf.Abs(ps.y) > 0.001f) sy = Mathf.Abs(ps.y);
                if (Mathf.Abs(ps.z) > 0.001f) sz = Mathf.Abs(ps.z);
            }
        }
        catch (Exception) { }

        transform.localScale = new Vector3(PlateScale / sx, PlateScale / sy, PlateScale / sz);
    }

    private GameObject BuildBar(string barName, Vector2 anchorMin, Vector2 anchorMax,
        Color bgColor, Color fillColor, out Image fill)
    {
        fill = null;
        GameObject bgGO = new GameObject(barName);
        try
        {
            bgGO.transform.SetParent(transform, false);
            RectTransform bgRT = bgGO.AddComponent<RectTransform>();
            bgRT.anchorMin = anchorMin;
            bgRT.anchorMax = anchorMax;
            bgRT.offsetMin = Vector2.zero;
            bgRT.offsetMax = Vector2.zero;
            Image bg = bgGO.AddComponent<Image>();
            bg.sprite = GetWhiteSprite();
            bg.color = bgColor;
            bg.raycastTarget = false;

            GameObject fillGO = new GameObject("Fill");
            fillGO.transform.SetParent(bgGO.transform, false);
            fill = fillGO.AddComponent<Image>();
            fill.sprite = GetWhiteSprite();
            fill.color = fillColor;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.raycastTarget = false;
            RectTransform fillRT = fillGO.GetComponent<RectTransform>();
            fillRT.anchorMin = Vector2.zero;
            fillRT.anchorMax = Vector2.one;
            fillRT.offsetMin = Vector2.zero;
            fillRT.offsetMax = Vector2.zero;
        }
        catch (Exception) { }
        return bgGO;
    }

    private void LateUpdate()
    {
        try
        {
            if (enemy == null || enemy.dead)
            {
                if (canvas != null && gameObject.activeSelf)
                    gameObject.SetActive(false);
                return;
            }

            if (gameObject.activeSelf == false)
                gameObject.SetActive(true);

            // Keep the plate above the head and readable: the canvas +Z points
            // away from the viewer (its UI faces -Z). Player-view camera first:
            // Camera.main is ambiguous when the menu scene and the arena both
            // own a MainCamera-tagged camera.
            try
            {
                float sy = 1f;
                try
                {
                    if (transform.parent != null)
                    {
                        float psy = Mathf.Abs(transform.parent.lossyScale.y);
                        if (psy > 0.001f)
                            sy = psy;
                    }
                }
                catch (Exception) { }
                transform.localPosition = new Vector3(0f, topOffset / sy, 0f);
                Camera camera = null;
                try
                {
                    GroundCharacterController walker = GroundCharacterController.Instance;
                    if (walker != null)
                        camera = walker.ViewCamera;
                }
                catch (Exception) { }
                if (camera == null)
                    camera = Camera.main;
                if (camera == null)
                {
                    try
                    {
                        OGCamera og = OGCameraFunctions.GetOGCamera();
                        if (og != null && og.mainCamera != null)
                            camera = og.mainCamera.GetComponent<Camera>();
                    }
                    catch (Exception) { }
                }
                if (camera != null)
                {
                    Vector3 toCam = camera.transform.position - transform.position;
                    if (toCam.sqrMagnitude > 0.0001f)
                    {
                        // UI reads on the -Z side of the canvas: point the
                        // plate's +Z away from the viewer, or the name comes
                        // out mirrored.
                        transform.rotation = Quaternion.LookRotation(-toCam, Vector3.up);
                    }
                }
            }
            catch (Exception) { }

            // Creature prefab roots can carry import scale; keep the plate a
            // constant world size even if it changed after Ensure.
            ApplyWorldPlateScale();

            Refresh(false);
        }
        catch (Exception) { }
    }

    private void Refresh(bool force)
    {
        try
        {
            if (enemy == null)
                return;

            if (nameText != null)
            {
                string label = enemy.def != null && string.IsNullOrEmpty(enemy.def.displayName) == false
                    ? enemy.def.displayName
                    : (enemy.def != null ? enemy.def.type : "Hostil");
                if (force || nameText.text != label)
                    nameText.text = label;
            }

            float maxHP = enemy.def != null ? Math.Max(1f, enemy.def.maxHP) : 100f;
            float hpFrac = Mathf.Clamp01(enemy.hp / maxHP);
            if (hpFill != null)
            {
                hpFill.fillAmount = hpFrac;
                hpFill.color = hpFrac > 0.55f
                    ? new Color(0.3f, 0.8f, 0.35f, 0.95f)
                    : (hpFrac > 0.25f
                        ? new Color(0.95f, 0.75f, 0.25f, 0.95f)
                        : new Color(0.85f, 0.2f, 0.2f, 0.95f));
            }

            float maxShield = enemy.def != null ? Math.Max(0f, enemy.def.shield) : 0f;
            bool showShield = maxShield > 0f;
            if (shieldRow != null && shieldRow.activeSelf != showShield)
                shieldRow.SetActive(showShield);
            if (showShield && shieldFill != null)
                shieldFill.fillAmount = Mathf.Clamp01(enemy.shield / Math.Max(1f, maxShield));
        }
        catch (Exception) { }
    }

    private static Font ResolveFont()
    {
        try
        {
            if (menuFont != null)
                return menuFont;
            MainMenu mainMenu = null;
            try { mainMenu = UnityEngine.Object.FindObjectOfType<MainMenu>(); }
            catch (Exception) { }
            if (mainMenu != null && mainMenu.MenuTitle != null && mainMenu.MenuTitle.font != null)
                menuFont = mainMenu.MenuTitle.font;
        }
        catch (Exception) { }
        return menuFont != null ? menuFont : Resources.GetBuiltinResource<Font>("Arial.ttf");
    }

    private static Sprite GetWhiteSprite()
    {
        if (whiteSprite == null)
        {
            Texture2D whiteTexture = Texture2D.whiteTexture;
            whiteSprite = Sprite.Create(
                whiteTexture,
                new Rect(0f, 0f, whiteTexture.width, whiteTexture.height),
                new Vector2(0.5f, 0.5f),
                100f);
            whiteSprite.name = "RuntimeWhiteUISprite";
        }
        return whiteSprite;
    }
}
