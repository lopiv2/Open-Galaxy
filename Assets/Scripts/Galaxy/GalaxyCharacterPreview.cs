using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Vista previa 3D del piloto en la pantalla de Modo Galaxia.
// Instancia el prefab real de la especie seleccionada (p. ej. rebel_pilot)
// lejos de la escena, lo encuadra con una cámara dedicada a una
// RenderTexture y lo muestra en un RawImage con pie de foto.
// El modelo gira despacio (turntable) y usa su Animator (Idle).
//
// Aislamiento (ver AGENTS.md): todo el rig va en la capa 30 (libre en el
// proyecto) y la cámara de preview solo renderiza esa capa; al resto de
// cámaras se les enmascara el bit 30 mientras la pantalla está abierta.
public class GalaxyCharacterPreview : MonoBehaviour
{
    public const int PreviewLayer = 30;
    private static readonly Vector3 PreviewPos = new Vector3(5000f, 0f, 5000f);

    private RawImage image;
    private Text caption;
    private Font menuFont;
    private GameObject rig;
    private Camera cam;
    private RenderTexture rt;
    private GameObject model;
    private string currentPrefab;
    private readonly List<Material> clonedMaterials = new List<Material>();
    private string appliedColorsKey;
    private string appliedHeadKey;
    private readonly Dictionary<Camera, int> savedMasks = new Dictionary<Camera, int>();

    // Localiza el contenedor persistente bajo el contenido del scroll o lo crea.
    // El contenedor NO se destruye en los refrescos de la pantalla.
    public static GalaxyCharacterPreview Ensure(Transform content)
    {
        Transform existing = content != null ? content.Find("GalaxyPreview") : null;
        GalaxyCharacterPreview preview = existing != null
            ? existing.GetComponent<GalaxyCharacterPreview>()
            : null;

        if (preview != null)
        {
            return preview;
        }

        MainMenu mainMenu = MainMenuFunctions.GetMainMenu();
        Font font = null;

        if (mainMenu != null)
        {
            if (mainMenu.MenuTitle != null)
            {
                font = mainMenu.MenuTitle.font;
            }
            else
            {
                Text anyText = mainMenu.GetComponentInChildren<Text>();

                if (anyText != null)
                {
                    font = anyText.font;
                }
            }
        }

        GameObject container = new GameObject("GalaxyPreview");
        container.transform.SetParent(content, false);

        VerticalLayoutGroup group = container.AddComponent<VerticalLayoutGroup>();
        group.spacing = 4f;
        group.padding = new RectOffset(0, 0, 0, 0);
        group.childAlignment = TextAnchor.UpperCenter;
        group.childControlWidth = true;
        group.childControlHeight = true;
        group.childForceExpandWidth = true;
        group.childForceExpandHeight = false;

        LayoutElement containerLayout = container.AddComponent<LayoutElement>();
        containerLayout.minHeight = 300f;
        containerLayout.flexibleWidth = 1f;
        containerLayout.flexibleHeight = 0f;

        GameObject imgGO = new GameObject("Model");

        // Contenedor centrador: mantiene el RawImage en 264x264 sin estirar
        // (el VerticalLayoutGroup padre expande a ancho completo por defecto).
        GameObject center = new GameObject("ModelCenter");
        center.transform.SetParent(container.transform, false);

        HorizontalLayoutGroup centerLayout = center.AddComponent<HorizontalLayoutGroup>();
        centerLayout.spacing = 0f;
        centerLayout.padding = new RectOffset(0, 0, 0, 0);
        centerLayout.childAlignment = TextAnchor.MiddleCenter;
        centerLayout.childControlWidth = true;
        centerLayout.childControlHeight = true;
        centerLayout.childForceExpandWidth = false;
        centerLayout.childForceExpandHeight = false;

        LayoutElement centerElement = center.AddComponent<LayoutElement>();
        centerElement.minHeight = 264f;
        centerElement.flexibleWidth = 1f;
        centerElement.flexibleHeight = 0f;

        imgGO.transform.SetParent(center.transform, false);

        RawImage raw = imgGO.AddComponent<RawImage>();
        raw.raycastTarget = false;

        LayoutElement rawLayout = imgGO.AddComponent<LayoutElement>();
        rawLayout.preferredWidth = 264f;
        rawLayout.preferredHeight = 264f;
        rawLayout.flexibleWidth = 0f;
        rawLayout.flexibleHeight = 0f;

        GameObject capGO = DefaultControls.CreateText(new DefaultControls.Resources());
        capGO.transform.SetParent(container.transform, false);
        capGO.GetComponent<Text>().raycastTarget = false;

        preview = container.AddComponent<GalaxyCharacterPreview>();
        preview.image = raw;
        preview.caption = capGO.GetComponent<Text>();
        preview.caption.alignment = TextAnchor.MiddleCenter;
        preview.caption.fontSize = 13;
        preview.caption.color = Color.white;
        preview.menuFont = font;

        if (preview.caption != null && font != null)
        {
            preview.caption.font = font;
        }

        LayoutElement capLayout = capGO.GetComponent<LayoutElement>();

        if (capLayout == null)
        {
            capLayout = capGO.AddComponent<LayoutElement>();
        }

        capLayout.flexibleWidth = 1f;
        capLayout.minHeight = 24f;

        preview.BuildRig();
        preview.Refresh();

        return preview;
    }

