#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Creates playable or NPC character prefabs without AI:
// pick a model/prefab (or start from rebel_pilot/ithorian_rebel), set id/name,
// ensure the full character component stack, assign the Animator Controller,
// save under Resources/objects/characters and register the row in
// SpeciesTypes.json (Playable) or NpcTypes.json (NPC).
public class CharacterCreatorWindow : EditorWindow
{
    public const string MenuPath = "Tools/Open Galaxy/Character Creator";
    public const string SpeciesTypesPath = "Assets/Resources/files/SpeciesTypes.json";
    public const string NpcTypesPath = "Assets/Resources/files/NpcTypes.json";
    public const string DefaultAnimatorControllerPath =
        "Assets/Data/objects/readyrooms/characters/animations/PlayerLocomotion.controller";

    private static readonly string[] NpcRoles = { "merchant", "mission_giver" };

    [Serializable]
    public class CharacterCreationSettings
    {
        public GameObject source;

        // Shared prefab data
        public string type = "";
        public string displayName = "";
        public string description = "";
        public string prefabFolder = "objects/characters/";
        public RuntimeAnimatorController animatorController;
        public Avatar avatar;
        public float prefabScale = 1f;
        public float characterHeight = 1.8f;
        public float characterRadius = 0.3f;
        public bool overwritePrefab = true;
        public bool registerInCatalog = true;
        // One prefab can serve both roles: SpeciesTypes.json + NpcTypes.json.
        public bool catalogPlayable = true;
        public bool catalogNpc = true;

        // Playable -> SpeciesTypes.json
        public float walkMultiplier = 1f;
        public float runMultiplier = 1f;
        public int attrStrength;
        public int attrEndurance;
        public int attrAgility;
        public int attrPerception;
        public int attrIntelligence;
        public int attrCharisma;
        public int attrTechnique;
        public string bonusText = "";
        public bool isProxy;

        // NPC -> NpcTypes.json
        public string npcRole = "merchant";
        public string planet = "Tatooine";
        public string poi = "TOSCHE STATION";
        public float offsetX;
        public float offsetZ;
        public float yaw;
        public float interactionRange = 5f;
        public string greeting = "";
    }

    [SerializeField] private CharacterCreationSettings current = DefaultSettings();
    private Vector2 scroll;
    private string statusMessage = "Elige un modelo FBX/GLB/prefab base o parte de rebel_pilot / ithorian_rebel.";
    private MessageType statusType = MessageType.Info;

    [UnityEditor.MenuItem(MenuPath)]
    private static void ShowWindow()
    {
        CharacterCreatorWindow window = GetWindow<CharacterCreatorWindow>("Character Creator");
        window.minSize = new Vector2(560f, 640f);
        window.maximized = true;
        window.Show();
        window.Focus();
    }

