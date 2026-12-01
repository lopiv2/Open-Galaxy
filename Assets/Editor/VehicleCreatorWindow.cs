#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

// Creates pilotable ground vehicles (hover or walker) without AI:
// pick the imported FBX/prefab, optionally assign its textures and clips,
// save a prefab under Resources/objects/vehicles and register it in both
// PropsTypes.json (spawn/catalog) and VehiclesTypes.json (handling/aim data).
//
// Gameplay scripts are intentionally NOT baked into the prefab. As with the
// X-34, PlanetNavigation adds PilotableVehicle or PilotableWalkerVehicle at
// spawn time according to VehiclesTypes.movementType.
public class VehicleCreatorWindow : EditorWindow
{
    private const string MenuPath = "Tools/Open Galaxy/Vehicle Creator (VehiclesTypes)";
    private const string PropsTypesPath = "Assets/Resources/files/PropsTypes.json";
    private const string VehiclesTypesPath = "Assets/Resources/files/VehiclesTypes.json";
    private const string PlanetPOIsPath = "Assets/Resources/files/PlanetPOIs.json";
    private const string VehiclesRoot = "Assets/Resources/objects/vehicles/";
    private const string AtStModelPath = "Assets/Data/objects/vehicles/AT-ST.fbx";

    private static readonly string[] MovementTypes = { "walker", "hover" };
    private static readonly string[] ColliderOptions = { "Box", "Capsule", "Mesh (convex)", "None" };

    [Serializable]
    public class VehicleCreationSettings
    {
        public GameObject source;
        public string type = "";
        public string displayName = "";
        public string movementType = "walker";
        public float targetLength = -1f;
        public int colliderIndex;
        public bool pilotable = true;
        // Adds/updates one fixed, pilotable spawn in Tatooine's prop list so the
        // vehicle is immediately reachable in game after creation.
        public bool addTatooineSpawn = true;
        public float spawnX = 2140f;
        public float spawnZ = 1540f;
        public float spawnRotY = 200f;
        public string tags = "vehicle, pilotable";

        public float maxSpeedKmh = 40f;
        public float reverseSpeed = 10f;
        public float acceleration = 12f;
        public float brakeStrength = 25f;
        public float turnSpeed = 70f;
        public float boostMultiplier = 1.4f;
        public float hoverHeight = 1f;
        public float maxAltitude = 2f;
        public float boardRadius = 5f;

        public string ignitionSounds = "";
        public string shutdownSounds = "";
        public string engineSound = "";
        public string dustTrailEffect = "SandDustTrail";
        public float soundDistance = 100f;
        public float soundVolume = 0.35f;
        public float engineIdlePitch = 0.85f;
        public float engineMaxPitch = 1.5f;
        // Global engine pitch multiplier; use the same value as animationSpeed
        // to make the engine loop follow the walk cycle.
        public float enginePlaybackSpeed = 1f;

        public AnimationClip walkClip;
        public AnimationClip idleClip;
        public float animationSpeed = 1f;
        public float stepHeight = 2f;
        public float aimDistance = 400f;

        // Comma-separated bone names, e.g. "Neck, Cannon Pivot".
        public string turretBones = "";
        // Parallel list of WeaponManagement.weaponType values, e.g. "lasers, ion".
        // Empty means that pivot always follows the reticle.
        public string turretWeapons = "";
        // Parallel yaw limits, e.g. "45, 180". Neck ±45° drags the hull, 360/180
        // means free spin (tank). Empty = 180 for all.
        public string turretYawLimits = "";
        // Bones that drag the whole hull past their yaw limit (parallel bool
        // list or single bone name). AT-ST: Neck.
        public string turretHullTurn = "";
        // Ship-style banks (parallel list, optional): "gunbank01, ionbank01".
        // Empty = auto from weapon (lasers->gunbank01, ion->ionbank01,
        // plasma->plasmabank01, torpedos->missilebank01, none->no bank).
        public string turretBanks = "";
        // Muzzles per bank (parallel ints): "2, 1" means first bank 2 slots
        // alternating (chin L/R), rest 1. Empty = 2 for lasers, 1 otherwise.
        public string turretBankSlots = "";

        public Texture2D baseMap;
        public Texture2D normalMap;
        public Texture2D roughnessMap;
    }

    [SerializeField] private VehicleCreationSettings current = DefaultSettings();
    private Vector3 measuredSize;
    private bool hasMeasurement;
    private Vector2 scroll;
    private string statusMessage = "Arrastra un modelo (FBX/prefab) o aplica el preset AT-ST.";
    private MessageType statusType = MessageType.Info;

