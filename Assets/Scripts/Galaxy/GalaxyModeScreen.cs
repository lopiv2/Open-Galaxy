using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Pantalla dedicada de Modo Galaxia (fuera del MainMenu de listas).
// Se construye 100% por código como overlay sobre el canvas del MainMenu:
// nombre, especie, profesión, facción, nave, láser, planeta, resumen y
// lanzamiento en un solo panel con scroll. Todo lo elegible va en dropdowns
// para que la pantalla sea lo más compacta posible.
//
// ESTILO (ver AGENTS.md): reutiliza los prefabs de botones del MainMenu
// (ContentButton02 / GameButton02 de MainMenu.buttons), fuente TIE-Wing
// blanca y fondo gris de botón. Los dropdowns copian esa fuente y colores.
public class GalaxyModeScreen : MonoBehaviour
{
    public static GalaxyModeScreen Instance { get; private set; }
    public static bool IsOpen { get { return Instance != null; } }
    public static bool IsWorldOverlayOpen
    {
        get { return Instance != null && Instance.worldOverlay; }
    }

    // Gris de fondo de los botones del MainMenu (ContentButton02/GameButton02).
    private static readonly Color ButtonGray = new Color(0.4716981f, 0.4657648f, 0.4657648f, 1f);
    private static readonly Color FieldHighlight = new Color(0.62f, 0.61f, 0.61f, 1f);
    private static readonly Color PanelDark = new Color(0.07f, 0.07f, 0.10f, 1f);

    private MainMenu mainMenu;
    private Font menuFont;
    private ScrollRect scroll;
    private GameObject content;
    private float savedScroll = 1f;

    // In-game variant (Galaxy Mode destroys MainMenu): own overlay canvas.
    private bool worldOverlay;
    private GameObject worldCanvas;
    private float previousTimeScale = 1f;
    private bool previousCursorVisible;
    private CursorLockMode previousCursorLock;

    // Optional custom builder: other MainMenu-style screens (trade, missions)
    // reuse this shell/helpers instead of duplicating the style code.
    private System.Action<GalaxyModeScreen> customBuild;

    // Abre la pantalla (llamado desde el menú: función "OpenGalaxyModeScreen").
    public static void Open()
    {
        OpenInternal("GalaxyModeScreen", null);
    }

    // Reuses this overlay shell and MainMenu styling for other dedicated
    // screens (trade, mission board). The builder runs on every Refresh().
    public static void OpenCustom(string rootName, System.Action<GalaxyModeScreen> build)
    {
        OpenInternal(string.IsNullOrEmpty(rootName) ? "GalaxyModeScreen" : rootName, build);
    }

    // In-game overlay: Galaxy Mode destroys the MainMenu, so this builds the
    // same MainMenu-styled shell under its own Canvas and pauses/uncaps the
    // cursor while the screen is open.
    public static bool OpenWorldCustom(string rootName, System.Action<GalaxyModeScreen> build)
    {
        if (Instance != null)
        {
            if (Instance.worldOverlay)
                return false;
            Close();
        }

        string safeName = string.IsNullOrEmpty(rootName) ? "GalaxyModeScreen" : rootName;

        // Limpia restos (p. ej. tras un domain reload en el editor en play).
        GameObject oldCanvas = GameObject.Find(safeName + "Canvas");
        if (oldCanvas != null)
            Destroy(oldCanvas);

        EnsureEventSystem();

        GameObject canvasGO = new GameObject(safeName + "Canvas");
        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;

        // Match the MainMenu canvas (800x600, Shrink): the shell reuses the
        // menu button prefabs and TIE-Wing sizes, so a 1920x1080 reference
        // rendered the whole world overlay at half scale and unreadably small.
        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(800f, 600f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Shrink;
        scaler.matchWidthOrHeight = 0f;
        canvasGO.AddComponent<GraphicRaycaster>();

        GameObject root = new GameObject(safeName);
        root.transform.SetParent(canvasGO.transform, false);

        RectTransform rootRT = root.AddComponent<RectTransform>();
        rootRT.anchorMin = Vector2.zero;
        rootRT.anchorMax = Vector2.one;
        rootRT.offsetMin = Vector2.zero;
        rootRT.offsetMax = Vector2.zero;
        rootRT.localScale = Vector3.one;

        Image dim = root.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.72f);

        GalaxyModeScreen screen = root.AddComponent<GalaxyModeScreen>();
        screen.worldOverlay = true;
        screen.worldCanvas = canvasGO;
        screen.customBuild = build;
        screen.menuFont = FindMenuFont();
        screen.previousTimeScale = Time.timeScale;
        screen.previousCursorVisible = Cursor.visible;
        screen.previousCursorLock = Cursor.lockState;

        Instance = screen;
        screen.BuildShell(root);
        screen.BuildContent();

        Time.timeScale = 0f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        return true;
    }

