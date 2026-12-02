using UnityEngine;
using UnityEngine.UI;

// Drives the PlanetName / PlanetClock labels that live in the Hud prefab
// (children of the root Canvas, top-left). Shows planet time (00-24h) while
// on a planet so the day/night cycle can be watched. Hides itself outside
// planets. If the prefab labels are missing, they are created at runtime.
public class PlanetClockHud : MonoBehaviour
{
    private Text nameText;
    private Text clockText;
    private static PlanetClockHud instance;

    public static void Ensure()
    {
        if (instance != null) return;
        Hud hud = HudFunctions.GetHud();
        if (hud == null) return;

        GameObject go = new GameObject("PlanetClockDriver");
        go.transform.SetParent(hud.transform, false);
        instance = go.AddComponent<PlanetClockHud>();
        instance.CacheLabels(hud);
    }

    private static Transform RootCanvasTransform(Hud hud)
    {
        Transform t = hud.transform;
        while (t.parent != null)
            t = t.parent;
        return t;
    }

    private void CacheLabels(Hud hud)
    {
        nameText = HudFunctions.FindText("PlanetName");
        clockText = HudFunctions.FindText("PlanetClock");

        // Fallback: build them under the root (fullscreen) canvas so they
        // always land top-left, never inside the centered Hud/Hud container.
        if (nameText == null || clockText == null)
        {
            Transform root = RootCanvasTransform(hud);
            if (nameText == null)
                nameText = CreateLabel(root, "PlanetName", new Vector2(16f, -10f), 24,
                    new Color(1f, 0.82f, 0.45f, 1f));
            if (clockText == null)
                clockText = CreateLabel(root, "PlanetClock", new Vector2(16f, -44f), 22,
                    new Color(1f, 0.95f, 0.85f, 1f));
        }
    }

    private static Text CreateLabel(Transform parent, string labelName, Vector2 anchoredPos, int size, Color color)
    {
        Text reference = HudFunctions.FindText("MissionLog");
        GameObject labelGO = new GameObject(labelName);
        labelGO.transform.SetParent(parent, false);
        RectTransform rt = labelGO.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(420f, 34f);
        Text label = labelGO.AddComponent<Text>();
        if (reference != null)
        {
            label.font = reference.font;
            label.fontSize = Mathf.Max(20, size);
        }
        else
        {
            label.fontSize = size;
        }
        label.fontStyle = FontStyle.Bold;
        label.color = color;
        label.alignment = TextAnchor.UpperLeft;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        Outline outline = labelGO.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(2f, -2f);
        return label;
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    void Update()
    {
        if (nameText == null || clockText == null)
        {
            Hud hud = HudFunctions.GetHud();
            if (hud != null) CacheLabels(hud);
            if (nameText == null || clockText == null) return;
        }

        bool show = GalaxyPlanetEntry.IsOnPlanet
            && PlanetDayNightController.Instance != null
            && !GalaxyPlanetEntry.IsTransitioning;
        nameText.gameObject.SetActive(show);
        clockText.gameObject.SetActive(show);
        if (!show) return;

        float tod = PlanetDayNightController.Instance.CurrentTimeOfDay;
        float hours = tod * 24f;
        int hh = Mathf.FloorToInt(hours) % 24;
        int mm = Mathf.FloorToInt((hours - Mathf.FloorToInt(hours)) * 60f);

        string phase;
        string icon;
        float d = PlanetDayNightController.Instance.Daylight;
        if (d >= 0.7f) { phase = "DIA"; icon = "☀"; }
        else if (d <= 0.15f) { phase = "NOCHE"; icon = "☽"; }
        else if (PlanetDayNightController.Instance.SunElevation >= 0f) { phase = "AMANECER"; icon = "☀"; }
        else { phase = "ATARDECER"; icon = "☀"; }

        Scene scene = SceneFunctions.GetScene();
        nameText.text = scene != null && !string.IsNullOrEmpty(scene.currentLocation)
            ? scene.currentLocation
            : "";
        clockText.text = string.Format("{0} {1:00}:{2:00}  {3}", icon, hh, mm, phase);
    }
}