    [UnityEditor.MenuItem(MenuPath)]
    private static void ShowWindow()
    {
        GetWindow<VehicleCreatorWindow>("Vehicle Creator");
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.LabelField("Open Galaxy - Vehicle Creator", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Crea vehículos pilotables sin IA. El prefab queda en Resources/objects/vehicles y los datos en "
            + "PropsTypes.json + VehiclesTypes.json (y un spawn pilotable opcional en Tatooine). "
            + "El controlador se añade al instanciar: hover usa "
            + "PilotableVehicle y walker usa PilotableWalkerVehicle (caminata + cañones apuntados por la retícula).",
            MessageType.None);

        if (GUILayout.Button("Aplicar preset AT-ST (modelo + texturas + Walk importados)", GUILayout.Height(28f)))
        {
            current = AtStPreset();
            hasMeasurement = false;
            SetStatus("Preset AT-ST aplicado. Revisa la configuración y pulsa crear.", MessageType.Info);
        }

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("1. Modelo", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        GameObject newSource = (GameObject)EditorGUILayout.ObjectField(
            "Modelo / Prefab", current.source, typeof(GameObject), false);
        if (EditorGUI.EndChangeCheck())
        {
            current.source = newSource;
            hasMeasurement = false;
            if (newSource != null && string.IsNullOrEmpty(current.type))
            {
                current.type = SanitizeTypeName(newSource.name);
                current.displayName = newSource.name;
            }
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Medir modelo"))
            MeasureSource();
        if (GUILayout.Button("Usar largo medido"))
        {
            if (!hasMeasurement)
                MeasureSource();
            if (hasMeasurement)
                current.targetLength = Mathf.Max(measuredSize.x, measuredSize.y, measuredSize.z);
        }
        EditorGUILayout.EndHorizontal();

        if (hasMeasurement)
        {
            EditorGUILayout.LabelField("Medido: " + F(measuredSize.x) + " x " + F(measuredSize.y)
                + " x " + F(measuredSize.z) + " m", EditorStyles.miniLabel);
        }

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("2. Catálogo", EditorStyles.boldLabel);
        current.type = EditorGUILayout.TextField("Type (id)", current.type ?? "");
        current.displayName = EditorGUILayout.TextField("Display name", current.displayName ?? "");
        int moveIndex = Array.IndexOf(MovementTypes, current.movementType);
        moveIndex = EditorGUILayout.Popup("Movement type", Mathf.Max(0, moveIndex), MovementTypes);
        current.movementType = MovementTypes[moveIndex % MovementTypes.Length];
        current.targetLength = EditorGUILayout.FloatField("Target length (m, -1 = medido)", current.targetLength);
        current.pilotable = EditorGUILayout.Toggle("Pilotable", current.pilotable);
        current.addTatooineSpawn = EditorGUILayout.Toggle("Añadir spawn Tatooine", current.addTatooineSpawn);
        if (current.addTatooineSpawn == true)
        {
            EditorGUILayout.BeginHorizontal();
            current.spawnX = EditorGUILayout.FloatField("Spawn X", current.spawnX);
            current.spawnZ = EditorGUILayout.FloatField("Spawn Z", current.spawnZ);
            EditorGUILayout.EndHorizontal();
            current.spawnRotY = EditorGUILayout.FloatField("Spawn rot Y", current.spawnRotY);
        }
        current.tags = EditorGUILayout.TextField("Tags (coma)", current.tags ?? "");
        current.colliderIndex = EditorGUILayout.Popup("Collider", current.colliderIndex, ColliderOptions);
        EditorGUILayout.LabelField("Prefab destino:", VehiclesRoot + SanitizeTypeName(current.type) + ".prefab", EditorStyles.miniLabel);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("3. Conducción y audio", EditorStyles.boldLabel);
        current.maxSpeedKmh = EditorGUILayout.FloatField("Max speed (km/h)", current.maxSpeedKmh);
        current.reverseSpeed = EditorGUILayout.FloatField("Reverse (m/s)", current.reverseSpeed);
        current.acceleration = EditorGUILayout.FloatField("Acceleration", current.acceleration);
        current.brakeStrength = EditorGUILayout.FloatField("Brake", current.brakeStrength);
        current.turnSpeed = EditorGUILayout.FloatField("Turn speed", current.turnSpeed);
        current.boostMultiplier = EditorGUILayout.FloatField("Boost", current.boostMultiplier);
        current.boardRadius = EditorGUILayout.FloatField("Board radius", current.boardRadius);

        if (current.movementType == "hover")
        {
            current.hoverHeight = EditorGUILayout.FloatField("Hover height", current.hoverHeight);
            current.maxAltitude = EditorGUILayout.FloatField("Max altitude", current.maxAltitude);
        }
        else
        {
            current.stepHeight = EditorGUILayout.FloatField("Max step height", current.stepHeight);
            current.aimDistance = EditorGUILayout.FloatField("Aim ray distance", current.aimDistance);
        }

        current.engineSound = EditorGUILayout.TextField("Engine sound", current.engineSound ?? "");
        current.ignitionSounds = EditorGUILayout.TextField("Ignition sounds", current.ignitionSounds ?? "");
        current.shutdownSounds = EditorGUILayout.TextField("Shutdown sounds", current.shutdownSounds ?? "");
        current.dustTrailEffect = EditorGUILayout.TextField("Dust trail", current.dustTrailEffect ?? "");
        current.soundVolume = EditorGUILayout.FloatField("Sound volume", current.soundVolume);
        current.soundDistance = EditorGUILayout.FloatField("Sound distance", current.soundDistance);
        current.engineIdlePitch = EditorGUILayout.FloatField("Idle pitch", current.engineIdlePitch);
        current.engineMaxPitch = EditorGUILayout.FloatField("Max pitch", current.engineMaxPitch);
        EditorGUILayout.BeginHorizontal();
        current.enginePlaybackSpeed = EditorGUILayout.FloatField("Playback speed (x)", current.enginePlaybackSpeed);
        if (GUILayout.Button("Igualar anim.", GUILayout.Width(110f)))
            current.enginePlaybackSpeed = current.animationSpeed;
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.HelpBox(
            "Multiplica el pitch del engine. 1 = sin cambio; usa el mismo valor que Animation speed para cuadrar sonido y pisadas.",
            MessageType.None);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("4. Animación (walker)", EditorStyles.boldLabel);
        current.walkClip = (AnimationClip)EditorGUILayout.ObjectField(
            "Walk clip", current.walkClip, typeof(AnimationClip), false);
        current.idleClip = (AnimationClip)EditorGUILayout.ObjectField(
            "Idle clip (opcional)", current.idleClip, typeof(AnimationClip), false);
        current.animationSpeed = EditorGUILayout.FloatField("Animation speed", current.animationSpeed);
        EditorGUILayout.HelpBox(
            "El clip de Walk se guarda como estado \"Walk\". Si el FBX trae \"AT-ST Armature|Walk\", la herramienta lo detecta sola.",
            MessageType.None);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("5. Cañones apuntados por retícula", EditorStyles.boldLabel);
        current.turretBones = EditorGUILayout.TextField("Huesos / anclas", current.turretBones ?? "");
        current.turretWeapons = EditorGUILayout.TextField("Armas (paralelo)", current.turretWeapons ?? "");
        current.turretYawLimits = EditorGUILayout.TextField("Yaw max (paralelo)", current.turretYawLimits ?? "");
        current.turretHullTurn = EditorGUILayout.TextField("Arrastra casco", current.turretHullTurn ?? "");
        current.turretBanks = EditorGUILayout.TextField("Banks (paralelo)", current.turretBanks ?? "");
        current.turretBankSlots = EditorGUILayout.TextField("Slots por bank", current.turretBankSlots ?? "");
        EditorGUILayout.HelpBox(
            "Ejemplo: huesos \"Neck, Cannon Pivot, Side Weapon 1\" y armas \", lasers, ion\", yaw \"45, 180, 0\" y banks \", gunbank01, \". "
            + "Cada hueso gira sólo cuando el jugador selecciona esa arma; deja el arma vacía para que gire siempre. "
            + "45 = tope ±45° que arrastra el casco (AT-ST); 180/360 = giro libre (tanque); 0 = yaw bloqueado, solo rota en pitch vertical (laterales). "
            + "Los banks crean gunbank01-01/-02... bajo el pivot como en las naves; los disparos alternan entre slots.",
            MessageType.None);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("6. Materiales URP", EditorStyles.boldLabel);
        current.baseMap = (Texture2D)EditorGUILayout.ObjectField("Base / diffuse", current.baseMap, typeof(Texture2D), false);
        current.normalMap = (Texture2D)EditorGUILayout.ObjectField("Normal", current.normalMap, typeof(Texture2D), false);
        current.roughnessMap = (Texture2D)EditorGUILayout.ObjectField("Roughness / occlusion", current.roughnessMap, typeof(Texture2D), false);

        EditorGUILayout.Space(8f);
        GUI.enabled = current.source != null && !string.IsNullOrEmpty(current.type);
        if (GUILayout.Button("Crear / actualizar prefab + catálogos", GUILayout.Height(34f)))
        {
            string message;
            bool ok = CreateFromSettings(current, out message);
            SetStatus(message, ok ? MessageType.Info : MessageType.Error);
        }
        GUI.enabled = true;

        EditorGUILayout.Space(4f);
        EditorGUILayout.HelpBox(statusMessage, statusType);
        EditorGUILayout.EndScrollView();
    }

    private void MeasureSource()
    {
        if (current.source == null)
        {
            SetStatus("Selecciona primero un modelo.", MessageType.Warning);
            return;
        }

        GameObject temp = InstantiateSource(current.source);
        if (temp == null)
        {
            SetStatus("No se pudo instanciar el modelo.", MessageType.Error);
            return;
        }

        try
        {
            Bounds bounds;
            if (ComputeRendererBounds(temp, out bounds))
            {
                measuredSize = bounds.size;
                hasMeasurement = true;
                SetStatus("Medido: " + F(bounds.size.x) + " x " + F(bounds.size.y)
                    + " x " + F(bounds.size.z) + " m.", MessageType.Info);
            }
            else
            {
                hasMeasurement = false;
                SetStatus("El modelo no tiene renderers con malla.", MessageType.Warning);
            }
        }
        finally
        {
            DestroyImmediate(temp);
        }
    }

    public static bool CreateFromSettings(VehicleCreationSettings settings, out string status)
    {
        status = "";

        if (settings == null || settings.source == null)
        {
            status = "Falta el modelo origen.";
            return false;
        }

        string type = SanitizeTypeName(settings.type);
        if (string.IsNullOrEmpty(type))
        {
            status = "Falta el type (id).";
            return false;
        }

        string prefabPath = VehiclesRoot + type + ".prefab";
        GameObject root = new GameObject(type);
        GameObject model = null;

        try
        {
            model = InstantiateSource(settings.source);
            if (model == null)
            {
                status = "No se pudo instanciar el modelo.";
                return false;
            }

            model.name = "Model";
            model.transform.SetParent(root.transform, false);

            Bounds bounds;
            if (!ComputeRendererBounds(root, out bounds))
            {
                status = "El modelo no tiene geometría visible.";
                return false;
            }

            ApplyMaterials(model, settings, type);
            AddDriverSeat(root, bounds);
            ApplyCollider(root, bounds, settings.colliderIndex);
            SetupAnimator(root, model, settings, type);
            VehicleTurret[] banks = BuildTurrets(settings);
            CreateVehicleBanks(model, banks, ParseInts(settings.turretBankSlots));

            EnsureAssetFolder(Path.GetDirectoryName(prefabPath).Replace('\\', '/'));
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            if (saved == null)
            {
                status = "No se pudo guardar " + prefabPath;
                return false;
            }

            float finalTarget = settings.targetLength > 0f
                ? settings.targetLength
                : Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));

            UpsertPropType(type, settings, finalTarget);
            UpsertVehicleType(type, settings, finalTarget);
            bool spawnAdded = false;
            if (settings.addTatooineSpawn == true && settings.pilotable == true)
                spawnAdded = UpsertTatooineSpawn(type, settings);

            AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(PropsTypesPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(VehiclesTypesPath, ImportAssetOptions.ForceUpdate);
            if (spawnAdded == true)
                AssetDatabase.ImportAsset(PlanetPOIsPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath));

            status = "Vehículo '" + type + "' guardado en " + prefabPath
                + " y registrado en PropsTypes/VehiclesTypes (" + F(bounds.size.x) + " x "
                + F(bounds.size.y) + " x " + F(bounds.size.z) + " m)"
                + (spawnAdded == true ? ", con spawn pilotable en Tatooine." : ".");
            return true;
        }
        catch (Exception ex)
        {
            status = "Error: " + ex.Message;
            return false;
        }
        finally
        {
            DestroyImmediate(root);
        }
    }

