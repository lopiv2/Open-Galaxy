using UnityEngine;
using UnityEngine.Rendering;

// Ocean surface for planets with water enabled: a large translucent plane
// following the ship at sea level, plus a static water level other systems
// (landing, POIs, vegetation filter) read. Destroyed on atmosphere exit.
public class PlanetOceanController : MonoBehaviour
{
    public static PlanetOceanController Instance;

    // Water level in terrain metres. NegativeInfinity = dry planet.
    public static float CurrentLevel = float.NegativeInfinity;
    public static bool HasWater
    {
        get { return Instance != null && CurrentLevel > float.NegativeInfinity / 2f; }
    }

    private Scene scene;
    private GameObject planeGO;
    private Material waterMat;

    private const float PlaneSize = 60000f;

    public void ApplySettings(float waterLevel, string colorHtml, float opacity, Scene sceneRef)
    {
        scene = sceneRef;
        ClearPlane();
        CurrentLevel = waterLevel;

        Color tint = new Color(0.18f, 0.44f, 0.56f, 1f);
        if (!string.IsNullOrEmpty(colorHtml))
            ColorUtility.TryParseHtmlString(colorHtml, out tint);
        opacity = Mathf.Clamp01(opacity <= 0f ? 0.78f : opacity);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) lit = Shader.Find("Universal Render Pipeline/Unlit");
        if (lit == null) lit = Shader.Find("Unlit/Color");
        if (lit == null) return;

        waterMat = new Material(lit);
        waterMat.color = new Color(tint.r, tint.g, tint.b, opacity);
        if (waterMat.HasProperty("_BaseColor"))
            waterMat.SetColor("_BaseColor", new Color(tint.r, tint.g, tint.b, opacity));
        if (waterMat.HasProperty("_Surface")) waterMat.SetFloat("_Surface", 1f);
        if (waterMat.HasProperty("_Blend")) waterMat.SetFloat("_Blend", 0f);
        if (waterMat.HasProperty("_ZWrite")) waterMat.SetFloat("_ZWrite", 0f);
        if (waterMat.HasProperty("_Cull")) waterMat.SetFloat("_Cull", 0f);
        if (waterMat.HasProperty("_Smoothness")) waterMat.SetFloat("_Smoothness", 0.9f);
        if (waterMat.HasProperty("_Metallic")) waterMat.SetFloat("_Metallic", 0f);
        try
        {
            waterMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            waterMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            waterMat.DisableKeyword("_ALPHATEST_ON");
            waterMat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            waterMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        catch { }
        waterMat.renderQueue = (int)RenderQueue.Transparent;

        planeGO = GameObject.CreatePrimitive(PrimitiveType.Plane);
        planeGO.name = "PlanetOcean";
        if (scene != null && scene.transform != null)
            planeGO.transform.SetParent(scene.transform, true);
        Collider col = planeGO.GetComponent<Collider>();
        if (col != null) Destroy(col);
        planeGO.transform.localScale = new Vector3(PlaneSize / 10f, 1f, PlaneSize / 10f);
        var renderer = planeGO.GetComponent<Renderer>();
        renderer.sharedMaterial = waterMat;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private void ClearPlane()
    {
        if (planeGO != null)
        {
            Destroy(planeGO);
            planeGO = null;
        }
        if (waterMat != null)
        {
            Destroy(waterMat);
            waterMat = null;
        }
    }

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        ClearPlane();
        if (Instance == this)
        {
            Instance = null;
            CurrentLevel = float.NegativeInfinity;
        }
    }

    void LateUpdate()
    {
        if (planeGO == null) return;
        // Sin nivel valido (planeta seco o transicion): no asignar una
        // posicion no finita, Unity loguea un error por frame.
        if (float.IsNaN(CurrentLevel) || float.IsInfinity(CurrentLevel))
        {
            if (planeGO.activeSelf) planeGO.SetActive(false);
            return;
        }
        if (!planeGO.activeSelf) planeGO.SetActive(true);
        Camera cam = Camera.main;
        Vector3 anchor = cam != null ? cam.transform.position : Vector3.zero;
        planeGO.transform.position = new Vector3(anchor.x, CurrentLevel, anchor.z);
    }

    public static PlanetOceanController Ensure(Scene sceneRef)
    {
        if (Instance != null) return Instance;
        GameObject go = new GameObject("PlanetOceanController");
        if (sceneRef != null && sceneRef.transform != null)
            go.transform.SetParent(sceneRef.transform, false);
        return go.AddComponent<PlanetOceanController>();
    }
}
