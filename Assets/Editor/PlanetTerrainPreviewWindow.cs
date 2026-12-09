#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Editor-only preview: reads a planet from StarSystems.json (14 identity
// fields) + terrainData/<Planet>.json (terrain, water, vegetation, suns,
// hyperroutes...) and builds a small terrain patch with the exact same
// generator, material, cliff maps, detail maps and procedural overlays used
// by TerrainStreamer at runtime.
public class PlanetTerrainPreviewWindow : EditorWindow
{
    private const string MenuPath = "Tools/Open Galaxy/Planet Terrain Preview";
    private const string RootNamePrefix = "PlanetTerrainPreview_";
    private const string SelectedPlanetKey = "OpenGalaxy.TerrainPreview.SelectedPlanet";
    private const float PreviewTileSize = 1000f;
    private const double LiveRefreshDelaySeconds = 0.4;

    private static readonly BindingFlags InstanceFlags =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [SerializeField] private string selectedPlanet = "";
    [SerializeField] private string searchText = "";
    [SerializeField] private int gridSize = 2;
    [SerializeField] private int centerTileX;
    [SerializeField] private int centerTileZ;
    [SerializeField] private bool showOverlays = true;
    [SerializeField] private bool showDetail = true;
    [SerializeField] private bool showVegetation = true;
    [SerializeField] private bool showProps = true;
    [SerializeField] private bool showCreatures = true;
    [SerializeField] private bool showPoiMarkers = true;
    [SerializeField] private bool showCalculatedRoute = true;
    [SerializeField] private bool poseCreatures = true;
    [SerializeField] private bool regenerateAfterApply = true;
    [SerializeField] private bool liveUpdate = true;
    [SerializeField] private bool liveRefreshPending;
    [SerializeField] private double liveRefreshTime;
    [SerializeField] private string lastPreviewSignature = "";
    [SerializeField] private Vector2 panelScroll = Vector2.zero;

    // Editable copy of the selected planet. The preview uses these values;
    // "Aplicar a JSON" writes them back to StarSystems.json.
    [SerializeField] private string draftPlanet = "";
    [SerializeField] private string draftPlanetType = "";
    [SerializeField] private int draftSeed = 1138;
    [SerializeField] private string draftTerrainTexture = "";
    [SerializeField] private string draftDetailTexture = "";
    [SerializeField] private float draftDetailTiling;
    [SerializeField] private float draftDetailStrength;
    [SerializeField] private float draftDetailNormalStrength;
    [SerializeField] private float draftDetailHeightScale;
    [SerializeField] private float draftDetailAOStrength;
    [SerializeField] private float draftDetailFadeDistance;
    [SerializeField] private string draftSkybox = "";
    [SerializeField] private string draftWeatherType = "clear";
    [SerializeField] private float draftWeatherIntensity = 0.5f;
    [SerializeField] private int draftWeatherSeed = 0;
    [SerializeField] private bool draftWeatherAuto = false;
    [SerializeField] private bool draftWeatherDeterministic = false;
    [SerializeField] private float draftWeatherChangeSeconds = 0f;
    [SerializeField] private WeatherOption[] draftWeatherOptions = new WeatherOption[0];
    [SerializeField] private string draftTimeOfDayMode = "fixed";
    [SerializeField] private float draftTimeOfDay = 0.5f;
    [SerializeField] private float draftDayLengthSeconds = 600f;
    [SerializeField] private int draftTimeSeed = 0;
    [SerializeField] private bool draftHasCliffs;
    [SerializeField] private bool draftCliffsFromJson;
    [SerializeField] private CliffSettings draftCliffs = new CliffSettings();
    [SerializeField] private TerrainOverlay[] draftOverlays = new TerrainOverlay[0];
    [SerializeField] private VegetationSettings[] draftVegetation = new VegetationSettings[0];
    [SerializeField] private GrassSettings[] draftGrass = new GrassSettings[0];

    // Identity block (StarSystems.json header fields). Planets already exist;
    // this window edits them in place, it never creates new entries.
    [SerializeField] private float draftX;
    [SerializeField] private float draftY;
    [SerializeField] private float draftZ;
    [SerializeField] private float draftSectorRadius;
    [SerializeField] private string draftRegion = "";
    [SerializeField] private string draftSector = "";
    [SerializeField] private string draftGrid = "";
    [SerializeField] private string draftSystem = "";
    [SerializeField] private int draftSystemNumber;
    [SerializeField] private string draftSystemSunType = "";
    [SerializeField] private string draftPlanetPrefab = "";
    [SerializeField] private string draftFaction = "";
    [SerializeField] private float draftPlanetDistance;
    // Landing dust tuning (optional "landingDust" block).
    [SerializeField] private bool draftHasLandingDust;
    [SerializeField] private bool draftLandingDustFromJson;
    [SerializeField] private LandingDustSettings draftLandingDust = new LandingDustSettings();
    // Per-planet cloud roof override (optional; zero/empty = PlanetTypes default).
    [SerializeField] private float draftCloudCoverage;
    [SerializeField] private float draftCloudOpacity;
    [SerializeField] private string draftCloudTint = "";
    [SerializeField] private float draftCloudAltitude;
    [SerializeField] private float draftCloudThickness;
    [SerializeField] private int draftCloudPuffs;
    [SerializeField] private float draftCloudWhiteout;
    // Binary/multiple suns (optional "suns" array, Tatooine = 2).
    [SerializeField] private List<StarSystemSun> draftSuns = new List<StarSystemSun>();
    // Per-planet relief profile (optional "relief" block). Missing block =
    // historical Tatooine constants (25/90/120/220, shares 0.25, base 0).
    [SerializeField] private bool draftHasRelief;
    [SerializeField] private bool draftReliefFromJson;
    [SerializeField] private float draftReliefPlainsAmp = 25f;
    [SerializeField] private float draftReliefDesertAmp = 90f;
    [SerializeField] private float draftReliefHillsAmp = 120f;
    [SerializeField] private float draftReliefMountAmp = 220f;
    [SerializeField] private float draftReliefPlainsShare = 0.25f;
    [SerializeField] private float draftReliefDesertShare = 0.25f;
    [SerializeField] private float draftReliefHillsShare = 0.25f;
    [SerializeField] private float draftReliefBaseHeight = 0f;
    // Per-planet ocean (optional "water" block). Disabled = dry planet.
    [SerializeField] private bool draftHasWater;
    [SerializeField] private float draftWaterLevel = 0f;
    [SerializeField] private string draftWaterColor = "#2E6F8E";
    [SerializeField] private float draftWaterOpacity = 0.78f;

    // Editable copy of the planet's PlanetPOIs.json entry (POIs, isolated
    // props, settlements and creature herds). The preview instantiates the
    // real prefabs on the generated terrain; "Guardar en PlanetPOIs.json"
    // writes this block back.
    [SerializeField] private PlanetPOILocation draftLocation = new PlanetPOILocation();
    [SerializeField] private bool draftHasLocation;
    [SerializeField] private string draftLocationPlanet = "";

    [SerializeField] private bool configFoldout = true;
    [SerializeField] private bool generalFoldout = true;
    [SerializeField] private bool identityFoldout = true;
    [SerializeField] private bool landingDustFoldout = true;
    [SerializeField] private bool cloudFoldout = true;
    [SerializeField] private bool sunsFoldout = true;
    [SerializeField] private bool reliefFoldout = true;
    [SerializeField] private bool waterFoldout = true;
    [SerializeField] private bool mapFoldout = true;
    [SerializeField] private bool cliffsFoldout;
    [SerializeField] private bool overlaysFoldout = true;
    [SerializeField] private bool vegetationFoldout = true;
    [SerializeField] private bool grassFoldout = true;
    [SerializeField] private bool[] grassFoldouts = new bool[8];
    [SerializeField] private bool[] vegetationFoldouts = new bool[8];
    [SerializeField] private bool[] overlayFoldouts = new bool[3];
    [SerializeField] private bool[] overlayAdvancedFoldouts = new bool[3];
    [SerializeField] private bool propsFoldout = true;
    [SerializeField] private bool poisFoldout = true;
    [SerializeField] private bool[] poiFoldouts = new bool[4];
    [SerializeField] private bool[] propFoldouts = new bool[8];
    [SerializeField] private bool[] siteFoldouts = new bool[8];
    [SerializeField] private bool[] siteRuleFoldouts = new bool[8];
    [SerializeField] private bool[] creatureFoldouts = new bool[8];
    [SerializeField] private bool[] creatureMemberFoldouts = new bool[16];

    private static readonly string[] OverlayModes = { "patch", "cliffFoot", "path", "poiPath" };
    private static readonly string[] OverlayCurvePresets = { "straight", "balanced", "winding" };
    private static readonly string[] OverlayCurvePresetLabels = { "Recto", "Equilibrado", "Serpenteante" };

    private StarSystems starSystems;
    private PlanetPOIs planetPoiDefs;
    private PropTypes propTypes;
    private string[] propPrefabOptions = new string[0];
    private string[] creaturePrefabOptions = new string[0];
    private string[] creatureSoundOptions = new string[0];
    private string[] vegetationPrefabOptions = new string[0];
    private string[] vegetationMaterialOptions = new string[0];
    private Texture2D[] terrainTextureCache = new Texture2D[0];
    private Material[] skyboxOptions = new Material[0];
    private bool liveRefreshCallbackRegistered;
    private bool sceneGuiCallbackRegistered;
    private string[] allPlanets = new string[0];
    private string[] filteredPlanets = new string[0];
    private GameObject previewRoot;
    private Transform previewVegetationViewer;
    private TerrainGenerator previewGenerator;
    private int previewPropsInside;
    private int previewPropsOutside;
    private int previewPropsRelaxed;
    private int previewCreaturesInside;
    private int previewCreaturesOutside;
    private bool previewHasPoiContent;
    private readonly List<Mesh> generatedMeshes = new List<Mesh>();
    private readonly List<Material> generatedMaterials = new List<Material>();

    private string statusMessage = "Selecciona un planeta y pulsa Generar vista previa.";
    private MessageType statusType = MessageType.Info;
    private bool dataLoaded;

    [UnityEditor.MenuItem(MenuPath)]
    private static void ShowWindow()
    {
        PlanetTerrainPreviewWindow window =
            GetWindow<PlanetTerrainPreviewWindow>("Planet Terrain Preview");
        window.minSize = new Vector2(430f, 460f);
    }

    private void OnEnable()
    {
        selectedPlanet = SessionState.GetString(SelectedPlanetKey, selectedPlanet);
        LoadData();

        if (!liveRefreshCallbackRegistered)
        {
            EditorApplication.update += HandleLiveRefresh;
            liveRefreshCallbackRegistered = true;
        }

        if (!sceneGuiCallbackRegistered)
        {
            SceneView.duringSceneGui += HandleSceneGui;
            sceneGuiCallbackRegistered = true;
        }
    }

    private void OnDisable()
    {
        SessionState.SetString(SelectedPlanetKey, selectedPlanet ?? "");

        if (liveRefreshCallbackRegistered)
        {
            EditorApplication.update -= HandleLiveRefresh;
            liveRefreshCallbackRegistered = false;
        }

        if (sceneGuiCallbackRegistered)
        {
            SceneView.duringSceneGui -= HandleSceneGui;
            sceneGuiCallbackRegistered = false;
        }
    }

    private void OnDestroy()
    {
        CleanupPreview();
    }

    private void LoadData()
    {
        TextAsset asset = Resources.Load<TextAsset>(OGGetAddress.files + "StarSystems");

        if (asset == null)
        {
            dataLoaded = false;
            allPlanets = new string[0];
            filteredPlanets = new string[0];
            SetStatus("No se encontró Assets/Resources/files/StarSystems.json.", MessageType.Error);
            return;
        }

        starSystems = JsonUtility.FromJson<StarSystems>(asset.text);

        if (starSystems == null || starSystems.starSystemsData == null)
        {
            dataLoaded = false;
            allPlanets = new string[0];
            filteredPlanets = new string[0];
            SetStatus("StarSystems.json no se pudo parsear.", MessageType.Error);
            return;
        }

        allPlanets = starSystems.starSystemsData
            .Where(s => s != null && !string.IsNullOrEmpty(s.Planet))
            .Select(s => s.Planet)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        dataLoaded = allPlanets.Length > 0;

        if (string.IsNullOrEmpty(selectedPlanet)
            || !allPlanets.Any(name => string.Equals(name, selectedPlanet, StringComparison.OrdinalIgnoreCase)))
        {
            selectedPlanet = allPlanets.FirstOrDefault(
                name => string.Equals(name, "Tatooine", StringComparison.OrdinalIgnoreCase))
                ?? (allPlanets.Length > 0 ? allPlanets[0] : "");
        }

        RebuildFilteredPlanets();
        LoadPoiData();
        SyncDraftIfNeeded(true);
        lastPreviewSignature = ComputePreviewSignature();
        SetStatus("StarSystems.json cargado. " + allPlanets.Length + " planetas disponibles.", MessageType.Info);
    }