    public static VehicleCreationSettings AtStPreset()
    {
        VehicleCreationSettings settings = DefaultSettings();
        settings.type = "ATST";
        settings.displayName = "AT-ST";
        settings.movementType = "walker";
        settings.targetLength = -1f;
        settings.maxSpeedKmh = 35f;
        settings.reverseSpeed = 8f;
        settings.acceleration = 9f;
        settings.brakeStrength = 22f;
        settings.turnSpeed = 65f;
        settings.boostMultiplier = 1.25f;
        settings.boardRadius = 6f;
        settings.engineSound = "atst-walking";
        settings.soundVolume = 0.35f;
        settings.engineIdlePitch = 0.85f;
        settings.engineMaxPitch = 1.5f;
        settings.enginePlaybackSpeed = settings.animationSpeed;
        settings.turretBones = "Neck, Cannon Pivot, Side Weapon 1, Side Weapon 2";
        settings.turretWeapons = ", lasers, ion, plasma";
        settings.turretYawLimits = "45, 180, 0, 0";
        settings.turretHullTurn = "Neck";
        settings.turretBanks = ", gunbank01, ionbank01, plasmabank01";
        settings.turretBankSlots = "0, 2, 1, 1";

        settings.source = AssetDatabase.LoadAssetAtPath<GameObject>(AtStModelPath);

        string textureFolder = "Assets/Data/objects/vehicles/textures/";
        settings.baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(textureFolder + "AT-ST-diffuse.png");
        settings.normalMap = AssetDatabase.LoadAssetAtPath<Texture2D>(textureFolder + "AT-ST-normal.png");
        settings.roughnessMap = AssetDatabase.LoadAssetAtPath<Texture2D>(textureFolder + "AT-ST-roughness.png");

        if (settings.source != null)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(AtStModelPath))
            {
                AnimationClip clip = asset as AnimationClip;
                if (clip == null)
                    continue;

                if (settings.walkClip == null && clip.name.IndexOf("Walk", StringComparison.OrdinalIgnoreCase) >= 0)
                    settings.walkClip = clip;
                if (settings.idleClip == null && clip.name.IndexOf("Idle", StringComparison.OrdinalIgnoreCase) >= 0)
                    settings.idleClip = clip;
            }
        }

        return settings;
    }

    private static VehicleCreationSettings DefaultSettings()
    {
        return new VehicleCreationSettings();
    }

    private static GameObject InstantiateSource(GameObject source)
    {
        GameObject child = PrefabUtility.InstantiatePrefab(source) as GameObject;
        if (child == null)
            child = Object.Instantiate(source);
        if (child == null)
            return null;

        // Keep the FBX correction rotation/scale: resetting it makes the
        // measured size and final orientation wrong.
        Vector3 sourceScale = child.transform.localScale;
        Quaternion sourceRotation = child.transform.rotation;
        child.transform.position = Vector3.zero;
        child.transform.rotation = sourceRotation;
        child.transform.localScale = sourceScale;
        return child;
    }

    private static void AddDriverSeat(GameObject root, Bounds bounds)
    {
        Transform existing = FindChild(root.transform, "DriverSeatRight");
        if (existing != null)
            return;

        GameObject seat = new GameObject("DriverSeatRight");
        seat.transform.SetParent(root.transform, false);
        float seatHeight = bounds.max.y - root.transform.position.y - Mathf.Min(1f, bounds.size.y * 0.15f);
        seat.transform.localPosition = new Vector3(0f, Mathf.Max(0f, seatHeight), 0f);
        seat.transform.localRotation = Quaternion.identity;
        seat.transform.localScale = Vector3.one;
    }

    private static void ApplyCollider(GameObject root, Bounds bounds, int colliderIndex)
    {
        foreach (Collider collider in root.GetComponents<Collider>())
            DestroyImmediate(collider, true);

        Vector3 center = bounds.center - root.transform.position;
        Vector3 size = bounds.size;
        int option = ((colliderIndex % ColliderOptions.Length) + ColliderOptions.Length) % ColliderOptions.Length;

        switch (ColliderOptions[option])
        {
            case "Capsule":
            {
                CapsuleCollider capsule = root.AddComponent<CapsuleCollider>();
                capsule.center = center;
                capsule.direction = 1;
                capsule.radius = Mathf.Max(size.x, size.z) * 0.5f;
                capsule.height = Mathf.Max(size.y, 0.01f);
                break;
            }
            case "Mesh (convex)":
            {
                bool added = false;
                foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>())
                {
                    if (filter == null || filter.sharedMesh == null || filter.GetComponent<MeshCollider>() != null)
                        continue;
                    MeshCollider meshCollider = filter.gameObject.AddComponent<MeshCollider>();
                    meshCollider.sharedMesh = filter.sharedMesh;
                    meshCollider.convex = true;
                    added = true;
                }
                if (!added)
                    AddBoxCollider(root, center, size);
                break;
            }
            case "None":
                break;
            default:
                AddBoxCollider(root, center, size);
                break;
        }
    }

    private static void AddBoxCollider(GameObject root, Vector3 center, Vector3 size)
    {
        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = center;
        box.size = size;
    }

    private static void SetupAnimator(GameObject root, GameObject model,
        VehicleCreationSettings settings, string type)
    {
        if (settings.walkClip == null && settings.idleClip == null)
            return;

        Animator animator = root.GetComponentInChildren<Animator>(true);
        if (animator == null)
            animator = model.AddComponent<Animator>();

        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        string folder = VehiclesRoot + "animations/";
        string controllerPath = folder + type + ".controller";
        RuntimeAnimatorController existing = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerPath);
        AnimatorController controller = existing as AnimatorController;

        if (controller == null)
        {
            EnsureAssetFolder(folder);
            controller = settings.walkClip != null
                ? AnimatorController.CreateAnimatorControllerAtPathWithClip(controllerPath, settings.walkClip)
                : AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        }

        if (controller != null && controller.layers.Length > 0)
        {
            AnimatorStateMachine machine = controller.layers[0].stateMachine;

            if (settings.walkClip != null)
            {
                AnimatorState walkState = FindState(machine, "Walk");
                if (walkState == null)
                {
                    // CreateAnimatorControllerAtPathWithClip names the state after
                    // the FBX clip. Rename it so "Walk" is always addressable.
                    foreach (ChildAnimatorState childState in machine.states)
                    {
                        if (childState.state != null && childState.state.motion == settings.walkClip)
                        {
                            walkState = childState.state;
                            walkState.name = "Walk";
                            break;
                        }
                    }
                }
                if (walkState == null)
                {
                    walkState = machine.AddState("Walk");
                    walkState.motion = settings.walkClip;
                }
                else
                    walkState.motion = settings.walkClip;
            }

            if (settings.idleClip != null)
            {
                AnimatorState idleState = FindState(machine, "Idle");
                if (idleState == null)
                {
                    idleState = machine.AddState("Idle");
                    idleState.motion = settings.idleClip;
                }
                else
                    idleState.motion = settings.idleClip;
            }

            bool hasSpeed = false;
            foreach (AnimatorControllerParameter parameter in controller.parameters)
            {
                if (parameter != null && parameter.name == "Speed")
                {
                    hasSpeed = true;
                    break;
                }
            }
            if (hasSpeed == false)
                controller.AddParameter("Speed", AnimatorControllerParameterType.Float);

            EditorUtility.SetDirty(controller);
        }

        animator.runtimeAnimatorController = controller;
        AssetDatabase.SaveAssets();
    }

    private static AnimatorState FindState(AnimatorStateMachine machine, string name)
    {
        foreach (ChildAnimatorState child in machine.states)
        {
            if (child.state != null && string.Equals(child.state.name, name, StringComparison.OrdinalIgnoreCase))
                return child.state;
        }
        return null;
    }

    private static void ApplyMaterials(GameObject model, VehicleCreationSettings settings, string type)
    {
        if (settings.baseMap == null && settings.normalMap == null && settings.roughnessMap == null)
            return;

        if (settings.normalMap != null)
            ForceNormalMapImport(settings.normalMap);

        string folder = VehiclesRoot + "materials/";
        EnsureAssetFolder(folder);
        string materialPath = folder + type + ".mat";

        Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, materialPath);
        }

        SetMaterialTexture(material, "_BaseMap", settings.baseMap);
        SetMaterialTexture(material, "_MainTex", settings.baseMap);
        SetMaterialTexture(material, "_BumpMap", settings.normalMap);
        SetMaterialTexture(material, "_OcclusionMap", settings.roughnessMap);
        SetMaterialTexture(material, "_MetallicGlossMap", settings.roughnessMap);

        if (settings.normalMap != null)
            material.EnableKeyword("_NORMALMAP");
        else
            material.DisableKeyword("_NORMALMAP");

        EditorUtility.SetDirty(material);

        foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            Material[] shared = renderer.sharedMaterials;
            if (shared == null || shared.Length == 0)
            {
                renderer.sharedMaterial = material;
                continue;
            }

            for (int i = 0; i < shared.Length; i++)
                shared[i] = material;
            renderer.sharedMaterials = shared;
        }
    }

    private static void SetMaterialTexture(Material material, string property, Texture texture)
    {
        if (material == null || !material.HasProperty(property))
            return;
        material.SetTexture(property, texture);
    }

    private static void ForceNormalMapImport(Texture2D texture)
    {
        string path = AssetDatabase.GetAssetPath(texture);
        if (string.IsNullOrEmpty(path))
            return;

        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null || importer.textureType == TextureImporterType.NormalMap)
            return;

        importer.textureType = TextureImporterType.NormalMap;
        importer.SaveAndReimport();
    }

    private static void UpsertPropType(string type, VehicleCreationSettings settings, float finalTarget)
    {
        PropTypes catalog = LoadJson<PropTypes>(PropsTypesPath);
        if (catalog == null)
            catalog = new PropTypes();
        if (catalog.propTypesData == null)
            catalog.propTypesData = new PropType[0];

        List<PropType> entries = new List<PropType>(catalog.propTypesData);
        PropType entry = entries.Find(e => e != null && string.Equals(e.type, type, StringComparison.OrdinalIgnoreCase));
        if (entry == null)
        {
            entry = new PropType { type = type };
            entries.Add(entry);
        }

        entry.type = type;
        entry.displayName = string.IsNullOrEmpty(settings.displayName) ? type : settings.displayName;
        entry.folder = "objects/vehicles/";
        entry.prefab = type;
        entry.targetLength = finalTarget;
        entry.category = "vehicle";
        entry.tags = ParseList(settings.tags);
        if (entry.tags.Length == 0)
            entry.tags = new[] { "vehicle", "pilotable" };
        entry.pilotable = settings.pilotable;

        catalog.propTypesData = entries.ToArray();
        File.WriteAllText(PropsTypesPath, JsonUtility.ToJson(catalog, true));
    }

    private static void UpsertVehicleType(string type, VehicleCreationSettings settings, float finalTarget)
    {
        VehicleTypes catalog = LoadJson<VehicleTypes>(VehiclesTypesPath);
        if (catalog == null)
            catalog = new VehicleTypes();
        if (catalog.vehicleTypesData == null)
            catalog.vehicleTypesData = new VehicleType[0];

        List<VehicleType> entries = new List<VehicleType>(catalog.vehicleTypesData);
        VehicleType entry = entries.Find(e => e != null && string.Equals(e.type, type, StringComparison.OrdinalIgnoreCase));
        if (entry == null)
        {
            entry = new VehicleType { type = type };
            entries.Add(entry);
        }

        entry.type = type;
        entry.displayName = string.IsNullOrEmpty(settings.displayName) ? type : settings.displayName;
        entry.prefab = type;
        entry.targetLength = finalTarget;
        entry.maxSpeedKmh = settings.maxSpeedKmh;
        entry.maxSpeed = 0f;
        entry.reverseSpeed = settings.reverseSpeed;
        entry.acceleration = settings.acceleration;
        entry.brakeStrength = settings.brakeStrength;
        entry.turnSpeed = settings.turnSpeed;
        entry.boostMultiplier = settings.boostMultiplier;
        entry.hoverHeight = settings.hoverHeight;
        entry.maxAltitude = settings.maxAltitude;
        entry.boardRadius = settings.boardRadius;
        entry.movementType = settings.movementType;

        entry.idleAnimation = settings.idleClip != null ? "Idle" : "";
        entry.walkAnimation = "Walk";
        entry.animationSpeed = settings.animationSpeed;
        entry.stepHeight = settings.stepHeight;
        entry.aimDistance = settings.aimDistance;
        entry.turrets = BuildTurrets(settings);

        entry.ignitionSounds = ParseList(settings.ignitionSounds);
        entry.shutdownSounds = ParseList(settings.shutdownSounds);
        entry.engineSound = settings.engineSound ?? "";
        entry.dustTrailEffect = settings.dustTrailEffect ?? "";
        entry.soundDistance = settings.soundDistance;
        entry.soundVolume = settings.soundVolume;
        entry.engineIdlePitch = settings.engineIdlePitch;
        entry.engineMaxPitch = settings.engineMaxPitch;
        entry.enginePlaybackSpeed = Mathf.Max(0.01f, settings.enginePlaybackSpeed);

        catalog.vehicleTypesData = entries.ToArray();
        File.WriteAllText(VehiclesTypesPath, JsonUtility.ToJson(catalog, true));
    }

    // Keeps the vehicle reachable without hand-editing JSON: adds one fixed
    // spawn to Tatooine's props list. An existing entry for the same type is
    // left untouched so re-running the tool never moves the player's placement.
    private static bool UpsertTatooineSpawn(string type, VehicleCreationSettings settings)
    {
        PlanetPOIs catalog = LoadJson<PlanetPOIs>(PlanetPOIsPath);
        if (catalog == null || catalog.planetPOIsData == null)
            return false;

        PlanetPOILocation tatooine = null;
        foreach (PlanetPOILocation location in catalog.planetPOIsData)
        {
            if (location != null && string.Equals(location.planet, "Tatooine", StringComparison.OrdinalIgnoreCase))
            {
                tatooine = location;
                break;
            }
        }

        if (tatooine == null)
            return false;

        List<PlanetPOIProp> props = tatooine.props == null
            ? new List<PlanetPOIProp>()
            : new List<PlanetPOIProp>(tatooine.props);

        foreach (PlanetPOIProp prop in props)
        {
            if (prop == null)
                continue;

            if (string.Equals(prop.type, type, StringComparison.OrdinalIgnoreCase)
                || string.Equals(prop.prefab, type, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        props.Add(new PlanetPOIProp
        {
            id = type + "_Spawn",
            type = type,
            prefab = "",
            x = settings.spawnX,
            z = settings.spawnZ,
            rotY = settings.spawnRotY,
            scale = 1f,
            count = 1,
            pilotable = true
        });

        tatooine.props = props.ToArray();
        File.WriteAllText(PlanetPOIsPath, JsonUtility.ToJson(catalog, true));
        return true;
    }

    private static VehicleTurret[] BuildTurrets(VehicleCreationSettings settings)
    {
        string[] bones = ParseList(settings.turretBones);
        if (bones.Length == 0)
            return new VehicleTurret[0];

        string[] weapons = ParseParallelList(settings.turretWeapons);
        float[] yawLimits = ParseFloats(settings.turretYawLimits);
        string[] banks = ParseParallelList(settings.turretBanks);
        int[] slots = ParseInts(settings.turretBankSlots);
        HashSet<string> hullTurn = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (string h in ParseList(settings.turretHullTurn))
            hullTurn.Add(h);
        // Single "true" means every limited turret drags the hull.
        bool allHull = hullTurn.Contains("true") || hullTurn.Contains("all");

        List<VehicleTurret> turrets = new List<VehicleTurret>();

        for (int i = 0; i < bones.Length; i++)
        {
            string weapon = i < weapons.Length ? weapons[i] : "";
            float yaw = i < yawLimits.Length ? yawLimits[i] : 180f;
            if (yaw < 0f)
                yaw = 0f;
            bool isNeck = string.Equals(bones[i], "Neck", System.StringComparison.OrdinalIgnoreCase);
            bool dragHull = allHull || hullTurn.Contains(bones[i]) || (isNeck && hullTurn.Count == 0);
            // Neck aims always (empty weapon) but never fires; cannons fire.
            bool canFire = isNeck == false;
            if (isNeck && string.IsNullOrEmpty(weapon) == false && hullTurn.Count > 0)
                canFire = true;

            string bank = i < banks.Length ? banks[i] : "";
            if (string.IsNullOrEmpty(bank) == true && canFire == true)
                bank = DefaultBankForWeapon(weapon);
            int slotCount = i < slots.Length ? slots[i] : 0;
            if (bank != "" && slotCount <= 0)
                slotCount = string.Equals(weapon, "lasers", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
            if (canFire == false)
                bank = "";

            turrets.Add(new VehicleTurret
            {
                boneName = bones[i],
                weaponType = weapon,
                muzzleName = "",
                bankName = bank,
                yawLimit = yaw,
                pitchMin = isNeck ? 0f : -35f,
                pitchMax = isNeck ? 0f : 45f,
                aimSpeed = isNeck ? 120f : 160f,
                restrictForward = false,
                turnHullWithTurret = dragHull,
                canFire = canFire,
                fireInterval = 0.25f
            });
        }

        return turrets.ToArray();
    }

    private static string DefaultBankForWeapon(string weapon)
    {
        if (string.Equals(weapon, "lasers", StringComparison.OrdinalIgnoreCase))
            return "gunbank01";
        if (string.Equals(weapon, "ion", StringComparison.OrdinalIgnoreCase))
            return "ionbank01";
        if (string.Equals(weapon, "plasma", StringComparison.OrdinalIgnoreCase))
            return "plasmabank01";
        if (string.Equals(weapon, "torpedos", StringComparison.OrdinalIgnoreCase))
            return "missilebank01";
        return "";
    }

    private static T LoadJson<T>(string path) where T : class
    {
        if (!File.Exists(path))
            return null;

        try
        {
            return JsonUtility.FromJson<T>(File.ReadAllText(path));
        }
        catch (Exception ex)
        {
            throw new Exception(Path.GetFileName(path) + " corrupto: " + ex.Message);
        }
    }

    private static string[] ParseList(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new string[0];

        string[] parts = text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        List<string> result = new List<string>();
        foreach (string part in parts)
        {
            string value = part.Trim();
            if (!string.IsNullOrEmpty(value))
                result.Add(value);
        }
        return result.ToArray();
    }

    // Parallel lists (weapons/yaw) keep empty slots: " , lasers" means
    // [always, lasers], so the Neck pivot can aim always while cannons wait
    // for their weapon.
    private static string[] ParseParallelList(string text)
    {
        if (text == null)
            return new string[0];
        string[] parts = text.Split(new[] { ',', ';' });
        for (int i = 0; i < parts.Length; i++)
            parts[i] = parts[i] != null ? parts[i].Trim() : "";
        // Drop a single trailing empty caused by a trailing comma.
        if (parts.Length > 0 && string.IsNullOrEmpty(parts[parts.Length - 1]) == true)
        {
            // Keep it only if there are more slots than bones; caller clamps.
        }
        return parts;
    }

    private static float[] ParseFloats(string text)
    {
        string[] parts = ParseParallelList(text);
        List<float> result = new List<float>();
        foreach (string part in parts)
        {
            float v;
            if (float.TryParse(part, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out v) == true)
                result.Add(v);
            else if (string.IsNullOrEmpty(part) == false)
                result.Add(0f);
            else
                result.Add(0f);
        }
        // Empty input -> empty array so caller defaults to 180.
        if (parts.Length == 1 && string.IsNullOrEmpty(parts[0]) == true)
            return new float[0];
        return result.ToArray();
    }

    private static int[] ParseInts(string text)
    {
        string[] parts = ParseParallelList(text);
        if (parts.Length == 1 && string.IsNullOrEmpty(parts[0]) == true)
            return new int[0];
        List<int> result = new List<int>();
        foreach (string part in parts)
        {
            int v;
            if (int.TryParse(part, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out v) == true)
                result.Add(v);
            else
                result.Add(0);
        }
        return result.ToArray();
    }

    // Ship-style banks for vehicles: creates <bank> under each firing pivot
    // with <slots> muzzles (<bank>-01, <bank>-02...) offset forward. Like the
    // X-Wing gunbank01, shots alternate between slots at runtime.
    private static void CreateVehicleBanks(GameObject model, VehicleTurret[] turrets, int[] slotsOverride)
    {
        if (model == null || turrets == null)
            return;

        for (int i = 0; i < turrets.Length; i++)
        {
            VehicleTurret turret = turrets[i];
            if (turret == null || turret.canFire == false)
                continue;
            if (string.IsNullOrEmpty(turret.bankName) == true)
                continue;

            Transform pivot = FindInRoot(model.transform, turret.boneName);
            if (pivot == null)
                continue;

            Transform existing = pivot.Find(turret.bankName);
            if (existing != null)
                continue;

            int slots = i < slotsOverride.Length ? slotsOverride[i] : 0;
            if (slots <= 0)
                slots = string.Equals(turret.weaponType, "lasers", StringComparison.OrdinalIgnoreCase) ? 2 : 1;

            GameObject bank = new GameObject(turret.bankName);
            bank.transform.SetParent(pivot, false);
            bank.transform.localPosition = Vector3.zero;
            bank.transform.localRotation = Quaternion.identity;

            for (int s = 1; s <= slots; s++)
            {
                GameObject slot = new GameObject(turret.bankName + "-" + s.ToString("00"));
                slot.transform.SetParent(bank.transform, false);
                float x = slots == 1 ? 0f : (s - (slots + 1f) * 0.5f) * 0.24f;
                slot.transform.localPosition = new Vector3(x, 0f, 0.35f);
                slot.transform.localRotation = Quaternion.identity;
            }
        }
    }

    private static Transform FindInRoot(Transform root, string name)
    {
        if (root == null || string.IsNullOrEmpty(name) == true)
            return null;
        if (string.Equals(root.name, name, StringComparison.OrdinalIgnoreCase) == true)
            return root;
        foreach (Transform child in root)
        {
            Transform found = FindInRoot(child, name);
            if (found != null)
                return found;
        }
        return null;
    }

    private static bool ComputeRendererBounds(GameObject root, out Bounds bounds)
    {
        bounds = new Bounds(root.transform.position, Vector3.zero);
        bool found = false;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || renderer is ParticleSystemRenderer
                || renderer is TrailRenderer || renderer is LineRenderer)
            {
                continue;
            }

            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return found;
    }

    private static Transform FindChild(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (string.Equals(child.name, name, StringComparison.OrdinalIgnoreCase))
                return child;
            Transform found = FindChild(child, name);
            if (found != null)
                return found;
        }
        return null;
    }

    private static void EnsureAssetFolder(string assetFolder)
    {
        if (string.IsNullOrEmpty(assetFolder) || AssetDatabase.IsValidFolder(assetFolder))
            return;

        string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
        string name = Path.GetFileName(assetFolder);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            EnsureAssetFolder(parent);
        if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
            AssetDatabase.CreateFolder(parent, name);
    }

    private static string SanitizeTypeName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return "";

        StringBuilder builder = new StringBuilder();
        foreach (char c in name.Trim())
        {
            if (char.IsLetterOrDigit(c) || c == '_')
                builder.Append(c);
            else if (c == ' ' || c == '-')
                builder.Append('_');
        }

        string result = builder.ToString().Trim('_');
        return string.IsNullOrEmpty(result) ? "NewVehicle" : result;
    }

    private static string F(float value)
    {
        return value.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private void SetStatus(string message, MessageType type)
    {
        statusMessage = message ?? "";
        statusType = type;
    }
}
#endif