    private void OnEnable()
    {
        if (current == null)
            current = DefaultSettings();
        if (current.animatorController == null)
            current.animatorController = LoadDefaultController();
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.LabelField("Open Galaxy — Character Creator", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Crea personajes sin IA: elige un modelo FBX/GLB/prefab (o usa un piloto existente como base), "
            + "añade Animator + CharacterController + GroundFootprints + WorldNpcInteractable, "
            + "asigna el Animator Controller y guarda el prefab en Resources/objects/characters. "
            + "El mismo prefab puede registrarse como Playable (SpeciesTypes.json, seleccionable en Galaxy Mode) "
            + "y/o como NPC (NpcTypes.json, spawn por Planeta/POI): WorldNpcInteractable queda inerte en el "
            + "jugador y solo se activa en instancias configuradas por PlanetNpcDirector.",
            MessageType.None);

        if (EditorApplication.isPlaying)
        {
            EditorGUILayout.HelpBox(
                "Sal del Play Mode para crear o actualizar personajes y catálogos.",
                MessageType.Warning);
        }

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("1. Modelo base", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        GameObject newSource = (GameObject)EditorGUILayout.ObjectField(
            "Modelo / Prefab", current.source, typeof(GameObject), false);
        if (EditorGUI.EndChangeCheck())
        {
            current.source = newSource;
            if (newSource != null)
            {
                if (string.IsNullOrEmpty(current.type))
                {
                    current.type = SanitizeTypeName(newSource.name);
                    current.displayName = newSource.name;
                }
                AutoFillSourceSetup();
            }
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Usar rebel_pilot como base"))
            UseTemplate("Assets/Resources/objects/characters/rebel_pilot.prefab", "rebel_pilot");
        if (GUILayout.Button("Usar ithorian_rebel como base"))
            UseTemplate("Assets/Resources/objects/characters/ithorian_rebel.prefab", "ithorian_rebel");
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("2. Identidad y salida", EditorStyles.boldLabel);
        current.type = EditorGUILayout.TextField("Type (id)", current.type ?? "");
        current.displayName = EditorGUILayout.TextField("Display name", current.displayName ?? "");
        current.prefabFolder = EditorGUILayout.TextField("Carpeta Resources", current.prefabFolder ?? "objects/characters/");
        string typeId = SanitizeTypeName(current.type);
        string folder = NormalizeResourceFolder(current.prefabFolder);
        string prefabPathPreview = folder != null && string.IsNullOrEmpty(typeId) == false
            ? "Assets/Resources/" + folder + typeId + ".prefab"
            : "(type/carpeta inválidos)";
        EditorGUILayout.LabelField("Prefab destino:", prefabPathPreview, EditorStyles.miniLabel);

        current.overwritePrefab = EditorGUILayout.Toggle("Sobrescribir prefab", current.overwritePrefab);
        current.registerInCatalog = EditorGUILayout.Toggle("Registrar en catálogos", current.registerInCatalog);
        if (current.registerInCatalog)
        {
            current.catalogPlayable = EditorGUILayout.Toggle(
                "  Como personaje jugable (SpeciesTypes.json)", current.catalogPlayable);
            current.catalogNpc = EditorGUILayout.Toggle(
                "  Como NPC (NpcTypes.json)", current.catalogNpc);

            if (current.catalogPlayable == false && current.catalogNpc == false)
            {
                EditorGUILayout.HelpBox(
                    "Marca al menos un catálogo (o desactiva Registrar en catálogos para guardar solo el prefab).",
                    MessageType.Warning);
            }
            else if (current.catalogPlayable && current.catalogNpc)
            {
                EditorGUILayout.HelpBox(
                    "Mismo prefab para ambos: jugador (GroundCharacterController) y NPC (PlanetNpcDirector).",
                    MessageType.None);
            }
        }

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("3. Controladores y componentes", EditorStyles.boldLabel);
        current.animatorController = (RuntimeAnimatorController)EditorGUILayout.ObjectField(
            "Animator Controller", current.animatorController, typeof(RuntimeAnimatorController), false);
        current.avatar = (Avatar)EditorGUILayout.ObjectField(
            "Avatar (opcional)", current.avatar, typeof(Avatar), false);
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Altura objetivo", GUILayout.Width(210f));
        current.characterHeight = EditorGUILayout.FloatField("Alto (m)", current.characterHeight);
        current.characterRadius = EditorGUILayout.FloatField("Radio CC (m)", current.characterRadius);
        EditorGUILayout.EndHorizontal();
        current.prefabScale = EditorGUILayout.FloatField("Multiplicador extra de escala", current.prefabScale);
        EditorGUILayout.HelpBox(
            "El modelo visual se escala automáticamente a la Altura indicada (alto total en metros, con los pies a y=0). "
            + "El CharacterController se ajusta a esa misma altura y radio aunque el modelo ya traiga uno. "
            + "El multiplicador extra queda en 1 salvo que quieras agrandar/reducir el conjunto. "
            + "Se asigna el Animator Controller indicado; GroundFootprints y WorldNpcInteractable se añaden si faltan.",
            MessageType.None);

        if (current.registerInCatalog == false || current.catalogPlayable)
            DrawPlayableFields();

        if (current.registerInCatalog == false || current.catalogNpc)
            DrawNpcFields();

        EditorGUILayout.Space(8f);
        bool catalogsOk = current.registerInCatalog == false
            || current.catalogPlayable || current.catalogNpc;
        bool canCreate = EditorApplication.isPlaying == false
            && current.source != null
            && string.IsNullOrEmpty(SanitizeTypeName(current.type)) == false
            && NormalizeResourceFolder(current.prefabFolder) != null
            && catalogsOk;
        GUI.enabled = canCreate;

        if (GUILayout.Button("Crear / actualizar prefab + catálogo", GUILayout.Height(34f)))
        {
            string message;
            bool ok = CreateFromSettings(current, out message);
            statusMessage = message;
            statusType = ok ? MessageType.Info : MessageType.Error;
        }

        GUI.enabled = true;

        EditorGUILayout.Space(4f);
        EditorGUILayout.HelpBox(statusMessage, statusType);
        EditorGUILayout.EndScrollView();
    }

    private void DrawPlayableFields()
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("4. Datos Playable (SpeciesTypes.json)", EditorStyles.boldLabel);
        current.description = EditorGUILayout.TextArea(current.description ?? "", GUILayout.MinHeight(36f));
        current.bonusText = EditorGUILayout.TextField("Bonus text", current.bonusText ?? "");
        current.walkMultiplier = EditorGUILayout.FloatField("Walk multiplier (0.5–2)", current.walkMultiplier);
        current.runMultiplier = EditorGUILayout.FloatField("Run multiplier (0.5–2)", current.runMultiplier);
        current.isProxy = EditorGUILayout.Toggle("Marcar como proxy visual", current.isProxy);

        EditorGUILayout.LabelField("Modificadores de atributos (−3…+3)", EditorStyles.miniLabel);
        current.attrStrength = EditorGUILayout.IntSlider("Fuerza", current.attrStrength, -3, 3);
        current.attrEndurance = EditorGUILayout.IntSlider("Resistencia", current.attrEndurance, -3, 3);
        current.attrAgility = EditorGUILayout.IntSlider("Agilidad", current.attrAgility, -3, 3);
        current.attrPerception = EditorGUILayout.IntSlider("Percepción", current.attrPerception, -3, 3);
        current.attrIntelligence = EditorGUILayout.IntSlider("Inteligencia", current.attrIntelligence, -3, 3);
        current.attrCharisma = EditorGUILayout.IntSlider("Carisma", current.attrCharisma, -3, 3);
        current.attrTechnique = EditorGUILayout.IntSlider("Técnica", current.attrTechnique, -3, 3);
    }

    private void DrawNpcFields()
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("5. Datos NPC (NpcTypes.json)", EditorStyles.boldLabel);
        int roleIndex = Mathf.Max(0, Array.IndexOf(NpcRoles, current.npcRole));
        roleIndex = EditorGUILayout.Popup("Rol", roleIndex, NpcRoles);
        current.npcRole = NpcRoles[roleIndex % NpcRoles.Length];

        current.planet = EditorGUILayout.TextField("Planeta", current.planet ?? "Tatooine");
        current.poi = EditorGUILayout.TextField("POI", current.poi ?? "TOSCHE STATION");
        EditorGUILayout.BeginHorizontal();
        current.offsetX = EditorGUILayout.FloatField("Offset X", current.offsetX);
        current.offsetZ = EditorGUILayout.FloatField("Offset Z", current.offsetZ);
        EditorGUILayout.EndHorizontal();
        current.yaw = EditorGUILayout.FloatField("Yaw", current.yaw);
        current.interactionRange = EditorGUILayout.FloatField("Rango de interacción (m)", current.interactionRange);
        current.greeting = EditorGUILayout.TextField("Saludo", current.greeting ?? "");
        EditorGUILayout.HelpBox(
            "El prefab se guarda con la escala indicada y NpcTypes.scale queda en 1 para no escalar dos veces. "
            + "El NPC aparece en ese POI al entrar en la atmósfera (PlanetNpcDirector).",
            MessageType.None);
    }