    private void LoadPoiData()
    {
        TextAsset poiAsset = Resources.Load<TextAsset>(OGGetAddress.files + "PlanetPOIs");
        planetPoiDefs = poiAsset != null ? JsonUtility.FromJson<PlanetPOIs>(poiAsset.text) : null;

        TextAsset propAsset = Resources.Load<TextAsset>(OGGetAddress.files + "PropsTypes");
        propTypes = propAsset != null ? JsonUtility.FromJson<PropTypes>(propAsset.text) : null;

        propPrefabOptions = propTypes != null && propTypes.propTypesData != null
            ? propTypes.propTypesData
                .Where(def => def != null
                    && (!string.IsNullOrEmpty(def.type) || !string.IsNullOrEmpty(def.prefab)))
                .Select(def => string.IsNullOrEmpty(def.type) ? def.prefab : def.type)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray()
            : new string[0];

        creaturePrefabOptions = Resources.LoadAll<GameObject>("objects/creatures")
            .Where(prefab => prefab != null)
            .Select(prefab => prefab.name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        creatureSoundOptions = Resources.LoadAll<AudioClip>("audio/audioclips")
            .Where(clip => clip != null)
            .Select(clip => clip.name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        // Vegetation can be trees/bushes or any prop-like model (rocks, stumps,
        // debris...). Offer everything that lives in the usual object folders.
        string[] vegetationFolders = { "objects/trees/", "objects/props/" };
        vegetationPrefabOptions = vegetationFolders
            .SelectMany(folder => Resources.LoadAll<GameObject>(folder))
            .Where(prefab => prefab != null)
            .Select(prefab => prefab.name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        vegetationMaterialOptions = vegetationFolders
            .SelectMany(folder => Resources.LoadAll<Material>(folder))
            .Where(material => material != null)
            .Select(material => material.name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        terrainTextureCache = Resources.LoadAll<Texture2D>("objects/terrain/textures");

        skyboxOptions = Resources.LoadAll<Material>("Skyboxes");
        if (skyboxOptions == null || skyboxOptions.Length == 0)
            skyboxOptions = Resources.LoadAll<Material>("skyboxes");
    }

    private PlanetPOILocation FindSelectedLocation()
    {
        if (planetPoiDefs == null || planetPoiDefs.planetPOIsData == null)
            return null;

        foreach (PlanetPOILocation location in planetPoiDefs.planetPOIsData)
        {
            if (location != null
                && string.Equals(location.planet, selectedPlanet, StringComparison.OrdinalIgnoreCase))
            {
                return location;
            }
        }

        return null;
    }

    private void RebuildFilteredPlanets()
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            filteredPlanets = allPlanets;
            return;
        }

        string filter = searchText.Trim();
        filteredPlanets = allPlanets
            .Where(name => name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToArray();
    }

    private StarSystem FindSelectedSystem()
    {
        if (starSystems == null || starSystems.starSystemsData == null)
            return null;

        foreach (StarSystem system in starSystems.starSystemsData)
        {
            if (system != null && string.Equals(system.Planet, selectedPlanet, StringComparison.OrdinalIgnoreCase))
                return MergeWithTerrainFile(system);
        }

        return null;
    }

    // Strict split: StarSystems.json holds the 14 identity fields, the rest
    // comes from Assets/Resources/files/terrainData/<Planet>.json on disk.
    // File IO (not Resources) so the preview sees the file even before Unity
    // reimports it. Missing file = planet without overrides.
    private static StarSystem MergeWithTerrainFile(StarSystem baseSystem)
    {
        if (baseSystem == null)
            return null;

        StarSystem terrain = LoadTerrainFile(baseSystem.Planet);

        if (terrain == null)
            return baseSystem;

        StarSystem merged = JsonUtility.FromJson<StarSystem>(JsonUtility.ToJson(baseSystem));
        PlanetTerrainData.ApplyTerrain(merged, terrain);
        return merged;
    }

    private static StarSystem LoadTerrainFile(string planet)
    {
        if (string.IsNullOrEmpty(planet))
            return null;

        try
        {
            string path = PlanetTerrainData.AssetPath(planet);

            if (!File.Exists(path))
                return null;

            string json = File.ReadAllText(path);
            return JsonUtility.FromJson<StarSystem>(json);
        }
        catch
        {
            return null;
        }
    }

    private void OnGUI()
    {
        SyncDraftIfNeeded();

        panelScroll = EditorGUILayout.BeginScrollView(
            panelScroll, false, true,
            GUI.skin.horizontalScrollbar,
            GUI.skin.verticalScrollbar,
            GUI.skin.scrollView,
            GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));

        EditorGUILayout.LabelField("Planet Terrain Preview", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Edita los parámetros del planeta y la vista previa se actualizará sola. " +
            "'Aplicar a JSON' escribe la identidad en StarSystems.json y el terreno en terrainData/<planeta>.json.",
            MessageType.Info);

        EditorGUILayout.BeginHorizontal();
        string newSearch = EditorGUILayout.TextField("Buscar", searchText);
        if (newSearch != searchText)
        {
            searchText = newSearch;
            RebuildFilteredPlanets();
        }

        if (GUILayout.Button("Recargar JSON", GUILayout.Width(110f)))
            LoadData();
        EditorGUILayout.EndHorizontal();

        if (filteredPlanets.Length > 0)
        {
            int index = Array.FindIndex(filteredPlanets,
                name => string.Equals(name, selectedPlanet, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                index = 0;

            int newIndex = EditorGUILayout.Popup("Planeta", index, filteredPlanets);
            if (newIndex != index)
            {
                selectedPlanet = filteredPlanets[newIndex];
                SyncDraftIfNeeded(true);
            }
        }
        else
        {
            EditorGUILayout.HelpBox("No hay planetas que coincidan con la búsqueda.", MessageType.Warning);
        }

        StarSystem system = FindSelectedSystem();
        bool hasPlanet = dataLoaded && system != null;

        EditorGUILayout.Space(4f);
        configFoldout = EditorGUILayout.Foldout(
            configFoldout, "Configuración editable (StarSystems.json + terrainData)", true,
            EditorStyles.foldoutHeader);

        if (configFoldout)
        {
            EditorGUI.BeginDisabledGroup(!hasPlanet);
            DrawGeneralConfig();
            DrawIdentityConfig();
            DrawWeatherTimeConfig();
            DrawLandingDustConfig();
            DrawCloudConfig();
            DrawSunsConfig();
            DrawReliefConfig();
            DrawWaterConfig();
            DrawCliffConfig();
            DrawOverlayConfig();
            DrawVegetationConfig();
            DrawGrassConfig();
            DrawPoiConfig();
            DrawMapLink();
            EditorGUI.EndDisabledGroup();

            EditorGUILayout.Space(4f);
            EditorGUI.BeginDisabledGroup(!hasPlanet);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Restablecer desde JSON"))
            {
                SyncDraftIfNeeded(true);
                SetStatus("Parámetros de terreno y POIs restablecidos desde los JSON.", MessageType.Info);
            }

            if (GUILayout.Button("Aplicar a JSON", GUILayout.Height(28f)))
                ApplyConfigToJson();
            EditorGUILayout.EndHorizontal();

            regenerateAfterApply = EditorGUILayout.Toggle(
                "Regenerar vista previa al aplicar", regenerateAfterApply);
            EditorGUI.EndDisabledGroup();
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Vista previa", EditorStyles.boldLabel);
        gridSize = EditorGUILayout.IntSlider("Tiles por lado", gridSize, 1, 6);
        centerTileX = EditorGUILayout.IntField("Centro tile X", centerTileX);
        centerTileZ = EditorGUILayout.IntField("Centro tile Z", centerTileZ);
        if (GUILayout.Button("Ajustar rejilla a POIs, props y asentamientos"))
            FrameGridToPoiContent();
        showOverlays = EditorGUILayout.Toggle("Overlays (caminos/arena)", showOverlays);
        showDetail = EditorGUILayout.Toggle("Detalle cercano", showDetail);
        showVegetation = EditorGUILayout.Toggle("Vegetación (bloque vegetation)", showVegetation);
        showProps = EditorGUILayout.Toggle("Props y asentamientos", showProps);
        showCreatures = EditorGUILayout.Toggle("Criaturas (rebaños)", showCreatures);
        showPoiMarkers = EditorGUILayout.Toggle("Marcar POIs y radios", showPoiMarkers);
        showCalculatedRoute = EditorGUILayout.Toggle("Mostrar ruta calculada", showCalculatedRoute);
        poseCreatures = EditorGUILayout.Toggle("Posar criaturas (animación)", poseCreatures);

        EditorGUI.BeginChangeCheck();
        liveUpdate = EditorGUILayout.Toggle("Actualización en vivo", liveUpdate);
        if (EditorGUI.EndChangeCheck())
        {
            if (liveUpdate)
                ScheduleLiveRefresh();
            else
                CancelLiveRefresh();
        }

        EditorGUILayout.Space(6f);
        EditorGUI.BeginDisabledGroup(!hasPlanet);
        if (GUILayout.Button("Generar vista previa", GUILayout.Height(30f)))
            GeneratePreview(null);
        EditorGUI.EndDisabledGroup();

        if (GUILayout.Button("Limpiar vista previa"))
            CleanupPreview();

        EditorGUILayout.Space(6f);
        EditorGUILayout.HelpBox(statusMessage, statusType);

        EditorGUILayout.EndScrollView();

        TrackLivePreviewChanges();
    }

    private void DrawGeneralConfig()
    {
        generalFoldout = EditorGUILayout.Foldout(generalFoldout, "General", true);
        if (!generalFoldout)
            return;

        draftSeed = EditorGUILayout.IntField("Seed", draftSeed);
        DrawPlanetTypeField();
        DrawBaseTexturesField();
        DrawDetailTextureField();
        DrawSkyboxField();
        EditorGUILayout.HelpBox(
            "Texturas base admite palabras clave separadas por comas. Textura detalle usa <nombre>_d/_n/_h/_ao.",
            MessageType.None);
    }

    private void DrawPlanetTypeField()
    {
        string current = (draftPlanetType ?? "").Trim();
        PlanetTypeId parsed;
        bool isKnown = TryParsePlanetType(current, out parsed);

        if (!isKnown && !string.IsNullOrEmpty(current))
        {
            EditorGUILayout.HelpBox(
                "Planet type '" + current + "' no está en el enum. Elige uno para normalizarlo o edítalo como texto.",
                MessageType.Warning);
        }

        PlanetTypeId shown = isKnown ? parsed : PlanetTypeId.desert;
        EditorGUI.BeginChangeCheck();
        PlanetTypeId picked = (PlanetTypeId)EditorGUILayout.EnumPopup("Planet type", shown);
        if (EditorGUI.EndChangeCheck())
            draftPlanetType = picked.ToString();

        draftPlanetType = EditorGUILayout.TextField("Planet type (JSON)", draftPlanetType ?? "");
    }

    private static bool TryParsePlanetType(string value, out PlanetTypeId result)
    {
        result = PlanetTypeId.desert;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        try
        {
            result = (PlanetTypeId)Enum.Parse(typeof(PlanetTypeId), value.Trim(), true);
            return Enum.IsDefined(typeof(PlanetTypeId), result);
        }
        catch
        {
            return false;
        }
    }

    private void DrawBaseTexturesField()
    {
        List<string> keywords = (draftTerrainTexture ?? "")
            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Trim())
            .Where(part => part.Length > 0)
            .ToList();

        for (int i = 0; i < keywords.Count; i++)
        {
            EditorGUILayout.BeginHorizontal();
            Texture2D current = ResolveBaseKeywordTexture(keywords[i]);
            Texture2D picked = (Texture2D)EditorGUILayout.ObjectField(
                "Base " + (i + 1), current, typeof(Texture2D), false);
            if (picked != current)
            {
                if (picked == null)
                {
                    keywords.RemoveAt(i);
                    i--;
                    EditorGUILayout.EndHorizontal();
                    continue;
                }

                keywords[i] = OverlayBaseNameFromTexture(picked);
            }

            string edited = EditorGUILayout.TextField(keywords[i] ?? "");
            if (edited != keywords[i])
                keywords[i] = edited.Trim();

            if (GUILayout.Button("X", GUILayout.Width(28f)))
            {
                keywords.RemoveAt(i);
                i--;
            }
            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.BeginHorizontal();
        Texture2D toAdd = (Texture2D)EditorGUILayout.ObjectField(
            "Añadir base (círculo)", null, typeof(Texture2D), false);
        if (toAdd != null)
            keywords.Add(OverlayBaseNameFromTexture(toAdd));
        if (GUILayout.Button("Añadir texto", GUILayout.Width(110f)))
            keywords.Add("sandy");
        EditorGUILayout.EndHorizontal();

        draftTerrainTexture = EditorGUILayout.TextField("Texturas base (JSON)", string.Join(", ", keywords.ToArray()));
    }

    private void DrawDetailTextureField()
    {
        Texture2D current = ResolveOverlayTexture(draftDetailTexture);
        Texture2D picked = (Texture2D)EditorGUILayout.ObjectField(
            "Textura detalle", current, typeof(Texture2D), false);
        if (picked != current)
            draftDetailTexture = picked == null ? "" : OverlayBaseNameFromTexture(picked);

        draftDetailTexture = EditorGUILayout.TextField("Textura detalle (JSON)", draftDetailTexture ?? "");
        draftDetailTiling = EditorGUILayout.FloatField("Detalle tiling (0 = 0.05)", draftDetailTiling);
        draftDetailStrength = EditorGUILayout.FloatField("Detalle fuerza (0 = 0.6)", draftDetailStrength);
        draftDetailNormalStrength = EditorGUILayout.FloatField("Detalle normal (0 = 0.8)", draftDetailNormalStrength);
        draftDetailHeightScale = EditorGUILayout.FloatField("Detalle altura (0 = 0.015)", draftDetailHeightScale);
        draftDetailAOStrength = EditorGUILayout.FloatField("Detalle AO (0 = 0.8)", draftDetailAOStrength);
        draftDetailFadeDistance = EditorGUILayout.FloatField("Detalle fade m (0 = 350)", draftDetailFadeDistance);
    }

    private void DrawSkyboxField()
    {
        Material current = ResolveSkyboxMaterial(draftSkybox);
        Material picked = (Material)EditorGUILayout.ObjectField(
            "Skybox material", current, typeof(Material), false);
        if (picked != current)
            draftSkybox = picked == null ? "" : picked.name;

        if (skyboxOptions != null && skyboxOptions.Length > 0)
        {
            List<string> names = new List<string> { "(por planetType)" };
            names.AddRange(skyboxOptions
                .Where(m => m != null && !string.IsNullOrEmpty(m.name))
                .Select(m => m.name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase));

            int index = string.IsNullOrEmpty(draftSkybox)
                ? 0
                : Mathf.Max(0, names.FindIndex(n => string.Equals(n, draftSkybox, StringComparison.OrdinalIgnoreCase)));
            int newIndex = EditorGUILayout.Popup("Elegir skybox", index, names.ToArray());
            if (newIndex != index)
                draftSkybox = newIndex <= 0 ? "" : names[newIndex];
        }

        draftSkybox = EditorGUILayout.TextField("Skybox (JSON)", draftSkybox ?? "");

        if (string.IsNullOrEmpty(draftSkybox))
        {
            EditorGUILayout.HelpBox(
                "Vacío = cadena por planetType (Tatooine/desierto → loworbit_desert_png01...).",
                MessageType.None);
        }
        else if (ResolveSkyboxMaterial(draftSkybox) == null)
        {
            EditorGUILayout.HelpBox(
                "No se encontró '" + draftSkybox + "' en Resources/Skyboxes. Se guardará igual, pero en runtime caerá al siguiente de la cadena.",
                MessageType.Warning);
        }
    }

    private Material ResolveSkyboxMaterial(string skyboxName)
    {
        if (string.IsNullOrWhiteSpace(skyboxName))
            return null;

        string clean = skyboxName.Trim();

        if (skyboxOptions != null)
        {
            foreach (Material candidate in skyboxOptions)
            {
                if (candidate != null && string.Equals(candidate.name, clean, StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }
        }

        Material fromResources = Resources.Load<Material>("Skyboxes/" + clean);
        if (fromResources != null)
            return fromResources;

        return Resources.Load<Material>("skyboxes/" + clean);
    }

    private Texture2D ResolveBaseKeywordTexture(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return null;

        string needle = keyword.Trim().ToLowerInvariant();

        Texture2D direct = ResolveOverlayTexture(keyword);
        if (direct != null)
            return direct;

        if (terrainTextureCache == null || terrainTextureCache.Length == 0)
            return null;

        foreach (Texture2D candidate in terrainTextureCache)
        {
            if (candidate == null || string.IsNullOrEmpty(candidate.name))
                continue;

            if (candidate.name.ToLowerInvariant().Contains(needle))
            {
                string lower = candidate.name.ToLowerInvariant();
                if (lower.EndsWith("_d") || lower.EndsWith("_n") || lower.EndsWith("_h") || lower.EndsWith("_ao"))
                    return candidate;
            }
        }

        foreach (Texture2D candidate in terrainTextureCache)
        {
            if (candidate == null || string.IsNullOrEmpty(candidate.name))
                continue;

            if (candidate.name.ToLowerInvariant().Contains(needle))
                return candidate;
        }

        return null;
    }

    private void DrawIdentityConfig()
    {
        identityFoldout = EditorGUILayout.Foldout(identityFoldout, "Identidad y sistema (StarSystems.json)", true);
        if (!identityFoldout)
            return;

        EditorGUI.indentLevel++;
        draftX = EditorGUILayout.FloatField("X", draftX);
        draftY = EditorGUILayout.FloatField("Y", draftY);
        draftZ = EditorGUILayout.FloatField("Z", draftZ);
        draftSectorRadius = EditorGUILayout.FloatField("Sector Radius", draftSectorRadius);
        draftRegion = EditorGUILayout.TextField("Region", draftRegion ?? "");
        draftSector = EditorGUILayout.TextField("Sector", draftSector ?? "");
        draftGrid = EditorGUILayout.TextField("Grid", draftGrid ?? "");
        draftSystem = EditorGUILayout.TextField("System", draftSystem ?? "");
        draftSystemNumber = EditorGUILayout.IntField("System Number", draftSystemNumber);
        draftSystemSunType = EditorGUILayout.TextField("System Sun Type", draftSystemSunType ?? "");
        draftPlanetPrefab = EditorGUILayout.TextField("Planet Prefab", draftPlanetPrefab ?? "");
        draftFaction = EditorGUILayout.TextField("Faction", draftFaction ?? "");
        draftPlanetDistance = EditorGUILayout.FloatField("Planet Distance", draftPlanetDistance);
        EditorGUILayout.HelpBox(
            "El nombre del planeta es la clave y no se renombra desde aquí.",
            MessageType.None);
        EditorGUI.indentLevel--;
    }

    private void DrawLandingDustConfig()
    {
        landingDustFoldout = EditorGUILayout.Foldout(landingDustFoldout, "Polvo de aterrizaje (landingDust)", true);
        if (!landingDustFoldout)
            return;

        bool hasDust = EditorGUILayout.Toggle("Editar bloque de landingDust", draftHasLandingDust);
        if (hasDust != draftHasLandingDust)
        {
            draftHasLandingDust = hasDust;
            if (draftHasLandingDust && draftLandingDust == null)
                draftLandingDust = new LandingDustSettings();
            if (!draftHasLandingDust && draftLandingDustFromJson && draftLandingDust != null)
                draftLandingDust.enabled = false;
        }

        if (!draftHasLandingDust || draftLandingDust == null)
        {
            EditorGUILayout.HelpBox(
                draftLandingDustFromJson
                    ? "El bloque existente se guardará con enabled = false."
                    : "Este planeta no tiene bloque de landingDust.",
                MessageType.None);
            return;
        }

        EditorGUI.indentLevel++;
        draftLandingDust.enabled = EditorGUILayout.Toggle("Enabled", draftLandingDust.enabled);
        draftLandingDust.color = EditorGUILayout.TextField("Color (hex)", draftLandingDust.color ?? "");
        draftLandingDust.amount = EditorGUILayout.FloatField("Amount", draftLandingDust.amount);
        draftLandingDust.size = EditorGUILayout.FloatField("Size", draftLandingDust.size);
        draftLandingDust.speed = EditorGUILayout.FloatField("Speed", draftLandingDust.speed);
        draftLandingDust.lifetime = EditorGUILayout.FloatField("Lifetime", draftLandingDust.lifetime);
        draftLandingDust.updraft = EditorGUILayout.FloatField("Updraft", draftLandingDust.updraft);
        draftLandingDust.altitude = EditorGUILayout.FloatField("Altitude", draftLandingDust.altitude);
        draftLandingDust.audioClip = EditorGUILayout.TextField("Audio Clip", draftLandingDust.audioClip ?? "");
        draftLandingDust.audioVolume = EditorGUILayout.FloatField("Audio Volume", draftLandingDust.audioVolume);
        EditorGUI.indentLevel--;
    }

    private void DrawCloudConfig()
    {
        cloudFoldout = EditorGUILayout.Foldout(cloudFoldout, "Techo de nubes (override por planeta)", true);
        if (!cloudFoldout)
            return;

        EditorGUI.indentLevel++;
        draftCloudCoverage = EditorGUILayout.FloatField("Coverage", draftCloudCoverage);
        draftCloudOpacity = EditorGUILayout.FloatField("Opacity", draftCloudOpacity);
        draftCloudTint = EditorGUILayout.TextField("Tint (hex)", draftCloudTint ?? "");
        draftCloudAltitude = EditorGUILayout.FloatField("Altitude", draftCloudAltitude);
        draftCloudThickness = EditorGUILayout.FloatField("Thickness", draftCloudThickness);
        draftCloudPuffs = EditorGUILayout.IntField("Puffs", draftCloudPuffs);
        draftCloudWhiteout = EditorGUILayout.FloatField("Whiteout", draftCloudWhiteout);
        EditorGUILayout.HelpBox(
            "Cero/vacío = hereda el clima de PlanetTypes.json para su planetType.",
            MessageType.None);
        EditorGUI.indentLevel--;
    }

    private void DrawReliefConfig()
    {
        reliefFoldout = EditorGUILayout.Foldout(reliefFoldout, "Relieve por planeta (relief)", true);
        if (!reliefFoldout)
            return;

        EditorGUILayout.LabelField("Presets (solo parámetros: relieve + agua + nubes)", EditorStyles.miniBoldLabel);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Llanura")) ApplyBiomePreset(BiomePreset.Plains);
        if (GUILayout.Button("Dunas")) ApplyBiomePreset(BiomePreset.Dunes);
        if (GUILayout.Button("Colinas")) ApplyBiomePreset(BiomePreset.Hills);
        if (GUILayout.Button("Montañas")) ApplyBiomePreset(BiomePreset.Mountains);
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Mesas")) ApplyBiomePreset(BiomePreset.Mesas);
        if (GUILayout.Button("Archipiélago")) ApplyBiomePreset(BiomePreset.Islands);
        if (GUILayout.Button("Océano")) ApplyBiomePreset(BiomePreset.Ocean);
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.HelpBox(
            "Los presets rellenan relieve, agua y nubes. La vegetación, los POIs y la " +
            "arena de tormenta se dejan como estén (las plantillas no copian contenido).",
            MessageType.None);

        bool hasRelief = EditorGUILayout.Toggle("Editar bloque de relief", draftHasRelief);
        if (hasRelief != draftHasRelief)
        {
            draftHasRelief = hasRelief;
            if (!draftHasRelief)
            {
                draftReliefPlainsAmp = 25f;
                draftReliefDesertAmp = 90f;
                draftReliefHillsAmp = 120f;
                draftReliefMountAmp = 220f;
                draftReliefPlainsShare = 0.25f;
                draftReliefDesertShare = 0.25f;
                draftReliefHillsShare = 0.25f;
                draftReliefBaseHeight = 0f;
            }
        }

        if (!draftHasRelief)
        {
            EditorGUILayout.HelpBox(
                "Sin bloque: relieve histórico de Tatooine (25/90/120/220, reparto 0.25, base 0).",
                MessageType.None);
            return;
        }

        EditorGUI.indentLevel++;
        draftReliefPlainsAmp = EditorGUILayout.FloatField("Plains Amp", draftReliefPlainsAmp);
        draftReliefDesertAmp = EditorGUILayout.FloatField("Desert Amp", draftReliefDesertAmp);
        draftReliefHillsAmp = EditorGUILayout.FloatField("Hills Amp", draftReliefHillsAmp);
        draftReliefMountAmp = EditorGUILayout.FloatField("Mount Amp", draftReliefMountAmp);
        draftReliefPlainsShare = EditorGUILayout.FloatField("Plains Share", draftReliefPlainsShare);
        draftReliefDesertShare = EditorGUILayout.FloatField("Desert Share", draftReliefDesertShare);
        draftReliefHillsShare = EditorGUILayout.FloatField("Hills Share", draftReliefHillsShare);
        draftReliefBaseHeight = EditorGUILayout.FloatField("Base Height", draftReliefBaseHeight);
        EditorGUILayout.HelpBox(
            "Amplitudes en metros; shares suman ~1 (montañas = resto). Base negativa " +
            "hunde el terreno: con agua activada crea mares e islas.",
            MessageType.None);
        EditorGUI.indentLevel--;
    }

    private enum BiomePreset { Plains, Dunes, Hills, Mountains, Mesas, Islands, Ocean }

    private void ApplyBiomePreset(BiomePreset preset)
    {
        draftHasRelief = true;
        draftReliefFromJson = true;
        switch (preset)
        {
            case BiomePreset.Plains:
                draftReliefPlainsAmp = 15f; draftReliefDesertAmp = 40f;
                draftReliefHillsAmp = 80f; draftReliefMountAmp = 150f;
                draftReliefPlainsShare = 0.4f; draftReliefDesertShare = 0.3f;
                draftReliefHillsShare = 0.2f; draftReliefBaseHeight = 0f;
                draftHasWater = false;
                break;
            case BiomePreset.Dunes:
                draftReliefPlainsAmp = 25f; draftReliefDesertAmp = 90f;
                draftReliefHillsAmp = 120f; draftReliefMountAmp = 220f;
                draftReliefPlainsShare = 0.25f; draftReliefDesertShare = 0.25f;
                draftReliefHillsShare = 0.25f; draftReliefBaseHeight = 0f;
                draftHasWater = false;
                break;
            case BiomePreset.Hills:
                draftReliefPlainsAmp = 20f; draftReliefDesertAmp = 60f;
                draftReliefHillsAmp = 160f; draftReliefMountAmp = 260f;
                draftReliefPlainsShare = 0.2f; draftReliefDesertShare = 0.25f;
                draftReliefHillsShare = 0.35f; draftReliefBaseHeight = 0f;
                draftHasWater = false;
                break;
            case BiomePreset.Mountains:
                draftReliefPlainsAmp = 30f; draftReliefDesertAmp = 80f;
                draftReliefHillsAmp = 200f; draftReliefMountAmp = 420f;
                draftReliefPlainsShare = 0.15f; draftReliefDesertShare = 0.2f;
                draftReliefHillsShare = 0.3f; draftReliefBaseHeight = 0f;
                draftHasWater = false;
                break;
            case BiomePreset.Mesas:
                draftReliefPlainsAmp = 20f; draftReliefDesertAmp = 70f;
                draftReliefHillsAmp = 110f; draftReliefMountAmp = 180f;
                draftReliefPlainsShare = 0.2f; draftReliefDesertShare = 0.4f;
                draftReliefHillsShare = 0.2f; draftReliefBaseHeight = 0f;
                draftHasWater = false;
                break;
            case BiomePreset.Islands:
                draftReliefPlainsAmp = 20f; draftReliefDesertAmp = 60f;
                draftReliefHillsAmp = 150f; draftReliefMountAmp = 250f;
                draftReliefPlainsShare = 0.25f; draftReliefDesertShare = 0.25f;
                draftReliefHillsShare = 0.25f; draftReliefBaseHeight = -40f;
                draftHasWater = true;
                draftWaterLevel = 0f;
                draftWaterColor = "#2E6F8E";
                draftWaterOpacity = 0.78f;
                draftCloudCoverage = 0.45f;
                draftCloudOpacity = 0.5f;
                break;
            case BiomePreset.Ocean:
                draftReliefPlainsAmp = 10f; draftReliefDesertAmp = 30f;
                draftReliefHillsAmp = 80f; draftReliefMountAmp = 150f;
                draftReliefPlainsShare = 0.3f; draftReliefDesertShare = 0.3f;
                draftReliefHillsShare = 0.25f; draftReliefBaseHeight = -120f;
                draftHasWater = true;
                draftWaterLevel = 0f;
                draftWaterColor = "#1F5A7A";
                draftWaterOpacity = 0.82f;
                draftCloudCoverage = 0.6f;
                draftCloudOpacity = 0.55f;
                draftCloudTint = "#C9D4DC";
                break;
        }
        SetStatus("Preset aplicado: revisa y pulsa Aplicar a JSON.", MessageType.Info);
    }

    private void DrawWaterConfig()
    {
        waterFoldout = EditorGUILayout.Foldout(waterFoldout, "Océano (water)", true);
        if (!waterFoldout)
            return;

        draftHasWater = EditorGUILayout.Toggle("Planeta con agua", draftHasWater);
        if (!draftHasWater)
        {
            EditorGUILayout.HelpBox("Planeta seco: sin lámina de agua.", MessageType.None);
            return;
        }

        EditorGUI.indentLevel++;
        draftWaterLevel = EditorGUILayout.FloatField("Sea Level", draftWaterLevel);
        draftWaterColor = EditorGUILayout.TextField("Color (hex)", draftWaterColor ?? "");
        draftWaterOpacity = EditorGUILayout.Slider("Opacity", draftWaterOpacity, 0f, 1f);
        EditorGUILayout.HelpBox(
            "Nivel del mar en metros de terreno. Todo lo que quede por debajo " +
            "no tendrá vegetación, props ni POIs, y no se podrá aterrizar en ello.",
            MessageType.None);
        EditorGUI.indentLevel--;
    }

    private void DrawSunsConfig()
    {
        sunsFoldout = EditorGUILayout.Foldout(sunsFoldout, "Soles (suns, Tatooine = 2)", true);
        if (!sunsFoldout)
            return;

        if (draftSuns == null)
            draftSuns = new List<StarSystemSun>();

        for (int i = 0; i < draftSuns.Count; i++)
        {
            if (draftSuns[i] == null)
                draftSuns[i] = new StarSystemSun();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Sol " + (i + 1), GUILayout.Width(50f));
            draftSuns[i].sunType = EditorGUILayout.TextField(draftSuns[i].sunType ?? "normal", GUILayout.Width(90f));
            draftSuns[i].angle = EditorGUILayout.FloatField("Ángulo", draftSuns[i].angle, GUILayout.Width(130f));
            if (GUILayout.Button("X", GUILayout.Width(22f)))
            {
                draftSuns.RemoveAt(i);
                break;
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(54f);
            draftSuns[i].distance = EditorGUILayout.FloatField("Distancia", draftSuns[i].distance, GUILayout.Width(150f));
            draftSuns[i].scale = EditorGUILayout.FloatField("Escala", draftSuns[i].scale, GUILayout.Width(150f));
            EditorGUILayout.EndHorizontal();
        }

        if (GUILayout.Button("+ Añadir sol"))
            draftSuns.Add(new StarSystemSun { sunType = "normal", angle = 0f, distance = 22000f, scale = 800f });
    }

    private void DrawMapLink()
    {
        EditorGUILayout.Space(4f);
        mapFoldout = EditorGUILayout.Foldout(mapFoldout, "Mapa de la galaxia", true);
        if (!mapFoldout)
            return;

        bool inMap = IsPlanetOnMap(selectedPlanet);
        EditorGUILayout.LabelField("Estado en el mapa", inMap ? "Activado (se puede viajar)" : "No activado");
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Abrir Galaxy Map Adder"))
            GalaxyMapPlanetAdder.ShowWithPlanet(selectedPlanet);
        if (GUILayout.Button("Probar descenso (play)"))
            GalaxyPlanetTestMenu.TestPlanetInEditor(selectedPlanet, false);
        EditorGUILayout.EndHorizontal();
    }

    private static bool IsPlanetOnMap(string planetName)
    {
        if (string.IsNullOrEmpty(planetName))
            return false;
        return Array.IndexOf(GalaxyModeFunctions.StartPlanets, planetName) >= 0;
    }

    private void DrawWeatherTimeConfig()
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Clima y día/noche (StarSystems.json)", EditorStyles.boldLabel);
        PlanetWeatherController.WeatherType wKind =
            (PlanetWeatherController.WeatherType)EditorGUILayout.EnumPopup(
                new GUIContent("Weather Type (fallback)",
                    "Clima base del planeta si Weather Options está vacío. Se guarda como texto en minúsculas en StarSystems.json."),
                ParseWeatherKind(draftWeatherType));
        draftWeatherType = WeatherKindToJson(wKind);
        draftWeatherIntensity = EditorGUILayout.Slider("Weather Intensity", draftWeatherIntensity, 0f, 1f);
        draftWeatherSeed = EditorGUILayout.IntField("Weather Seed (0=usa seed)", draftWeatherSeed);
        EditorGUILayout.BeginHorizontal();
        draftWeatherAuto = EditorGUILayout.Toggle(
            new GUIContent("Weather Auto",
                "Cambio automático de clima en el planeta.\n\nActivado: cada Weather Change Seconds se sortea un clima de Weather Options según su peso (requiere 2+ opciones y segundos > 0). Cada cambio regenera dirección y ráfagas del viento.\n\nApagado (o segundos = 0): el clima queda fijo en el sorteado al entrar."),
            draftWeatherAuto);
        EditorGUILayout.LabelField(
            new GUIContent("ⓘ",
                "Cambio automático de clima en el planeta.\n\nActivado: cada Weather Change Seconds se sortea un clima de Weather Options según su peso (requiere 2+ opciones y segundos > 0). Cada cambio regenera dirección y ráfagas del viento.\n\nApagado (o segundos = 0): el clima queda fijo en el sorteado al entrar."),
            GUILayout.Width(18f));
        EditorGUILayout.EndHorizontal();
        draftWeatherDeterministic = EditorGUILayout.Toggle("Weather Deterministic (misma seed = mismo clima)", draftWeatherDeterministic);
        draftWeatherChangeSeconds = EditorGUILayout.FloatField("Weather Change Seconds (0=sin rotación)", draftWeatherChangeSeconds);

        EditorGUILayout.Space(2f);
        EditorGUILayout.LabelField("Weather Options (varios climas, peso + intensidad)", EditorStyles.boldLabel);
        if (draftWeatherOptions == null) draftWeatherOptions = new WeatherOption[0];
        for (int i = 0; i < draftWeatherOptions.Length; i++)
        {
            if (draftWeatherOptions[i] == null) draftWeatherOptions[i] = new WeatherOption();
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("[" + i + "]", GUILayout.Width(28f));
            PlanetWeatherController.WeatherType optKind = ParseWeatherKind(draftWeatherOptions[i].type);
            optKind = (PlanetWeatherController.WeatherType)EditorGUILayout.EnumPopup(optKind, GUILayout.Width(120f));
            draftWeatherOptions[i].type = WeatherKindToJson(optKind);
            draftWeatherOptions[i].weight = EditorGUILayout.FloatField(draftWeatherOptions[i].weight, GUILayout.Width(70f));
            draftWeatherOptions[i].intensity = EditorGUILayout.Slider(draftWeatherOptions[i].intensity, 0f, 1f);
            if (GUILayout.Button("X", GUILayout.Width(22f)))
            {
                var list = new System.Collections.Generic.List<WeatherOption>(draftWeatherOptions);
                list.RemoveAt(i);
                draftWeatherOptions = list.ToArray();
                break;
            }
            EditorGUILayout.EndHorizontal();
        }
        if (GUILayout.Button("+ Añadir Weather Option"))
        {
            var list = new System.Collections.Generic.List<WeatherOption>(draftWeatherOptions);
            list.Add(new WeatherOption { type = "clear", weight = 1f, intensity = 0.5f });
            draftWeatherOptions = list.ToArray();
        }

        EditorGUILayout.Space(2f);
        string[] timeModes = new string[] { "fixed", "cycle" };
        int tIdx = Mathf.Max(0, System.Array.IndexOf(timeModes, draftTimeOfDayMode ?? "fixed"));
        int tNew = EditorGUILayout.Popup("Time Of Day Mode", tIdx, timeModes);
        draftTimeOfDayMode = timeModes[Mathf.Clamp(tNew, 0, timeModes.Length - 1)];
        draftTimeOfDay = EditorGUILayout.Slider("Time Of Day (0..1)", draftTimeOfDay, 0f, 1f);
        draftDayLengthSeconds = EditorGUILayout.FloatField("Day Length Seconds (cycle)", draftDayLengthSeconds);
        draftTimeSeed = EditorGUILayout.IntField("Time Seed (0=usa seed)", draftTimeSeed);
    }

    private void DrawCliffConfig()
    {
        cliffsFoldout = EditorGUILayout.Foldout(cliffsFoldout, "Acantilados / mesas / cañones", true);
        if (!cliffsFoldout)
            return;

        bool hasCliffs = EditorGUILayout.Toggle("Editar bloque de cliffs", draftHasCliffs);
        if (hasCliffs != draftHasCliffs)
        {
            draftHasCliffs = hasCliffs;
            if (draftHasCliffs && draftCliffs == null)
                draftCliffs = new CliffSettings();

            if (!draftHasCliffs && draftCliffsFromJson && draftCliffs != null)
                draftCliffs.enabled = false;
        }

        if (!draftHasCliffs || draftCliffs == null)
        {
            EditorGUILayout.HelpBox(
                draftCliffsFromJson
                    ? "El bloque existente se guardará con enabled = false."
                    : "Este planeta no tiene bloque de cliffs. Actívalo para añadirlo.",
                MessageType.None);
            return;
        }

        EditorGUI.indentLevel++;
        draftCliffs.enabled = EditorGUILayout.Toggle("Enabled", draftCliffs.enabled);
        draftCliffs.mesaHeight = EditorGUILayout.FloatField("Mesa height", draftCliffs.mesaHeight);
        draftCliffs.mesaRoughness = EditorGUILayout.FloatField("Mesa roughness", draftCliffs.mesaRoughness);
        draftCliffs.edgeWidth = EditorGUILayout.FloatField("Edge width", draftCliffs.edgeWidth);
        draftCliffs.canyonDepth = EditorGUILayout.FloatField("Canyon depth", draftCliffs.canyonDepth);
        draftCliffs.canyonWidth = EditorGUILayout.FloatField("Canyon width", draftCliffs.canyonWidth);
        draftCliffs.strength = EditorGUILayout.FloatField("Strength", draftCliffs.strength);
        draftCliffs.coverage = EditorGUILayout.FloatField("Coverage", draftCliffs.coverage);
        draftCliffs.regionFrequency = EditorGUILayout.FloatField("Region frequency", draftCliffs.regionFrequency);
        draftCliffs.regionFeather = EditorGUILayout.FloatField("Region feather", draftCliffs.regionFeather);
        draftCliffs.maskThreshold = EditorGUILayout.FloatField("Mask threshold", draftCliffs.maskThreshold);
        draftCliffs.maskFrequency = EditorGUILayout.FloatField("Mask frequency", draftCliffs.maskFrequency);
        draftCliffs.slopeStart = EditorGUILayout.FloatField("Slope start", draftCliffs.slopeStart);
        draftCliffs.slopeSoftness = EditorGUILayout.FloatField("Slope softness", draftCliffs.slopeSoftness);
        draftCliffs.textureType = EditorGUILayout.TextField("Texture type", draftCliffs.textureType ?? "");
        draftCliffs.verticesPerSide = EditorGUILayout.IntField("Vertices per side", draftCliffs.verticesPerSide);
        draftCliffs.outerVerticesPerSide = EditorGUILayout.IntField("Outer vertices per side", draftCliffs.outerVerticesPerSide);
        draftCliffs.highDetailRadiusKm = EditorGUILayout.FloatField("High detail radius km", draftCliffs.highDetailRadiusKm);
        EditorGUI.indentLevel--;
    }

    private void DrawOverlayConfig()
    {
        overlaysFoldout = EditorGUILayout.Foldout(overlaysFoldout, "Overlays (máx. 3)", true);
        if (!overlaysFoldout)
            return;

        if (draftOverlays == null)
            draftOverlays = new TerrainOverlay[0];

        for (int i = 0; i < draftOverlays.Length; i++)
        {
            TerrainOverlay overlay = draftOverlays[i];
            if (overlay == null)
                continue;

            if (i >= overlayFoldouts.Length)
                Array.Resize(ref overlayFoldouts, i + 1);

            string label = string.IsNullOrWhiteSpace(overlay.texture)
                ? "Overlay " + (i + 1) + " (sin textura)"
                : "Overlay " + (i + 1) + ": " + overlay.texture + " [" + overlay.mode + "]";

            EditorGUILayout.BeginHorizontal();
            overlayFoldouts[i] = EditorGUILayout.Foldout(overlayFoldouts[i], label, true);
            if (GUILayout.Button("Quitar", GUILayout.Width(60f)))
            {
                RemoveOverlayAt(i);
                EditorGUILayout.EndHorizontal();
                break;
            }
            EditorGUILayout.EndHorizontal();

            if (!overlayFoldouts[i])
                continue;

            EditorGUI.indentLevel++;
            overlay.enabled = EditorGUILayout.Toggle("Enabled", overlay.enabled);
            overlay.label = EditorGUILayout.TextField("Label", overlay.label ?? "");
            Texture2D currentTexture = ResolveOverlayTexture(overlay.texture);
            Texture2D pickedTexture = (Texture2D)EditorGUILayout.ObjectField(
                "Textura", currentTexture, typeof(Texture2D), false);
            if (pickedTexture != currentTexture)
            {
                if (pickedTexture == null)
                    overlay.texture = "";
                else
                    overlay.texture = OverlayBaseNameFromTexture(pickedTexture);
            }
            overlay.texture = EditorGUILayout.TextField("Texture (base _d/_n/_ao)", overlay.texture ?? "");

            int modeIndex = ModeToIndex(overlay.mode);
            int newModeIndex = EditorGUILayout.Popup("Mode", modeIndex, OverlayModes);
            if (newModeIndex != modeIndex)
                overlay.mode = OverlayModes[newModeIndex];

            overlay.tiling = EditorGUILayout.FloatField("Tiling", overlay.tiling);
            overlay.strength = EditorGUILayout.FloatField("Strength", overlay.strength);
            overlay.width = EditorGUILayout.FloatField("Ancho (m)", overlay.width);
            overlay.feather = EditorGUILayout.FloatField("Borde suave (m)", overlay.feather);

            string currentPreset = string.IsNullOrEmpty(overlay.curvePreset)
                ? "balanced"
                : overlay.curvePreset;
            int presetIndex = Mathf.Max(0, Array.FindIndex(
                OverlayCurvePresets,
                candidate => string.Equals(candidate, currentPreset,
                    StringComparison.OrdinalIgnoreCase)));
            int newPresetIndex = EditorGUILayout.Popup(
                "Curvatura", presetIndex, OverlayCurvePresetLabels);

            if (newPresetIndex != presetIndex)
                overlay.curvePreset = OverlayCurvePresets[newPresetIndex];

            EditorGUILayout.HelpBox(
                "Las paredes nunca se cruzan. Mesetas y fondos de cañón sí, "
                + "pero solo se baja entre ellos por rampas.",
                MessageType.None);

            if (i >= overlayAdvancedFoldouts.Length)
                Array.Resize(ref overlayAdvancedFoldouts, i + 1);

            overlayAdvancedFoldouts[i] = EditorGUILayout.Foldout(
                overlayAdvancedFoldouts[i], "Avanzado", true);

            if (overlayAdvancedFoldouts[i])
            {
                EditorGUI.indentLevel++;
                EditorGUI.BeginChangeCheck();
                overlay.curviness = EditorGUILayout.FloatField(
                    "Curvatura manual (0..1, -1 = preset)", overlay.curviness);

                if (EditorGUI.EndChangeCheck())
                    overlay.curvinessSet = overlay.curviness >= 0f;

                overlay.maxDetour = EditorGUILayout.FloatField(
                    "Desvío máximo (m, -1 = preset)", overlay.maxDetour);
                overlay.wallClearance = EditorGUILayout.FloatField(
                    "Margen a paredes (m)", overlay.wallClearance);
                overlay.wanderAmplitude = EditorGUILayout.FloatField(
                    "Ruido fino del borde (m)", overlay.wanderAmplitude);
                overlay.wanderFrequency = EditorGUILayout.FloatField(
                    "Frecuencia del ruido", overlay.wanderFrequency);
                overlay.fadeDistance = EditorGUILayout.FloatField(
                    "Fade distance", overlay.fadeDistance);
                overlay.normalStrength = EditorGUILayout.FloatField(
                    "Normal strength", overlay.normalStrength);
                overlay.aoStrength = EditorGUILayout.FloatField(
                    "AO strength", overlay.aoStrength);
                overlay.angle = EditorGUILayout.FloatField("Angle", overlay.angle);
                overlay.offset = EditorGUILayout.FloatField("Offset", overlay.offset);
                overlay.noiseScale = EditorGUILayout.FloatField(
                    "Noise scale", overlay.noiseScale);
                overlay.threshold = EditorGUILayout.FloatField(
                    "Threshold", overlay.threshold);
                overlay.patchFeather = EditorGUILayout.FloatField(
                    "Patch feather", overlay.patchFeather);
                overlay.seedOffset = EditorGUILayout.FloatField(
                    "Seed offset", overlay.seedOffset);
                overlay.connectPois = EditorGUILayout.Toggle(
                    "Connect POIs", overlay.connectPois);
                EditorGUI.indentLevel--;
            }

            EditorGUI.indentLevel--;
        }

        EditorGUI.BeginDisabledGroup(draftOverlays.Length >= 3);
        if (GUILayout.Button("Añadir overlay"))
        {
            Array.Resize(ref draftOverlays, draftOverlays.Length + 1);
            draftOverlays[draftOverlays.Length - 1] = new TerrainOverlay
            {
                label = "Nuevo overlay",
                texture = "",
                mode = "patch"
            };
        }
        EditorGUI.EndDisabledGroup();
    }

    private void DrawVegetationConfig()
    {
        vegetationFoldout = EditorGUILayout.Foldout(
            vegetationFoldout, "Vegetación: árboles, arbustos y rocas (StarSystems.json)", true,
            EditorStyles.foldoutHeader);
        if (!vegetationFoldout)
            return;

        if (draftVegetation == null)
            draftVegetation = new VegetationSettings[0];

        EnsureFoldouts(ref vegetationFoldouts, draftVegetation.Length + 1);

        for (int i = 0; i < draftVegetation.Length; i++)
        {
            VegetationSettings entry = draftVegetation[i];
            if (entry == null)
                continue;

            string label = string.IsNullOrWhiteSpace(entry.label)
                ? "Vegetación " + (i + 1) + (string.IsNullOrEmpty(entry.prefab) ? " (sin prefab)" : ": " + entry.prefab)
                : "Vegetación " + (i + 1) + ": " + entry.label;

            EditorGUILayout.BeginHorizontal();
            vegetationFoldouts[i] = EditorGUILayout.Foldout(vegetationFoldouts[i], label, true);
            if (GUILayout.Button("Quitar", GUILayout.Width(60f)))
            {
                draftVegetation = RemoveAt(draftVegetation, i);
                ShiftFoldouts(vegetationFoldouts, i);
                EditorGUILayout.EndHorizontal();
                break;
            }
            EditorGUILayout.EndHorizontal();

            if (!vegetationFoldouts[i])
                continue;

            EditorGUI.indentLevel++;
            entry.enabled = EditorGUILayout.Toggle("Enabled", entry.enabled);
            entry.label = EditorGUILayout.TextField("Label", entry.label ?? "");

            EditorGUILayout.HelpBox(
                "El prefab se carga desde Resources/<carpeta><prefab>. Usa 'objects/trees/' para árboles y arbustos, "
                + "u 'objects/props/' para rocas y otros modelos instanciados.",
                MessageType.None);

            entry.folder = EditorGUILayout.TextField(
                "Carpeta", string.IsNullOrEmpty(entry.folder) ? "objects/trees/" : entry.folder);
            entry.folder = (entry.folder ?? "").Trim().Replace('\\', '/');
            if (!entry.folder.EndsWith("/", StringComparison.Ordinal))
                entry.folder += "/";

            entry.prefab = DrawPrefabPicker("Prefab", entry.prefab, vegetationPrefabOptions);
            entry.material = DrawPrefabPicker("Material (opcional)", entry.material, vegetationMaterialOptions);

            entry.countPerTile = Mathf.Max(0, EditorGUILayout.IntField("Instancias por tile", entry.countPerTile));
            entry.minScale = Mathf.Max(0.01f, EditorGUILayout.FloatField("Escala mínima", entry.minScale));
            entry.maxScale = Mathf.Max(entry.minScale, EditorGUILayout.FloatField("Escala máxima", entry.maxScale));
            entry.maxSlope = Mathf.Max(0f, EditorGUILayout.FloatField("Pendiente máx. (0 = todas)", entry.maxSlope));
            entry.maxDistance = Mathf.Max(0f, EditorGUILayout.FloatField("Distancia máx. (m)", entry.maxDistance));
            entry.lodPrefab = DrawPrefabPicker("LOD prefab (opcional)", entry.lodPrefab, vegetationPrefabOptions);
            entry.lodMaterial = DrawPrefabPicker("LOD material (opcional)", entry.lodMaterial, vegetationMaterialOptions);
            entry.lodDistance = Mathf.Max(0f, EditorGUILayout.FloatField("Distancia LOD (m, 0 = sin LOD)", entry.lodDistance));
            entry.lodIndex = Mathf.Max(0, EditorGUILayout.IntField("LOD index mismo FBX (0 = off, 2 = far)", entry.lodIndex));
            entry.yOffset = EditorGUILayout.FloatField("Offset vertical Y (m)", entry.yOffset);
            entry.placementAttempts = Mathf.Max(1, EditorGUILayout.IntField("Intentos de colocación", entry.placementAttempts));
            entry.seedOffset = EditorGUILayout.IntField("Seed offset", entry.seedOffset);

            EditorGUILayout.Space(2f);
            entry.windStrength = EditorGUILayout.FloatField("Fuerza del viento", entry.windStrength);
            entry.windSpeed = EditorGUILayout.FloatField("Velocidad del viento", entry.windSpeed);
            entry.windFrequency = EditorGUILayout.FloatField("Frecuencia del viento", entry.windFrequency);
            EditorGUILayout.Space(2f);
            entry.patchScale = Mathf.Max(0f, EditorGUILayout.FloatField("Manchas escala/m (0 = uniforme)", entry.patchScale));
            entry.patchThreshold = EditorGUILayout.Slider("Manchas umbral", entry.patchThreshold, 0f, 1f);
            entry.colorVariation = EditorGUILayout.Slider("Variación color", entry.colorVariation, 0f, 1f);
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Añadir vegetación"))
        {
            AddVegetationEntry(new VegetationSettings
            {
                label = "Nueva vegetación",
                folder = "objects/trees/",
                prefab = vegetationPrefabOptions != null && vegetationPrefabOptions.Length > 0
                    ? vegetationPrefabOptions[0]
                    : ""
            });
        }

        if (GUILayout.Button("Añadir roca"))
        {
            AddVegetationEntry(new VegetationSettings
            {
                label = "Rocas",
                folder = "objects/props/",
                prefab = "",
                countPerTile = 40,
                minScale = 1f,
                maxScale = 2f,
                maxSlope = 45f,
                maxDistance = 700f
            });
        }
        EditorGUILayout.EndHorizontal();
    }

    private void AddVegetationEntry(VegetationSettings entry)
    {
        if (draftVegetation == null)
            draftVegetation = new VegetationSettings[0];

        if (entry.seedOffset == 0)
            entry.seedOffset = 17 + draftVegetation.Length * 17;

        Array.Resize(ref draftVegetation, draftVegetation.Length + 1);
        draftVegetation[draftVegetation.Length - 1] = entry;
        EnsureFoldouts(ref vegetationFoldouts, draftVegetation.Length + 1);
        vegetationFoldouts[draftVegetation.Length - 1] = true;
    }

    private void DrawGrassConfig()
    {
        grassFoldout = EditorGUILayout.Foldout(
            grassFoldout, "Césped: alfombra de billboards (StarSystems.json grass)", true,
            EditorStyles.foldoutHeader);
        if (!grassFoldout)
            return;

        if (draftGrass == null)
            draftGrass = new GrassSettings[0];

        EnsureFoldouts(ref grassFoldouts, draftGrass.Length + 1);

        for (int i = 0; i < draftGrass.Length; i++)
        {
            GrassSettings entry = draftGrass[i];
            if (entry == null)
                continue;

            string label = string.IsNullOrWhiteSpace(entry.label)
                ? "Hierba " + (i + 1) + (string.IsNullOrEmpty(entry.prefab) ? " (sin prefab)" : ": " + entry.prefab)
                : "Hierba " + (i + 1) + ": " + entry.label;

            EditorGUILayout.BeginHorizontal();
            grassFoldouts[i] = EditorGUILayout.Foldout(grassFoldouts[i], label, true);
            if (GUILayout.Button("Quitar", GUILayout.Width(60f)))
            {
                draftGrass = RemoveAt(draftGrass, i);
                ShiftFoldouts(grassFoldouts, i);
                EditorGUILayout.EndHorizontal();
                break;
            }
            EditorGUILayout.EndHorizontal();

            if (!grassFoldouts[i])
                continue;

            EditorGUI.indentLevel++;
            entry.enabled = EditorGUILayout.Toggle("Enabled", entry.enabled);
            entry.label = EditorGUILayout.TextField("Label", entry.label ?? "");
            entry.folder = EditorGUILayout.TextField(
                "Carpeta", string.IsNullOrEmpty(entry.folder) ? "objects/trees/" : entry.folder);
            entry.folder = (entry.folder ?? "").Trim().Replace('\\', '/');
            if (!entry.folder.EndsWith("/", StringComparison.Ordinal))
                entry.folder += "/";
            entry.prefab = DrawPrefabPicker("Prefab (billboard)", entry.prefab, vegetationPrefabOptions);
            entry.material = DrawPrefabPicker("Material", entry.material, vegetationMaterialOptions);
            entry.countPerTile = Mathf.Max(0, EditorGUILayout.IntField("Instancias por tile", entry.countPerTile));
            entry.fieldCount = Mathf.Max(0, EditorGUILayout.IntField("Matas campo denso (0 = usar tile)", entry.fieldCount));
            entry.minScale = Mathf.Max(0.01f, EditorGUILayout.FloatField("Escala mínima", entry.minScale));
            entry.maxScale = Mathf.Max(entry.minScale, EditorGUILayout.FloatField("Escala máxima", entry.maxScale));
            entry.maxSlope = Mathf.Max(0f, EditorGUILayout.FloatField("Pendiente máx. (0 = todas)", entry.maxSlope));
            entry.maxDistance = Mathf.Max(0f, EditorGUILayout.FloatField("Distancia máx. (m)", entry.maxDistance));
            entry.fadeStart = Mathf.Max(0f, EditorGUILayout.FloatField("Fundido desde (m)", entry.fadeStart));
            entry.placementAttempts = Mathf.Max(1, EditorGUILayout.IntField("Intentos de colocación", entry.placementAttempts));
            entry.patchScale = Mathf.Max(0f, EditorGUILayout.FloatField("Manchas escala/m (0 = uniforme)", entry.patchScale));
            entry.patchThreshold = EditorGUILayout.Slider("Manchas umbral", entry.patchThreshold, 0f, 1f);
            entry.colorVariation = EditorGUILayout.Slider("Variación color", entry.colorVariation, 0f, 1f);
            entry.yOffset = EditorGUILayout.FloatField("Offset vertical Y (m)", entry.yOffset);
            entry.seedOffset = EditorGUILayout.IntField("Seed offset", entry.seedOffset);
            EditorGUILayout.Space(2f);
            entry.windStrength = EditorGUILayout.FloatField("Fuerza del viento", entry.windStrength);
            entry.windSpeed = EditorGUILayout.FloatField("Velocidad del viento", entry.windSpeed);
            entry.windFrequency = EditorGUILayout.FloatField("Frecuencia del viento", entry.windFrequency);
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Añadir hierba"))
        {
            AddGrassEntry(new GrassSettings
            {
                label = "Nueva hierba",
                folder = "objects/trees/",
                prefab = vegetationPrefabOptions != null && vegetationPrefabOptions.Length > 0
                    ? vegetationPrefabOptions[0]
                    : ""
            });
        }
        EditorGUILayout.EndHorizontal();
    }

    private void AddGrassEntry(GrassSettings entry)
    {
        if (draftGrass == null)
            draftGrass = new GrassSettings[0];

        if (entry.seedOffset == 0)
            entry.seedOffset = 401 + draftGrass.Length * 32;

        entry.patchScale = 0.02f;
        entry.patchThreshold = 0.55f;
        entry.colorVariation = 0.6f;
        entry.maxDistance = 150f;
        entry.fadeStart = 90f;

        Array.Resize(ref draftGrass, draftGrass.Length + 1);
        draftGrass[draftGrass.Length - 1] = entry;
        EnsureFoldouts(ref grassFoldouts, draftGrass.Length + 1);
        grassFoldouts[draftGrass.Length - 1] = true;
    }

    private void DrawPoiConfig()
    {
        propsFoldout = EditorGUILayout.Foldout(
            propsFoldout, "POIs, props, asentamientos y criaturas (PlanetPOIs.json)", true,
            EditorStyles.foldoutHeader);
        if (!propsFoldout)
            return;

        EditorGUILayout.HelpBox(
            "Landmarks aislados, asentamientos, rebaños y balizas de POI tal y como los instancia el juego. " +
            "'Guardar POIs en JSON' escribe este bloque en PlanetPOIs.json.",
            MessageType.None);

        if (draftLocation == null)
            draftLocation = new PlanetPOILocation();

        NormalizeLocationArrays(draftLocation);

        if (!draftHasLocation)
        {
            if (GUILayout.Button("Crear entrada de POIs para " + selectedPlanet))
            {
                draftHasLocation = true;
                draftLocation.planet = selectedPlanet;
                draftLocation.pois = new PlanetPOIEntry[0];
                draftLocation.props = new PlanetPOIProp[0];
                draftLocation.sites = new PlanetPOISite[0];
                draftLocation.creatures = new PlanetPOICreature[0];
            }

            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.LabelField("Sin entrada en PlanetPOIs.json", EditorStyles.miniLabel);
            EditorGUI.EndDisabledGroup();
            return;
        }

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Planeta", selectedPlanet, EditorStyles.boldLabel);
        if (GUILayout.Button("Restablecer POIs desde JSON", GUILayout.Width(190f)))
        {
            SyncPoiDraftIfNeeded(true);
            SetStatus("POIs restablecidos desde PlanetPOIs.json.", MessageType.Info);
        }
        EditorGUILayout.EndHorizontal();

        draftLocation.planet = selectedPlanet;
        draftLocation.entryX = EditorGUILayout.FloatField("Entrada X", draftLocation.entryX);
        draftLocation.entryZ = EditorGUILayout.FloatField("Entrada Z", draftLocation.entryZ);

        EditorGUILayout.Space(4f);
        DrawPoiEntries();
        EditorGUILayout.Space(4f);
        DrawPropEntries();
        EditorGUILayout.Space(4f);
        DrawSiteEntries();
        EditorGUILayout.Space(4f);
        DrawCreatureEntries();

        EditorGUILayout.Space(4f);
        if (GUILayout.Button("Guardar POIs en PlanetPOIs.json", GUILayout.Height(28f)))
            ApplyPoiConfigToJson();
    }

    private void DrawPoiEntries()
    {
        poisFoldout = EditorGUILayout.Foldout(
            poisFoldout, "POIs / balizas (" + draftLocation.pois.Length + ")", true);
        if (!poisFoldout)
            return;

        EnsureFoldouts(ref poiFoldouts, draftLocation.pois.Length + 1);

        for (int i = 0; i < draftLocation.pois.Length; i++)
        {
            PlanetPOIEntry poi = draftLocation.pois[i];
            if (poi == null)
                continue;

            EditorGUILayout.BeginHorizontal();
            poiFoldouts[i] = EditorGUILayout.Foldout(
                poiFoldouts[i],
                string.IsNullOrEmpty(poi.name) ? "POI " + (i + 1) : poi.name,
                true);
            if (GUILayout.Button("Quitar", GUILayout.Width(60f)))
            {
                draftLocation.pois = RemoveAt(draftLocation.pois, i);
                ShiftFoldouts(poiFoldouts, i);
                EditorGUILayout.EndHorizontal();
                break;
            }
            EditorGUILayout.EndHorizontal();

            if (!poiFoldouts[i])
                continue;

            EditorGUI.indentLevel++;
            poi.name = EditorGUILayout.TextField("Nombre", poi.name ?? "");
            poi.id = EditorGUILayout.TextField("Id (enlaces y caminos)", poi.id ?? "");
            poi.x = EditorGUILayout.FloatField("X (m)", poi.x);
            poi.z = EditorGUILayout.FloatField("Z (m)", poi.z);
            poi.radius = EditorGUILayout.FloatField("Radio (m)", poi.radius);
            if (GUILayout.Button("Centrar rejilla aquí"))
                CenterGridOn(poi.x, poi.z, poi.radius);
            EditorGUI.indentLevel--;
        }

        if (GUILayout.Button("Añadir POI"))
        {
            Array.Resize(ref draftLocation.pois, draftLocation.pois.Length + 1);
            draftLocation.pois[draftLocation.pois.Length - 1] = new PlanetPOIEntry
            {
                name = "NUEVO POI",
                x = 0f,
                z = 0f,
                radius = 300f
            };
        }
    }

    private void DrawPropEntries()
    {
        EditorGUILayout.LabelField("Props aislados (" + draftLocation.props.Length + ")",
            EditorStyles.boldLabel);

        EditorGUILayout.HelpBox(
            "Un prop es un objeto fijo: x/z, rotación y escala. Los que tienen "
            + "cantidad > 1 son el formato antiguo de grupo (swarm). Para pueblos "
            + "con casas y vehículos mezclados usa 'Asentamientos'.",
            MessageType.None);

        EnsureFoldouts(ref propFoldouts, draftLocation.props.Length + 1);

        for (int i = 0; i < draftLocation.props.Length; i++)
        {
            PlanetPOIProp prop = draftLocation.props[i];
            if (prop == null)
                continue;

            string type = PlanetContentUtility.GetPropType(prop);
            string title = string.IsNullOrEmpty(type) ? "Prop " + (i + 1) : type;

            if (prop.count > 1)
                title += " (grupo legacy x" + prop.count + ")";
            else
                title += " (aislado)";

            EditorGUILayout.BeginHorizontal();
            propFoldouts[i] = EditorGUILayout.Foldout(propFoldouts[i], title, true);
            if (GUILayout.Button("Quitar", GUILayout.Width(60f)))
            {
                draftLocation.props = RemoveAt(draftLocation.props, i);
                ShiftFoldouts(propFoldouts, i);
                EditorGUILayout.EndHorizontal();
                break;
            }
            EditorGUILayout.EndHorizontal();

            if (!propFoldouts[i])
                continue;

            EditorGUI.indentLevel++;
            prop.id = EditorGUILayout.TextField("Id (opcional)", prop.id ?? "");
            prop.type = DrawPrefabPicker("Tipo (PropsTypes)", type, propPrefabOptions);

            // Keep legacy prefab in sync while the entry has no catalog type;
            // old PlanetPOIs.json files only have "prefab".
            if (string.IsNullOrEmpty(prop.type))
                prop.prefab = EditorGUILayout.TextField("Prefab legacy", prop.prefab ?? "");

            prop.site = DrawSitePicker("Sitio (opcional)", prop.site);
            prop.x = EditorGUILayout.FloatField("X (m)", prop.x);
            prop.z = EditorGUILayout.FloatField("Z (m)", prop.z);
            prop.rotY = EditorGUILayout.FloatField("Rotación Y", prop.rotY);
            prop.scale = EditorGUILayout.FloatField("Escala", prop.scale);
            prop.count = Mathf.Max(1, EditorGUILayout.IntField("Cantidad", prop.count));

            if (prop.count > 1)
            {
                prop.radius = EditorGUILayout.FloatField("Radio del grupo (m)", prop.radius);
                prop.seed = EditorGUILayout.IntField("Seed", prop.seed);
                prop.randomYaw = EditorGUILayout.Toggle("Rotación aleatoria", prop.randomYaw);
                prop.scaleVar = Mathf.Clamp01(EditorGUILayout.FloatField("Variación escala (0-1)", prop.scaleVar));
                prop.minDist = EditorGUILayout.FloatField("Separación mínima (m)", prop.minDist);
                DrawSwarmHint(prop);

                if (GUILayout.Button("Convertir este grupo en asentamiento"))
                    ConvertLegacyPropToSite(i);
            }

            if (GUILayout.Button("Centrar rejilla aquí"))
                CenterGridOn(prop.x, prop.z, Mathf.Max(prop.radius, 40f));
            EditorGUI.indentLevel--;
        }

        if (GUILayout.Button("Añadir prop aislado"))
        {
            Array.Resize(ref draftLocation.props, draftLocation.props.Length + 1);
            draftLocation.props[draftLocation.props.Length - 1] = new PlanetPOIProp
            {
                type = propPrefabOptions.Length > 0 ? propPrefabOptions[0] : "",
                x = 0f,
                z = 0f,
                rotY = 0f,
                scale = 1f,
                count = 1,
                radius = 0f,
                seed = 1,
                randomYaw = false,
                scaleVar = 0f,
                minDist = 30f
            };
        }
    }

    private void DrawSiteEntries()
    {
        EditorGUILayout.LabelField("Asentamientos / pueblos (" + draftLocation.sites.Length + ")",
            EditorStyles.boldLabel);

        EditorGUILayout.HelpBox(
            "Un sitio agrupa varios tipos de PropsTypes (casas, vehículos...) y los "
            + "reparte con un layout: scatter (disco), grid (manzanas), radial o "
            + "alongPath (calle). Puede enlazarse a un POI para que caminos y "
            + "navegación sigan al pueblo.",
            MessageType.None);

        EnsureFoldouts(ref siteFoldouts, draftLocation.sites.Length + 1);
        EnsureFoldouts(ref siteRuleFoldouts, draftLocation.sites.Length * 8 + 8);

        for (int i = 0; i < draftLocation.sites.Length; i++)
        {
            PlanetPOISite site = draftLocation.sites[i];
            if (site == null)
                continue;

            string title = string.IsNullOrEmpty(site.name)
                ? (string.IsNullOrEmpty(site.id) ? "Sitio " + (i + 1) : site.id)
                : site.name;

            EditorGUILayout.BeginHorizontal();
            siteFoldouts[i] = EditorGUILayout.Foldout(siteFoldouts[i],
                title + " (" + (site.rules != null ? site.rules.Length : 0) + " tipos)", true);
            if (GUILayout.Button("Quitar", GUILayout.Width(60f)))
            {
                draftLocation.sites = RemoveAt(draftLocation.sites, i);
                ShiftFoldouts(siteFoldouts, i);
                EditorGUILayout.EndHorizontal();
                break;
            }
            EditorGUILayout.EndHorizontal();

            if (!siteFoldouts[i])
                continue;

            EditorGUI.indentLevel++;
            site.id = EditorGUILayout.TextField("Id", site.id ?? "");
            site.name = EditorGUILayout.TextField("Nombre", site.name ?? "");
            site.poi = DrawPoiPicker("POI enlazado", site.poi);
            DrawSitePoiLink(site);

            string[] kinds = { "town", "outpost", "camp", "ruins" };
            int kindIndex = Mathf.Max(0, Array.FindIndex(kinds,
                candidate => string.Equals(candidate, site.kind, StringComparison.OrdinalIgnoreCase)));
            kindIndex = EditorGUILayout.Popup("Tipo", kindIndex, kinds);
            site.kind = kinds[kindIndex];

            string[] layouts = { "scatter", "grid", "radial", "alongPath" };
            int layoutIndex = Mathf.Max(0, Array.FindIndex(layouts,
                candidate => string.Equals(candidate, site.layout, StringComparison.OrdinalIgnoreCase)));
            layoutIndex = EditorGUILayout.Popup("Layout", layoutIndex, layouts);
            site.layout = layouts[layoutIndex];

            site.x = EditorGUILayout.FloatField("X (m)", site.x);
            site.z = EditorGUILayout.FloatField("Z (m)", site.z);
            site.radius = EditorGUILayout.FloatField("Radio (m)", site.radius);
            site.rotation = EditorGUILayout.FloatField("Rotación del layout", site.rotation);
            site.seed = EditorGUILayout.IntField("Seed", site.seed);
            site.spacing = EditorGUILayout.FloatField("Separación / paso (m)", site.spacing);

            if (GUILayout.Button("Centrar rejilla aquí"))
                CenterGridOn(site.x, site.z, Mathf.Max(site.radius, 40f));

            DrawSiteHint(site);
            DrawSiteRules(site);
            EditorGUI.indentLevel--;
        }

        if (GUILayout.Button("Añadir asentamiento"))
        {
            Array.Resize(ref draftLocation.sites, draftLocation.sites.Length + 1);
            draftLocation.sites[draftLocation.sites.Length - 1] = new PlanetPOISite
            {
                id = MakeUniqueSiteId("site"),
                name = "Nuevo asentamiento",
                kind = "town",
                layout = "grid",
                x = 0f,
                z = 0f,
                radius = 300f,
                rotation = 0f,
                seed = 1,
                spacing = 45f,
                rules = new[]
                {
                    new PlanetPOISiteRule
                    {
                        type = GetDefaultSettlementType(),
                        count = 6,
                        weight = 1f,
                        scale = 1f,
                        scaleVar = 0.1f,
                        randomYaw = true
                    }
                }
            };
        }
    }

    private void DrawSitePoiLink(PlanetPOISite site)
    {
        if (string.IsNullOrEmpty(site.poi))
            return;

        PlanetPOIEntry linked = FindPoiById(site.poi);

        if (linked == null)
        {
            EditorGUILayout.HelpBox(
                "El POI '" + site.poi + "' no existe en este planeta.",
                MessageType.Warning);
            return;
        }

        float distance = Vector2.Distance(
            new Vector2(site.x, site.z), new Vector2(linked.x, linked.z));

        if (distance < 1f)
        {
            EditorGUILayout.LabelField("Alineado con el POI.", EditorStyles.miniLabel);
            return;
        }

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField(
            "Separado " + Mathf.RoundToInt(distance) + " m del POI.",
            EditorStyles.miniLabel);

        if (GUILayout.Button("Alinear", GUILayout.Width(70f)))
        {
            site.x = linked.x;
            site.z = linked.z;
            ScheduleLiveRefresh();
        }

        EditorGUILayout.EndHorizontal();
    }

    private PlanetPOIEntry FindPoiById(string id)
    {
        if (draftLocation == null || draftLocation.pois == null || string.IsNullOrEmpty(id))
            return null;

        foreach (PlanetPOIEntry poi in draftLocation.pois)
        {
            if (poi != null && string.Equals(PlanetContentUtility.GetPoiId(poi), id,
                    StringComparison.OrdinalIgnoreCase))
            {
                return poi;
            }
        }

        return null;
    }

    private string GetDefaultSettlementType()
    {
        if (propTypes != null && propTypes.propTypesData != null)
        {
            foreach (PropType def in propTypes.propTypesData)
            {
                if (def == null)
                    continue;

                bool isSettlement = string.Equals(def.category, "building",
                        StringComparison.OrdinalIgnoreCase)
                    || (def.tags != null && def.tags.Any(tag => string.Equals(tag,
                        "settlement", StringComparison.OrdinalIgnoreCase)));

                if (isSettlement)
                {
                    string type = string.IsNullOrEmpty(def.type) ? def.prefab : def.type;

                    if (!string.IsNullOrEmpty(type))
                        return type;
                }
            }
        }

        return propPrefabOptions.Length > 0 ? propPrefabOptions[0] : "";
    }

    private void DrawSiteRules(PlanetPOISite site)
    {
        if (site.rules == null)
            site.rules = new PlanetPOISiteRule[0];

        EditorGUILayout.LabelField("Tipos del asentamiento", EditorStyles.miniBoldLabel);

        int baseIndex = Array.IndexOf(draftLocation.sites, site) * 8;
        if (baseIndex < 0)
            baseIndex = 0;

        for (int i = 0; i < site.rules.Length; i++)
        {
            PlanetPOISiteRule rule = site.rules[i];
            if (rule == null)
                continue;

            EditorGUILayout.BeginHorizontal();
            int foldIndex = baseIndex + i;
            EnsureFoldouts(ref siteRuleFoldouts, foldIndex + 1);
            siteRuleFoldouts[foldIndex] = EditorGUILayout.Foldout(
                siteRuleFoldouts[foldIndex],
                (string.IsNullOrEmpty(rule.type) ? "Tipo " + (i + 1) : rule.type)
                + " x" + Mathf.Max(rule.count, 0),
                true);

            if (GUILayout.Button("Quitar", GUILayout.Width(60f)))
            {
                site.rules = RemoveAt(site.rules, i);
                EditorGUILayout.EndHorizontal();
                break;
            }
            EditorGUILayout.EndHorizontal();

            if (!siteRuleFoldouts[foldIndex])
                continue;

            EditorGUI.indentLevel++;
            rule.type = DrawPrefabPicker("Tipo (PropsTypes)", rule.type, propPrefabOptions);
            rule.count = Mathf.Max(0, EditorGUILayout.IntField("Cantidad", rule.count));
            rule.weight = EditorGUILayout.FloatField("Peso de mezcla", rule.weight);
            rule.scale = EditorGUILayout.FloatField("Escala", rule.scale);
            rule.scaleVar = Mathf.Clamp01(EditorGUILayout.FloatField("Variación escala (0-1)", rule.scaleVar));
            rule.randomYaw = EditorGUILayout.Toggle("Rotación aleatoria", rule.randomYaw);
            rule.mode = EditorGUILayout.TextField("Modo (parked, street...)", rule.mode ?? "");
            EditorGUI.indentLevel--;
        }

        if (GUILayout.Button("Añadir tipo al asentamiento"))
        {
            Array.Resize(ref site.rules, site.rules.Length + 1);
            site.rules[site.rules.Length - 1] = new PlanetPOISiteRule
            {
                type = GetDefaultSettlementType(),
                count = 1,
                weight = 1f,
                scale = 1f,
                scaleVar = 0f,
                randomYaw = true
            };
        }
    }

    private void DrawCreatureEntries()
    {
        EditorGUILayout.LabelField("Rebaños (" + draftLocation.creatures.Length + ")",
            EditorStyles.boldLabel);
        EnsureFoldouts(ref creatureFoldouts, draftLocation.creatures.Length + 1);

        for (int i = 0; i < draftLocation.creatures.Length; i++)
        {
            PlanetPOICreature creature = draftLocation.creatures[i];
            if (creature == null)
                continue;

            if (creature.members == null)
                creature.members = new PlanetPOICreatureMember[0];

            EditorGUILayout.BeginHorizontal();
            creatureFoldouts[i] = EditorGUILayout.Foldout(
                creatureFoldouts[i],
                creature.GetDisplayName() + " (" + creature.herdMin + "-" + creature.herdMax + ")",
                true);
            if (GUILayout.Button("Quitar", GUILayout.Width(60f)))
            {
                draftLocation.creatures = RemoveAt(draftLocation.creatures, i);
                ShiftFoldouts(creatureFoldouts, i);
                EditorGUILayout.EndHorizontal();
                break;
            }
            EditorGUILayout.EndHorizontal();

            if (!creatureFoldouts[i])
                continue;

            EditorGUI.indentLevel++;
            creature.x = EditorGUILayout.FloatField("X (m)", creature.x);
            creature.z = EditorGUILayout.FloatField("Z (m)", creature.z);
            creature.site = DrawSitePicker("Sitio (opcional)", creature.site);
            creature.herdMin = EditorGUILayout.IntField("Miembros mín.", creature.herdMin);
            creature.herdMax = EditorGUILayout.IntField("Miembros máx.", creature.herdMax);
            creature.herdRadius = EditorGUILayout.FloatField("Radio rebaño (m)", creature.herdRadius);
            creature.wanderRadius = EditorGUILayout.FloatField("Radio deambular (m)", creature.wanderRadius);
            creature.speed = EditorGUILayout.FloatField("Velocidad", creature.speed);
            creature.seed = EditorGUILayout.IntField("Seed", creature.seed);

            EditorGUILayout.LabelField("Criaturas del rebaño (configuración individual)", EditorStyles.miniLabel);
            int memberSlot = 0;

            for (int p = 0; p < creature.members.Length; p++)
            {
                PlanetPOICreatureMember member = creature.members[p];
                if (member == null)
                    continue;

                EnsureFoldouts(ref creatureMemberFoldouts, memberSlot + 1);
                EditorGUILayout.BeginHorizontal();
                creatureMemberFoldouts[memberSlot] = EditorGUILayout.Foldout(
                    creatureMemberFoldouts[memberSlot],
                    (string.IsNullOrEmpty(member.prefab) ? "(sin prefab)" : member.prefab)
                        + (member.weight > 1 ? " x" + member.weight : ""),
                    true);
                if (GUILayout.Button("X", GUILayout.Width(28f)))
                {
                    creature.members = RemoveAt(creature.members, p);
                    EditorGUILayout.EndHorizontal();
                    break;
                }
                EditorGUILayout.EndHorizontal();

                if (creatureMemberFoldouts[memberSlot])
                {
                    EditorGUI.indentLevel++;
                    member.prefab = DrawPrefabPicker("Prefab", member.prefab, creaturePrefabOptions);
                    member.weight = EditorGUILayout.IntField("Peso en el rebaño", member.weight);

                    EditorGUILayout.LabelField("Sonidos (audio/audioclips)", EditorStyles.miniLabel);

                    if (member.sounds == null)
                        member.sounds = new string[0];

                    for (int s = 0; s < member.sounds.Length; s++)
                    {
                        EditorGUILayout.BeginHorizontal();
                        member.sounds[s] = DrawPrefabPicker("Sonido " + (s + 1), member.sounds[s], creatureSoundOptions);
                        if (GUILayout.Button("X", GUILayout.Width(28f)))
                        {
                            member.sounds = RemoveAt(member.sounds, s);
                            EditorGUILayout.EndHorizontal();
                            break;
                        }
                        EditorGUILayout.EndHorizontal();
                    }

                    if (GUILayout.Button("Añadir sonido"))
                    {
                        List<string> sounds = new List<string>(member.sounds ?? new string[0]);
                        sounds.Add(creatureSoundOptions.Length > 0 ? creatureSoundOptions[0] : "");
                        member.sounds = sounds.ToArray();
                    }

                    member.soundMinInterval = EditorGUILayout.FloatField("Sonido cada mín. (s)", member.soundMinInterval);
                    member.soundMaxInterval = EditorGUILayout.FloatField("Sonido cada máx. (s)", member.soundMaxInterval);
                    member.soundDistance = EditorGUILayout.FloatField("Alcance sonido (m)", member.soundDistance);
                    member.soundVolume = EditorGUILayout.Slider("Volumen sonido", member.soundVolume, 0f, 1f);

                    EditorGUILayout.LabelField("Huellas en el terreno", EditorStyles.miniLabel);
                    member.footprints = EditorGUILayout.Toggle("Dejar huellas", member.footprints);
                    member.footprintStepDistance = EditorGUILayout.FloatField("Paso huella (m)", member.footprintStepDistance);
                    member.footprintSize = EditorGUILayout.FloatField("Tamaño huella (m)", member.footprintSize);
                    member.footprintTexture = EditorGUILayout.TextField("Textura huella (opcional)", member.footprintTexture ?? "");
                    member.footprintNormalTexture = EditorGUILayout.TextField("Normal huella (opcional)", member.footprintNormalTexture ?? "");
                    member.footprintSounds = EditorGUILayout.Toggle("Sonido de pisadas", member.footprintSounds);
                    EditorGUI.indentLevel--;
                }

                memberSlot++;
            }

            if (GUILayout.Button("Añadir criatura al rebaño"))
            {
                string first = creaturePrefabOptions.Length > 0 ? creaturePrefabOptions[0] : "";
                List<PlanetPOICreatureMember> list = new List<PlanetPOICreatureMember>(creature.members);
                list.Add(CreateCreatureMember(first));
                creature.members = list.ToArray();
            }

            if (GUILayout.Button("Centrar rejilla aquí"))
                CenterGridOn(creature.x, creature.z, Mathf.Max(creature.wanderRadius, 60f));
            EditorGUI.indentLevel--;
        }

        if (GUILayout.Button("Añadir rebaño"))
        {
            string first = creaturePrefabOptions.Length > 0 ? creaturePrefabOptions[0] : "";
            Array.Resize(ref draftLocation.creatures, draftLocation.creatures.Length + 1);
            draftLocation.creatures[draftLocation.creatures.Length - 1] = new PlanetPOICreature
            {
                members = new PlanetPOICreatureMember[] { CreateCreatureMember(first) },
                x = 0f,
                z = 0f,
                herdMin = 3,
                herdMax = 6,
                herdRadius = 14f,
                wanderRadius = 90f,
                speed = 2.2f,
                seed = 1
            };
        }
    }

    private static PlanetPOICreatureMember CreateCreatureMember(string prefab)
    {
        return new PlanetPOICreatureMember
        {
            prefab = prefab,
            weight = 1,
            sounds = new string[0],
            soundMinInterval = 8f,
            soundMaxInterval = 22f,
            soundDistance = 150f,
            soundVolume = 0.7f,
            footprints = true,
            footprintStepDistance = 1.8f,
            footprintSize = 0.28f,
            footprintTexture = "",
            footprintNormalTexture = "",
            footprintSounds = true
        };
    }

    private static void DrawSiteHint(PlanetPOISite site)
    {
        int total = 0;

        if (site.rules != null)
        {
            foreach (PlanetPOISiteRule rule in site.rules)
            {
                if (rule != null)
                    total += Mathf.Max(rule.count, 0);
            }
        }

        if (total <= 0)
        {
            EditorGUILayout.HelpBox("El asentamiento no tiene props que colocar.",
                MessageType.Warning);
            return;
        }

        if (site.radius <= 0f)
        {
            EditorGUILayout.HelpBox(
                "Radio 0: los " + total + " props se apilan en el mismo punto.",
                MessageType.Warning);
            return;
        }

        float spacing = Mathf.Max(site.spacing, 1f);
        int capacity;

        switch (PlanetContentUtility.NormalizeLayout(site.layout))
        {
            case PlanetContentUtility.LayoutGrid:
            {
                int steps = Mathf.Max(1, Mathf.FloorToInt(site.radius / spacing));
                capacity = Mathf.FloorToInt(Mathf.PI * steps * steps);
                break;
            }
            case PlanetContentUtility.LayoutRadial:
                capacity = Mathf.Max(1, Mathf.FloorToInt(
                    0.65f * 4f * site.radius * site.radius / (spacing * spacing)));
                break;
            case PlanetContentUtility.LayoutAlongPath:
                capacity = 2 * (2 * Mathf.FloorToInt(site.radius / spacing) + 1);
                break;
            default:
                capacity = Mathf.Max(1, Mathf.FloorToInt(
                    0.7f * 4f * site.radius * site.radius / (spacing * spacing)));
                break;
        }

        if (capacity < total)
        {
            EditorGUILayout.HelpBox(
                "Cabida estimada ~" + capacity + " de " + total + " props (radio "
                + site.radius + " m, separación " + spacing + " m). Se colocarán todos, "
                + "pero el layout puede rellenar el resto con separación reducida.",
                MessageType.Warning);
        }
        else
        {
            EditorGUILayout.LabelField(
                "Total: " + total + " props. Cabida estimada: ~" + capacity + ".",
                EditorStyles.miniLabel);
        }
    }

    private string DrawPoiPicker(string label, string current)
    {
        if (draftLocation.pois == null || draftLocation.pois.Length == 0)
            return EditorGUILayout.TextField(label, current ?? "");

        List<string> ids = new List<string>();

        foreach (PlanetPOIEntry poi in draftLocation.pois)
        {
            if (poi == null)
                continue;

            string id = PlanetContentUtility.GetPoiId(poi);

            if (!string.IsNullOrEmpty(id) && !ids.Contains(id))
                ids.Add(id);
        }

        return DrawIdPicker(label, current, ids);
    }

    private string DrawSitePicker(string label, string current)
    {
        if (draftLocation.sites == null || draftLocation.sites.Length == 0)
            return EditorGUILayout.TextField(label, current ?? "");

        List<string> ids = new List<string>();

        foreach (PlanetPOISite site in draftLocation.sites)
        {
            if (site == null)
                continue;

            string id = PlanetContentUtility.GetSiteId(site);

            if (!string.IsNullOrEmpty(id) && !ids.Contains(id))
                ids.Add(id);
        }

        return DrawIdPicker(label, current, ids);
    }

    private static string DrawIdPicker(string label, string current, List<string> ids)
    {
        if (!string.IsNullOrEmpty(current) && !ids.Contains(current))
            ids.Add(current);

        string[] options = new string[ids.Count + 1];
        options[0] = "(ninguno)";

        for (int i = 0; i < ids.Count; i++)
            options[i + 1] = ids[i];

        int index = string.IsNullOrEmpty(current)
            ? 0
            : Mathf.Max(0, Array.FindIndex(options,
                candidate => string.Equals(candidate, current, StringComparison.OrdinalIgnoreCase)));

        int newIndex = EditorGUILayout.Popup(label, index, options);
        return newIndex <= 0 ? "" : options[newIndex];
    }

    private string MakeUniqueSiteId(string baseId)
    {
        string root = SanitizeName(string.IsNullOrEmpty(baseId) ? "site" : baseId)
            .Trim('_', ' ');

        if (string.IsNullOrEmpty(root))
            root = "site";

        string candidate = root;
        int suffix = 2;

        while (SiteIdExists(candidate))
        {
            candidate = root + "_" + suffix;
            suffix++;
        }

        return candidate;
    }

    private bool SiteIdExists(string id)
    {
        if (draftLocation == null || draftLocation.sites == null)
            return false;

        foreach (PlanetPOISite site in draftLocation.sites)
        {
            if (site != null && string.Equals(PlanetContentUtility.GetSiteId(site), id,
                    StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void ConvertLegacyPropToSite(int index)
    {
        if (draftLocation == null || draftLocation.props == null
            || index < 0 || index >= draftLocation.props.Length)
        {
            return;
        }

        PlanetPOIProp prop = draftLocation.props[index];
        string type = PlanetContentUtility.GetPropType(prop);

        if (prop == null || string.IsNullOrEmpty(type))
        {
            SetStatus("El prop no tiene un tipo válido.", MessageType.Warning);
            return;
        }

        PlanetPOISite site = new PlanetPOISite
        {
            id = MakeUniqueSiteId(type + "_site"),
            name = type + " (asentamiento)",
            kind = "town",
            layout = PlanetContentUtility.LayoutScatter,
            x = prop.x,
            z = prop.z,
            radius = prop.radius,
            rotation = prop.rotY,
            seed = prop.seed,
            spacing = Mathf.Max(prop.minDist, 1f),
            rules = new[]
            {
                new PlanetPOISiteRule
                {
                    type = type,
                    count = Mathf.Max(prop.count, 1),
                    weight = 1f,
                    scale = prop.scale,
                    scaleVar = prop.scaleVar,
                    randomYaw = prop.randomYaw
                }
            }
        };

        draftLocation.props = RemoveAt(draftLocation.props, index);
        ShiftFoldouts(propFoldouts, index);
        Array.Resize(ref draftLocation.sites, draftLocation.sites.Length + 1);
        draftLocation.sites[draftLocation.sites.Length - 1] = site;
        EnsureFoldouts(ref siteFoldouts, draftLocation.sites.Length + 1);
        siteFoldouts[draftLocation.sites.Length - 1] = true;

        SetStatus("Grupo convertido en asentamiento '" + site.id
            + "'. Revisa el layout y guarda PlanetPOIs.json.", MessageType.Info);
        ScheduleLiveRefresh();
    }

    private static void DrawSwarmHint(PlanetPOIProp prop)
    {
        int count = Mathf.Max(prop.count, 1);
        if (count <= 1)
            return;

        if (prop.radius <= 0f)
        {
            EditorGUILayout.HelpBox(
                "Radio 0: los " + count
                + " props se colocan en el mismo punto y parecerán uno solo.",
                MessageType.Warning);
            return;
        }

        float spacing = Mathf.Max(prop.minDist, 1f);
        int approx = Mathf.Max(1, Mathf.FloorToInt(
            0.7f * 4f * prop.radius * prop.radius / (spacing * spacing)));

        if (approx < count)
        {
            EditorGUILayout.HelpBox(
                "Cabida estimada ~" + approx + " de " + count + " props (radio " + prop.radius
                + " m, separación " + spacing + " m). Se colocarán todos, pero los que no caben "
                + "quedarán más juntos. Amplía el radio o reduce la separación/cantidad.",
                MessageType.Warning);
        }
        else
        {
            EditorGUILayout.LabelField("Cabida estimada: ~" + approx + " props.",
                EditorStyles.miniLabel);
        }
    }

    private static string DrawPrefabPicker(string label, string current, string[] options)
    {
        string result = EditorGUILayout.TextField(label, current ?? "");

        if (options != null && options.Length > 0)
        {
            int index = Array.FindIndex(options,
                candidate => string.Equals(candidate, result, StringComparison.OrdinalIgnoreCase));
            int newIndex = EditorGUILayout.Popup("Elegir", index, options);
            if (newIndex >= 0 && newIndex != index && newIndex < options.Length)
                result = options[newIndex];
        }

        return result;
    }

    private static T[] RemoveAt<T>(T[] source, int index)
    {
        List<T> list = new List<T>(source);
        list.RemoveAt(index);
        return list.ToArray();
    }

    private static void EnsureFoldouts(ref bool[] foldouts, int length)
    {
        if (foldouts == null)
            foldouts = new bool[length];
        else if (foldouts.Length < length)
            Array.Resize(ref foldouts, length);
    }

    private static void ShiftFoldouts(bool[] foldouts, int index)
    {
        if (foldouts == null || index < 0 || index >= foldouts.Length)
            return;

        for (int i = index; i < foldouts.Length - 1; i++)
            foldouts[i] = foldouts[i + 1];
        foldouts[foldouts.Length - 1] = false;
    }

    private static void NormalizeLocationArrays(PlanetPOILocation location)
    {
        PlanetContentUtility.Normalize(location);
    }

    private void CenterGridOn(float x, float z, float radius)
    {
        centerTileX = Mathf.FloorToInt(x / PreviewTileSize);
        centerTileZ = Mathf.FloorToInt(z / PreviewTileSize);
        gridSize = Mathf.Clamp(
            Mathf.CeilToInt(radius * 2f / PreviewTileSize) + 1, 1, 6);
        ScheduleLiveRefresh();
    }

    private void FrameGridToPoiContent()
    {
        if (draftLocation == null || !draftHasLocation)
        {
            SetStatus("Este planeta no tiene POIs, props, asentamientos ni criaturas definidos.", MessageType.Warning);
            return;
        }

        float minX = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float minZ = float.PositiveInfinity;
        float maxZ = float.NegativeInfinity;
        bool any = false;

        NormalizeLocationArrays(draftLocation);

        foreach (PlanetPOIEntry poi in draftLocation.pois)
        {
            if (poi == null)
                continue;
            any |= Accumulate(poi.x - poi.radius, poi.x + poi.radius,
                poi.z - poi.radius, poi.z + poi.radius, ref minX, ref maxX, ref minZ, ref maxZ);
        }

        foreach (PlanetPOIProp prop in draftLocation.props)
        {
            if (prop == null)
                continue;
            float radius = Mathf.Max(prop.radius, 40f);
            any |= Accumulate(prop.x - radius, prop.x + radius,
                prop.z - radius, prop.z + radius, ref minX, ref maxX, ref minZ, ref maxZ);
        }

        foreach (PlanetPOISite site in draftLocation.sites)
        {
            if (site == null)
                continue;
            float radius = Mathf.Max(site.radius, 40f);
            any |= Accumulate(site.x - radius, site.x + radius,
                site.z - radius, site.z + radius, ref minX, ref maxX, ref minZ, ref maxZ);
        }

        foreach (PlanetPOICreature creature in draftLocation.creatures)
        {
            if (creature == null)
                continue;
            float radius = Mathf.Max(creature.wanderRadius, 60f);
            any |= Accumulate(creature.x - radius, creature.x + radius,
                creature.z - radius, creature.z + radius, ref minX, ref maxX, ref minZ, ref maxZ);
        }

        if (!any)
        {
            SetStatus("No hay POIs, props, asentamientos ni criaturas que encuadrar.", MessageType.Warning);
            return;
        }

        int startTileX = Mathf.FloorToInt(minX / PreviewTileSize);
        int endTileX = Mathf.FloorToInt(maxX / PreviewTileSize);
        int startTileZ = Mathf.FloorToInt(minZ / PreviewTileSize);
        int endTileZ = Mathf.FloorToInt(maxZ / PreviewTileSize);

        int tilesX = endTileX - startTileX + 1;
        int tilesZ = endTileZ - startTileZ + 1;
        gridSize = Mathf.Clamp(Mathf.Max(tilesX, tilesZ), 1, 6);
        centerTileX = (startTileX + endTileX) / 2;
        centerTileZ = (startTileZ + endTileZ) / 2;
        ScheduleLiveRefresh();
        SetStatus("Rejilla ajustada a " + (centerTileX * PreviewTileSize) + ", "
            + (centerTileZ * PreviewTileSize) + " m (" + gridSize + " tiles/lado).", MessageType.Info);
    }

    private static bool Accumulate(float x0, float x1, float z0, float z1,
        ref float minX, ref float maxX, ref float minZ, ref float maxZ)
    {
        minX = Mathf.Min(minX, x0);
        maxX = Mathf.Max(maxX, x1);
        minZ = Mathf.Min(minZ, z0);
        maxZ = Mathf.Max(maxZ, z1);
        return true;
    }

    private void GeneratePreview(StarSystem system)
    {
        // The preview always uses the editable draft, so changes can be
        // checked before they are written to StarSystems.json.
        SyncDraftIfNeeded();
        CancelLiveRefresh();
        lastPreviewSignature = ComputePreviewSignature();

        if (system == null)
            system = BuildDraftSystem();

        if (system == null)
        {
            SetStatus("Selecciona un planeta válido.", MessageType.Warning);
            return;
        }

        CleanupPreview();

        previewRoot = new GameObject(RootNamePrefix + SanitizeName(system.Planet));
        previewRoot.transform.position = Vector3.zero;
        previewRoot.transform.rotation = Quaternion.identity;
        previewRoot.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;

        TerrainStreamer streamer = previewRoot.AddComponent<TerrainStreamer>();
        streamer.enabled = false;
        streamer.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;
        ConfigureStreamer(streamer, system);
        // Unsave POI edits feed "poiPath" road overlays in the preview too.
        streamer.poiOverride = draftHasLocation ? draftLocation : null;
        streamer.EnsureSceneWind(previewRoot.transform);

        Material baseMaterial = Invoke<Material>(streamer, "LoadBaseMaterial", "objects/terrain/material/terrain");
        if (baseMaterial == null)
        {
            SetStatus("No se encontró el material objects/terrain/material/terrain.", MessageType.Error);
            CleanupPreview();
            return;
        }

        // Clone before LoadDetailTextures/LoadOverlays: those helpers write to
        // the material and the loaded Resources asset must stay untouched.
        Material previewBaseMaterial = new Material(baseMaterial);
        previewBaseMaterial.name = "PreviewBase_" + SanitizeName(system.Planet);
        previewBaseMaterial.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;
        generatedMaterials.Add(previewBaseMaterial);
        SetField(streamer, "terrainMaterial", previewBaseMaterial);
        SetField(streamer, "tileSize", PreviewTileSize);
        SetField(streamer, "heightCurve", AnimationCurve.Linear(0f, 0f, 1f, 1f));

        Texture2D[] groundTextures = Invoke<Texture2D[]>(
            streamer, "LoadTexturesFromResources", "objects/terrain/textures/");
        SetField(streamer, "terrainTextures", groundTextures);

        if (groundTextures == null || groundTextures.Length == 0)
        {
            SetStatus("No hay texturas de terreno que coincidan con: " + streamer.terrainTextureType, MessageType.Error);
            CleanupPreview();
            return;
        }

        // Cast to object: Texture2D[] would otherwise be spread across the
        // reflection params array as individual arguments.
        Invoke(streamer, "ResolveMapSiblings",
            (object)Resources.LoadAll<Texture2D>("objects/terrain/textures/"));

        Texture2D[] cliffTextures = Invoke<Texture2D[]>(
            streamer, "LoadCliffTextures", "objects/terrain/cliffs/");
        SetField(streamer, "cliffTextures", cliffTextures ?? new Texture2D[0]);

        if (!showDetail)
            streamer.detailTextureType = null;
        if (!showOverlays)
            streamer.overlayConfig = null;

        Invoke(streamer, "LoadDetailTextures");

        // ApplyDetailMaps() returns early when no detail set is loaded, which
        // would leave the base material's default _DetailEnabled value intact.
        if (!showDetail)
            previewBaseMaterial.SetFloat("_DetailEnabled", 0f);

        int verticesPerSide = streamer.cliffsEnabled && streamer.verticesPerSide > 0
            ? streamer.verticesPerSide
            : 32;

        TerrainGenerator generator = new TerrainGenerator(
            streamer.seed,
            PreviewTileSize,
            verticesPerSide,
            streamer.maxTerrainHeight,
            AnimationCurve.Linear(0f, 0f, 1f, 1f));

        CopyGeneratorSettings(streamer, generator);
        SetField(streamer, "terrainGenerator", generator);

        // Road overlays need the configured generator before masks are sampled.
        Invoke(streamer, "LoadOverlays");

        // Build the same mesh/material prototypes used by TerrainStreamer at
        // runtime. Runtime materials are tracked so repeated previews don't leak.
        VegetationPrototype[] vegetationPrototypes = null;
        if (showVegetation && streamer.vegetationConfig != null
            && streamer.vegetationConfig.Length > 0)
        {
            vegetationPrototypes = Invoke<VegetationPrototype[]>(
                streamer, "BuildVegetationPrototypes");

            if (vegetationPrototypes != null)
            {
                foreach (VegetationPrototype prototype in vegetationPrototypes)
                {
                    if (prototype == null)
                        continue;
                    if (prototype.materials != null)
                    {
                        foreach (Material m in prototype.materials)
                            if (m != null && !generatedMaterials.Contains(m))
                                generatedMaterials.Add(m);
                    }
                    else if (prototype.material != null)
                        generatedMaterials.Add(prototype.material);
                    if (prototype.lodMaterials != null)
                    {
                        foreach (Material m in prototype.lodMaterials)
                            if (m != null && !generatedMaterials.Contains(m))
                                generatedMaterials.Add(m);
                    }
                }
            }
        }

        // Build the same grass prototypes used at runtime.
        GrassPrototype[] grassPrototypes = null;
        if (showVegetation && streamer.grassConfig != null
            && streamer.grassConfig.Length > 0)
        {
            grassPrototypes = Invoke<GrassPrototype[]>(
                streamer, "BuildGrassPrototypes");

            if (grassPrototypes != null)
            {
                foreach (GrassPrototype prototype in grassPrototypes)
                {
                    if (prototype != null && prototype.material != null
                        && !generatedMaterials.Contains(prototype.material))
                        generatedMaterials.Add(prototype.material);
                }
            }
        }
        // Distance culling needs a viewer. In the editor there is no ship, so
        // place a dummy one at eye level over the centre tile being previewed.
        // (At maxTerrainHeight altitude the 3D distance culling hid all hero
        // grass and LOD billboards from the preview.)
        GameObject viewer = new GameObject("PreviewVegetationViewer");
        viewer.transform.SetParent(previewRoot.transform);
        float viewerWorldX = (centerTileX + 0.5f) * PreviewTileSize;
        float viewerWorldZ = (centerTileZ + 0.5f) * PreviewTileSize;
        Vector2Int viewerTile = new Vector2Int(
            Mathf.FloorToInt(viewerWorldX / PreviewTileSize),
            Mathf.FloorToInt(viewerWorldZ / PreviewTileSize));
        float viewerGround = generator.GetHeightAtLocalPosition(viewerTile,
            new Vector3(viewerWorldX - viewerTile.x * PreviewTileSize, 0f,
                viewerWorldZ - viewerTile.y * PreviewTileSize));
        viewer.transform.localPosition = new Vector3(
            viewerWorldX,
            viewerGround + 2f,
            viewerWorldZ);
        viewer.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;
        previewVegetationViewer = viewer.transform;

        int startX = centerTileX - Mathf.FloorToInt(gridSize / 2f);
        int startZ = centerTileZ - Mathf.FloorToInt(gridSize / 2f);
        int generatedTiles = 0;

        for (int z = startZ; z < startZ + gridSize; z++)
        {
            for (int x = startX; x < startX + gridSize; x++)
            {
                Vector2Int coordinate = new Vector2Int(x, z);
                Mesh mesh = generator.GenerateMesh(coordinate);
                mesh.name = "PreviewMesh_" + x + "_" + z;
                mesh.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;
                generatedMeshes.Add(mesh);

                GameObject tile = new GameObject("PreviewTile_" + x + "_" + z);
                tile.transform.SetParent(previewRoot.transform);
                tile.transform.localPosition = new Vector3(
                    x * PreviewTileSize, 0f, z * PreviewTileSize);
                tile.transform.localRotation = Quaternion.identity;
                tile.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;

                MeshFilter meshFilter = tile.AddComponent<MeshFilter>();
                meshFilter.sharedMesh = mesh;

                // Ground sampling for props/herds uses these colliders, so the
                // placement matches the interpolated runtime mesh (not just the
                // continuous noise height) and prefabs do not float or sink.
                MeshCollider meshCollider = tile.AddComponent<MeshCollider>();
                meshCollider.sharedMesh = mesh;

                MeshRenderer renderer = tile.AddComponent<MeshRenderer>();

                Material tileMaterial = new Material(previewBaseMaterial);
                tileMaterial.name = "PreviewTileMaterial_" + x + "_" + z;
                tileMaterial.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;
                generatedMaterials.Add(tileMaterial);

                int textureIndex = Invoke<int>(streamer, "GetFinalTextureIndex", coordinate);
                Invoke(streamer, "SetTileGroundMaps", tileMaterial, textureIndex);
                Invoke(streamer, "SetNeighborTextures", tileMaterial, coordinate);
                Invoke(streamer, "SetTileCliffMaps", tileMaterial, coordinate);

                renderer.sharedMaterial = tileMaterial;

                if (vegetationPrototypes != null)
                {
                    foreach (VegetationPrototype prototype in vegetationPrototypes)
                    {
                        TileVegetation.Attach(
                            tile, coordinate, PreviewTileSize,
                            generator, prototype, previewVegetationViewer,
                            verticesPerSide);
                    }
                }

                if (grassPrototypes != null)
                {
                    foreach (GrassPrototype prototype in grassPrototypes)
                    {
                        TileGrass.Attach(
                            tile, coordinate, PreviewTileSize,
                            generator, prototype, previewVegetationViewer,
                            verticesPerSide);
                    }
                }

                generatedTiles++;
            }
        }

        // Dense camera-anchored carpet around the preview viewer (same as game).
        if (grassPrototypes != null && grassPrototypes.Length > 0)
        {
            GameObject fieldGO = new GameObject("PreviewGrassField");
            fieldGO.transform.SetParent(previewRoot.transform, false);
            fieldGO.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;
            GrassField field = fieldGO.AddComponent<GrassField>();
            field.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;
            field.Initialize(generator, grassPrototypes, previewVegetationViewer,
                previewRoot.transform, PreviewTileSize, 70f, 2000, 250f,
                verticesPerSide);
        }

        previewGenerator = generator;
        Physics.SyncTransforms();
        SpawnPoiContent(generator, startX, startZ);

        if (draftHasWater)
            SpawnPreviewOcean(startX, startZ);

        FramePreview();
        SetStatus(
            "Generadas " + generatedTiles + " tiles de " + system.Planet
            + " con " + verticesPerSide + " vértices/lado. " + DescribeOverlays(streamer)
            + " " + DescribeVegetation(vegetationPrototypes, generatedTiles)
            + " " + DescribeGrass(grassPrototypes, generatedTiles)
            + " " + DescribePoiContent(),
            MessageType.Info);
    }

    // Instantiates the real PlanetPOIs.json prefabs (POIs are drawn by the
    // scene-view gizmos) on top of the preview terrain, using the same
    // swarm/herd layout, scale rules and ground clamping as the runtime.
    private void SpawnPreviewOcean(int startTileX, int startTileZ)
    {
        float size = gridSize * PreviewTileSize;
        float cx = (startTileX + gridSize / 2f) * PreviewTileSize;
        float cz = (startTileZ + gridSize / 2f) * PreviewTileSize;

        GameObject ocean = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ocean.name = "PreviewOcean";
        ocean.transform.SetParent(previewRoot.transform, false);
        ocean.transform.localPosition = new Vector3(cx, draftWaterLevel, cz);
        ocean.transform.localScale = new Vector3(size / 10f, 1f, size / 10f);
        SetPreviewHideFlags(ocean);
        Collider collider = ocean.GetComponent<Collider>();
        if (collider != null)
            DestroyImmediate(collider);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) lit = Shader.Find("Universal Render Pipeline/Unlit");
        if (lit == null) lit = Shader.Find("Unlit/Color");
        if (lit == null)
            return;

        Color tint = new Color(0.18f, 0.44f, 0.56f, 0.78f);
        if (!string.IsNullOrEmpty(draftWaterColor))
            ColorUtility.TryParseHtmlString(draftWaterColor, out tint);
        float opacity = Mathf.Clamp01(draftWaterOpacity <= 0f ? 0.78f : draftWaterOpacity);

        Material mat = new Material(lit);
        mat.name = "PreviewOceanMaterial";
        mat.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;
        mat.color = new Color(tint.r, tint.g, tint.b, opacity);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(tint.r, tint.g, tint.b, opacity));
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
        try
        {
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        catch { }
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        generatedMaterials.Add(mat);

        Renderer renderer = ocean.GetComponent<Renderer>();
        renderer.sharedMaterial = mat;
    }

    private void SpawnPoiContent(TerrainGenerator generator, int startTileX, int startTileZ)
    {
        previewHasPoiContent = false;
        previewPropsInside = 0;
        previewPropsOutside = 0;
        previewPropsRelaxed = 0;
        previewCreaturesInside = 0;
        previewCreaturesOutside = 0;

        if (draftLocation == null || !draftHasLocation)
            return;

        NormalizeLocationArrays(draftLocation);

        GameObject contentRoot = new GameObject("PoiProps");
        contentRoot.transform.SetParent(previewRoot.transform, false);
        contentRoot.transform.localPosition = Vector3.zero;
        contentRoot.transform.localRotation = Quaternion.identity;
        contentRoot.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;

        bool hasContent = draftLocation.pois.Length > 0
            || draftLocation.props.Length > 0
            || draftLocation.sites.Length > 0
            || draftLocation.creatures.Length > 0;
        previewHasPoiContent = hasContent;

        float minX = startTileX * PreviewTileSize;
        float maxX = minX + gridSize * PreviewTileSize;
        float minZ = startTileZ * PreviewTileSize;
        float maxZ = minZ + gridSize * PreviewTileSize;

        if (showProps)
        {
            int relaxedPlacements;
            List<string> placementWarnings;
            List<PlanetPropPlacement> placements = PlanetContentUtility.BuildPlacements(
                draftLocation, out relaxedPlacements, out placementWarnings);
            previewPropsRelaxed = relaxedPlacements;

            foreach (string warning in placementWarnings)
                Debug.LogWarning("[TerrainPreview] " + warning);

            foreach (PlanetPropPlacement placement in placements)
            {
                if (string.IsNullOrEmpty(placement.type))
                    continue;

                SpawnPropPreview(placement, contentRoot.transform, generator,
                    minX, maxX, minZ, maxZ);
            }
        }

        if (showCreatures)
        {
            foreach (PlanetPOICreature creature in draftLocation.creatures)
            {
                if (creature == null || creature.GetPrefabs().Length == 0)
                    continue;

                SpawnCreaturePreview(creature, contentRoot.transform, generator, minX, maxX, minZ, maxZ);
            }
        }
    }

    private void SpawnPropPreview(PlanetPropPlacement placement, Transform parent,
        TerrainGenerator generator, float minX, float maxX, float minZ, float maxZ)
    {
        PropType def = FindPropType(placement.type);
        string folder = def != null && !string.IsNullOrEmpty(def.folder)
            ? def.folder
            : "objects/vehicles/";
        string prefabName = def != null && !string.IsNullOrEmpty(def.prefab)
            ? def.prefab
            : placement.type;
        GameObject prefab = Resources.Load<GameObject>(folder + prefabName);

        if (prefab == null)
        {
            Debug.LogWarning("[TerrainPreview] Prop prefab not found: " + folder + prefabName);
            return;
        }

        bool inside = placement.x >= minX && placement.x <= maxX
            && placement.z >= minZ && placement.z <= maxZ;

        if (!inside)
        {
            previewPropsOutside++;
            return;
        }

        previewPropsInside++;
        Quaternion baseRotation = prefab.transform.localRotation;
        GameObject go = Instantiate(prefab);
        go.name = "PreviewProp_" + placement.type;
        go.transform.SetParent(parent, true);
        float groundY = SamplePreviewGround(generator, placement.x, placement.z);
        // Ocean worlds: no props on the seabed (mirrors runtime).
        if (draftHasWater && groundY < draftWaterLevel)
        {
            previewPropsInside--;
            previewPropsOutside++;
            DestroyImmediate(go);
            return;
        }
        go.transform.position = new Vector3(placement.x, groundY, placement.z);
        // Keep the prefab's own correction rotation (e.g. -90 on X). The
        // placement yaw is applied afterwards, on top of it.
        go.transform.localRotation = baseRotation;
        SetPreviewHideFlags(go);

        if (def != null && def.targetLength > 0f)
        {
            // Measure before yaw: otherwise a 45-degree prop gets a bigger
            // AABB and would be scaled differently from the same prop at 0.
            Bounds rawBounds = GetPreviewBounds(go);
            float longest = Mathf.Max(rawBounds.size.x, rawBounds.size.y, rawBounds.size.z);

            if (longest > 0.01f)
                go.transform.localScale *= def.targetLength / longest;
        }

        go.transform.localScale *= placement.scaleMul;
        Bounds bounds = GetPreviewBounds(go);
        float lift = groundY - bounds.min.y;
        go.transform.position += Vector3.up * lift;
        go.transform.localRotation = Quaternion.Euler(0f, placement.rotY, 0f) * baseRotation;
    }

    private void SpawnCreaturePreview(PlanetPOICreature creature, Transform parent,
        TerrainGenerator generator, float minX, float maxX, float minZ, float maxZ)
    {
        PlanetPOICreatureMember[] creatureTypes = creature != null ? creature.GetMembers() : new PlanetPOICreatureMember[0];
        List<GameObject> prefabs = new List<GameObject>();
        List<string> foundNames = new List<string>();
        int[] entryByType = new int[creatureTypes.Length];

        for (int t = 0; t < creatureTypes.Length; t++)
        {
            entryByType[t] = -1;
            PlanetPOICreatureMember type = creatureTypes[t];
            GameObject found = Resources.Load<GameObject>("objects/creatures/" + type.prefab);

            if (found == null)
            {
                Debug.LogWarning("[TerrainPreview] Creature prefab not found: objects/creatures/" + type.prefab);
                continue;
            }

            entryByType[t] = prefabs.Count;
            prefabs.Add(found);
            foundNames.Add(type.prefab);
        }

        if (prefabs.Count == 0)
            return;

        // Weighted roster with missing prefabs removed (mirrors runtime).
        List<int> spawnRoster = new List<int>();
        int[] weightedRoster = creature.GetSpawnRoster();

        foreach (int typeIndex in weightedRoster)
        {
            if (typeIndex >= 0 && typeIndex < entryByType.Length && entryByType[typeIndex] >= 0)
                spawnRoster.Add(entryByType[typeIndex]);
        }

        if (spawnRoster.Count == 0)
            return;

        System.Random rng = new System.Random(creature.seed);
        int min = Mathf.Max(1, creature.herdMin);
        int max = Mathf.Max(min, creature.herdMax);
        int count = min + rng.Next(max - min + 1);
        float herdRadius = Mathf.Max(creature.herdRadius, 1f);
        Vector3 home = new Vector3(creature.x, 0f, creature.z);
        System.Random layoutRng = new System.Random(creature.seed * 31 + 7);
        int startOffset = spawnRoster.Count > 1 ? rng.Next(spawnRoster.Count) : 0;

        for (int i = 0; i < count; i++)
        {
            double angle = layoutRng.NextDouble() * Mathf.PI * 2.0;
            double distance = herdRadius * Math.Sqrt((float)layoutRng.NextDouble());
            float px = home.x + (float)(Math.Cos(angle) * distance);
            float pz = home.z + (float)(Math.Sin(angle) * distance);

            bool inside = px >= minX && px <= maxX && pz >= minZ && pz <= maxZ;
            if (!inside)
            {
                previewCreaturesOutside++;
                continue;
            }

            int prefabIndex = spawnRoster[(startOffset + i) % spawnRoster.Count];
            GameObject prefab = prefabs[prefabIndex];
            string prefabName = foundNames[prefabIndex];
            Quaternion baseRotation = prefab.transform.localRotation;
            previewCreaturesInside++;
            float ground = SamplePreviewGround(generator, px, pz);
            // Ocean worlds: herds stay on dry land (mirrors runtime).
            if (draftHasWater && ground < draftWaterLevel)
            {
                previewCreaturesInside--;
                previewCreaturesOutside++;
                continue;
            }
            GameObject go = Instantiate(prefab);
            go.name = "PreviewCreature_" + prefabName + "_" + i;
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(px, ground, pz);
            go.transform.localRotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f) * baseRotation;
            PlanetCreatures.SnapToGround(go, ground);
            SetPreviewHideFlags(go);

            Animator animator = go.GetComponentInChildren<Animator>(true);

            if (poseCreatures && animator != null)
            {
                try
                {
                    if (animator.HasState(0, Animator.StringToHash("Unreal Take")))
                    {
                        animator.Play("Unreal Take", 0, (float)rng.NextDouble());
                        animator.Update(0f);
                    }
                    else
                    {
                        // Locomotion state machines (e.g. TuskenRaider):
                        // feed the herd pace and start mid-stride so the
                        // preview shows the walk instead of the bind pose.
                        float pace = Mathf.Max(creature.speed, 0.5f);
                        bool drove = false;

                        foreach (AnimatorControllerParameter p in animator.parameters)
                        {
                            if (p != null && p.name == "Speed")
                            {
                                animator.SetFloat("Speed", pace);
                                drove = true;
                            }
                            else if (p != null && p.name == "IsRunning")
                            {
                                animator.SetBool("IsRunning", creature.speed >= 4f);
                                drove = true;
                            }
                        }

                        if (drove)
                        {
                            float phase = (float)rng.NextDouble();

                            if (creature.speed >= 4f && animator.HasState(0, Animator.StringToHash("Run")))
                                animator.Play("Run", 0, phase);
                            else if (animator.HasState(0, Animator.StringToHash("Walk")))
                                animator.Play("Walk", 0, phase);

                            for (int k = 0; k < 5; k++)
                                animator.Update(0.1f);
                        }
                    }
                }
                catch (Exception)
                {
                    // Edit-mode posing is best-effort; the prefab still shows
                    // its bind pose when the controller can't be sampled.
                }
            }
        }
    }

    private float SamplePreviewHeight(TerrainGenerator generator, float x, float z)
    {
        return generator.GetHeightAtLocalPosition(Vector2Int.zero, new Vector3(x, 0f, z));
    }

    // Raycasts the generated preview tiles (the same mesh colliders the game
    // uses), falling back to the continuous noise height when there is no tile
    // under that spot. Props already placed are ignored by name.
    private float SamplePreviewGround(TerrainGenerator generator, float x, float z)
    {
        if (previewRoot != null)
        {
            Vector3 origin = new Vector3(x, 2000f, z);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 4000f, ~0,
                QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;

            foreach (RaycastHit hit in hits)
            {
                if (hit.transform == null
                    || !hit.transform.name.StartsWith("PreviewTile_", StringComparison.Ordinal))
                {
                    continue;
                }

                if (hit.point.y > best)
                    best = hit.point.y;
            }

            if (!float.IsNegativeInfinity(best))
                return best;
        }

        return SamplePreviewHeight(generator, x, z);
    }

    private static void SetPreviewHideFlags(GameObject go)
    {
        foreach (Transform child in go.GetComponentsInChildren<Transform>(true))
            child.gameObject.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontUnloadUnusedAsset;
    }

    private static Bounds GetPreviewBounds(GameObject go)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = new Bounds(go.transform.position, Vector3.zero);
        bool initialized = false;

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null)
                continue;

            if (!initialized)
            {
                bounds = renderer.bounds;
                initialized = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return bounds;
    }

    private static float GetCreatureGroundOffset(GameObject prefab)
    {
        SkinnedMeshRenderer[] renderers = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        bool found = false;
        float lowest = 0f;

        foreach (SkinnedMeshRenderer renderer in renderers)
        {
            if (renderer == null)
                continue;

            Vector3 min = renderer.transform.TransformPoint(renderer.localBounds.min);

            if (!found)
            {
                lowest = min.y;
                found = true;
            }
            else
            {
                lowest = Mathf.Min(lowest, min.y);
            }
        }

        if (found)
            return -lowest;

        MeshRenderer[] meshes = prefab.GetComponentsInChildren<MeshRenderer>(true);

        foreach (MeshRenderer renderer in meshes)
        {
            if (renderer == null)
                continue;

            MeshFilter filter = renderer.GetComponent<MeshFilter>();

            if (filter == null || filter.sharedMesh == null)
                continue;

            Vector3 min = renderer.transform.TransformPoint(filter.sharedMesh.bounds.min);

            if (!found)
            {
                lowest = min.y;
                found = true;
            }
            else
            {
                lowest = Mathf.Min(lowest, min.y);
            }
        }

        return found ? -lowest : 0.97f;
    }

    private PropType FindPropType(string prefabName)
    {
        if (propTypes == null || propTypes.propTypesData == null || string.IsNullOrEmpty(prefabName))
            return null;

        foreach (PropType def in propTypes.propTypesData)
        {
            if (def == null)
                continue;

            if (string.Equals(def.type, prefabName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(def.prefab, prefabName, StringComparison.OrdinalIgnoreCase))
            {
                return def;
            }
        }

        return null;
    }

    private string DescribePoiContent()
    {
        if (!draftHasLocation)
            return "POIs: sin entrada.";

        int pois = draftLocation != null && draftLocation.pois != null ? draftLocation.pois.Length : 0;
        int props = draftLocation != null && draftLocation.props != null ? draftLocation.props.Length : 0;
        int sites = draftLocation != null && draftLocation.sites != null ? draftLocation.sites.Length : 0;
        int herds = draftLocation != null && draftLocation.creatures != null ? draftLocation.creatures.Length : 0;

        string text = "POIs: " + pois + ", props: " + previewPropsInside
            + "/" + (previewPropsInside + previewPropsOutside)
            + " (" + props + " aislados, " + sites + " asentamientos), criaturas: "
            + previewCreaturesInside
            + "/" + (previewCreaturesInside + previewCreaturesOutside)
            + " (" + herds + " rebaños).";

        if (previewPropsOutside + previewCreaturesOutside > 0)
            text += " Fuera de la rejilla: " + (previewPropsOutside + previewCreaturesOutside)
                + ". Usa 'Ajustar rejilla a POIs, props y asentamientos'.";

        if (previewPropsRelaxed > 0)
            text += " Props con separación reducida: " + previewPropsRelaxed
                + " (no caben con ese radio/separación).";

        return text;
    }


    private static void ConfigureStreamer(TerrainStreamer streamer, StarSystem system)
    {
        streamer.seed = system.seed != 0 ? system.seed : 1138;
        streamer.planetName = system.Planet;
        streamer.terrainTextureType = GetTerrainTextureKeywords(system);
        streamer.maxTerrainHeight = 250f;
        streamer.tileRadiusInKilometres = 3f;
        streamer.outerTileRadiusInKilometres = 8f;
        streamer.plainsAmp = system.relief != null && system.relief.plainsAmp > 0f ? system.relief.plainsAmp : 25f;
        streamer.desertAmp = system.relief != null && system.relief.desertAmp > 0f ? system.relief.desertAmp : 90f;
        streamer.hillsAmp = system.relief != null && system.relief.hillsAmp > 0f ? system.relief.hillsAmp : 120f;
        streamer.mountAmp = system.relief != null && system.relief.mountAmp > 0f ? system.relief.mountAmp : 220f;
        streamer.plainsShare = system.relief != null && system.relief.plainsShare > 0f ? system.relief.plainsShare : 0.25f;
        streamer.desertShare = system.relief != null && system.relief.desertShare > 0f ? system.relief.desertShare : 0.25f;
        streamer.hillsShare = system.relief != null && system.relief.hillsShare > 0f ? system.relief.hillsShare : 0.25f;
        streamer.baseHeight = system.relief != null ? system.relief.baseHeight : 0f;
        streamer.waterEnabled = system.water != null && system.water.enabled;
        streamer.waterLevel = streamer.waterEnabled ? system.water.level : float.NegativeInfinity;
        streamer.waterColor = system.water != null && !string.IsNullOrEmpty(system.water.color) ? system.water.color : "#2E6F8E";
        streamer.waterOpacity = system.water != null && system.water.opacity > 0f ? system.water.opacity : 0.78f;

        CliffSettings cliffs = system.cliffs;
        if (cliffs != null && cliffs.enabled)
        {
            streamer.verticesPerSide = cliffs.verticesPerSide > 0 ? cliffs.verticesPerSide : 48;
            streamer.outerVerticesPerSide = cliffs.outerVerticesPerSide > 0 ? cliffs.outerVerticesPerSide : 32;
            streamer.tileRadiusInKilometres = cliffs.highDetailRadiusKm > 0f ? cliffs.highDetailRadiusKm : 5f;
            streamer.cliffsEnabled = true;
            streamer.cliffMesaHeight = cliffs.mesaHeight > 0f ? cliffs.mesaHeight : 60f;
            streamer.cliffMesaRoughness = cliffs.mesaRoughness > 0f ? cliffs.mesaRoughness : 25f;
            streamer.cliffEdgeWidth = cliffs.edgeWidth > 0f ? cliffs.edgeWidth : 0.02f;
            streamer.cliffCanyonDepth = cliffs.canyonDepth > 0f ? cliffs.canyonDepth : 55f;
            streamer.cliffCanyonWidth = cliffs.canyonWidth > 0f ? cliffs.canyonWidth : 0.06f;
            streamer.cliffStrength = cliffs.strength > 0f ? cliffs.strength : 1f;
            streamer.cliffCoverage = cliffs.coverage > 0f ? cliffs.coverage : 1f;
            streamer.cliffRegionFrequency = cliffs.regionFrequency > 0f ? cliffs.regionFrequency : 0.00012f;
            streamer.cliffRegionFeather = cliffs.regionFeather > 0f ? cliffs.regionFeather : 0.06f;
            streamer.cliffMaskThreshold = cliffs.maskThreshold > 0f ? cliffs.maskThreshold : 0.45f;
            streamer.cliffMaskFrequency = cliffs.maskFrequency > 0f ? cliffs.maskFrequency : 0.00045f;
            streamer.cliffSlopeStart = cliffs.slopeStart > 0f ? cliffs.slopeStart : 0.72f;
            streamer.cliffSlopeSoftness = cliffs.slopeSoftness > 0f ? cliffs.slopeSoftness : 0.15f;
            streamer.cliffTextureType = string.IsNullOrEmpty(cliffs.textureType)
                ? "cliff"
                : cliffs.textureType;
        }
        else
        {
            streamer.cliffsEnabled = false;
        }

        streamer.detailTextureType = system.detailTexture;
        if (system.detailTiling > 0f) streamer.detailTiling = system.detailTiling;
        if (system.detailStrength > 0f) streamer.detailStrength = system.detailStrength;
        if (system.detailNormalStrength > 0f) streamer.detailNormalStrength = system.detailNormalStrength;
        if (system.detailHeightScale > 0f) streamer.detailHeightScale = system.detailHeightScale;
        if (system.detailAOStrength > 0f) streamer.detailAOStrength = system.detailAOStrength;
        if (system.detailFadeDistance > 0f) streamer.detailFadeDistance = system.detailFadeDistance;
        streamer.overlayConfig = system.overlays;
        streamer.vegetationConfig = system.vegetation;
        streamer.grassConfig = system.grass;
        streamer.vegetationRadiusInKilometres = 8f;
    }

    private static void CopyGeneratorSettings(TerrainStreamer streamer, TerrainGenerator generator)
    {
        generator.plainsAmp = streamer.plainsAmp;
        generator.desertAmp = streamer.desertAmp;
        generator.hillsAmp = streamer.hillsAmp;
        generator.mountAmp = streamer.mountAmp;
        generator.plainsShare = streamer.plainsShare;
        generator.desertShare = streamer.desertShare;
        generator.hillsShare = streamer.hillsShare;
        generator.baseHeight = streamer.baseHeight;
        generator.waterLevel = streamer.waterEnabled ? streamer.waterLevel : float.NegativeInfinity;

        generator.cliffsEnabled = streamer.cliffsEnabled;
        generator.cliffMesaHeight = streamer.cliffMesaHeight;
        generator.cliffMesaRoughness = streamer.cliffMesaRoughness;
        generator.cliffEdgeWidth = streamer.cliffEdgeWidth;
        generator.cliffCanyonDepth = streamer.cliffCanyonDepth;
        generator.cliffCanyonWidth = streamer.cliffCanyonWidth;
        generator.cliffStrength = streamer.cliffStrength;
        generator.cliffCoverage = streamer.cliffCoverage;
        generator.cliffRegionFrequency = streamer.cliffRegionFrequency;
        generator.cliffRegionFeather = streamer.cliffRegionFeather;
        generator.cliffMaskThreshold = streamer.cliffMaskThreshold;
        generator.cliffMaskFrequency = streamer.cliffMaskFrequency;
    }

    private static string GetTerrainTextureKeywords(StarSystem system)
    {
        if (system != null && !string.IsNullOrEmpty(system.terrainTexture))
            return system.terrainTexture;

        string planetType = system != null ? system.planetType : null;
        if (!string.IsNullOrEmpty(planetType))
        {
            TextAsset asset = Resources.Load<TextAsset>(OGGetAddress.files + "PlanetTypes");
            if (asset != null)
            {
                PlanetTypes planetTypes = JsonUtility.FromJson<PlanetTypes>(asset.text);
                if (planetTypes != null && planetTypes.planetTypesData != null)
                {
                    foreach (PlanetType def in planetTypes.planetTypesData)
                    {
                        if (def != null
                            && string.Equals(def.planetType, planetType, StringComparison.OrdinalIgnoreCase)
                            && !string.IsNullOrEmpty(def.terrainTexture))
                        {
                            return def.terrainTexture;
                        }
                    }
                }
            }
        }

        return "sandy";
    }

    private void FramePreview()
    {
        if (previewRoot == null)
            return;
        Bounds bounds = new Bounds(previewRoot.transform.position, Vector3.zero);
        bool haveBounds = false;

        foreach (MeshRenderer renderer in previewRoot.GetComponentsInChildren<MeshRenderer>())
        {
            if (!haveBounds)
            {
                bounds = renderer.bounds;
                haveBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (!haveBounds)
            return;

        Vector3 focus = bounds.center;
        float distance = Mathf.Max(10f, bounds.extents.magnitude * 1.35f);
        bool framedPoiContent = false;

        // Props and herds are small compared to a 1-2 km patch, so frame their
        // actual positions instead of the whole terrain when they are shown.
        if (previewHasPoiContent && previewGenerator != null)
        {
            Vector3 contentFocus;
            float contentRadius;

            if (TryGetPoiContentFocus(out contentFocus, out contentRadius))
            {
                focus = contentFocus;
                distance = Mathf.Clamp(contentRadius * 2.4f, 90f, 1600f);
                framedPoiContent = true;
            }
        }

        // Bushes are 1-3 m tall and disappear at the distance needed to frame a
        // whole 1-2 km preview. When vegetation is enabled, frame the centre
        // tile up close so the instanced bushes can actually be inspected.
        if (!framedPoiContent && showVegetation && previewVegetationViewer != null)
        {
            focus = new Vector3(
                previewVegetationViewer.position.x,
                bounds.center.y,
                previewVegetationViewer.position.z);
            distance = 220f;
        }

        SceneView view = SceneView.lastActiveSceneView;
        if (view != null)
        {
            view.LookAt(focus, Quaternion.Euler(35f, 45f, 0f), distance);
            view.Repaint();
        }

        SceneView.RepaintAll();
    }

    private bool TryGetPoiContentFocus(out Vector3 focus, out float radius)
    {
        focus = Vector3.zero;
        radius = 0f;

        if (draftLocation == null || previewGenerator == null)
            return false;

        NormalizeLocationArrays(draftLocation);

        int startTileX = centerTileX - Mathf.FloorToInt(gridSize / 2f);
        int startTileZ = centerTileZ - Mathf.FloorToInt(gridSize / 2f);
        float gridMinX = startTileX * PreviewTileSize;
        float gridMinZ = startTileZ * PreviewTileSize;
        float gridMaxX = gridMinX + gridSize * PreviewTileSize;
        float gridMaxZ = gridMinZ + gridSize * PreviewTileSize;

        float minX = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float minZ = float.PositiveInfinity;
        float maxZ = float.NegativeInfinity;

        if (showPoiMarkers)
        {
            foreach (PlanetPOIEntry poi in draftLocation.pois)
            {
                if (poi == null || !IsInsideGrid(poi.x, poi.z, gridMinX, gridMaxX, gridMinZ, gridMaxZ))
                    continue;
                Accumulate(poi.x - poi.radius, poi.x + poi.radius,
                    poi.z - poi.radius, poi.z + poi.radius,
                    ref minX, ref maxX, ref minZ, ref maxZ);
            }
        }

        if (showProps)
        {
            foreach (PlanetPOIProp prop in draftLocation.props)
            {
                if (prop == null || !IsInsideGrid(prop.x, prop.z, gridMinX, gridMaxX, gridMinZ, gridMaxZ))
                    continue;
                float extent = Mathf.Max(prop.radius, 30f);
                Accumulate(prop.x - extent, prop.x + extent,
                    prop.z - extent, prop.z + extent,
                    ref minX, ref maxX, ref minZ, ref maxZ);
            }

            foreach (PlanetPOISite site in draftLocation.sites)
            {
                if (site == null || !IsInsideGrid(site.x, site.z,
                        gridMinX, gridMaxX, gridMinZ, gridMaxZ))
                {
                    continue;
                }

                float extent = Mathf.Max(site.radius, 30f);
                Accumulate(site.x - extent, site.x + extent,
                    site.z - extent, site.z + extent,
                    ref minX, ref maxX, ref minZ, ref maxZ);
            }
        }

        if (showCreatures)
        {
            foreach (PlanetPOICreature creature in draftLocation.creatures)
            {
                if (creature == null || !IsInsideGrid(creature.x, creature.z,
                        gridMinX, gridMaxX, gridMinZ, gridMaxZ))
                    continue;
                float extent = Mathf.Max(creature.wanderRadius, 40f);
                Accumulate(creature.x - extent, creature.x + extent,
                    creature.z - extent, creature.z + extent,
                    ref minX, ref maxX, ref minZ, ref maxZ);
            }
        }

        if (float.IsPositiveInfinity(minX))
            return false;

        float centerX = (minX + maxX) * 0.5f;
        float centerZ = (minZ + maxZ) * 0.5f;
        focus = new Vector3(centerX, SamplePreviewGround(previewGenerator, centerX, centerZ), centerZ);
        radius = Mathf.Max(maxX - minX, maxZ - minZ) * 0.5f;
        return true;
    }

    private static bool IsInsideGrid(float x, float z,
        float gridMinX, float gridMaxX, float gridMinZ, float gridMaxZ)
    {
        return x >= gridMinX && x <= gridMaxX && z >= gridMinZ && z <= gridMaxZ;
    }

    // POI/radius helpers drawn in the scene view, independent of the spawned
    // prefabs, so placement can be tuned even when a prefab fails to load.
    private void HandleSceneGui(SceneView view)
    {
        if (previewRoot == null || previewGenerator == null)
            return;

        if (showCalculatedRoute)
            DrawCalculatedRouteGizmos();

        if (!showPoiMarkers || draftLocation == null || !draftHasLocation)
            return;

        NormalizeLocationArrays(draftLocation);
        Color previousColor = Handles.color;

        foreach (PlanetPOIEntry poi in draftLocation.pois)
        {
            if (poi == null)
                continue;

            Vector3 position = new Vector3(
                poi.x,
                SamplePreviewGround(previewGenerator, poi.x, poi.z),
                poi.z);
            Handles.color = new Color(1f, 0.72f, 0.25f, 0.95f);
            Handles.DrawWireDisc(position, Vector3.up, Mathf.Max(poi.radius, 1f));
            Handles.DrawLine(position, position + Vector3.up * 750f);
            Handles.Label(position + Vector3.up * 770f,
                string.IsNullOrEmpty(poi.name) ? "POI" : poi.name);
        }

        foreach (PlanetPOIProp prop in draftLocation.props)
        {
            if (prop == null || prop.count <= 1 || prop.radius <= 0f)
                continue;

            string type = PlanetContentUtility.GetPropType(prop);
            Vector3 position = new Vector3(
                prop.x,
                SamplePreviewGround(previewGenerator, prop.x, prop.z),
                prop.z);
            Handles.color = new Color(0.35f, 0.8f, 1f, 0.9f);
            Handles.DrawWireDisc(position, Vector3.up, prop.radius);
            Handles.Label(position + Vector3.up * 40f, type + " x" + prop.count);
        }

        foreach (PlanetPOISite site in draftLocation.sites)
        {
            if (site == null)
                continue;

            Vector3 position = new Vector3(
                site.x,
                SamplePreviewGround(previewGenerator, site.x, site.z),
                site.z);
            Handles.color = new Color(0.9f, 0.55f, 1f, 0.9f);
            Handles.DrawWireDisc(position, Vector3.up, Mathf.Max(site.radius, 1f));
            Handles.Label(position + Vector3.up * 55f,
                (string.IsNullOrEmpty(site.name) ? "Asentamiento" : site.name)
                + " [" + PlanetContentUtility.NormalizeLayout(site.layout) + "]");
        }

        foreach (PlanetPOICreature creature in draftLocation.creatures)
        {
            if (creature == null)
                continue;

            Vector3 position = new Vector3(
                creature.x,
                SamplePreviewGround(previewGenerator, creature.x, creature.z),
                creature.z);
            Handles.color = new Color(0.45f, 1f, 0.55f, 0.85f);
            Handles.DrawWireDisc(position, Vector3.up, Mathf.Max(creature.herdRadius, 1f));
            Handles.color = new Color(0.45f, 1f, 0.55f, 0.35f);
            Handles.DrawWireDisc(position, Vector3.up, Mathf.Max(creature.wanderRadius, 1f));
            Handles.Label(position + Vector3.up * 30f, creature.GetDisplayName());
        }

        Handles.color = previousColor;
    }

    private void DrawCalculatedRouteGizmos()
    {
        TerrainStreamer streamer = previewRoot.GetComponent<TerrainStreamer>();
        if (streamer == null)
            return;

        Array overlays = GetField<Array>(streamer, "overlays");
        if (overlays == null)
            return;

        Color previousColor = Handles.color;

        foreach (object overlay in overlays)
        {
            if (overlay == null)
                continue;

            Type type = overlay.GetType();
            FieldInfo activeField = type.GetField("active", InstanceFlags);
            if (activeField == null || !(bool)activeField.GetValue(overlay))
                continue;

            Array segments = GetField<Array>(overlay, "segments");
            int count = GetField<int>(overlay, "segmentCount");
            if (segments == null || count <= 0)
                continue;

            string status = GetField<string>(overlay, "routeStatus");
            bool trimmed = !string.IsNullOrEmpty(status)
                && status.IndexOf("recort", StringComparison.OrdinalIgnoreCase) >= 0;

            Handles.color = trimmed
                ? new Color(1f, 0.45f, 0.2f, 0.95f)
                : new Color(0.25f, 1f, 0.55f, 0.9f);
            Vector3 labelPosition = Vector3.zero;

            for (int i = 0; i < count && i < segments.Length; i++)
            {
                Vector4 segment = (Vector4)segments.GetValue(i);
                Vector3 start = new Vector3(
                    segment.x,
                    SamplePreviewGround(previewGenerator, segment.x, segment.y) + 4f,
                    segment.y);
                Vector3 end = new Vector3(
                    segment.z,
                    SamplePreviewGround(previewGenerator, segment.z, segment.w) + 4f,
                    segment.w);

                Handles.DrawLine(start, end);

                if (i == 0)
                    labelPosition = (start + end) * 0.5f;
            }

            if (!string.IsNullOrEmpty(status))
                Handles.Label(labelPosition + Vector3.up * 22f, status);
        }

        Handles.color = previousColor;
    }

    private static string DescribeOverlays(TerrainStreamer streamer)
    {
        Array overlays = GetField<Array>(streamer, "overlays");
        if (overlays == null)
            return "Overlays: 0.";

        int active = 0;
        int segments = 0;
        string routeStatus = "";

        foreach (object overlay in overlays)
        {
            if (overlay == null)
                continue;

            Type type = overlay.GetType();
            FieldInfo activeField = type.GetField("active", InstanceFlags);
            if (activeField == null || !(bool)activeField.GetValue(overlay))
                continue;

            active++;
            FieldInfo vectorField = type.GetField("pE", InstanceFlags);
            if (vectorField != null)
                segments += Mathf.RoundToInt(((Vector4)vectorField.GetValue(overlay)).z);

            FieldInfo statusField = type.GetField("routeStatus", InstanceFlags);
            if (statusField != null)
            {
                string status = statusField.GetValue(overlay) as string;
                if (!string.IsNullOrEmpty(status))
                {
                    routeStatus = string.IsNullOrEmpty(routeStatus)
                        ? status
                        : routeStatus + " | " + status;
                }
            }
        }

        string result = "Overlays activos: " + active
            + " (" + segments + " segmentos de ruta).";

        return string.IsNullOrEmpty(routeStatus)
            ? result
            : result + " " + routeStatus;
    }

    private static string DescribeVegetation(VegetationPrototype[] prototypes, int tiles)
    {
        if (prototypes == null || prototypes.Length == 0)
            return "Vegetación: 0.";

        int instances = 0;
        foreach (VegetationPrototype prototype in prototypes)
        {
            if (prototype != null && prototype.settings != null)
                instances += Mathf.Max(0, prototype.settings.countPerTile) * tiles;
        }

        return "Vegetación: " + prototypes.Length + " tipo(s), ~" + instances + " instancias.";
    }

    private static string DescribeGrass(GrassPrototype[] prototypes, int tiles)
    {
        if (prototypes == null || prototypes.Length == 0)
            return "Hierba: 0.";

        int instances = 0;
        int field = 0;
        foreach (GrassPrototype prototype in prototypes)
        {
            if (prototype != null && prototype.settings != null)
            {
                instances += Mathf.Max(0, prototype.settings.countPerTile) * tiles;
                int per = prototype.settings.fieldCount > 0
                    ? prototype.settings.fieldCount
                    : Mathf.Max(0, prototype.settings.countPerTile);
                field += per;
            }
        }

        return "Hierba: " + prototypes.Length + " tipo(s), ~" + instances
            + " matas/tile + campo denso ~" + field + ".";
    }

    private void CleanupPreview()
    {
        if (previewRoot != null)
        {
            TerrainStreamer streamer = previewRoot.GetComponent<TerrainStreamer>();
            if (streamer != null)
            {
                Dictionary<Vector2Int, GameObject> loaded =
                    GetField<Dictionary<Vector2Int, GameObject>>(streamer, "loadedTiles");
                if (loaded != null)
                    loaded.Clear();
                SetField(streamer, "sharedOuterMaterial", null);
            }

            DestroyImmediate(previewRoot);
            previewRoot = null;
            previewVegetationViewer = null;
        }

        previewGenerator = null;
        previewHasPoiContent = false;
        previewPropsInside = 0;
        previewPropsOutside = 0;
        previewPropsRelaxed = 0;
        previewCreaturesInside = 0;
        previewCreaturesOutside = 0;

        foreach (Mesh mesh in generatedMeshes)
        {
            if (mesh != null)
                DestroyImmediate(mesh);
        }
        generatedMeshes.Clear();

        foreach (Material material in generatedMaterials)
        {
            if (material != null)
                DestroyImmediate(material);
        }
        generatedMaterials.Clear();
    }

    [Serializable]
    private class OverlayArray
    {
        public TerrainOverlay[] items;
    }

    [Serializable]
    private class VegetationArray
    {
        public VegetationSettings[] items;
    }

    [Serializable]
    private class GrassArray
    {
        public GrassSettings[] items;
    }

    private void SyncDraftIfNeeded(bool force = false)
    {
        if (!force
            && string.Equals(draftPlanet, selectedPlanet, StringComparison.OrdinalIgnoreCase)
            && draftOverlays != null)
        {
            return;
        }

        StarSystem system = FindSelectedSystem();
        draftPlanet = selectedPlanet ?? "";

        if (system == null)
        {
            draftPlanetType = "";
            draftSeed = 1138;
            draftTerrainTexture = "";
            draftDetailTexture = "";
            draftSkybox = "";
            draftWeatherType = "clear";
            draftWeatherIntensity = 0.5f;
            draftWeatherSeed = 0;
            draftWeatherAuto = false;
            draftWeatherDeterministic = false;
            draftWeatherChangeSeconds = 0f;
            draftWeatherOptions = new WeatherOption[0];
            draftTimeOfDayMode = "fixed";
            draftTimeOfDay = 0.5f;
            draftDayLengthSeconds = 600f;
            draftTimeSeed = 0;
            draftX = 0f;
            draftY = 0f;
            draftZ = 0f;
            draftSectorRadius = 0f;
            draftRegion = "";
            draftSector = "";
            draftGrid = "";
            draftSystem = "";
            draftSystemNumber = 0;
            draftSystemSunType = "";
            draftPlanetPrefab = "";
            draftFaction = "";
            draftPlanetDistance = 0f;
            draftHasLandingDust = false;
            draftLandingDustFromJson = false;
            draftLandingDust = new LandingDustSettings();
            draftCloudCoverage = 0f;
            draftCloudOpacity = 0f;
            draftCloudTint = "";
            draftCloudAltitude = 0f;
            draftCloudThickness = 0f;
            draftCloudPuffs = 0;
            draftCloudWhiteout = 0f;
            draftSuns = new List<StarSystemSun>();
            draftHasRelief = false;
            draftReliefFromJson = false;
            draftReliefPlainsAmp = 25f;
            draftReliefDesertAmp = 90f;
            draftReliefHillsAmp = 120f;
            draftReliefMountAmp = 220f;
            draftReliefPlainsShare = 0.25f;
            draftReliefDesertShare = 0.25f;
            draftReliefHillsShare = 0.25f;
            draftReliefBaseHeight = 0f;
            draftHasWater = false;
            draftWaterLevel = 0f;
            draftWaterColor = "#2E6F8E";
            draftWaterOpacity = 0.78f;
            draftHasCliffs = false;
            draftCliffsFromJson = false;
            draftCliffs = new CliffSettings();
            draftOverlays = new TerrainOverlay[0];
            draftVegetation = new VegetationSettings[0];
            draftGrass = new GrassSettings[0];
        }
        else
        {
            draftPlanetType = system.planetType ?? "";
            draftSeed = system.seed;
            draftTerrainTexture = system.terrainTexture ?? "";
            draftDetailTexture = system.detailTexture ?? "";
            draftDetailTiling = system.detailTiling;
            draftDetailStrength = system.detailStrength;
            draftDetailNormalStrength = system.detailNormalStrength;
            draftDetailHeightScale = system.detailHeightScale;
            draftDetailAOStrength = system.detailAOStrength;
            draftDetailFadeDistance = system.detailFadeDistance;
            draftSkybox = system.skybox ?? "";
            draftWeatherType = string.IsNullOrEmpty(system.weatherType) ? "clear" : system.weatherType;
            draftWeatherIntensity = system.weatherIntensity > 0f ? system.weatherIntensity : 0.5f;
            draftWeatherSeed = system.weatherSeed;
            draftWeatherAuto = system.weatherAuto;
            draftWeatherDeterministic = system.weatherDeterministic;
            draftWeatherChangeSeconds = system.weatherChangeSeconds;
            draftWeatherOptions = system.weatherOptions != null ? CloneWeatherOptions(system.weatherOptions) : new WeatherOption[0];
            draftTimeOfDayMode = string.IsNullOrEmpty(system.timeOfDayMode) ? "fixed" : system.timeOfDayMode;
            draftTimeOfDay = system.timeOfDay > 0f ? system.timeOfDay : 0.5f;
            draftDayLengthSeconds = system.dayLengthSeconds > 0f ? system.dayLengthSeconds : 600f;
            draftTimeSeed = system.timeSeed;
            draftX = system.X;
            draftY = system.Y;
            draftZ = system.Z;
            draftSectorRadius = system.sectorRadius;
            draftRegion = system.Region ?? "";
            draftSector = system.Sector ?? "";
            draftGrid = system.Grid ?? "";
            draftSystem = system.System ?? "";
            draftSystemNumber = system.SystemNumber;
            draftSystemSunType = system.SystemSunType ?? "";
            draftPlanetPrefab = system.planetPrefab ?? "";
            draftFaction = system.faction ?? "";
            draftPlanetDistance = system.planetDistance;
            draftHasLandingDust = system.landingDust != null;
            draftLandingDustFromJson = draftHasLandingDust;
            draftLandingDust = draftHasLandingDust ? CloneLandingDust(system.landingDust) : new LandingDustSettings();
            draftCloudCoverage = system.cloudCoverage;
            draftCloudOpacity = system.cloudOpacity;
            draftCloudTint = system.cloudTint ?? "";
            draftCloudAltitude = system.cloudAltitude;
            draftCloudThickness = system.cloudThickness;
            draftCloudPuffs = system.cloudPuffs;
            draftCloudWhiteout = system.cloudWhiteout;
            draftSuns = CloneSuns(system.suns);
            draftHasRelief = system.relief != null;
            draftReliefFromJson = draftHasRelief;
            draftReliefPlainsAmp = system.relief != null && system.relief.plainsAmp > 0f ? system.relief.plainsAmp : 25f;
            draftReliefDesertAmp = system.relief != null && system.relief.desertAmp > 0f ? system.relief.desertAmp : 90f;
            draftReliefHillsAmp = system.relief != null && system.relief.hillsAmp > 0f ? system.relief.hillsAmp : 120f;
            draftReliefMountAmp = system.relief != null && system.relief.mountAmp > 0f ? system.relief.mountAmp : 220f;
            draftReliefPlainsShare = system.relief != null && system.relief.plainsShare > 0f ? system.relief.plainsShare : 0.25f;
            draftReliefDesertShare = system.relief != null && system.relief.desertShare > 0f ? system.relief.desertShare : 0.25f;
            draftReliefHillsShare = system.relief != null && system.relief.hillsShare > 0f ? system.relief.hillsShare : 0.25f;
            draftReliefBaseHeight = system.relief != null ? system.relief.baseHeight : 0f;
            draftHasWater = system.water != null && system.water.enabled;
            draftWaterLevel = system.water != null ? system.water.level : 0f;
            draftWaterColor = system.water != null && !string.IsNullOrEmpty(system.water.color) ? system.water.color : "#2E6F8E";
            draftWaterOpacity = system.water != null && system.water.opacity > 0f ? system.water.opacity : 0.78f;
            draftHasCliffs = system.cliffs != null;
            draftCliffsFromJson = draftHasCliffs;
            draftCliffs = draftHasCliffs ? CloneCliffs(system.cliffs) : new CliffSettings();
            draftOverlays = CloneOverlays(system.overlays);
            draftVegetation = CloneVegetation(system.vegetation);
            draftGrass = CloneGrass(system.grass);
        }

        if (overlayFoldouts == null || overlayFoldouts.Length < 3)
            overlayFoldouts = new bool[3];

        SyncPoiDraftIfNeeded(force);
    }

    private void SyncPoiDraftIfNeeded(bool force = false)
    {
        if (!force
            && draftLocation != null
            && string.Equals(draftLocationPlanet, selectedPlanet, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        draftLocationPlanet = selectedPlanet ?? "";
        PlanetPOILocation location = FindSelectedLocation();

        if (location == null)
        {
            draftHasLocation = false;
            draftLocation = new PlanetPOILocation
            {
                planet = draftLocationPlanet,
                pois = new PlanetPOIEntry[0],
                props = new PlanetPOIProp[0],
                sites = new PlanetPOISite[0],
                creatures = new PlanetPOICreature[0]
            };
        }
        else
        {
            draftHasLocation = true;
            draftLocation = CloneLocation(location);
            draftLocation.planet = draftLocationPlanet;
        }

        NormalizeLocationArrays(draftLocation);
    }

    private static PlanetPOILocation CloneLocation(PlanetPOILocation source)
    {
        if (source == null)
            return new PlanetPOILocation();

        PlanetPOILocation copy = JsonUtility.FromJson<PlanetPOILocation>(JsonUtility.ToJson(source));
        return copy ?? new PlanetPOILocation();
    }

    private StarSystem BuildDraftSystem()
    {
        if (string.IsNullOrEmpty(selectedPlanet))
            return null;

        return new StarSystem
        {
            Planet = selectedPlanet,
            planetType = draftPlanetType,
            seed = draftSeed,
            X = draftX,
            Y = draftY,
            Z = draftZ,
            sectorRadius = draftSectorRadius,
            Region = draftRegion,
            Sector = draftSector,
            Grid = draftGrid,
            System = draftSystem,
            SystemNumber = draftSystemNumber,
            SystemSunType = draftSystemSunType,
            planetPrefab = draftPlanetPrefab,
            faction = draftFaction,
            planetDistance = draftPlanetDistance,
            terrainTexture = draftTerrainTexture,
            detailTexture = draftDetailTexture,
            detailTiling = draftDetailTiling,
            detailStrength = draftDetailStrength,
            detailNormalStrength = draftDetailNormalStrength,
            detailHeightScale = draftDetailHeightScale,
            detailAOStrength = draftDetailAOStrength,
            detailFadeDistance = draftDetailFadeDistance,
            skybox = draftSkybox,
            weatherType = draftWeatherType,
            weatherIntensity = draftWeatherIntensity,
            weatherSeed = draftWeatherSeed,
            weatherAuto = draftWeatherAuto,
            weatherDeterministic = draftWeatherDeterministic,
            weatherChangeSeconds = draftWeatherChangeSeconds,
            weatherOptions = CloneWeatherOptions(draftWeatherOptions),
            timeOfDayMode = draftTimeOfDayMode,
            timeOfDay = draftTimeOfDay,
            dayLengthSeconds = draftDayLengthSeconds,
            timeSeed = draftTimeSeed,
            cloudCoverage = draftCloudCoverage,
            cloudOpacity = draftCloudOpacity,
            cloudTint = draftCloudTint,
            cloudAltitude = draftCloudAltitude,
            cloudThickness = draftCloudThickness,
            cloudPuffs = draftCloudPuffs,
            cloudWhiteout = draftCloudWhiteout,
            suns = CloneSuns(draftSuns),
            relief = draftHasRelief ? new ReliefSettings
            {
                plainsAmp = draftReliefPlainsAmp,
                desertAmp = draftReliefDesertAmp,
                hillsAmp = draftReliefHillsAmp,
                mountAmp = draftReliefMountAmp,
                plainsShare = draftReliefPlainsShare,
                desertShare = draftReliefDesertShare,
                hillsShare = draftReliefHillsShare,
                baseHeight = draftReliefBaseHeight
            } : null,
            water = new WaterSettings
            {
                enabled = draftHasWater,
                level = draftWaterLevel,
                color = draftWaterColor,
                opacity = draftWaterOpacity
            },
            landingDust = draftHasLandingDust ? CloneLandingDust(draftLandingDust) : null,
            cliffs = draftHasCliffs ? CloneCliffs(draftCliffs) : null,
            overlays = CloneOverlays(draftOverlays),
            vegetation = CloneVegetation(draftVegetation),
            grass = CloneGrass(draftGrass)
        };
    }

    private static CliffSettings CloneCliffs(CliffSettings source)
    {
        if (source == null)
            return new CliffSettings();

        CliffSettings copy = JsonUtility.FromJson<CliffSettings>(JsonUtility.ToJson(source));
        return copy ?? new CliffSettings();
    }

    private static TerrainOverlay[] CloneOverlays(TerrainOverlay[] source)
    {
        if (source == null)
            return new TerrainOverlay[0];

        OverlayArray wrapper = JsonUtility.FromJson<OverlayArray>(
            JsonUtility.ToJson(new OverlayArray { items = source }));

        return wrapper != null && wrapper.items != null ? wrapper.items : new TerrainOverlay[0];
    }

    private static VegetationSettings[] CloneVegetation(VegetationSettings[] source)
    {
        if (source == null)
            return new VegetationSettings[0];

        VegetationArray wrapper = JsonUtility.FromJson<VegetationArray>(
            JsonUtility.ToJson(new VegetationArray { items = source }));

        return wrapper != null && wrapper.items != null
            ? wrapper.items
            : new VegetationSettings[0];
    }

    private static GrassSettings[] CloneGrass(GrassSettings[] source)
    {
        if (source == null)
            return new GrassSettings[0];

        GrassArray wrapper = JsonUtility.FromJson<GrassArray>(
            JsonUtility.ToJson(new GrassArray { items = source }));

        return wrapper != null && wrapper.items != null
            ? wrapper.items
            : new GrassSettings[0];
    }

    private static WeatherOption[] CloneWeatherOptions(WeatherOption[] source)
    {
        if (source == null)
            return new WeatherOption[0];
        WeatherOption[] copy = new WeatherOption[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] == null) { copy[i] = null; continue; }
            copy[i] = new WeatherOption { type = WeatherKindToJson(ParseWeatherKind(source[i].type)), weight = source[i].weight, intensity = source[i].intensity };
        }
        return copy;
    }

    // Weather type as enum in the editor, string in JSON (JsonUtility parses
    // enums as int, so WeatherOption.type stays string for compat). Canonical
    // JSON form is lowercase ("clear", "sandstorm"...); legacy aliases
    // ("tormenta", "tormenta de arena") map to sandstorm on load/save.
    private static PlanetWeatherController.WeatherType ParseWeatherKind(string s)
    {
        switch ((s ?? "clear").Trim().ToLowerInvariant())
        {
            case "sunny": return PlanetWeatherController.WeatherType.Sunny;
            case "cloudy": return PlanetWeatherController.WeatherType.Cloudy;
            case "rain": return PlanetWeatherController.WeatherType.Rain;
            case "snow": return PlanetWeatherController.WeatherType.Snow;
            case "sandstorm":
            case "tormenta":
            case "tormenta de arena":
                return PlanetWeatherController.WeatherType.Sandstorm;
            default: return PlanetWeatherController.WeatherType.Clear;
        }
    }

    private static string WeatherKindToJson(PlanetWeatherController.WeatherType kind)
    {
        return kind.ToString().ToLowerInvariant();
    }

    private static LandingDustSettings CloneLandingDust(LandingDustSettings source)
    {
        if (source == null)
            return new LandingDustSettings();

        LandingDustSettings copy = JsonUtility.FromJson<LandingDustSettings>(JsonUtility.ToJson(source));
        return copy ?? new LandingDustSettings();
    }

    private static List<StarSystemSun> CloneSuns(List<StarSystemSun> source)
    {
        List<StarSystemSun> copy = new List<StarSystemSun>();
        if (source == null)
            return copy;
        foreach (StarSystemSun sun in source)
        {
            if (sun == null) continue;
            copy.Add(new StarSystemSun
            {
                sunType = sun.sunType,
                angle = sun.angle,
                distance = sun.distance,
                scale = sun.scale
            });
        }
        return copy;
    }

    private void RemoveOverlayAt(int index)
    {
        if (draftOverlays == null || index < 0 || index >= draftOverlays.Length)
            return;

        List<TerrainOverlay> list = new List<TerrainOverlay>(draftOverlays);
        list.RemoveAt(index);
        draftOverlays = list.ToArray();

        if (overlayFoldouts == null || index >= overlayFoldouts.Length)
            return;

        for (int i = index; i < overlayFoldouts.Length - 1; i++)
            overlayFoldouts[i] = overlayFoldouts[i + 1];
        overlayFoldouts[overlayFoldouts.Length - 1] = false;
    }

    private static int ModeToIndex(string mode)
    {
        int index = Array.FindIndex(OverlayModes,
            candidate => string.Equals(candidate, mode, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? 0 : index;
    }

    private static readonly string[] OverlayTextureSuffixes =
        { "_disp", "_height", "_normal", "_occlusion", "_ao", "_d", "_n", "_h", "_r" };

    private static Texture2D ResolveOverlayTexture(string baseName)
    {
        if (string.IsNullOrWhiteSpace(baseName))
            return null;

        string clean = baseName.Trim();
        string lower = clean.ToLowerInvariant();
        foreach (string suffix in OverlayTextureSuffixes)
        {
            if (lower.EndsWith(suffix))
            {
                clean = clean.Substring(0, clean.Length - suffix.Length);
                break;
            }
        }

        if (string.IsNullOrEmpty(clean))
            return null;

        Texture2D fromResources = Resources.Load<Texture2D>("objects/terrain/textures/" + clean + "_d");
        if (fromResources != null)
            return fromResources;

        Texture2D exact = Resources.Load<Texture2D>("objects/terrain/textures/" + clean);
        if (exact != null)
            return exact;

#if UNITY_EDITOR
        string[] guids = AssetDatabase.FindAssets(clean + "_d t:Texture2D",
            new[] { "Assets/Resources/objects/terrain/textures" });
        if (guids != null && guids.Length > 0)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            Texture2D fromDb = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (fromDb != null)
                return fromDb;
        }
#endif
        return null;
    }

    private static string OverlayBaseNameFromTexture(Texture2D texture)
    {
        if (texture == null)
            return "";

        string assetName = texture.name ?? "";
#if UNITY_EDITOR
        string path = AssetDatabase.GetAssetPath(texture);
        if (!string.IsNullOrEmpty(path))
        {
            string file = Path.GetFileNameWithoutExtension(path);
            if (!string.IsNullOrEmpty(file))
                assetName = file;
        }
#endif
        string lower = assetName.ToLowerInvariant();
        foreach (string suffix in OverlayTextureSuffixes)
        {
            if (lower.EndsWith(suffix))
                return assetName.Substring(0, assetName.Length - suffix.Length);
        }

        return assetName;
    }

    private void ApplyConfigToJson()
    {
        SyncDraftIfNeeded();

        if (string.IsNullOrEmpty(selectedPlanet))
        {
            SetStatus("Selecciona un planeta válido.", MessageType.Warning);
            return;
        }

        try
        {
            string path = GetStarSystemsPath();
            if (!File.Exists(path))
            {
                SetStatus("No se encontró " + path, MessageType.Error);
                return;
            }

            string json = File.ReadAllText(path);
            int objectStart;
            int objectEnd;
            if (!TryFindPlanetObject(json, selectedPlanet, out objectStart, out objectEnd))
            {
                SetStatus("No se encontró el objeto del planeta '" + selectedPlanet + "' en el JSON.", MessageType.Error);
                return;
            }

            // Strict split: StarSystems.json keeps ONLY the 14 identity fields.
            string planetObject = json.Substring(objectStart, objectEnd - objectStart + 1);
            string nl = json.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";

            planetObject = ReplaceJsonField(planetObject, "seed",
                draftSeed.ToString(CultureInfo.InvariantCulture),
                GetFieldIndent(planetObject, "seed", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "planetType",
                JsonString(draftPlanetType),
                GetFieldIndent(planetObject, "planetType", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "X",
                draftX.ToString(CultureInfo.InvariantCulture),
                GetFieldIndent(planetObject, "X", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "Y",
                draftY.ToString(CultureInfo.InvariantCulture),
                GetFieldIndent(planetObject, "Y", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "Z",
                draftZ.ToString(CultureInfo.InvariantCulture),
                GetFieldIndent(planetObject, "Z", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "sectorRadius",
                draftSectorRadius.ToString(CultureInfo.InvariantCulture),
                GetFieldIndent(planetObject, "sectorRadius", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "Region",
                JsonString(draftRegion),
                GetFieldIndent(planetObject, "Region", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "Sector",
                JsonString(draftSector),
                GetFieldIndent(planetObject, "Sector", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "Grid",
                JsonString(draftGrid),
                GetFieldIndent(planetObject, "Grid", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "System",
                JsonString(draftSystem),
                GetFieldIndent(planetObject, "System", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "SystemNumber",
                draftSystemNumber.ToString(CultureInfo.InvariantCulture),
                GetFieldIndent(planetObject, "SystemNumber", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "SystemSunType",
                JsonString(draftSystemSunType),
                GetFieldIndent(planetObject, "SystemSunType", nl), nl);

            planetObject = ReplaceJsonField(planetObject, "faction",
                JsonString(draftFaction),
                GetFieldIndent(planetObject, "faction", nl), nl);

            string updated = json.Substring(0, objectStart)
                + planetObject
                + json.Substring(objectEnd + 1);

            File.WriteAllText(path, updated);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            // Terrain + galaxy extras go to terrainData/<Planet>.json.
            // Targeted edit: footsteps, hyperrouteStops and any other field
            // not edited here are preserved as-is.
            WriteTerrainDataFile();

            // Reload StarSystems.json without discarding unsaved POI edits.
            PlanetPOILocation savedLocation = draftLocation;
            bool savedHasLocation = draftHasLocation;
            string savedLocationPlanet = draftLocationPlanet;

            LoadData();

            draftLocation = savedLocation;
            draftHasLocation = savedHasLocation;
            draftLocationPlanet = savedLocationPlanet;

            CancelLiveRefresh();

            if (regenerateAfterApply)
                GeneratePreview(null);

            SetStatus("Configuración de " + selectedPlanet
                + " guardada en StarSystems.json + terrainData/" + selectedPlanet + ".json.",
                MessageType.Info);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SetStatus("No se pudo guardar el JSON: " + exception.Message, MessageType.Error);
        }
    }

    // Writes every non-identity draft field to
    // Assets/Resources/files/terrainData/<Planet>.json, creating the file
    // when the planet has no overrides yet. Existing fields that this window
    // does not edit (footsteps, hyperrouteStops...) are left untouched.
    private void WriteTerrainDataFile()
    {
        string terrainPath = PlanetTerrainData.AssetPath(selectedPlanet);
        string directory = Path.GetDirectoryName(terrainPath);

        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            Directory.CreateDirectory(directory);

        string terrainObject = File.Exists(terrainPath)
            ? File.ReadAllText(terrainPath)
            : "{\n  \"Planet\": " + JsonString(selectedPlanet) + "\n}";
        string nl = terrainObject.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";

        terrainObject = ReplaceJsonField(terrainObject, "Planet",
            JsonString(selectedPlanet),
            GetFieldIndent(terrainObject, "Planet", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "planetPrefab",
            JsonString(draftPlanetPrefab),
            GetFieldIndent(terrainObject, "planetPrefab", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "planetDistance",
            draftPlanetDistance.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "planetDistance", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "terrainTexture",
            JsonString(draftTerrainTexture),
            GetFieldIndent(terrainObject, "terrainTexture", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "detailTexture",
            JsonString(draftDetailTexture),
            GetFieldIndent(terrainObject, "detailTexture", nl) ?? "  ", nl);
        string detailIndent = GetFieldIndent(terrainObject, "detailTexture", nl) ?? "  ";
        terrainObject = ReplaceJsonField(terrainObject, "detailTiling",
            Num(draftDetailTiling), detailIndent, nl);
        terrainObject = ReplaceJsonField(terrainObject, "detailStrength",
            Num(draftDetailStrength), detailIndent, nl);
        terrainObject = ReplaceJsonField(terrainObject, "detailNormalStrength",
            Num(draftDetailNormalStrength), detailIndent, nl);
        terrainObject = ReplaceJsonField(terrainObject, "detailHeightScale",
            Num(draftDetailHeightScale), detailIndent, nl);
        terrainObject = ReplaceJsonField(terrainObject, "detailAOStrength",
            Num(draftDetailAOStrength), detailIndent, nl);
        terrainObject = ReplaceJsonField(terrainObject, "detailFadeDistance",
            Num(draftDetailFadeDistance), detailIndent, nl);

        terrainObject = ReplaceJsonField(terrainObject, "skybox",
            JsonString(draftSkybox),
            GetFieldIndent(terrainObject, "skybox", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "cloudCoverage",
            draftCloudCoverage.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "cloudCoverage", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "cloudOpacity",
            draftCloudOpacity.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "cloudOpacity", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "cloudTint",
            JsonString(draftCloudTint),
            GetFieldIndent(terrainObject, "cloudTint", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "cloudAltitude",
            draftCloudAltitude.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "cloudAltitude", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "cloudThickness",
            draftCloudThickness.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "cloudThickness", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "cloudPuffs",
            draftCloudPuffs.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "cloudPuffs", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "cloudWhiteout",
            draftCloudWhiteout.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "cloudWhiteout", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "suns",
            SerializeSuns(draftSuns, GetFieldIndent(terrainObject, "suns", nl) ?? "  ", nl),
            GetFieldIndent(terrainObject, "suns", nl) ?? "  ", nl);

        if (draftHasRelief)
        {
            ReliefSettings reliefToSave = new ReliefSettings
            {
                plainsAmp = draftReliefPlainsAmp,
                desertAmp = draftReliefDesertAmp,
                hillsAmp = draftReliefHillsAmp,
                mountAmp = draftReliefMountAmp,
                plainsShare = draftReliefPlainsShare,
                desertShare = draftReliefDesertShare,
                hillsShare = draftReliefHillsShare,
                baseHeight = draftReliefBaseHeight
            };
            string reliefIndent = GetFieldIndent(terrainObject, "relief", nl) ?? "  ";
            terrainObject = ReplaceJsonField(terrainObject, "relief",
                SerializeRelief(reliefToSave, reliefIndent, nl), reliefIndent, nl);
        }
        else if (draftReliefFromJson)
        {
            terrainObject = ReplaceJsonField(terrainObject, "relief",
                "null", GetFieldIndent(terrainObject, "relief", nl) ?? "  ", nl);
        }

        {
            WaterSettings waterToSave = new WaterSettings
            {
                enabled = draftHasWater,
                level = draftWaterLevel,
                color = draftWaterColor,
                opacity = draftWaterOpacity
            };
            string waterIndent = GetFieldIndent(terrainObject, "water", nl) ?? "  ";
            terrainObject = ReplaceJsonField(terrainObject, "water",
                SerializeWater(waterToSave, waterIndent, nl), waterIndent, nl);
        }

        if ((draftHasLandingDust || draftLandingDustFromJson) && draftLandingDust != null)
        {
            string dustIndent = GetFieldIndent(terrainObject, "landingDust", nl) ?? "  ";
            terrainObject = ReplaceJsonField(terrainObject, "landingDust",
                SerializeLandingDust(draftLandingDust, dustIndent, nl), dustIndent, nl);
        }

        terrainObject = ReplaceJsonField(terrainObject, "weatherType",
            JsonString(draftWeatherType),
            GetFieldIndent(terrainObject, "weatherType", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "weatherIntensity",
            draftWeatherIntensity.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "weatherIntensity", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "weatherSeed",
            draftWeatherSeed.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "weatherSeed", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "weatherAuto",
            draftWeatherAuto ? "true" : "false",
            GetFieldIndent(terrainObject, "weatherAuto", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "weatherDeterministic",
            draftWeatherDeterministic ? "true" : "false",
            GetFieldIndent(terrainObject, "weatherDeterministic", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "weatherChangeSeconds",
            draftWeatherChangeSeconds.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "weatherChangeSeconds", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "weatherOptions",
            SerializeWeatherOptions(draftWeatherOptions, GetFieldIndent(terrainObject, "weatherOptions", nl) ?? "  ", nl),
            GetFieldIndent(terrainObject, "weatherOptions", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "timeOfDayMode",
            JsonString(draftTimeOfDayMode),
            GetFieldIndent(terrainObject, "timeOfDayMode", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "timeOfDay",
            draftTimeOfDay.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "timeOfDayMode", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "dayLengthSeconds",
            draftDayLengthSeconds.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "dayLengthSeconds", nl) ?? "  ", nl);

        terrainObject = ReplaceJsonField(terrainObject, "timeSeed",
            draftTimeSeed.ToString(CultureInfo.InvariantCulture),
            GetFieldIndent(terrainObject, "timeSeed", nl) ?? "  ", nl);

        if ((draftHasCliffs || draftCliffsFromJson) && draftCliffs != null)
        {
            string cliffIndent = GetFieldIndent(terrainObject, "cliffs", nl) ?? "  ";
            terrainObject = ReplaceJsonField(terrainObject, "cliffs",
                SerializeCliffs(draftCliffs, cliffIndent, nl), cliffIndent, nl);
        }

        string overlayIndent = GetFieldIndent(terrainObject, "overlays", nl) ?? "  ";
        terrainObject = ReplaceJsonField(terrainObject, "overlays",
            SerializeOverlays(draftOverlays, overlayIndent, nl), overlayIndent, nl);

        string vegetationIndent = GetFieldIndent(terrainObject, "vegetation", nl) ?? "  ";
        terrainObject = ReplaceJsonField(terrainObject, "vegetation",
            SerializeVegetation(draftVegetation, vegetationIndent, nl), vegetationIndent, nl);

        string grassIndent = GetFieldIndent(terrainObject, "grass", nl) ?? vegetationIndent;
        terrainObject = ReplaceJsonField(terrainObject, "grass",
            SerializeGrass(draftGrass, grassIndent, nl), grassIndent, nl);

        File.WriteAllText(terrainPath, terrainObject);
        AssetDatabase.ImportAsset(terrainPath, ImportAssetOptions.ForceUpdate);
    }



    private static string GetStarSystemsPath()
    {
        TextAsset asset = Resources.Load<TextAsset>(OGGetAddress.files + "StarSystems");
        string path = asset != null ? AssetDatabase.GetAssetPath(asset) : "";
        return string.IsNullOrEmpty(path) ? "Assets/Resources/files/StarSystems.json" : path;
    }

    private static string GetPlanetPoisPath()
    {
        TextAsset asset = Resources.Load<TextAsset>(OGGetAddress.files + "PlanetPOIs");
        string path = asset != null ? AssetDatabase.GetAssetPath(asset) : "";
        return string.IsNullOrEmpty(path) ? "Assets/Resources/files/PlanetPOIs.json" : path;
    }

    private void ApplyPoiConfigToJson()
    {
        SyncPoiDraftIfNeeded();

        if (!draftHasLocation || draftLocation == null || string.IsNullOrEmpty(selectedPlanet))
        {
            SetStatus("Este planeta no tiene entrada de POIs activa.", MessageType.Warning);
            return;
        }

        try
        {
            string path = GetPlanetPoisPath();
            if (!File.Exists(path))
            {
                SetStatus("No se encontró " + path, MessageType.Error);
                return;
            }

            string json = File.ReadAllText(path);
            string nl = json.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";
            NormalizeLocationArrays(draftLocation);
            draftLocation.planet = selectedPlanet;

            int objectStart;
            int objectEnd;
            string updated;

            if (TryFindObjectByFieldValue(json, "planet", selectedPlanet,
                    out objectStart, out objectEnd))
            {
                string indent = GetLineIndent(json, objectStart);
                updated = json.Substring(0, objectStart)
                    + SerializePoiLocation(draftLocation, indent, nl)
                    + json.Substring(objectEnd + 1);
            }
            else
            {
                updated = InsertPoiLocation(json, draftLocation, nl);
            }

            File.WriteAllText(path, updated);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            LoadPoiData();
            SyncPoiDraftIfNeeded(true);
            lastPreviewSignature = ComputePreviewSignature();
            CancelLiveRefresh();

            if (regenerateAfterApply)
                GeneratePreview(null);

            SetStatus("POIs, props, asentamientos y criaturas de " + selectedPlanet
                + " guardados en PlanetPOIs.json.", MessageType.Info);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SetStatus("No se pudo guardar PlanetPOIs.json: " + exception.Message, MessageType.Error);
        }
    }

    private static string InsertPoiLocation(string json, PlanetPOILocation location, string nl)
    {
        int valueStart;
        int valueEnd;

        if (!TryFindTopLevelFieldValue(json, "planetPOIsData", out valueStart, out valueEnd)
            || valueEnd <= valueStart
            || json[valueStart] != '[')
        {
            throw new InvalidOperationException(
                "El JSON no tiene un array planetPOIsData válido.");
        }

        int closeIndex = valueEnd - 1;
        int insertAt = closeIndex;

        while (insertAt > valueStart && char.IsWhiteSpace(json[insertAt - 1]))
            insertAt--;

        bool empty = insertAt <= valueStart + 1;
        string fieldIndent = GetFieldIndent(json, "planetPOIsData", nl);
        string itemIndent;
        string closeIndent;

        if (empty)
        {
            itemIndent = fieldIndent + "  ";
            closeIndent = fieldIndent;
        }
        else
        {
            int firstEntry = json.IndexOf('{', valueStart + 1);
            itemIndent = firstEntry >= 0 && firstEntry < closeIndex
                ? GetLineIndent(json, firstEntry)
                : fieldIndent + "  ";
            closeIndent = GetLineIndent(json, closeIndex);
        }

        string indent = itemIndent;
        string entry = SerializePoiLocation(location, indent, nl);

        string insert = empty
            ? nl + indent + entry + nl + closeIndent
            : "," + nl + indent + entry;

        return json.Substring(0, insertAt) + insert + json.Substring(insertAt);
    }

    private static string SerializePoiLocation(PlanetPOILocation location, string indent, string nl)
    {
        StringBuilder builder = new StringBuilder();
        string fieldIndent = indent + "  ";

        builder.Append('{').Append(nl);
        AppendField(builder, fieldIndent, "planet", JsonString(location.planet), true, nl);
        AppendField(builder, fieldIndent, "entryX", Num(location.entryX), true, nl);
        AppendField(builder, fieldIndent, "entryZ", Num(location.entryZ), true, nl);
        AppendField(builder, fieldIndent, "pois",
            SerializePois(location.pois, fieldIndent, nl), true, nl);
        AppendField(builder, fieldIndent, "props",
            SerializePoiProps(location.props, fieldIndent, nl), true, nl);
        AppendField(builder, fieldIndent, "sites",
            SerializePoiSites(location.sites, fieldIndent, nl), true, nl);
        AppendField(builder, fieldIndent, "creatures",
            SerializePoiCreatures(location.creatures, fieldIndent, nl), false, nl);
        builder.Append(indent).Append('}');

        return builder.ToString();
    }

    private static string SerializePois(PlanetPOIEntry[] items, string indent, string nl)
    {
        if (items == null || items.Length == 0)
            return "[]";

        StringBuilder builder = new StringBuilder();
        string itemIndent = indent + "  ";
        string fieldIndent = itemIndent + "  ";

        builder.Append('[').Append(nl);

        for (int i = 0; i < items.Length; i++)
        {
            PlanetPOIEntry poi = items[i];
            if (poi == null)
                continue;

            builder.Append(itemIndent).Append('{').Append(nl);
            AppendField(builder, fieldIndent, "name", JsonString(poi.name), true, nl);
            if (!string.IsNullOrEmpty(poi.id))
                AppendField(builder, fieldIndent, "id", JsonString(poi.id), true, nl);
            AppendField(builder, fieldIndent, "x", Num(poi.x), true, nl);
            AppendField(builder, fieldIndent, "z", Num(poi.z), true, nl);
            AppendField(builder, fieldIndent, "radius", Num(poi.radius), false, nl);
            builder.Append(itemIndent).Append('}');
            if (i < items.Length - 1)
                builder.Append(',');
            builder.Append(nl);
        }

        builder.Append(indent).Append(']');
        return builder.ToString();
    }

    private static string SerializePoiProps(PlanetPOIProp[] items, string indent, string nl)
    {
        if (items == null || items.Length == 0)
            return "[]";

        StringBuilder builder = new StringBuilder();
        string itemIndent = indent + "  ";
        string fieldIndent = itemIndent + "  ";

        builder.Append('[').Append(nl);

        for (int i = 0; i < items.Length; i++)
        {
            PlanetPOIProp prop = items[i];
            if (prop == null)
                continue;

            string type = PlanetContentUtility.GetPropType(prop);
            bool swarm = prop.count > 1 || prop.radius > 0f || prop.randomYaw
                || prop.scaleVar > 0f || prop.seed != 1;

            builder.Append(itemIndent).Append('{').Append(nl);

            if (!string.IsNullOrEmpty(prop.id))
                AppendField(builder, fieldIndent, "id", JsonString(prop.id), true, nl);

            if (!string.IsNullOrEmpty(type))
                AppendField(builder, fieldIndent, "type", JsonString(type), true, nl);

            if (!string.IsNullOrEmpty(prop.site))
                AppendField(builder, fieldIndent, "site", JsonString(prop.site), true, nl);

            AppendField(builder, fieldIndent, "x", Num(prop.x), true, nl);
            AppendField(builder, fieldIndent, "z", Num(prop.z), true, nl);
            AppendField(builder, fieldIndent, "rotY", Num(prop.rotY), true, nl);
            AppendField(builder, fieldIndent, "scale", Num(prop.scale), swarm, nl);

            if (swarm)
            {
                AppendField(builder, fieldIndent, "count",
                    Mathf.Max(prop.count, 1).ToString(CultureInfo.InvariantCulture), true, nl);
                AppendField(builder, fieldIndent, "radius", Num(prop.radius), true, nl);
                AppendField(builder, fieldIndent, "seed",
                    prop.seed.ToString(CultureInfo.InvariantCulture), true, nl);
                AppendField(builder, fieldIndent, "randomYaw", Bool(prop.randomYaw), true, nl);
                AppendField(builder, fieldIndent, "scaleVar", Num(prop.scaleVar), true, nl);
                AppendField(builder, fieldIndent, "minDist", Num(prop.minDist), false, nl);
            }

            builder.Append(itemIndent).Append('}');
            if (i < items.Length - 1)
                builder.Append(',');
            builder.Append(nl);
        }

        builder.Append(indent).Append(']');
        return builder.ToString();
    }

    private static string SerializePoiSites(PlanetPOISite[] items, string indent, string nl)
    {
        if (items == null || items.Length == 0)
            return "[]";

        StringBuilder builder = new StringBuilder();
        string itemIndent = indent + "  ";
        string fieldIndent = itemIndent + "  ";

        builder.Append('[').Append(nl);

        for (int i = 0; i < items.Length; i++)
        {
            PlanetPOISite site = items[i];
            if (site == null)
                continue;

            builder.Append(itemIndent).Append('{').Append(nl);
            AppendField(builder, fieldIndent, "id", JsonString(site.id ?? ""), true, nl);
            AppendField(builder, fieldIndent, "name", JsonString(site.name ?? ""), true, nl);
            AppendField(builder, fieldIndent, "poi", JsonString(site.poi ?? ""), true, nl);
            AppendField(builder, fieldIndent, "kind",
                JsonString(string.IsNullOrEmpty(site.kind) ? "town" : site.kind), true, nl);
            AppendField(builder, fieldIndent, "layout",
                JsonString(PlanetContentUtility.NormalizeLayout(site.layout)), true, nl);
            AppendField(builder, fieldIndent, "x", Num(site.x), true, nl);
            AppendField(builder, fieldIndent, "z", Num(site.z), true, nl);
            AppendField(builder, fieldIndent, "radius", Num(site.radius), true, nl);
            AppendField(builder, fieldIndent, "rotation", Num(site.rotation), true, nl);
            AppendField(builder, fieldIndent, "seed",
                site.seed.ToString(CultureInfo.InvariantCulture), true, nl);
            AppendField(builder, fieldIndent, "spacing", Num(site.spacing), true, nl);
            AppendField(builder, fieldIndent, "rules",
                SerializePoiSiteRules(site.rules, fieldIndent, nl), false, nl);
            builder.Append(itemIndent).Append('}');
            if (i < items.Length - 1)
                builder.Append(',');
            builder.Append(nl);
        }

        builder.Append(indent).Append(']');
        return builder.ToString();
    }

    private static string SerializePoiSiteRules(PlanetPOISiteRule[] items,
        string indent, string nl)
    {
        if (items == null || items.Length == 0)
            return "[]";

        StringBuilder builder = new StringBuilder();
        string itemIndent = indent + "  ";
        string fieldIndent = itemIndent + "  ";

        builder.Append('[').Append(nl);

        for (int i = 0; i < items.Length; i++)
        {
            PlanetPOISiteRule rule = items[i];
            if (rule == null)
                continue;

            builder.Append(itemIndent).Append('{').Append(nl);
            AppendField(builder, fieldIndent, "type", JsonString(rule.type ?? ""), true, nl);
            AppendField(builder, fieldIndent, "count",
                Mathf.Max(rule.count, 0).ToString(CultureInfo.InvariantCulture), true, nl);
            AppendField(builder, fieldIndent, "weight", Num(rule.weight), true, nl);
            AppendField(builder, fieldIndent, "scale", Num(rule.scale), true, nl);
            AppendField(builder, fieldIndent, "scaleVar", Num(rule.scaleVar), true, nl);
            AppendField(builder, fieldIndent, "randomYaw", Bool(rule.randomYaw), true, nl);
            AppendField(builder, fieldIndent, "mode", JsonString(rule.mode ?? ""), false, nl);
            builder.Append(itemIndent).Append('}');
            if (i < items.Length - 1)
                builder.Append(',');
            builder.Append(nl);
        }

        builder.Append(indent).Append(']');
        return builder.ToString();
    }

    private static string SerializePoiCreatures(PlanetPOICreature[] items, string indent, string nl)
    {
        if (items == null || items.Length == 0)
            return "[]";

        StringBuilder builder = new StringBuilder();
        string itemIndent = indent + "  ";
        string fieldIndent = itemIndent + "  ";

        builder.Append('[').Append(nl);

        for (int i = 0; i < items.Length; i++)
        {
            PlanetPOICreature creature = items[i];
            if (creature == null)
                continue;

            builder.Append(itemIndent).Append('{').Append(nl);
            AppendField(builder, fieldIndent, "x", Num(creature.x), true, nl);
            AppendField(builder, fieldIndent, "z", Num(creature.z), true, nl);
            if (!string.IsNullOrEmpty(creature.site))
                AppendField(builder, fieldIndent, "site", JsonString(creature.site), true, nl);
            AppendField(builder, fieldIndent, "herdMin",
                creature.herdMin.ToString(CultureInfo.InvariantCulture), true, nl);
            AppendField(builder, fieldIndent, "herdMax",
                creature.herdMax.ToString(CultureInfo.InvariantCulture), true, nl);
            AppendField(builder, fieldIndent, "herdRadius", Num(creature.herdRadius), true, nl);
            AppendField(builder, fieldIndent, "wanderRadius", Num(creature.wanderRadius), true, nl);
            AppendField(builder, fieldIndent, "speed", Num(creature.speed), true, nl);

            PlanetPOICreatureMember[] members = creature.GetMembers();
            builder.Append(fieldIndent).Append("\"members\": [").Append(nl);
            string memberIndent = fieldIndent + "  ";
            string memberField = memberIndent + "  ";

            for (int m = 0; m < members.Length; m++)
            {
                PlanetPOICreatureMember member = members[m];
                builder.Append(memberIndent).Append('{').Append(nl);
                AppendField(builder, memberField, "prefab", JsonString(member.prefab ?? ""), true, nl);
                AppendField(builder, memberField, "weight",
                    member.weight.ToString(CultureInfo.InvariantCulture), true, nl);

                string[] sounds = member.GetSounds();
                StringBuilder soundsArray = new StringBuilder();
                soundsArray.Append('[');

                for (int s = 0; s < sounds.Length; s++)
                {
                    if (s > 0)
                        soundsArray.Append(", ");
                    soundsArray.Append(JsonString(sounds[s]));
                }

                soundsArray.Append(']');
                AppendField(builder, memberField, "sounds", soundsArray.ToString(), true, nl);
                AppendField(builder, memberField, "soundMinInterval", Num(member.soundMinInterval), true, nl);
                AppendField(builder, memberField, "soundMaxInterval", Num(member.soundMaxInterval), true, nl);
                AppendField(builder, memberField, "soundDistance", Num(member.soundDistance), true, nl);
                AppendField(builder, memberField, "soundVolume", Num(member.soundVolume), true, nl);
                AppendField(builder, memberField, "footprints", Bool(member.footprints), true, nl);
                AppendField(builder, memberField, "footprintStepDistance", Num(member.footprintStepDistance), true, nl);
                AppendField(builder, memberField, "footprintSize", Num(member.footprintSize), true, nl);
                if (string.IsNullOrEmpty(member.footprintTexture) == false)
                    AppendField(builder, memberField, "footprintTexture", JsonString(member.footprintTexture), true, nl);
                if (string.IsNullOrEmpty(member.footprintNormalTexture) == false)
                    AppendField(builder, memberField, "footprintNormalTexture", JsonString(member.footprintNormalTexture), true, nl);
                AppendField(builder, memberField, "footprintSounds", Bool(member.footprintSounds), false, nl);

                builder.Append(memberIndent).Append('}');
                if (m < members.Length - 1)
                    builder.Append(',');
                builder.Append(nl);
            }

            builder.Append(fieldIndent).Append(']').Append(',').Append(nl);
            AppendField(builder, fieldIndent, "seed",
                creature.seed.ToString(CultureInfo.InvariantCulture), false, nl);
            builder.Append(itemIndent).Append('}');
            if (i < items.Length - 1)
                builder.Append(',');
            builder.Append(nl);
        }

        builder.Append(indent).Append(']');
        return builder.ToString();
    }

    private static bool TryFindPlanetObject(string json, string planetName,
        out int objectStart, out int objectEnd)
    {
        return TryFindObjectByFieldValue(json, "Planet", planetName, out objectStart, out objectEnd);
    }

    private static bool TryFindObjectByFieldValue(string json, string fieldName, string fieldValue,
        out int objectStart, out int objectEnd)
    {
        objectStart = -1;
        objectEnd = -1;

        List<int> objectStack = new List<int>();
        int i = 0;

        while (i < json.Length)
        {
            char c = json[i];

            if (c == '"')
            {
                string token;
                int end;
                if (!ReadJsonString(json, i, out token, out end))
                {
                    i++;
                    continue;
                }

                if (string.Equals(token, fieldName, StringComparison.Ordinal))
                {
                    int j = end + 1;
                    while (j < json.Length && char.IsWhiteSpace(json[j]))
                        j++;

                    if (j < json.Length && json[j] == ':')
                    {
                        j++;
                        while (j < json.Length && char.IsWhiteSpace(json[j]))
                            j++;

                        string value;
                        int valueEnd;
                        if (j < json.Length && json[j] == '"'
                            && ReadJsonString(json, j, out value, out valueEnd)
                            && string.Equals(value, fieldValue, StringComparison.Ordinal)
                            && objectStack.Count > 0)
                        {
                            objectStart = objectStack[objectStack.Count - 1];
                            objectEnd = FindMatchingBrace(json, objectStart);
                            return objectEnd > objectStart;
                        }
                    }
                }

                i = end + 1;
                continue;
            }

            if (c == '{')
                objectStack.Add(i);
            else if (c == '}' && objectStack.Count > 0)
                objectStack.RemoveAt(objectStack.Count - 1);

            i++;
        }

        return false;
    }

    private static int FindMatchingBrace(string text, int start)
    {
        int depth = 0;
        bool inString = false;
        bool escaped = false;

        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];

            if (inString)
            {
                if (escaped)
                    escaped = false;
                else if (c == '\\')
                    escaped = true;
                else if (c == '"')
                    inString = false;
                continue;
            }

            if (c == '"')
            {
                inString = true;
                continue;
            }

            if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
                if (depth == 0)
                    return i;
            }
        }

        return -1;
    }

    private static bool ReadJsonString(string text, int quoteIndex,
        out string value, out int endIndex)
    {
        value = "";
        endIndex = quoteIndex;

        if (quoteIndex < 0 || quoteIndex >= text.Length || text[quoteIndex] != '"')
            return false;

        StringBuilder builder = new StringBuilder();
        int i = quoteIndex + 1;

        while (i < text.Length)
        {
            char c = text[i];

            if (c == '"')
            {
                value = builder.ToString();
                endIndex = i;
                return true;
            }

            if (c == '\\')
            {
                i++;
                if (i >= text.Length)
                    break;

                char escape = text[i];
                switch (escape)
                {
                    case '"': builder.Append('"'); break;
                    case '\\': builder.Append('\\'); break;
                    case '/': builder.Append('/'); break;
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'u':
                        if (i + 4 < text.Length)
                        {
                            string hex = text.Substring(i + 1, 4);
                            int code;
                            if (int.TryParse(hex, NumberStyles.HexNumber,
                                    CultureInfo.InvariantCulture, out code))
                            {
                                builder.Append((char)code);
                                i += 4;
                            }
                            else
                            {
                                builder.Append(escape);
                            }
                        }
                        else
                        {
                            builder.Append(escape);
                        }
                        break;
                    default: builder.Append(escape); break;
                }

                i++;
                continue;
            }

            builder.Append(c);
            i++;
        }

        return false;
    }

    private static bool TryFindTopLevelFieldValue(string planetObject, string fieldName,
        out int valueStart, out int valueEnd)
    {
        valueStart = -1;
        valueEnd = -1;

        int depth = 0;
        int i = 0;

        while (i < planetObject.Length)
        {
            char c = planetObject[i];

            if (c == '"')
            {
                string token;
                int end;
                if (!ReadJsonString(planetObject, i, out token, out end))
                {
                    i++;
                    continue;
                }

                if (depth == 1 && string.Equals(token, fieldName, StringComparison.Ordinal))
                {
                    int j = end + 1;
                    while (j < planetObject.Length && char.IsWhiteSpace(planetObject[j]))
                        j++;

                    if (j < planetObject.Length && planetObject[j] == ':')
                    {
                        j++;
                        while (j < planetObject.Length && char.IsWhiteSpace(planetObject[j]))
                            j++;

                        valueStart = j;
                        valueEnd = FindValueEnd(planetObject, j);
                        return valueEnd > valueStart;
                    }
                }

                i = end + 1;
                continue;
            }

            if (c == '{')
                depth++;
            else if (c == '}')
                depth--;

            i++;
        }

        return false;
    }

    private static int FindValueEnd(string text, int start)
    {
        if (start >= text.Length)
            return -1;

        char first = text[start];
        int i = start;

        if (first == '"')
        {
            string value;
            int end;
            return ReadJsonString(text, start, out value, out end) ? end + 1 : -1;
        }

        if (first == '{' || first == '[')
        {
            int depth = 0;
            bool inString = false;
            bool escaped = false;

            for (; i < text.Length; i++)
            {
                char c = text[i];

                if (inString)
                {
                    if (escaped)
                        escaped = false;
                    else if (c == '\\')
                        escaped = true;
                    else if (c == '"')
                        inString = false;
                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                    continue;
                }

                if (c == '{' || c == '[')
                {
                    depth++;
                }
                else if (c == '}' || c == ']')
                {
                    depth--;
                    if (depth == 0)
                        return i + 1;
                }
            }

            return -1;
        }

        while (i < text.Length && text[i] != ',' && text[i] != '}' && text[i] != ']')
            i++;

        while (i > start && char.IsWhiteSpace(text[i - 1]))
            i--;

        return i;
    }

    private static string GetLineIndent(string text, int index)
    {
        int start = index;
        while (start > 0 && text[start - 1] != '\n' && text[start - 1] != '\r')
            start--;

        int end = start;
        while (end < text.Length && (text[end] == ' ' || text[end] == '\t'))
            end++;

        return text.Substring(start, end - start);
    }

    private static string DetectFieldIndent(string planetObject)
    {
        int start = 0;
        while (start < planetObject.Length && planetObject[start] != '\n' && planetObject[start] != '\r')
            start++;

        if (start < planetObject.Length)
        {
            if (planetObject[start] == '\r' && start + 1 < planetObject.Length
                && planetObject[start + 1] == '\n')
            {
                start += 2;
            }
            else
            {
                start++;
            }
        }

        int end = start;
        while (end < planetObject.Length && (planetObject[end] == ' ' || planetObject[end] == '\t'))
            end++;

        return end > start ? planetObject.Substring(start, end - start) : "    ";
    }

    private static string GetFieldIndent(string planetObject, string fieldName, string nl)
    {
        int valueStart;
        int valueEnd;
        return TryFindTopLevelFieldValue(planetObject, fieldName, out valueStart, out valueEnd)
            ? GetLineIndent(planetObject, valueStart)
            : DetectFieldIndent(planetObject);
    }

    private static string ReplaceJsonField(string planetObject, string fieldName,
        string valueJson, string indent, string nl)
    {
        int valueStart;
        int valueEnd;

        if (TryFindTopLevelFieldValue(planetObject, fieldName, out valueStart, out valueEnd))
        {
            return planetObject.Substring(0, valueStart)
                + valueJson
                + planetObject.Substring(valueEnd);
        }

        int close = planetObject.LastIndexOf('}');
        if (close < 0)
            return planetObject;

        int insertAt = close;
        while (insertAt > 0 && char.IsWhiteSpace(planetObject[insertAt - 1]))
            insertAt--;

        string comma = insertAt > 1
            && planetObject[insertAt - 1] != '{'
            && planetObject[insertAt - 1] != ','
            ? ","
            : "";

        string addition = comma + nl + indent + "\"" + fieldName + "\": " + valueJson;
        return planetObject.Substring(0, insertAt)
            + addition
            + planetObject.Substring(insertAt);
    }

    private static string JsonString(string value)
    {
        if (value == null)
            return "\"\"";

        StringBuilder builder = new StringBuilder("\"");
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\b': builder.Append("\\b"); break;
                case '\f': builder.Append("\\f"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default:
                    if (c < 32)
                        builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        builder.Append(c);
                    break;
            }
        }

        builder.Append('"');
        return builder.ToString();
    }

    private static string Num(float value)
    {
        string text = value.ToString("R", CultureInfo.InvariantCulture);
        if (text.IndexOf('.') < 0 && text.IndexOf('e') < 0 && text.IndexOf('E') < 0)
            text += ".0";
        return text;
    }

    private static string Bool(bool value)
    {
        return value ? "true" : "false";
    }

    private static void AppendField(StringBuilder builder, string indent,
        string name, string value, bool comma, string nl)
    {
        builder.Append(indent).Append('"').Append(name).Append("\": ").Append(value);
        if (comma)
            builder.Append(',');
        builder.Append(nl);
    }

    private static string SerializeCliffs(CliffSettings cliffs, string indent, string nl)
    {
        StringBuilder builder = new StringBuilder();
        string fieldIndent = indent + "  ";

        builder.Append('{').Append(nl);
        AppendField(builder, fieldIndent, "enabled", Bool(cliffs.enabled), true, nl);
        AppendField(builder, fieldIndent, "mesaHeight", Num(cliffs.mesaHeight), true, nl);
        AppendField(builder, fieldIndent, "mesaRoughness", Num(cliffs.mesaRoughness), true, nl);
        AppendField(builder, fieldIndent, "edgeWidth", Num(cliffs.edgeWidth), true, nl);
        AppendField(builder, fieldIndent, "canyonDepth", Num(cliffs.canyonDepth), true, nl);
        AppendField(builder, fieldIndent, "canyonWidth", Num(cliffs.canyonWidth), true, nl);
        AppendField(builder, fieldIndent, "strength", Num(cliffs.strength), true, nl);
        AppendField(builder, fieldIndent, "coverage", Num(cliffs.coverage), true, nl);
        AppendField(builder, fieldIndent, "regionFrequency", Num(cliffs.regionFrequency), true, nl);
        AppendField(builder, fieldIndent, "regionFeather", Num(cliffs.regionFeather), true, nl);
        AppendField(builder, fieldIndent, "maskThreshold", Num(cliffs.maskThreshold), true, nl);
        AppendField(builder, fieldIndent, "maskFrequency", Num(cliffs.maskFrequency), true, nl);
        AppendField(builder, fieldIndent, "slopeStart", Num(cliffs.slopeStart), true, nl);
        AppendField(builder, fieldIndent, "slopeSoftness", Num(cliffs.slopeSoftness), true, nl);
        AppendField(builder, fieldIndent, "textureType", JsonString(cliffs.textureType), true, nl);
        AppendField(builder, fieldIndent, "verticesPerSide",
            cliffs.verticesPerSide.ToString(CultureInfo.InvariantCulture), true, nl);
        AppendField(builder, fieldIndent, "outerVerticesPerSide",
            cliffs.outerVerticesPerSide.ToString(CultureInfo.InvariantCulture), true, nl);
        AppendField(builder, fieldIndent, "highDetailRadiusKm", Num(cliffs.highDetailRadiusKm), false, nl);
        builder.Append(indent).Append('}');

        return builder.ToString();
    }

    private static string SerializeOverlays(TerrainOverlay[] overlays, string indent, string nl)
    {
        if (overlays == null || overlays.Length == 0)
            return "[]";

        StringBuilder builder = new StringBuilder();
        string itemIndent = indent + "  ";
        string fieldIndent = itemIndent + "  ";

        builder.Append('[').Append(nl);

        for (int i = 0; i < overlays.Length; i++)
        {
            TerrainOverlay overlay = overlays[i];
            if (overlay == null)
                continue;

            builder.Append(itemIndent).Append('{').Append(nl);
            AppendField(builder, fieldIndent, "enabled", Bool(overlay.enabled), true, nl);
            AppendField(builder, fieldIndent, "label", JsonString(overlay.label), true, nl);
            AppendField(builder, fieldIndent, "texture", JsonString(overlay.texture), true, nl);
            AppendField(builder, fieldIndent, "mode", JsonString(overlay.mode), true, nl);
            AppendField(builder, fieldIndent, "tiling", Num(overlay.tiling), true, nl);
            AppendField(builder, fieldIndent, "strength", Num(overlay.strength), true, nl);
            AppendField(builder, fieldIndent, "fadeDistance", Num(overlay.fadeDistance), true, nl);
            AppendField(builder, fieldIndent, "normalStrength", Num(overlay.normalStrength), true, nl);
            AppendField(builder, fieldIndent, "aoStrength", Num(overlay.aoStrength), true, nl);
            AppendField(builder, fieldIndent, "width", Num(overlay.width), true, nl);
            AppendField(builder, fieldIndent, "feather", Num(overlay.feather), true, nl);
            AppendField(builder, fieldIndent, "wanderAmplitude", Num(overlay.wanderAmplitude), true, nl);
            AppendField(builder, fieldIndent, "wanderFrequency", Num(overlay.wanderFrequency), true, nl);
            AppendField(builder, fieldIndent, "curvePreset", JsonString(overlay.curvePreset), true, nl);
            AppendField(builder, fieldIndent, "curviness", Num(overlay.curviness), true, nl);
            AppendField(builder, fieldIndent, "curvinessSet", Bool(overlay.curvinessSet), true, nl);
            AppendField(builder, fieldIndent, "maxDetour", Num(overlay.maxDetour), true, nl);
            AppendField(builder, fieldIndent, "wallClearance", Num(overlay.wallClearance), true, nl);
            AppendField(builder, fieldIndent, "angle", Num(overlay.angle), true, nl);
            AppendField(builder, fieldIndent, "offset", Num(overlay.offset), true, nl);
            AppendField(builder, fieldIndent, "noiseScale", Num(overlay.noiseScale), true, nl);
            AppendField(builder, fieldIndent, "threshold", Num(overlay.threshold), true, nl);
            AppendField(builder, fieldIndent, "patchFeather", Num(overlay.patchFeather), true, nl);
            AppendField(builder, fieldIndent, "seedOffset", Num(overlay.seedOffset), true, nl);
            AppendField(builder, fieldIndent, "connectPois", Bool(overlay.connectPois), true, nl);
            AppendField(builder, fieldIndent, "footstepClip", JsonString(overlay.footstepClip), false, nl);
            builder.Append(itemIndent).Append('}');
            if (i < overlays.Length - 1)
                builder.Append(',');
            builder.Append(nl);
        }

        builder.Append(indent).Append(']');
        return builder.ToString();
    }

    private static string SerializeVegetation(VegetationSettings[] entries, string indent, string nl)
    {
        if (entries == null || entries.Length == 0)
            return "[]";

        StringBuilder builder = new StringBuilder();
        string itemIndent = indent + "  ";
        string fieldIndent = itemIndent + "  ";

        builder.Append('[').Append(nl);

        for (int i = 0; i < entries.Length; i++)
        {
            VegetationSettings entry = entries[i];
            if (entry == null)
                continue;

            builder.Append(itemIndent).Append('{').Append(nl);
            AppendField(builder, fieldIndent, "enabled", Bool(entry.enabled), true, nl);
            AppendField(builder, fieldIndent, "label", JsonString(entry.label), true, nl);
            AppendField(builder, fieldIndent, "folder", JsonString(entry.folder), true, nl);
            AppendField(builder, fieldIndent, "prefab", JsonString(entry.prefab), true, nl);
            AppendField(builder, fieldIndent, "material", JsonString(entry.material), true, nl);
            AppendField(builder, fieldIndent, "countPerTile",
                entry.countPerTile.ToString(CultureInfo.InvariantCulture), true, nl);
            AppendField(builder, fieldIndent, "minScale", Num(entry.minScale), true, nl);
            AppendField(builder, fieldIndent, "maxScale", Num(entry.maxScale), true, nl);
            AppendField(builder, fieldIndent, "maxSlope", Num(entry.maxSlope), true, nl);
            AppendField(builder, fieldIndent, "maxDistance", Num(entry.maxDistance), true, nl);
            AppendField(builder, fieldIndent, "lodPrefab", JsonString(entry.lodPrefab), true, nl);
            AppendField(builder, fieldIndent, "lodMaterial", JsonString(entry.lodMaterial), true, nl);
            AppendField(builder, fieldIndent, "lodDistance", Num(entry.lodDistance), true, nl);
            AppendField(builder, fieldIndent, "lodIndex", entry.lodIndex.ToString(CultureInfo.InvariantCulture), true, nl);
            AppendField(builder, fieldIndent, "yOffset", Num(entry.yOffset), true, nl);
            AppendField(builder, fieldIndent, "placementAttempts",
                entry.placementAttempts.ToString(CultureInfo.InvariantCulture), true, nl);
            AppendField(builder, fieldIndent, "windStrength", Num(entry.windStrength), true, nl);
            AppendField(builder, fieldIndent, "windSpeed", Num(entry.windSpeed), true, nl);
            AppendField(builder, fieldIndent, "windFrequency", Num(entry.windFrequency), true, nl);
            AppendField(builder, fieldIndent, "patchScale", Num(entry.patchScale), true, nl);
            AppendField(builder, fieldIndent, "patchThreshold", Num(entry.patchThreshold), true, nl);
            AppendField(builder, fieldIndent, "colorVariation", Num(entry.colorVariation), true, nl);
            AppendField(builder, fieldIndent, "seedOffset",
                entry.seedOffset.ToString(CultureInfo.InvariantCulture), false, nl);
            builder.Append(itemIndent).Append('}');
            if (i < entries.Length - 1)
                builder.Append(',');
            builder.Append(nl);
        }

        builder.Append(indent).Append(']');
        return builder.ToString();
    }

    private static string SerializeGrass(GrassSettings[] entries, string indent, string nl)
    {
        if (entries == null || entries.Length == 0)
            return "[]";

        StringBuilder builder = new StringBuilder();
        string itemIndent = indent + "  ";
        string fieldIndent = itemIndent + "  ";

        builder.Append('[').Append(nl);

        for (int i = 0; i < entries.Length; i++)
        {
            GrassSettings entry = entries[i];
            if (entry == null)
                continue;

            builder.Append(itemIndent).Append('{').Append(nl);
            AppendField(builder, fieldIndent, "enabled", Bool(entry.enabled), true, nl);
            AppendField(builder, fieldIndent, "label", JsonString(entry.label), true, nl);
            AppendField(builder, fieldIndent, "folder", JsonString(entry.folder), true, nl);
            AppendField(builder, fieldIndent, "prefab", JsonString(entry.prefab), true, nl);
            AppendField(builder, fieldIndent, "material", JsonString(entry.material), true, nl);
            AppendField(builder, fieldIndent, "countPerTile",
                entry.countPerTile.ToString(CultureInfo.InvariantCulture), true, nl);
            AppendField(builder, fieldIndent, "fieldCount",
                entry.fieldCount.ToString(CultureInfo.InvariantCulture), true, nl);
            AppendField(builder, fieldIndent, "minScale", Num(entry.minScale), true, nl);
            AppendField(builder, fieldIndent, "maxScale", Num(entry.maxScale), true, nl);
            AppendField(builder, fieldIndent, "maxSlope", Num(entry.maxSlope), true, nl);
            AppendField(builder, fieldIndent, "maxDistance", Num(entry.maxDistance), true, nl);
            AppendField(builder, fieldIndent, "fadeStart", Num(entry.fadeStart), true, nl);
            AppendField(builder, fieldIndent, "patchScale", Num(entry.patchScale), true, nl);
            AppendField(builder, fieldIndent, "patchThreshold", Num(entry.patchThreshold), true, nl);
            AppendField(builder, fieldIndent, "colorVariation", Num(entry.colorVariation), true, nl);
            AppendField(builder, fieldIndent, "yOffset", Num(entry.yOffset), true, nl);
            AppendField(builder, fieldIndent, "placementAttempts",
                entry.placementAttempts.ToString(CultureInfo.InvariantCulture), true, nl);
            AppendField(builder, fieldIndent, "windStrength", Num(entry.windStrength), true, nl);
            AppendField(builder, fieldIndent, "windSpeed", Num(entry.windSpeed), true, nl);
            AppendField(builder, fieldIndent, "windFrequency", Num(entry.windFrequency), true, nl);
            AppendField(builder, fieldIndent, "seedOffset",
                entry.seedOffset.ToString(CultureInfo.InvariantCulture), false, nl);
            builder.Append(itemIndent).Append('}');
            if (i < entries.Length - 1)
                builder.Append(',');
            builder.Append(nl);
        }

        builder.Append(indent).Append(']');
        return builder.ToString();
    }

    private static string SerializeWeatherOptions(WeatherOption[] options, string indent, string nl)
    {
        if (options == null || options.Length == 0)
            return "[]";
        StringBuilder builder = new StringBuilder();
        string itemIndent = indent + "  ";
        string fieldIndent = itemIndent + "  ";
        builder.Append('[').Append(nl);
        for (int i = 0; i < options.Length; i++)
        {
            WeatherOption opt = options[i];
            if (opt == null) continue;
            builder.Append(itemIndent).Append('{').Append(nl);
            AppendField(builder, fieldIndent, "type", JsonString(WeatherKindToJson(ParseWeatherKind(opt.type))), true, nl);
            AppendField(builder, fieldIndent, "weight", Num(opt.weight), true, nl);
            AppendField(builder, fieldIndent, "intensity", Num(opt.intensity), false, nl);
            builder.Append(itemIndent).Append('}');
            if (i < options.Length - 1) builder.Append(',');
            builder.Append(nl);
        }
        builder.Append(indent).Append(']');
        return builder.ToString();
    }

    private static string SerializeWater(WaterSettings water, string indent, string nl)
    {
        if (water == null)
            return "null";
        StringBuilder builder = new StringBuilder();
        string fieldIndent = indent + "  ";
        builder.Append('{').Append(nl);
        AppendField(builder, fieldIndent, "enabled", Bool(water.enabled), true, nl);
        AppendField(builder, fieldIndent, "level", Num(water.level), true, nl);
        AppendField(builder, fieldIndent, "color", JsonString(water.color), true, nl);
        AppendField(builder, fieldIndent, "opacity", Num(water.opacity), false, nl);
        builder.Append(indent).Append('}');
        return builder.ToString();
    }

    private static string SerializeRelief(ReliefSettings relief, string indent, string nl)
    {
        if (relief == null)
            return "null";
        StringBuilder builder = new StringBuilder();
        string fieldIndent = indent + "  ";
        builder.Append('{').Append(nl);
        AppendField(builder, fieldIndent, "plainsAmp", Num(relief.plainsAmp), true, nl);
        AppendField(builder, fieldIndent, "desertAmp", Num(relief.desertAmp), true, nl);
        AppendField(builder, fieldIndent, "hillsAmp", Num(relief.hillsAmp), true, nl);
        AppendField(builder, fieldIndent, "mountAmp", Num(relief.mountAmp), true, nl);
        AppendField(builder, fieldIndent, "plainsShare", Num(relief.plainsShare), true, nl);
        AppendField(builder, fieldIndent, "desertShare", Num(relief.desertShare), true, nl);
        AppendField(builder, fieldIndent, "hillsShare", Num(relief.hillsShare), true, nl);
        AppendField(builder, fieldIndent, "baseHeight", Num(relief.baseHeight), false, nl);
        builder.Append(indent).Append('}');
        return builder.ToString();
    }

    private static string SerializeLandingDust(LandingDustSettings dust, string indent, string nl)
    {
        if (dust == null)
            return "{}";
        StringBuilder builder = new StringBuilder();
        string fieldIndent = indent + "  ";
        builder.Append('{').Append(nl);
        AppendField(builder, fieldIndent, "enabled", Bool(dust.enabled), true, nl);
        AppendField(builder, fieldIndent, "color", JsonString(dust.color), true, nl);
        AppendField(builder, fieldIndent, "amount", Num(dust.amount), true, nl);
        AppendField(builder, fieldIndent, "size", Num(dust.size), true, nl);
        AppendField(builder, fieldIndent, "speed", Num(dust.speed), true, nl);
        AppendField(builder, fieldIndent, "lifetime", Num(dust.lifetime), true, nl);
        AppendField(builder, fieldIndent, "updraft", Num(dust.updraft), true, nl);
        AppendField(builder, fieldIndent, "altitude", Num(dust.altitude), true, nl);
        AppendField(builder, fieldIndent, "audioClip", JsonString(dust.audioClip), true, nl);
        AppendField(builder, fieldIndent, "audioVolume", Num(dust.audioVolume), false, nl);
        builder.Append(indent).Append('}');
        return builder.ToString();
    }

    private static string SerializeSuns(List<StarSystemSun> suns, string indent, string nl)
    {
        if (suns == null || suns.Count == 0)
            return "[]";
        StringBuilder builder = new StringBuilder();
        string itemIndent = indent + "  ";
        string fieldIndent = itemIndent + "  ";
        builder.Append('[').Append(nl);
        int written = 0;
        for (int i = 0; i < suns.Count; i++)
        {
            StarSystemSun sun = suns[i];
            if (sun == null) continue;
            builder.Append(itemIndent).Append('{').Append(nl);
            AppendField(builder, fieldIndent, "sunType", JsonString(sun.sunType), true, nl);
            AppendField(builder, fieldIndent, "angle", Num(sun.angle), true, nl);
            AppendField(builder, fieldIndent, "distance", Num(sun.distance), true, nl);
            AppendField(builder, fieldIndent, "scale", Num(sun.scale), false, nl);
            builder.Append(itemIndent).Append('}');
            if (i < suns.Count - 1) builder.Append(',');
            builder.Append(nl);
            written++;
        }
        if (written == 0)
            return "[]";
        builder.Append(indent).Append(']');
        return builder.ToString();
    }

    private string ComputePreviewSignature()
    {
        StarSystem draft = BuildDraftSystem();
        StringBuilder builder = new StringBuilder();

        builder.Append(draft == null ? "<no-planet>" : JsonUtility.ToJson(draft));
        builder.Append("|poi=").Append(draftHasLocation ? JsonUtility.ToJson(draftLocation) : "<none>");
        builder.Append("|grid=").Append(gridSize);
        builder.Append("|centerX=").Append(centerTileX);
        builder.Append("|centerZ=").Append(centerTileZ);
        builder.Append("|overlayToggle=").Append(showOverlays ? 1 : 0);
        builder.Append("|detailToggle=").Append(showDetail ? 1 : 0);
        builder.Append("|vegetationToggle=").Append(showVegetation ? 1 : 0);
        builder.Append("|propsToggle=").Append(showProps ? 1 : 0);
        builder.Append("|creaturesToggle=").Append(showCreatures ? 1 : 0);
        builder.Append("|markersToggle=").Append(showPoiMarkers ? 1 : 0);
        builder.Append("|poseToggle=").Append(poseCreatures ? 1 : 0);

        return builder.ToString();
    }

    private void TrackLivePreviewChanges()
    {
        string signature = ComputePreviewSignature();
        if (string.Equals(signature, lastPreviewSignature, StringComparison.Ordinal))
            return;

        lastPreviewSignature = signature;
        ScheduleLiveRefresh();
    }

    private void ScheduleLiveRefresh()
    {
        if (!liveUpdate || !dataLoaded || FindSelectedSystem() == null)
            return;

        liveRefreshPending = true;
        liveRefreshTime = EditorApplication.timeSinceStartup + LiveRefreshDelaySeconds;
    }

    private void CancelLiveRefresh()
    {
        liveRefreshPending = false;
    }

    private void HandleLiveRefresh()
    {
        if (!liveRefreshPending)
            return;

        if (!liveUpdate || EditorApplication.timeSinceStartup < liveRefreshTime)
            return;

        CancelLiveRefresh();

        if (!dataLoaded || FindSelectedSystem() == null)
            return;

        try
        {
            GeneratePreview(null);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SetStatus("No se pudo actualizar la vista previa: " + exception.Message, MessageType.Error);
        }
    }

    private void SetStatus(string message, MessageType type)
    {
        statusMessage = message;
        statusType = type;
        Repaint();
    }

    private static string SanitizeName(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "Planet";

        char[] invalid = System.IO.Path.GetInvalidFileNameChars();
        string result = value;
        foreach (char character in invalid)
            result = result.Replace(character, '_');
        return result.Replace(' ', '_');
    }

    private static T GetField<T>(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, InstanceFlags);
        return field != null ? (T)field.GetValue(target) : default(T);
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, InstanceFlags);
        if (field != null)
            field.SetValue(target, value);
    }

    private static object Invoke(object target, string name, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(name, InstanceFlags);
        if (method == null)
            throw new MissingMethodException(target.GetType().Name, name);
        return method.Invoke(target, arguments);
    }

    private static T Invoke<T>(object target, string name, params object[] arguments)
    {
        return (T)Invoke(target, name, arguments);
    }
}
#endif