    // Reconstruye el modelo si cambió la especie y actualiza el pie de foto.
    public void Refresh()
    {
        string prefabResource = GalaxyCharacterCreator.GetPilotPrefabResource();

        if (model == null || currentPrefab != prefabResource)
        {
            RebuildModel(prefabResource);
        }

        string headKey = HeadKey(prefabResource);

        if (model != null && appliedHeadKey != headKey)
        {
            GalaxyCharacterCreator.ApplySelectedHead(model);
            FixHeadLayer();
            appliedHeadKey = headKey;
            appliedColorsKey = null;
        }

        string colorKey = ColorKey();

        if (model != null && appliedColorsKey != colorKey)
        {
            GalaxyCharacterCreator.ApplyCharacterColors(model, clonedMaterials);
            appliedColorsKey = colorKey;
        }

        if (caption != null)
        {
            caption.text = GalaxyCharacterCreator.GetSelectedSpecies().displayName
                + " · " + GalaxyCharacterCreator.GetSelectedProfession().displayName;
        }
    }

    private void Update()
    {
        if (model != null)
        {
            model.transform.Rotate(Vector3.up, 12f * Time.unscaledDeltaTime, Space.Self);
        }
    }

    private void OnDestroy()
    {
        foreach (KeyValuePair<Camera, int> entry in new List<KeyValuePair<Camera, int>>(savedMasks))
        {
            if (entry.Key != null)
            {
                entry.Key.cullingMask = entry.Value;
            }
        }

        savedMasks.Clear();

        if (rig != null)
        {
            Destroy(rig);
            rig = null;
        }

        if (cam != null)
        {
            cam.targetTexture = null;
            cam = null;
        }

        if (rt != null)
        {
            rt.Release();
            Destroy(rt);
            rt = null;
        }

        DestroyClonedMaterials();
        model = null;
        currentPrefab = null;
        appliedHeadKey = null;
    }

    private void BuildRig()
    {
        rig = new GameObject("GalaxyPreviewRig");

        GameObject camGO = new GameObject("PreviewCamera");
        camGO.transform.SetParent(rig.transform, false);
        cam = camGO.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.05f, 0.05f, 0.08f, 1f);
        cam.cullingMask = 1 << PreviewLayer;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 60f;
        cam.fieldOfView = 24f;
        cam.transform.position = PreviewPos + new Vector3(0f, 1.25f, 4.4f);
        cam.transform.LookAt(PreviewPos + new Vector3(0f, 0.98f, 0f));

        rt = new RenderTexture(512, 512, 16, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;

        if (image != null)
        {
            image.texture = rt;
        }

        AddPointLight("Key", new Color(1f, 0.95f, 0.88f), 30f, PreviewPos + new Vector3(2.5f, 3.2f, 2.5f));
        AddPointLight("Fill", new Color(0.65f, 0.75f, 1f), 16f, PreviewPos + new Vector3(-3f, 1.6f, 2.8f));
        AddPointLight("Rim", new Color(1f, 1f, 1f), 35f, PreviewPos + new Vector3(0f, 2.6f, -3.2f));
        AddPointLight("Front", new Color(1f, 1f, 1f), 11f, PreviewPos + new Vector3(0f, 1.3f, 4f));
        AddStudioFloor();

        // Oculta la capa de preview al resto de cámaras mientras exista el rig.
        int bit = 1 << PreviewLayer;

        foreach (Camera other in Camera.allCameras)
        {
            if (other == null || other == cam)
            {
                continue;
            }

            if (savedMasks.ContainsKey(other) == false)
            {
                savedMasks.Add(other, other.cullingMask);
            }

            other.cullingMask &= ~bit;
        }
    }

    // Suelo de estudio mate: degrada la luz bajo los pies y asienta al modelo.
    private void AddStudioFloor()
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "StudioFloor";
        floor.transform.SetParent(rig.transform, false);
        floor.transform.position = PreviewPos + new Vector3(0f, -0.01f, 0f);
        floor.transform.localScale = new Vector3(0.8f, 1f, 0.8f);

        Collider collider = floor.GetComponent<Collider>();

        if (collider != null)
        {
            Destroy(collider);
        }