    private static void EnsureEventSystem()
    {
        EventSystem es = UnityEngine.Object.FindAnyObjectByType<EventSystem>();
        if (es == null)
        {
            GameObject go = new GameObject("EventSystem");
            es = go.AddComponent<EventSystem>();
            if (go.GetComponent<InputSystemUIInputModule>() == null)
                go.AddComponent<InputSystemUIInputModule>();
        }
        else if (es.GetComponent<InputSystemUIInputModule>() == null)
        {
            es.gameObject.AddComponent<InputSystemUIInputModule>();
        }
    }

    private static Font FindMenuFont()
    {
        try
        {
            GameObject prefab = Resources.Load<GameObject>(OGGetAddress.menubuttons + "ContentButton02");
            if (prefab != null)
            {
                Text text = prefab.GetComponentInChildren<Text>(true);
                if (text != null && text.font != null)
                    return text.font;
            }
        }
        catch (System.Exception) { }

        return null;
    }

    private static void OpenInternal(string rootName, System.Action<GalaxyModeScreen> build)
    {
        MainMenu mainMenu = MainMenuFunctions.GetMainMenu();

        if (mainMenu == null || mainMenu.gameObject == null)
        {
            return;
        }

        // Limpia restos (p. ej. tras un domain reload en el editor en play).
        foreach (GalaxyModeScreen old in mainMenu.GetComponentsInChildren<GalaxyModeScreen>(true))
        {
            Destroy(old.gameObject);
        }

        Instance = null;

        // Oculta el menú de listas mientras la pantalla dedicada está abierta.
        if (mainMenu.menu_cg != null)
        {
            mainMenu.menu_cg.alpha = 0f;
            mainMenu.menu_cg.interactable = false;
            mainMenu.menu_cg.blocksRaycasts = false;
        }

        GameObject root = new GameObject(rootName);
        root.transform.SetParent(mainMenu.gameObject.transform, false);

        RectTransform rootRT = root.AddComponent<RectTransform>();
        rootRT.anchorMin = Vector2.zero;
        rootRT.anchorMax = Vector2.one;
        rootRT.offsetMin = Vector2.zero;
        rootRT.offsetMax = Vector2.zero;
        rootRT.localScale = Vector3.one;

        // Fondo atenuado: deja ver el artwork como en el MainMenu.
        Image dim = root.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.6f);

        GalaxyModeScreen screen = root.AddComponent<GalaxyModeScreen>();
        screen.mainMenu = mainMenu;
        screen.customBuild = build;

        Text anyText = mainMenu.GetComponentInChildren<Text>();
        screen.menuFont = mainMenu.MenuTitle != null
            ? mainMenu.MenuTitle.font
            : (anyText != null ? anyText.font : null);
        Instance = screen;
        screen.BuildShell(root);
        screen.BuildContent();