    private void UseTemplate(string templatePath, string fallbackType)
    {
        GameObject template = AssetDatabase.LoadAssetAtPath<GameObject>(templatePath);
        if (template == null)
        {
            SetStatus("No se encontró " + templatePath, MessageType.Error);
            return;
        }

        current.source = template;
        if (string.IsNullOrEmpty(current.type))
        {
            current.type = fallbackType;
            current.displayName = template.name;
        }
        AutoFillSourceSetup();
        SetStatus("Base seleccionada: " + templatePath, MessageType.Info);
    }

    private void AutoFillSourceSetup()
    {
        if (current.source == null)
            return;

        Animator sourceAnimator = current.source.GetComponentInChildren<Animator>(true);
        if (sourceAnimator != null)
        {
            if (sourceAnimator.runtimeAnimatorController != null)
                current.animatorController = sourceAnimator.runtimeAnimatorController;
            current.avatar = sourceAnimator.avatar;
        }

        if (current.animatorController == null)
            current.animatorController = LoadDefaultController();
    }

    private void SetStatus(string message, MessageType type)
    {
        statusMessage = message;
        statusType = type;
    }

    private static RuntimeAnimatorController LoadDefaultController()
    {
        return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(DefaultAnimatorControllerPath);
    }

    private static CharacterCreationSettings DefaultSettings()
    {
        CharacterCreationSettings settings = new CharacterCreationSettings();
        settings.animatorController = LoadDefaultController();
        return settings;
    }