        Renderer renderer = floor.GetComponent<Renderer>();

        if (renderer != null)
        {
            renderer.material.color = new Color(0.02f, 0.02f, 0.03f, 1f);

            try { renderer.material.SetFloat("_Smoothness", 0f); }
            catch (System.Exception) { }
        }

        SetLayerRecursive(floor.transform, PreviewLayer);
    }

    private void AddPointLight(string lightName, Color color, float intensity, Vector3 position)
    {
        GameObject lightGO = new GameObject(lightName);
        lightGO.transform.SetParent(rig.transform, false);
        lightGO.transform.position = position;

        Light light = lightGO.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = 40f;
    }

    private static string ColorKey()
    {
        return GalaxyCharacterCreator.SelectedSkinColor + "|"
            + GalaxyCharacterCreator.SelectedJacketColor + "|"
            + GalaxyCharacterCreator.SelectedClothesColor;
    }

    private static string HeadKey(string prefabResource)
    {
        return GalaxyCharacterCreator.SelectedSpeciesId + "|"
            + GalaxyCharacterCreator.SelectedHeadId + "|"
            + (prefabResource ?? "");
    }

    // La cabeza recién intercambiada nace en la capa del prefab: debe pasar
    // a la capa de preview para que la cámara dedicada la vea.
    private void FixHeadLayer()
    {
        if (model == null)
        {
            return;
        }

        CharacterHeadSlot slot = model.GetComponentInChildren<CharacterHeadSlot>(true);

        if (slot != null && slot.CurrentHead != null)
        {
            SetLayerRecursive(slot.CurrentHead.transform, PreviewLayer);
        }
    }

    private void DestroyClonedMaterials()
    {
        for (int i = 0; i < clonedMaterials.Count; i++)
        {
            if (clonedMaterials[i] != null)
            {
                Destroy(clonedMaterials[i]);
            }
        }

        clonedMaterials.Clear();
        appliedColorsKey = null;
    }

    private void RebuildModel(string resource)
    {
        DestroyClonedMaterials();

        if (model != null)
        {
            Destroy(model);
            model = null;
        }

        currentPrefab = resource;

        if (string.IsNullOrEmpty(resource) || rig == null)
        {
            return;
        }

        GameObject prefab = Resources.Load<GameObject>(resource);

        if (prefab == null)
        {
            return;
        }

        model = Instantiate(prefab, PreviewPos, Quaternion.identity);
        model.transform.SetParent(rig.transform, false);
        SetLayerRecursive(model.transform, PreviewLayer);

        // Solo visual: fuera el CharacterController, huellas y audio del juego.
        foreach (CharacterController cc in model.GetComponentsInChildren<CharacterController>(true))
        {
            Destroy(cc);
        }

        foreach (GroundFootprints footprints in model.GetComponentsInChildren<GroundFootprints>(true))
        {
            Destroy(footprints);
        }

        foreach (AudioSource audio in model.GetComponentsInChildren<AudioSource>(true))
        {
            Destroy(audio);
        }

        model.SetActive(true);
        GalaxyCharacterCreator.ApplySelectedHead(model);
        FixHeadLayer();
        appliedHeadKey = HeadKey(resource);
        GalaxyCharacterCreator.ApplyCharacterColors(model, clonedMaterials);
        appliedColorsKey = ColorKey();
        FrameModel();
    }

    // Centra y encuadra el modelo por sus bounds reales para que prefabs con
    // pivote/escala distintos (p. ej. twi'lek vs rebel_pilot) se vean igual.
    private void FrameModel()
    {
        if (model == null || cam == null)
        {
            return;
        }

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0)
        {
            return;
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
        }

        Vector3 center = bounds.center;
        Vector3 extents = bounds.extents;
        if (extents.y <= 0.001f)
        {
            return;
        }

        // Apoya los pies en PreviewPos.y y centra en XZ.
        model.transform.position += new Vector3(
            PreviewPos.x - center.x,
            PreviewPos.y - bounds.min.y,
            PreviewPos.z - center.z);

        float height = extents.y * 2f;
        float midY = PreviewPos.y + extents.y;

        float halfH = height * 0.55f;
        float distance = halfH / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        distance = Mathf.Clamp(distance, 2.5f, 12f);

        cam.transform.position = PreviewPos + new Vector3(0f, midY + height * 0.08f, distance);
        cam.transform.LookAt(PreviewPos + new Vector3(0f, midY - height * 0.05f, 0f));
    }

    private static void SetLayerRecursive(Transform root, int layer)
    {
        if (root == null)
        {
            return;
        }

        root.gameObject.layer = layer;

        for (int i = 0; i < root.childCount; i++)
        {
            SetLayerRecursive(root.GetChild(i), layer);
        }
    }
}