        root.transform.SetAsLastSibling();
    }

    public static void Close()
    {
        if (Instance == null)
        {
            // Sin instancia (p. ej. tras un domain reload): barre restos por nombre.
            MainMenu cleanupMenu = MainMenuFunctions.GetMainMenu();

            if (cleanupMenu != null)
            {
                foreach (GalaxyModeScreen old in cleanupMenu.GetComponentsInChildren<GalaxyModeScreen>(true))
                {
                    Destroy(old.gameObject);
                }
            }

            return;
        }

        GalaxyModeScreen screen = Instance;
        Instance = null;

        if (screen != null && screen.worldOverlay)
        {
            GameObject canvas = screen.worldCanvas;
            RestoreWorldOverlayState(screen);

            if (canvas != null)
                Destroy(canvas);
            else if (screen.gameObject != null)
                Destroy(screen.gameObject);
            return;
        }

        MainMenu mainMenu = MainMenuFunctions.GetMainMenu();

        if (mainMenu != null && mainMenu.menu_cg != null)
        {
            mainMenu.menu_cg.alpha = 1f;
            mainMenu.menu_cg.interactable = true;
            mainMenu.menu_cg.blocksRaycasts = true;
        }

        if (screen != null && screen.gameObject != null)
        {
            Destroy(screen.gameObject);
        }
    }

    private static void RestoreWorldOverlayState(GalaxyModeScreen screen)
    {
        if (screen == null)
            return;

        screen.worldCanvas = null;
        Time.timeScale = screen.previousTimeScale > 0f ? screen.previousTimeScale : 1f;
        Cursor.visible = screen.previousCursorVisible;
        Cursor.lockState = screen.previousCursorLock;
    }

    public static void Refresh()
    {
        if (Instance != null)
        {
            Instance.BuildContent();
        }
    }

    private void Update()
    {
        // World overlays only exist while walking on a planet (or its ship
        // is there). Leaving the planet/unloading closes the overlay cleanly.
        if (worldOverlay && GalaxyPlanetEntry.IsOnPlanet == false
            && GalaxyPlanetEntry.IsTransitioning == false)
        {
            Close();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        if (worldOverlay)
        {
            GameObject canvas = worldCanvas;
            worldCanvas = null;
            RestoreWorldOverlayState(this);
            if (canvas != null)
                Destroy(canvas);
        }
    }

    private void BuildShell(GameObject root)
    {
        GameObject window = new GameObject("Window");
        window.transform.SetParent(root.transform, false);

        RectTransform windowRT = window.AddComponent<RectTransform>();
        windowRT.anchorMin = new Vector2(0.02f, 0.02f);
        windowRT.anchorMax = new Vector2(0.98f, 0.98f);
        windowRT.offsetMin = Vector2.zero;
        windowRT.offsetMax = Vector2.zero;
        windowRT.localScale = Vector3.one;

        GameObject scrollGO = DefaultControls.CreateScrollView(new DefaultControls.Resources());
        scrollGO.name = "GalaxyScroll";
        scrollGO.transform.SetParent(window.transform, false);

        RectTransform scrollRT = scrollGO.GetComponent<RectTransform>();
        scrollRT.anchorMin = Vector2.zero;
        scrollRT.anchorMax = Vector2.one;
        scrollRT.offsetMin = new Vector2(12f, 12f);
        scrollRT.offsetMax = new Vector2(-12f, -12f);
        scrollRT.localScale = Vector3.one;

        scroll = scrollGO.GetComponent<ScrollRect>();
        scroll.horizontal = false;

        // El viewport necesita su Image opaca para el Mask del scroll, pero se
        // oculta con showMaskGraphic para ver el artwork atenuado del menú.
        // (Poner alpha 0 rompería el recorte: el Mask usa el alfa del gráfico.)
        // El fondo del propio scroll no enmascara nada: ese sí va transparente.
        Image scrollBg = scrollGO.GetComponent<Image>();

        if (scrollBg != null)
        {
            scrollBg.color = new Color(1f, 1f, 1f, 0f);
        }

        if (scroll.viewport != null)
        {
            UnityEngine.UI.Mask viewportMask = scroll.viewport.GetComponent<UnityEngine.UI.Mask>();

            if (viewportMask != null)
            {
                viewportMask.showMaskGraphic = false;
            }
        }

        StyleScrollBar(scroll.verticalScrollbar);
        StyleScrollBar(scroll.horizontalScrollbar);

        content = scroll.content.gameObject;

        VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();

        if (layout == null)
        {
            layout = content.AddComponent<VerticalLayoutGroup>();
        }

        layout.spacing = 6f;
        layout.padding = new RectOffset(10, 10, 10, 10);
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();

        if (fitter == null)
        {
            fitter = content.AddComponent<ContentSizeFitter>();
        }

        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
    }

    private static void StyleScrollBar(Scrollbar bar)
    {
        if (bar == null)
        {
            return;
        }

        Image bg = bar.GetComponent<Image>();

        if (bg != null)
        {
            bg.color = new Color(0.1f, 0.1f, 0.12f, 0.85f);
        }

        if (bar.handleRect != null)
        {
            Image handle = bar.handleRect.GetComponent<Image>();

            if (handle != null)
            {
                handle.color = new Color(0.55f, 0.55f, 0.58f, 1f);
            }
        }
    }

    private void BuildContent()
    {
        if (content == null)
        {
            return;
        }

        if (scroll != null)
        {
            savedScroll = scroll.verticalNormalizedPosition;
        }

        for (int i = content.transform.childCount - 1; i >= 0; i--)
        {
            GameObject child = content.transform.GetChild(i).gameObject;

            // El visor 3D persiste entre refrescos (conserva cámara, RT y modelo).
            if (child.name == "GalaxyPreview")
            {
                continue;
            }

            Destroy(child);
        }

        if (customBuild != null)
        {
            customBuild(this);
            Canvas.ForceUpdateCanvases();
            if (scroll != null)
                scroll.verticalNormalizedPosition = savedScroll;
            return;
        }

        GalaxyCharacterPreview preview = GalaxyCharacterPreview.Ensure(content.transform);
        preview.transform.SetAsFirstSibling();
        preview.Refresh();

        NewTitle("GALAXY MODE — CREATE YOUR PILOT");
        NewNote(GalaxyCharacterCreator.GetSummaryText());

        NewMenuButton("GameButton02",
            "LAUNCH ON " + GalaxyModeFunctions.SelectedStartPlanet.ToUpper(),
            "Launch free-roam on the chosen planet with this character.",
            "",
            () =>
            {
                string planet = GalaxyModeFunctions.SelectedStartPlanet;
                Close();
                GalaxyModeFunctions.StartGalaxyMode(planet);
            });
        NewMenuButton("ContentButton02", "Continue Galaxy (sandbox)",
            "Loads persistentDataPath/galaxy_save.json.", "",
            () =>
            {
                Close();
                GalaxySaveManager.ContinueGalaxyMode();
            });

        BuildNameSection();
        BuildSpeciesSection();
        BuildGenderSection();
        BuildHeadSection();
        BuildColorSections();
        BuildProfessionSection();
        BuildBodySection();
        BuildFactionSection();
        BuildShipSection();
        BuildLaserSection();
        BuildPlanetSection();

        NewMenuButton("GameButton02",
            "LAUNCH ON " + GalaxyModeFunctions.SelectedStartPlanet.ToUpper(),
            GalaxyCharacterCreator.GetSummaryText(),
            "",
            () =>
            {
                string planet = GalaxyModeFunctions.SelectedStartPlanet;
                Close();
                GalaxyModeFunctions.StartGalaxyMode(planet);
            });
        NewMenuButton("ContentButton02", "Back to menu", "", "",
            () => Close());

        Canvas.ForceUpdateCanvases();

        if (scroll != null)
        {
            scroll.verticalNormalizedPosition = savedScroll;
        }
    }

    // ---- Filas compactas: etiqueta + dropdown (pantalla de mínima altura) ----

    private void BuildNameSection()
    {
        GameObject row = NewRow();

        NewRowLabel(row, "PILOT");

        InputField input = DefaultControls.CreateInputField(new DefaultControls.Resources())
            .GetComponent<InputField>();
        input.transform.SetParent(row.transform, false);
        input.text = GalaxyCharacterCreator.CharacterName;
        input.characterLimit = 16;

        Image bg = input.GetComponent<Image>();

        if (bg != null)
        {
            bg.color = ButtonGray;
        }

        Text text = input.textComponent;

        if (text != null)
        {
            text.color = Color.white;
            text.fontSize = 14;
            ApplyMenuFont(text);
        }

        Text placeholder = input.placeholder as Text;

        if (placeholder != null)
        {
            placeholder.text = "Pilot name...";
            placeholder.color = new Color(1f, 1f, 1f, 0.6f);
            placeholder.fontSize = 14;
            ApplyMenuFont(placeholder);
        }

        LayoutElement fieldLayout = input.GetComponent<LayoutElement>();

        if (fieldLayout == null)
        {
            fieldLayout = input.gameObject.AddComponent<LayoutElement>();
        }

        fieldLayout.flexibleWidth = 3f;
        fieldLayout.minHeight = 30f;
        fieldLayout.preferredHeight = 30f;

        input.onEndEdit.AddListener((string value) =>
        {
            GalaxyModeFunctions.SetGalaxyCharacterName(value);
        });

        NewRowButton(row, "Random",
            () => GalaxyModeFunctions.RandomizeGalaxyCharacterName());
    }

    private void BuildSpeciesSection()
    {
        List<GalaxyCharacterCreator.SpeciesDef> species = GalaxyCharacterCreator.GetSpecies();
        List<string> options = new List<string>();
        int selected = 0;

        for (int i = 0; i < species.Count; i++)
        {
            GalaxyCharacterCreator.SpeciesDef s = species[i];

            if (s == null)
            {
                continue;
            }

            if (s.id == GalaxyCharacterCreator.SelectedSpeciesId)
            {
                selected = options.Count;
            }

            options.Add(s.displayName + (s.isProxy ? " *" : "") + " — " + s.bonusText);
        }

        NewDropdownRow("SPECIES", options, selected,
            (int index) =>
            {
                if (index >= 0 && index < species.Count && species[index] != null)
                {
                    GalaxyModeFunctions.SelectGalaxySpecies(species[index].id);
                }
            });

        NewNote("* Placeholder visual: reuses an existing 3D model.");
    }

    // Gender dropdown (only for species with gendered profession variants).
    // Hoy la hembra twi'lek cae al modelo macho por el fallback del JSON.
    private void BuildGenderSection()
    {
        if (GalaxyCharacterCreator.SupportsGenderSelection() == false)
        {
            return;
        }

        List<string> options = new List<string> { "Male", "Female" };
        int selected = GalaxyCharacterCreator.SelectedGender == GalaxyCharacterCreator.GenderFemale ? 1 : 0;

        NewDropdownRow("GENDER", options, selected,
            (int index) =>
            {
                GalaxyModeFunctions.SelectGalaxyGender(index == 1
                    ? GalaxyCharacterCreator.GenderFemale
                    : GalaxyCharacterCreator.GenderMale);
            });

        NewNote("Female model pending: male model is used for now.");
    }

    // HEAD dropdown: cabezas intercambiables de headOptions (SpeciesTypes.json),
    // solo para especies con cuerpo sin cabeza + CharacterHeadSlot.
    private void BuildHeadSection()
    {
        GalaxyCharacterCreator.SpeciesDef def = GalaxyCharacterCreator.GetSelectedSpecies();
        List<GalaxyCharacterCreator.HeadOptionDef> options = GalaxyCharacterCreator.GetHeadOptions(def);

        if (options.Count == 0)
        {
            return;
        }

        GalaxyCharacterCreator.HeadOptionDef selectedOption = GalaxyCharacterCreator.GetSelectedHeadOption(def);
        List<string> labels = new List<string>();
        int selected = 0;

        for (int i = 0; i < options.Count; i++)
        {
            if (selectedOption != null && options[i] != null && options[i].id == selectedOption.id)
            {
                selected = options.Count == 0 ? 0 : labels.Count;
            }

            labels.Add(options[i] != null ? options[i].label : "?");
        }

        NewDropdownRow("HEAD", labels, selected,
            (int index) =>
            {
                if (index >= 0 && index < options.Count && options[index] != null)
                {
                    GalaxyModeFunctions.SelectGalaxyHead(options[index].id);
                }
            });
    }

    // Color tint dropdowns (slots definidos en SpeciesTypes.json por especie).
    private void BuildColorSections()
    {
        GalaxyCharacterCreator.SpeciesDef def = GalaxyCharacterCreator.GetSelectedSpecies();

        if (def == null || def.colorSlots == null)
        {
            return;
        }

        for (int i = 0; i < def.colorSlots.Count; i++)
        {
            GalaxyCharacterCreator.ColorSlotDef slotDef = def.colorSlots[i];

            if (slotDef != null && slotDef.options != null && slotDef.options.Count > 0)
            {
                BuildColorDropdown(slotDef.label, slotDef.options,
                    GalaxyCharacterCreator.GetSelectedColorId(slotDef.slot), slotDef.slot);
            }
        }
    }

    private void BuildColorDropdown(string title, List<GalaxyCharacterCreator.ColorOption> palette,
        string selectedId, string slot)
    {
        List<string> options = new List<string>();
        int selected = 0;

        for (int i = 0; i < palette.Count; i++)
        {
            if (palette[i] != null && palette[i].id == selectedId)
            {
                selected = options.Count;
            }

            options.Add(palette[i] != null ? palette[i].label : "?");
        }

        NewDropdownRow(title, options, selected,
            (int index) =>
            {
                if (index >= 0 && index < palette.Count && palette[index] != null)
                {
                    GalaxyModeFunctions.SelectGalaxyCharacterColor(slot, palette[index].id);
                }
            });
    }

    private void BuildProfessionSection()
    {
        List<GalaxyCharacterCreator.ProfessionDef> profs = GalaxyCharacterCreator.GetProfessions();
        List<string> options = new List<string>();
        int selected = 0;

        for (int i = 0; i < profs.Count; i++)
        {
            GalaxyCharacterCreator.ProfessionDef p = profs[i];

            if (p == null)
            {
                continue;
            }

            if (p.id == GalaxyCharacterCreator.SelectedProfessionId)
            {
                selected = options.Count;
            }

            options.Add(p.displayName + " — " + p.bonusText);
        }

        NewDropdownRow("PROFESSION", options, selected,
            (int index) =>
            {
                if (index >= 0 && index < profs.Count && profs[index] != null)
                {
                    GalaxyModeFunctions.SelectGalaxyProfession(profs[index].id);
                }
            });

        // M02: resulting attributes + starting kit (full screen rebuilds on
        // any selection change, so these always reflect the current pair).
        NewNote("ATRIBUTOS: " + GalaxyCharacterCreator.GetAttributesLine());
        NewNote("EQUIPO INICIAL: " + GalaxyCharacterCreator.GetStartingKitLine());
    }

    // BODY dropdown: cuerpos elegibles de la profesión (bodyOptions). La
    // cabeza sigue mandando de la especie, se elija el cuerpo que se elija.
    private void BuildBodySection()
    {
        List<GalaxyCharacterCreator.BodyOptionDef> options =
            GalaxyCharacterCreator.GetBodyOptions(GalaxyCharacterCreator.GetSelectedProfession());

        if (options.Count == 0)
        {
            return;
        }

        GalaxyCharacterCreator.BodyOptionDef selectedOption = GalaxyCharacterCreator.GetSelectedBodyOption();
        List<string> labels = new List<string>();
        int selected = 0;

        for (int i = 0; i < options.Count; i++)
        {
            if (selectedOption != null && options[i] != null && options[i].id == selectedOption.id)
            {
                selected = labels.Count;
            }

            labels.Add(options[i] != null ? options[i].label : "?");
        }

        NewDropdownRow("BODY", labels, selected,
            (int index) =>
            {
                if (index >= 0 && index < options.Count && options[index] != null)
                {
                    GalaxyModeFunctions.SelectGalaxyBody(options[index].id);
                }
            });
    }

    private void BuildFactionSection()
    {
        List<Allegiance> factions = GalaxyModeFunctions.GetPlayableFactions();
        List<string> options = new List<string>();
        int selected = 0;

        for (int i = 0; i < factions.Count; i++)
        {
            Allegiance faction = factions[i];

            if (faction == null || string.IsNullOrEmpty(faction.allegiance))
            {
                continue;
            }

            if (faction.allegiance == GalaxyModeFunctions.SelectedFaction)
            {
                selected = options.Count;
            }

            options.Add(GalaxyModeFunctions.GetFactionDisplayName(faction.allegiance));
        }

        NewDropdownRow("FACTION", options, selected,
            (int index) =>
            {
                if (index >= 0 && index < factions.Count
                    && factions[index] != null
                    && string.IsNullOrEmpty(factions[index].allegiance) == false)
                {
                    GalaxyModeFunctions.SelectGalaxyFaction(factions[index].allegiance);
                }
            });
    }

    private void BuildShipSection()
    {
        List<ShipType> flyable = GalaxyModeFunctions.GetFlyableShips();

        if (flyable.Count == 0)
        {
            NewNote("No flyable ships (no cockpit in ShipTypes.json).");
            return;
        }

        List<string> options = new List<string>();
        int selected = 0;

        for (int i = 0; i < flyable.Count; i++)
        {
            ShipType ship = flyable[i];

            if (ship == null)
            {
                continue;
            }

            if (ship.type == GalaxyModeFunctions.SelectedShipType)
            {
                selected = options.Count;
            }

            options.Add(GalaxyModeFunctions.GetShipDisplayName(ship)
                + " — " + ship.shipClass + ", Vel " + ship.speedRating);
        }

        NewDropdownRow("SHIP", options, selected,
            (int index) =>
            {
                if (index >= 0 && index < flyable.Count && flyable[index] != null)
                {
                    GalaxyModeFunctions.SelectGalaxyShip(flyable[index].type);
                }
            });
    }

    private void BuildLaserSection()
    {
        List<string> options = new List<string>();
        int selected = 0;

        for (int i = 0; i < GalaxyModeFunctions.LaserColors.Length; i++)
        {
            string laserColor = GalaxyModeFunctions.LaserColors[i];

            if (laserColor == GalaxyModeFunctions.SelectedLaserColor)
            {
                selected = options.Count;
            }

            options.Add(GalaxyModeFunctions.FormatIdAsName(laserColor) + " Lasers");
        }

        NewDropdownRow("LASER", options, selected,
            (int index) =>
            {
                if (index >= 0 && index < GalaxyModeFunctions.LaserColors.Length)
                {
                    GalaxyModeFunctions.SelectGalaxyLaser(GalaxyModeFunctions.LaserColors[index]);
                }
            });
    }

    private void BuildPlanetSection()
    {
        List<StarSystem> systems = GalaxyModeFunctions.GetStartSystems();
        List<string> options = new List<string>();
        int selected = 0;

        for (int i = 0; i < systems.Count; i++)
        {
            StarSystem system = systems[i];

            if (system == null || string.IsNullOrEmpty(system.Planet))
            {
                continue;
            }

            if (system.Planet == GalaxyModeFunctions.SelectedStartPlanet)
            {
                selected = options.Count;
            }

            options.Add(system.Planet + " — " + system.planetType
                + " (" + GalaxyModeFunctions.GetFactionDisplayName(system.faction) + ")");
        }

        NewDropdownRow("PLANET", options, selected,
            (int index) =>
            {
                if (index >= 0 && index < systems.Count
                    && systems[index] != null
                    && string.IsNullOrEmpty(systems[index].Planet) == false)
                {
                    GalaxyModeFunctions.SelectedStartPlanet = systems[index].Planet;
                    MainMenuFunctions.OutputMenuMessage("Start planet: " + systems[index].Planet);
                    Refresh();
                }
            });
    }

    // ---- API pública para pantallas dedicadas (mismo estilo MainMenu) ----

    public void AddTitle(string title) { NewTitle(title); }
    public void AddNote(string message) { NewNote(message); }
    public void AddMenuButton(string prefabName, string name, string desc, string right, UnityAction onClick)
    {
        NewMenuButton(prefabName, name, desc, right, onClick);
    }
    public GameObject AddRow() { return NewRow(); }
    public void AddRowLabel(GameObject row, string label) { NewRowLabel(row, label); }
    public void AddRowButton(GameObject row, string label, UnityAction onClick) { NewRowButton(row, label, onClick); }
    public void AddDropdownRow(string title, List<string> options, int selected, UnityAction<int> onSelect)
    {
        NewDropdownRow(title, options, selected, onSelect);
    }

    // ---- Helpers con estilo MainMenu ----

    // Instancia un prefab de botón del MainMenu (misma fuente TIE-Wing,
    // texto blanco, fondo gris). La selección se indica en informationRight.
    private GameObject FindButtonPrefab(string prefabName)
    {
        if (mainMenu != null && mainMenu.buttons != null)
        {
            foreach (GameObject b in mainMenu.buttons)
            {
                if (b != null && b.name == prefabName)
                    return b;
            }
        }

        try { return Resources.Load<GameObject>(OGGetAddress.menubuttons + prefabName); }
        catch (System.Exception) { return null; }
    }

    private void NewMenuButton(string prefabName, string name, string desc,
        string right, UnityAction onClick)
    {
        GameObject go = null;
        GameObject prefab = FindButtonPrefab(prefabName);

        if (prefab != null)
            go = Instantiate(prefab);

        if (go == null)
        {
            go = DefaultControls.CreateButton(new DefaultControls.Resources());
        }

        go.transform.SetParent(content.transform, false);

        RectTransform rt = go.GetComponent<RectTransform>();

        if (rt != null)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.localScale = Vector3.one;
        }

        float height = 44f;
        ButtonInfo info = go.GetComponent<ButtonInfo>();

        if (info != null)
        {
            height = info.buttonShiftDown;

            if (info.buttonName != null)
            {
                info.buttonName.text = name;
            }

            if (info.description != null)
            {
                info.description.text = desc ?? "";
            }

            if (info.informationRight != null)
            {
                info.informationRight.text = right ?? "";
            }
        }
        else
        {
            Text fallback = go.GetComponentInChildren<Text>();

            if (fallback != null)
            {
                fallback.text = name;
                fallback.color = Color.white;
                ApplyMenuFont(fallback);
            }
        }

        LayoutElement element = go.GetComponent<LayoutElement>();

        if (element == null)
        {
            element = go.AddComponent<LayoutElement>();
        }

        element.flexibleWidth = 1f;
        element.minHeight = height;
        element.preferredHeight = height;

        if (onClick != null)
        {
            Button button = go.GetComponent<Button>();

            if (button != null)
            {
                button.onClick.AddListener(onClick);
            }
        }
    }

    private GameObject NewRow()
    {
        GameObject row = new GameObject("Row");
        row.transform.SetParent(content.transform, false);

        HorizontalLayoutGroup layout = row.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 8f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        LayoutElement element = row.AddComponent<LayoutElement>();
        element.minHeight = 40f;
        element.flexibleWidth = 1f;

        return row;
    }

    private void NewRowLabel(GameObject row, string label)
    {
        GameObject go = DefaultControls.CreateText(new DefaultControls.Resources());
        go.transform.SetParent(row.transform, false);

        Text text = go.GetComponent<Text>();
        text.text = label;
        text.fontSize = 17;
        text.fontStyle = FontStyle.Bold;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleLeft;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        ApplyMenuFont(text);

        LayoutElement element = go.AddComponent<LayoutElement>();
        element.minWidth = 160f;
        element.preferredWidth = Mathf.Max(160f, (label != null ? label.Length : 0) * 10f);
        element.flexibleWidth = 0f;
        element.minHeight = 34f;
    }

    private void NewRowButton(GameObject row, string label, UnityAction onClick)
    {
        GameObject go = null;
        GameObject prefab = FindButtonPrefab("ContentButton02");

        if (prefab != null)
            go = Instantiate(prefab);

        if (go == null)
        {
            go = DefaultControls.CreateButton(new DefaultControls.Resources());
        }

        go.transform.SetParent(row.transform, false);

        RectTransform rt = go.GetComponent<RectTransform>();

        if (rt != null)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localScale = Vector3.one;
        }

        ButtonInfo info = go.GetComponent<ButtonInfo>();

        if (info != null)
        {
            if (info.buttonName != null)
            {
                info.buttonName.text = label;
            }

            if (info.informationRight != null)
            {
                info.informationRight.text = "";
            }
        }
        else
        {
            Text fallback = go.GetComponentInChildren<Text>();

            if (fallback != null)
            {
                fallback.text = label;
                fallback.color = Color.white;
                ApplyMenuFont(fallback);
            }
        }

        LayoutElement element = go.GetComponent<LayoutElement>();

        if (element == null)
        {
            element = go.AddComponent<LayoutElement>();
        }

        element.flexibleWidth = 1f;
        element.minHeight = 34f;
        element.preferredHeight = 34f;

        Button button = go.GetComponent<Button>();

        if (button != null && onClick != null)
        {
            button.onClick.AddListener(onClick);
        }
    }

    // Fila compacta: etiqueta + dropdown con estilo MainMenu.
    private void NewDropdownRow(string title, List<string> options, int selected,
        UnityAction<int> onSelect)
    {
        GameObject row = NewRow();

        NewRowLabel(row, title);

        Dropdown dropdown = CreateStyledDropdown(row.transform);
        dropdown.ClearOptions();
        dropdown.AddOptions(options);

        // value se asigna ANTES del listener: así no dispara callback al abrir.
        dropdown.value = Mathf.Clamp(selected, 0, Mathf.Max(0, options.Count - 1));
        dropdown.onValueChanged.AddListener((int index) =>
        {
            if (onSelect != null)
            {
                onSelect(index);
            }
        });

        LayoutElement element = dropdown.GetComponent<LayoutElement>();

        if (element == null)
        {
            element = dropdown.gameObject.AddComponent<LayoutElement>();
        }

        element.flexibleWidth = 1f;
        element.minHeight = 30f;
        element.preferredHeight = 30f;
    }

    // Dropdown con fuente TIE-Wing blanca y grises del MainMenu, tanto en el
    // campo cerrado como en la lista desplegable.
    private Dropdown CreateStyledDropdown(Transform parent)
    {
        GameObject go = DefaultControls.CreateDropdown(new DefaultControls.Resources());
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();

        if (rt != null)
        {
            rt.localScale = Vector3.one;
        }

        Dropdown dropdown = go.GetComponent<Dropdown>();

        Image fieldBg = go.GetComponent<Image>();

        if (fieldBg != null)
        {
            fieldBg.color = ButtonGray;
        }

        ColorBlock colors = dropdown.colors;
        colors.normalColor = ButtonGray;
        colors.highlightedColor = FieldHighlight;
        colors.pressedColor = FieldHighlight;
        dropdown.colors = colors;

        if (dropdown.captionText != null)
        {
            dropdown.captionText.color = Color.white;
            dropdown.captionText.fontSize = 14;
            ApplyMenuFont(dropdown.captionText);
        }

        if (dropdown.itemText != null)
        {
            dropdown.itemText.color = Color.white;
            dropdown.itemText.fontSize = 14;
            ApplyMenuFont(dropdown.itemText);
        }

        if (dropdown.template != null)
        {
            Image templateBg = dropdown.template.GetComponent<Image>();

            if (templateBg != null)
            {
                templateBg.color = PanelDark;
            }

            foreach (Text itemText in dropdown.template.GetComponentsInChildren<Text>(true))
            {
                itemText.color = Color.white;
                itemText.fontSize = 14;
                ApplyMenuFont(itemText);
            }

            foreach (Image itemImage in dropdown.template.GetComponentsInChildren<Image>(true))
            {
                if (itemImage.gameObject != dropdown.template.gameObject
                    && itemImage.gameObject.name != "Checkmark")
                {
                    itemImage.color = ButtonGray;
                }
            }

            foreach (Toggle toggle in dropdown.template.GetComponentsInChildren<Toggle>(true))
            {
                ColorBlock toggleColors = toggle.colors;
                toggleColors.normalColor = ButtonGray;
                toggleColors.highlightedColor = FieldHighlight;
                toggleColors.pressedColor = FieldHighlight;
                toggleColors.selectedColor = ButtonGray;
                toggle.colors = toggleColors;
            }
        }

        return dropdown;
    }

    private void NewTitle(string title)
    {
        GameObject go = DefaultControls.CreateText(new DefaultControls.Resources());
        go.transform.SetParent(content.transform, false);

        Text text = go.GetComponent<Text>();
        text.text = title;
        text.fontSize = 22;
        text.fontStyle = FontStyle.Bold;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;
        ApplyMenuFont(text);

        LayoutElement element = go.AddComponent<LayoutElement>();
        element.flexibleWidth = 1f;
        element.minHeight = 40f;
    }

    // Nota informativa estilo MenuMessage: TIE-Wing blanca centrada.
    private void NewNote(string message)
    {
        GameObject go = DefaultControls.CreateText(new DefaultControls.Resources());
        go.transform.SetParent(content.transform, false);

        Text text = go.GetComponent<Text>();
        text.text = message;
        text.fontSize = 15;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;
        ApplyMenuFont(text);

        LayoutElement element = go.AddComponent<LayoutElement>();
        element.flexibleWidth = 1f;
        element.minHeight = 30f;
    }

    private void ApplyMenuFont(Text text)
    {
        if (text != null && menuFont != null)
        {
            text.font = menuFont;
        }
    }
}