    // Reusable entry point (tests/automation) for creating a complete character.
    public static bool CreateFromSettings(CharacterCreationSettings settings, out string status)
    {
        status = "";

        if (settings == null || settings.source == null)
        {
            status = "Falta el modelo/prefab origen.";
            return false;
        }

        string type = SanitizeTypeName(settings.type);
        if (string.IsNullOrEmpty(type))
        {
            status = "Falta el type (id) del personaje.";
            return false;
        }

        string folder = NormalizeResourceFolder(settings.prefabFolder);
        if (folder == null)
        {
            status = "La carpeta debe empezar por \"objects/\" y no contener \"..\".";
            return false;
        }

        bool addPlayable = settings.registerInCatalog && settings.catalogPlayable;
        bool addNpc = settings.registerInCatalog && settings.catalogNpc;
        if (settings.registerInCatalog && addPlayable == false && addNpc == false)
        {
            status = "Marca al menos un catálogo (Playable o NPC).";
            return false;
        }

        string prefabPath = "Assets/Resources/" + folder + type + ".prefab";
        if (settings.overwritePrefab == false && File.Exists(prefabPath))
        {
            status = "Ya existe " + prefabPath + " (activa Sobrescribir prefab).";
            return false;
        }

        if (EditorUtility.IsPersistent(settings.source)
            && string.Equals(AssetDatabase.GetAssetPath(settings.source), prefabPath, StringComparison.OrdinalIgnoreCase))
        {
            status = "El prefab origen es el mismo que el destino; usa otro type o carpeta.";
            return false;
        }

        RuntimeAnimatorController controller = settings.animatorController != null
            ? settings.animatorController
            : LoadDefaultController();
        if (controller == null)
        {
            status = "No hay Animator Controller asignado ni PlayerLocomotion por defecto.";
            return false;
        }

        float targetHeight = Mathf.Max(0.2f, settings.characterHeight > 0.05f ? settings.characterHeight : 1.8f);
        float targetRadius = Mathf.Max(0.02f, settings.characterRadius > 0.01f ? settings.characterRadius : 0.3f);
        float extraScale = settings.prefabScale > 0.001f ? settings.prefabScale : 1f;
        float worldHeight = targetHeight * extraScale;
        float worldRadius = targetRadius * extraScale;
        GameObject root = null;

        try
        {
            root = InstantiateSource(settings.source);
            if (root == null)
            {
                status = "No se pudo instanciar el modelo origen.";
                return false;
            }

            // DCC/FBX/GLTF exports can contain a Camera and Light node (e.g.
            // jawa.fbx). A prefab carrying them spawns extra active cameras
            // into the world, rendering over the gameplay camera.
            StripSceneRig(root);

            Vector3 sourceScale = root.transform.localScale;
            Quaternion sourceRotation = root.transform.localRotation;
            root.name = type;
            root.transform.position = Vector3.zero;
            root.transform.rotation = sourceRotation;
            root.transform.localScale = sourceScale;

            // Fit the visual model to the requested height. Scaling the
            // children (not the root) keeps the root/CharacterController in
            // real meters; the controller itself is synced right below.
            FitModelToHeight(root, worldHeight);

            List<string> added = new List<string>();

            // Animator + controller (+ avatar from source or override)
            Animator animator = root.GetComponent<Animator>();
            if (animator == null)
            {
                Animator childAnimator = root.GetComponentInChildren<Animator>(true);
                animator = root.AddComponent<Animator>();
                if (animator.avatar == null && childAnimator != null)
                    animator.avatar = childAnimator.avatar;
                added.Add("Animator");
            }
            if (settings.avatar != null)
                animator.avatar = settings.avatar;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // CharacterController: create if missing and ALWAYS sync its world
            // height/radius to the target so the capsule matches the model
            // (existing prefabs used to keep stale 1.8m defaults on 3m models).
            CharacterController cc = root.GetComponent<CharacterController>();
            if (cc == null)
            {
                cc = root.AddComponent<CharacterController>();
                cc.slopeLimit = 45f;
                cc.stepOffset = 0.35f;
                cc.skinWidth = 0.08f;
                cc.minMoveDistance = 0f;
                added.Add("CharacterController");
            }

            Vector3 lossy = root.transform.lossyScale;
            float lossyY = Mathf.Max(0.0001f, Mathf.Abs(lossy.y));
            float lossyXZ = Mathf.Max(0.0001f, Mathf.Min(Mathf.Abs(lossy.x), Mathf.Abs(lossy.z)));
            cc.height = worldHeight / lossyY;
            cc.radius = Mathf.Clamp(worldRadius / lossyXZ, 0.01f, cc.height * 0.5f);
            cc.center = new Vector3(0f, cc.height * 0.5f, 0f);
            cc.stepOffset = Mathf.Min(cc.stepOffset, cc.height * 0.3f);

            // GroundFootprints
            if (root.GetComponent<GroundFootprints>() == null)
            {
                root.AddComponent<GroundFootprints>();
                added.Add("GroundFootprints");
            }

            // WorldNpcInteractable: inert until PlanetNpcDirector configures an
            // NPC instance; the player prefab keeps it disabled by Awake.
            WorldNpcInteractable interactable = root.GetComponent<WorldNpcInteractable>();
            if (interactable == null)
            {
                interactable = root.AddComponent<WorldNpcInteractable>();
                added.Add("WorldNpcInteractable");
            }
            interactable.def = null;
            interactable.enabled = true;

            EnsureAssetFolder(Path.GetDirectoryName(prefabPath).Replace('\\', '/'));
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            if (saved == null)
            {
                status = "No se pudo guardar " + prefabPath + ".";
                return false;
            }

            string prefabResource = folder + type;
            if (addPlayable)
                UpsertSpecies(type, settings, prefabResource);
            if (addNpc)
                UpsertNpc(type, settings, prefabResource);

            AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);
            if (addPlayable)
                AssetDatabase.ImportAsset(SpeciesTypesPath, ImportAssetOptions.ForceUpdate);
            if (addNpc)
                AssetDatabase.ImportAsset(NpcTypesPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath));

            string roles = addPlayable && addNpc
                ? "Playable + NPC"
                : (addPlayable ? "Playable" : (addNpc ? "NPC" : "solo prefab"));
            string catalogs = "";
            if (addPlayable && addNpc)
                catalogs = " y registrado en SpeciesTypes.json + NpcTypes.json.";
            else if (addPlayable)
                catalogs = " y registrado en SpeciesTypes.json.";
            else if (addNpc)
                catalogs = " y registrado en NpcTypes.json.";
            else
                catalogs = " (sin registrar en catálogos).";

            status = "Personaje '" + type + "' [" + roles + "] guardado en " + prefabPath
                + (added.Count > 0 ? " (añadidos: " + string.Join(", ", added.ToArray()) + ")" : " (componentes ya presentes)")
                + catalogs;
            return true;
        }
        catch (Exception ex)
        {
            status = "Error: " + ex.Message;
            return false;
        }
        finally
        {
            if (root != null)
                DestroyImmediate(root);
        }
    }

    // Scales the visual hierarchy so its renderer bounds are targetHeight
    // meters tall, then lifts it so the lowest point sits at y = 0 (root and
    // CharacterController bottom). The root transform scale is left alone so
    // the capsule stays in real meters.
    private static void FitModelToHeight(GameObject root, float targetHeight)
    {
        if (root == null || targetHeight <= 0.01f)
            return;

        Bounds bounds;
        if (TryGetVisualBounds(root, out bounds) == false || bounds.size.y <= 0.001f)
            return;

        float factor = targetHeight / bounds.size.y;
        if (factor <= 0.0001f || float.IsNaN(factor) || float.IsInfinity(factor))
            return;

        if (root.GetComponent<Renderer>() != null)
        {
            // Mesh renderer lives on the root itself: scale the root (the
            // CharacterController sync compensates with lossyScale).
            root.transform.localScale = root.transform.localScale * factor;
        }
        else
        {
            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform child = root.transform.GetChild(i);
                child.localScale = child.localScale * factor;
            }
        }

        if (TryGetVisualBounds(root, out bounds))
        {
            Vector3 worldShift = new Vector3(0f, -bounds.min.y, 0f);
            if (worldShift.sqrMagnitude > 0.0000001f)
            {
                Vector3 localShift = root.transform.InverseTransformVector(worldShift);
                for (int i = 0; i < root.transform.childCount; i++)
                    root.transform.GetChild(i).localPosition += localShift;
            }
        }
    }

    private static bool TryGetVisualBounds(GameObject root, out Bounds bounds)
    {
        bounds = new Bounds(root.transform.position, Vector3.zero);
        bool any = false;
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || renderer is ParticleSystemRenderer
                || renderer is TrailRenderer || renderer is LineRenderer)
                continue;
            if (renderer.enabled == false || renderer.gameObject.activeInHierarchy == false)
                continue;

            if (any == false)
            {
                bounds = renderer.bounds;
                any = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }
        return any;
    }

    // Character prefabs must never bring Cameras, Lights or AudioListeners from
    // the source model into the scene. Remove those nodes/components and keep
    // the visual hierarchy intact.
    private static void StripSceneRig(GameObject root)
    {
        Camera[] cameras = root.GetComponentsInChildren<Camera>(true);
        foreach (Camera camera in cameras)
        {
            if (camera == null)
                continue;
            if (camera.gameObject == root)
                DestroyImmediate(camera);
            else
                DestroyImmediate(camera.gameObject);
        }

        Light[] lights = root.GetComponentsInChildren<Light>(true);
        foreach (Light light in lights)
        {
            if (light == null)
                continue;
            if (light.gameObject == root)
                DestroyImmediate(light);
            else
                DestroyImmediate(light.gameObject);
        }

        AudioListener[] listeners = root.GetComponentsInChildren<AudioListener>(true);
        foreach (AudioListener listener in listeners)
        {
            if (listener == null)
                continue;
            if (listener.gameObject == root)
                DestroyImmediate(listener);
            else
                DestroyImmediate(listener.gameObject);
        }
    }

    private static GameObject InstantiateSource(GameObject source)
    {
        GameObject instance = null;
        string assetPath = EditorUtility.IsPersistent(source) ? AssetDatabase.GetAssetPath(source) : "";

        // Existing prefab assets: instantiate and unpack so the new asset is a
        // regular prefab, never a variant/nested copy of the source.
        if (string.IsNullOrEmpty(assetPath) == false
            && assetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
        {
            instance = PrefabUtility.InstantiatePrefab(source) as GameObject;
            if (instance != null && PrefabUtility.IsPartOfPrefabInstance(instance))
            {
                try { PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction); }
                catch (Exception) { }
            }
        }

        // Raw model assets (FBX/OBJ...) and scene objects: plain copy.
        if (instance == null)
            instance = UnityEngine.Object.Instantiate(source);

        return instance;
    }

    private static void UpsertSpecies(string type, CharacterCreationSettings settings, string prefabResource)
    {
        SpeciesTypes data = LoadCatalog<SpeciesTypes>(SpeciesTypesPath);
        if (data == null)
            data = new SpeciesTypes();
        if (data.speciesTypesData == null)
            data.speciesTypesData = new SpeciesType[0];

        List<SpeciesType> rows = new List<SpeciesType>(data.speciesTypesData);
        SpeciesType row = null;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] != null && string.Equals(rows[i].type, type, StringComparison.OrdinalIgnoreCase))
            {
                row = rows[i];
                break;
            }
        }
        if (row == null)
        {
            row = new SpeciesType();
            rows.Add(row);
        }

        row.type = type;
        row.displayName = string.IsNullOrEmpty(settings.displayName) ? type : settings.displayName.Trim();
        row.description = settings.description ?? "";
        row.prefabResource = prefabResource;
        row.walkMultiplier = ClampMultiplier(settings.walkMultiplier);
        row.runMultiplier = ClampMultiplier(settings.runMultiplier);
        row.attrStrength = Mathf.Clamp(settings.attrStrength, -3, 3);
        row.attrEndurance = Mathf.Clamp(settings.attrEndurance, -3, 3);
        row.attrAgility = Mathf.Clamp(settings.attrAgility, -3, 3);
        row.attrPerception = Mathf.Clamp(settings.attrPerception, -3, 3);
        row.attrIntelligence = Mathf.Clamp(settings.attrIntelligence, -3, 3);
        row.attrCharisma = Mathf.Clamp(settings.attrCharisma, -3, 3);
        row.attrTechnique = Mathf.Clamp(settings.attrTechnique, -3, 3);
        row.bonusText = settings.bonusText ?? "";
        row.isProxy = settings.isProxy;

        data.speciesTypesData = rows.ToArray();
        SaveCatalog(SpeciesTypesPath, JsonUtility.ToJson(data, true));
    }

    private static void UpsertNpc(string type, CharacterCreationSettings settings, string prefabResource)
    {
        NpcTypes data = LoadCatalog<NpcTypes>(NpcTypesPath);
        if (data == null)
            data = new NpcTypes();
        if (data.npcTypesData == null)
            data.npcTypesData = new NpcType[0];

        List<NpcType> rows = new List<NpcType>(data.npcTypesData);
        NpcType row = null;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] != null && string.Equals(rows[i].type, type, StringComparison.OrdinalIgnoreCase))
            {
                row = rows[i];
                break;
            }
        }
        if (row == null)
        {
            row = new NpcType();
            rows.Add(row);
        }

        row.type = type;
        row.displayName = string.IsNullOrEmpty(settings.displayName) ? type : settings.displayName.Trim();
        row.role = string.Equals(settings.npcRole, "mission_giver", StringComparison.OrdinalIgnoreCase)
            ? "mission_giver" : "merchant";
        row.prefab = prefabResource;
        row.planet = string.IsNullOrEmpty(settings.planet) ? "Tatooine" : settings.planet.Trim();
        row.poi = string.IsNullOrEmpty(settings.poi) ? "TOSCHE STATION" : settings.poi.Trim();
        row.offsetX = settings.offsetX;
        row.offsetZ = settings.offsetZ;
        row.yaw = settings.yaw;
        row.interactionRange = Mathf.Max(0.5f, settings.interactionRange);
        // Scale is baked into the prefab by the creator; keep the runtime
        // multiplier at 1 so PlanetNpcDirector does not scale twice.
        row.scale = 1f;
        row.greeting = settings.greeting ?? "";

        data.npcTypesData = rows.ToArray();
        SaveCatalog(NpcTypesPath, JsonUtility.ToJson(data, true));
    }

    private static T LoadCatalog<T>(string path) where T : class
    {
        if (File.Exists(path) == false)
            return null;

        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
                return null;
            return JsonUtility.FromJson<T>(json);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CharacterCreator] Could not read " + path + ": " + e.Message);
            return null;
        }
    }

    private static void SaveCatalog(string path, string json)
    {
        string dir = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(dir) == false)
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, json);
    }

    private static float ClampMultiplier(float value)
    {
        if (value < 0.5f || value > 2f)
            return Mathf.Clamp(value, 0.5f, 2f);
        return value;
    }

    private static void EnsureAssetFolder(string folder)
    {
        if (string.IsNullOrEmpty(folder))
            return;

        folder = folder.Replace('\\', '/').TrimEnd('/');
        if (AssetDatabase.IsValidFolder(folder))
            return;

        string[] parts = folder.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            if (string.IsNullOrEmpty(parts[i]))
                continue;
            string next = current + "/" + parts[i];
            if (AssetDatabase.IsValidFolder(next) == false)
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static string NormalizeResourceFolder(string folder)
    {
        if (string.IsNullOrEmpty(folder))
            return null;

        folder = folder.Trim().Replace('\\', '/');
        if (folder.StartsWith("Assets/Resources/", StringComparison.OrdinalIgnoreCase))
            folder = folder.Substring("Assets/Resources/".Length);
        if (folder.StartsWith("objects/", StringComparison.OrdinalIgnoreCase) == false)
            return null;
        if (folder.Contains(".."))
            return null;
        if (folder.EndsWith("/") == false)
            folder += "/";
        return folder;
    }

    private static string SanitizeTypeName(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return "";

        StringBuilder sb = new StringBuilder(raw.Length);
        bool lastUnderscore = false;

        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            char lower;
            if (c >= 'A' && c <= 'Z')
                lower = (char)(c + ('a' - 'A'));
            else if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                lower = c;
            else
                lower = '_';

            if (lower == '_')
            {
                if (lastUnderscore || sb.Length == 0)
                    continue;
                lastUnderscore = true;
                sb.Append('_');
            }
            else
            {
                lastUnderscore = false;
                sb.Append(lower);
            }
        }

        return sb.ToString().Trim('_');
    }
}
#endif
