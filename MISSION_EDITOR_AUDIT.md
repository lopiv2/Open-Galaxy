# MISSION_EDITOR_AUDIT.md — Auditoría del editor de misiones existente (H0)

Fecha: 2026-12-18 · HEAD auditado: `3be7af84` · Método: inspección estática de código/prefabs/JSON (sin Play Mode).

Objetivo: saber qué es real, qué es documentado/parcial y cómo reutilizar/ampliar el editor para misiones planetarias/RPG **sin crear un editor paralelo** (requisito de H8 en el tablero).

## 1. Resumen ejecutivo

- **Sí existe un editor de misiones funcional en el código**, no es solo documentación: 11 scripts en `Assets/Scripts/missioneditor/` (~520 KB de C#), un prefab UI `Assets/Resources/missioneditor/missioneditor.prefab` y entrada de menú en `Assets/Resources/files/Menu.json` (`Mission Editor` → botón `Run Mission Editor` → función `LoadMissionEditor`).
- Es un **editor de grafo de nodos** para el formato `Mission`/`MissionEvent[]` usado por las 18 misiones de campaña (`ANA`, `SAS`, `TGS`) y por misiones externas en `<persistentDataPath>/Custom Missions/*.json`.
- **No usa una escena de editor**: `MainMenuFunctions.LoadEditor()` instancia el prefab en la escena runtime (`MainScene`), construye la UI UGUI en tiempo de ejecución (`MissionEditorFunctions.Draw_MissionEditor`) y sale destruyendo el GameObject y volviendo al MainMenu (`ExitMissionEditor`).
- **Cobertura**: lista de "Add Event Node" con **89 tipos de evento**; `NodeTypes.cs` tiene ~86 métodos `Draw_*` y 98 etiquetas de evento; el runtime `MissionFunctions` despacha **83 comparaciones directas `eventType ==`** en `RunEvent` más los **preload_*** (en `FindAndRunPreLoadEvents`), `campaigninformation` (en `MissionDataFunctions`) y `custom_node`/comodines. Hay **5–6 nodos listados en el editor sin handler runtime localizado** (ver §4) → hay que validarlos antes de usarlos.
- **Conclusión de reutilización**: el editor es una base sólida para H8; conviene **extender el formato existente y añadir nodos/validación** (mismo prefab/scripts/runtime), no reescribirlo. Para misiones planetarias/NPC/economía hará falta extender `MissionEvent`/`Mission` con campos estructurados versionados (o un `payload`/`definition` compatible) y registrar tipos de nodo + handlers en `MissionFunctions`, reutilizando además la UI de preview de naves y las ventanas de información existentes.

## 2. Localización y arranque

| Pieza | Ruta | Notas |
|---|---|---|
| Menú | `Assets/Resources/files/Menu.json` L29 (submenú `Mission Editor`), L1316–1356 (`Run Mission Editor`, `Set Editor Window Mode`) | Función `LoadMissionEditor` |
| Bootstrap | `Assets/Scripts/Menu/MainMenuFunctions.cs` L1238–1252 (`LoadEditor`), L322, L1745 | Instancia `Resources.Load(OGGetAddress.missioneditor + "missioneditor")` si no existe `GameObject.Find("editor")`; oculta MainMenu con fade; música off |
| Prefab UI | `Assets/Resources/missioneditor/missioneditor.prefab` (~15,5 KB) | Raíz `missioneditor` con Canvas, `EditorContent`, `ContentWindow`, `Grid`, ScrollRect, etc.; UI generada/rellenada por código |
| Scripts | `Assets/Scripts/missioneditor/` | `MissionEditor.cs`, `MissionEditorFunctions.cs` (102 KB), `Node.cs`, `NodeLink.cs`, `NodeTypes.cs` (180 KB), `NodeFunctions.cs` (51 KB), `NodeDescriptions.cs` (60 KB), `Window.cs`, `WindowFunctions.cs` (93 KB), `InputFieldToText.cs`, `MiddleScrollRect.cs`, `SlowRotate.cs` |
| Salida | `Assets/Scripts/missioneditor/MissionEditorFunctions.cs` | `SaveMission`/`SaveMissionAs`/`ExportSelectionAs`, `OpenFileLoadMenu`/`OpenFileMergeMenu`, `NewMission`, `ExitMissionEditor` |
| Ficheros de misión | `Assets/Resources/missions/*.json` (18) + `<persistentDataPath>/Custom Missions/*.json` | Internas vía `Resources.LoadAll`; externas vía `File.ReadAllText` |

No hay un `EditorWindow` de Unity ni una escena `MissionEditor.unity`: todo vive en runtime con UGUI y `StandaloneFileBrowser` (diálogos nativos de abrir/guardar).

## 3. Modelo de datos, serialización e importación/carga

### 3.1 Esquema (`Assets/Scripts/Mission/Mission.cs`)

```csharp
[Serializable] public class MissionEvent {
  public string eventID;            // id lógico del nodo (usado por nextEvent*)
  public string eventType;          // tipo de evento (string, sin enum)
  public float conditionTime;       // tiempo/condición
  public string conditionLocation;  // location o nombre de lugar
  public float x, y, z, xRotation, yRotation, zRotation;
  public string data1..data20;      // 20 campos de texto SIN tipo ni semántica en el esquema
  public string nextEvent1..nextEvent4; // ramas (según nodo: next1/next2 o next1..4)
  public float nodePosX, nodePosY;  // posición del nodo en el grafo (solo editor)
}
[Serializable] public class Mission { public MissionEvent[] missionEventData; }
```

- **Formato**: JSON pretty-printed con `JsonUtility`/`JsonHelper.ToJson`. Sin campo `version`/`schemaVersion` en `Mission`; sin validación de tipos más allá de `float.TryParse` al guardar. Todo el payload de cada nodo va en `data1..data20` como strings interpretadas por el handler runtime (`MissionFunctions.*`).
- **Guardado**: `SaveMission()` escribe `File.WriteAllText(missionEditor.missionFileAddress, jsonString)` si el nombre no es `"Untitled Mission"`; `SaveMissionAs()` pide ruta con `StandaloneFileBrowser.SaveFilePanel(... Application.persistentDataPath + "/Custom Missions/", ..., "json")`, escribe y actualiza `missionFileAddress`/nombre. `ExportSelectionAs()` guarda nodos seleccionados a `*_selection.json`; `Copy`/`Cut`/`Paste` usan `clipboard` + `JsonHelper`.
- **Carga/importación**: `OpenFileLoadMenu()`/`OpenFileMergeMenu()` abren panel nativo en `Custom Missions/`, leen JSON, `JsonUtility.FromJson<Mission>`, crean nodos con `AddNode(eventType)` y rellenan campos/líneas (`LoadMissionData`/`MergeMissionData`, reconstrucción de `NodeLink` con `SearchNodes`). `campaigninformation` es un nodo especial de metadatos de campaña.
- **Carga en runtime de campaña**: `MissionDataFunctions.LoadMissionData()` escanea `Resources/missions/*` y `Custom Missions/*.json`, parsea `Mission`, extrae `campaigninformation` para construir campañas/descripciones/fechas y ordena por fecha; `MissionDataFunctions.LoadInternalMission/LoadExternalMission` y `MissionFunctions.CheckIfMissionExists` resuelven por nombre. `MissionFunctions.RunMission()` carga el JSON (interno `Resources.Load(missionAddress + name)` o externo `File.ReadAllText(path + name + ".json")`), crea `Scene`, `MissionManager`, preloads y lanza `RunEventSeries`.
- **Ejecución**: `RunEvent` tiene una cadena `if/else if (missionEvent.eventType == "...")` que llama al método del evento y encadena `FindNextEvent(nextEvent1..., eventSeries)`; `starteventseries`/`spliteventseries` lanzan varias series; `if*` eligen `nextEvent1` vs `nextEvent2`; `savestring` guarda memoria por misión; `wait`/timers usan `conditionTime`; `exitmission`/`exitmissionandloadnextmission` cierran y cargan la siguiente.

### 3.2 Misiones internas actuales (verificado por parseo local)

- **18 JSON** en `Assets/Resources/missions/`: 3 campañas × 6 (`A New Ally`, `Strike At Sullust`, `The Great Search`), **2.494 eventos** totales, todos parsean correctamente.
- Tipos más usados: `displaymessage` (357), `preload_loadsingleship` (280), `setobjective` (220), `setshiptarget` (145), `ifshipislessthandistancetowaypoint` (138), `loadsingleship` (135), `activatehyperspace` (119), `setwaypoint` (118), `spliteventseries` (88), `addaitagtosmallship` (87). Todos los `eventType` usados están en la lista del editor salvo `"none"` (posible nodo vacío/placeholder).
- Cada misión tiene subcarpetas `*_audio` (voces/SFX) y algunas `*_video` (clips); el editor no las gestiona directamente.

## 4. Cobertura de eventos y hallazgos

- Lista "Add Event Node": **89** entradas en `WindowFunctions.Draw_AddEvent`.
- Eventos con handler runtime por igualdad literal en `MissionFunctions` (`RunEvent` + `FindAndRunPreLoadEvents`): **~89** contando preloads; comparación directa en `RunEvent` = **83**.
- **Nodos del editor sin handler runtime localizado** (solo aparecen en `NodeDescriptions`/`NodeTypes`/`WindowFunctions`, no en `Assets/Scripts/Mission/*.cs`):
  - `loadsingleshiponground`
  - `preload_loadsingleshiponground`
  - `fadeinfromcolour`
  - `fadetocolour`
  - `custom_node` (es un comodín intencional: el usuario teclea un `eventType` propio; requiere handler externo/manual)
  - `campaigninformation` sí se consume, pero en `MissionDataFunctions` (metadatos de campaña), no en `RunEvent`.
- **Posibles erratas/alias en `NodeTypes.cs`**: etiquetas `pl_*` (p. ej. `pl_loadplanet`, `pl_sethutcolour` con typo) y `loadsingleshipfromhanagr` no coinciden con los `eventType` que espera el runtime (`preload_loadplanet`, `preload_sethudcolour`, `loadsingleshipfromhangar`). Revisar si son métodos heredados sin uso o nodos que generan eventos inválidos.
- **Función de simulación/preview**: el editor tiene soporte de cámara/RenderTexture/modelo de preview (`MissionEditor.previewCamera/previewModel/previewRenderTexture`) usado por la ventana de información de naves (`WindowFunctions` carga `objects/ships/<prefab>` y renderiza en 256×256); no hay un modo "probar misión" dentro del editor: para jugar se guarda y se lanza desde el menú/Campaign.
- **UX/UI**: menús `File/Edit/Events/Window/Help`, ventanas `Add Event Node`, `Display Location`, `Ship Information`, `Sound Information`, `Allegiance Information`, `Torpedo Information`, `About Editor`; atajos copy/cut/paste/delete; drag/zoom/selección; textos con `LegacyRuntime.ttf` (estilo upstream, no TIE-Wing del MainMenu actual).
- **Robustez**: sin esquema versionado, sin validación de referencias (`nextEvent*` a IDs inexistentes, nodos huérfanos, campos vacíos), sin autosave/undo evidente en el código revisado, sin tests; usa `File.WriteAllText` directo.

## 5. Qué reutilizar y cómo ampliar para misiones planetarias/RPG (sin editor paralelo)

### Reutilizable tal cual
1. **Formato de grafo y runtime**: `Mission`/`MissionEvent[]`, `MissionFunctions.RunMission`/`RunEvent`/`RunEventSeries`, `MissionDataFunctions` (campañas internas + externas), `MissionManager`, `TaskManager`, `savestring`, condiciones `if*`, ramas `nextEvent1..4`.
2. **UI del editor**: prefab `missioneditor`, `MissionEditor`/`Node`/`NodeLink`/`Window`, `MissionEditorFunctions`, `NodeFunctions`, `NodeTypes` (nodos existentes), `WindowFunctions` (info de naves/sonido/allegiance/torpedos), `StandaloneFileBrowser`, `LoadEditor`/`ExitMissionEditor`.
3. **Base espacial ya soportada**: preloads de `loadplanet`, `loadterrain`, `loadtiles`, spawn de naves, `displayhangarlaunch`, `activatedocking`, `activatehyperspace`, `displaychoice`, objetivos/HUD, etc. (útil para misiones que mezclen espacio y planeta).

### Extensiones recomendadas (ordenadas por coste/valor)
1. **Versionado + validación del esquema** (previo a H8): añadir `schemaVersion`/`missionId` a `Mission` con defaults compatibles (`JsonUtility` ignora campos ausentes en JSON antiguo) y un validador central (`MissionValidator`) usado por editor y runtime: ids duplicados, `nextEvent*` inexistentes, campos obligatorios por tipo, referencias a naves/armas/localizaciones/POIs, softlocks (series sin salida). Botón "Validate" en el editor.
2. **Payload tipado sin romper JSON legacy**: mantener `data1..data20` para nodos existentes; para nodos nuevos añadir campos dedicados a `MissionEvent` (p. ej. `targetId`, `poiId`, `npcId`, `itemId`, `count`, `credits`, `xp`, `reputationFaction`, `reputationDelta`, `dialogueId`, `rewardJson`) o un `payloadJson` opcional, con helper de parseo; el editor renderiza inputs concretos en `NodeTypes` y el runtime llama a `RPG/*Functions` / POI API.
3. **Nuevos nodos RPG/planetarios** (añadir en `NodeTypes` + `NodeDescriptions` + lista `WindowFunctions.Draw_AddEvent` + handler en `MissionFunctions`):
   - Condiciones: `if_poi_visited` / `if_poi_state`, `if_item_count`, `if_credits`, `if_reputation`, `if_profession`/`if_species`, `if_quest_state`, `if_npc_relation`, `if_on_foot`/`if_landed`, `if_faction_control`.
   - Acciones: `grant_credits`, `grant_xp`, `add_item`/`remove_item`, `change_reputation`, `set_quest_state`/`set_quest_objective`, `start_dialogue`/`show_dialogue_choice`, `spawn_npc`/`despawn_npc`, `spawn_poi_prop`/`interact_poi`, `mark_poi_discovered/looted`, `open_market`, `repair_ship`, `complete_mission`/`fail_mission`.
   - Objetivos: `set_quest_objective` con texto/contador; `if_objective_complete`; recompensas declarativas (`rewardJson`: créditos/XP/items/reputación).
   - Todos deben delegar en APIs validadas (`PlayerProfileFunctions`, `InventoryFunctions`, `ReputationFunctions`, `QuestLogFunctions`, `../../Galaxy/PlanetNavigation` POIs) y no tocar estado directamente desde el nodo.
4. **Misiones manuales como plantillas reutilizables**: añadir nodo/cabecera `missiontemplate` (o metadatos en `Mission` extensible) con parámetros (`{{poi}}`, `{{npc}}`, `{{faction}}`, `{{item}}`, `{{count}}`); el generador procedural instancia la misma `Mission`/`MissionEvent[]` sustituyendo parámetros (así editor y generador comparten formato, como pide H8).
5. **Localizaciones/POIs/NPCs como datos**: exponer POIs de `PlanetPOIs.json` con IDs estables (hoy `PlanetNavigation` usa nombre) y un catálogo de NPCs/diálogos; añadir a `WindowFunctions.Draw_DisplayLocation` la lista de POIs planetarios y a la ventana de info catálogos RPG.
6. **Ampliación de runtime**: extender `MissionFunctions.RunEvent` con los nuevos handlers y `MissionDataFunctions` para indexar plantillas/definiciones; considerar mover el dispatch a una tabla `Dictionary<string, Action<MissionEvent...>>` para evitar más `else if` en el god-file y facilitar tests unitarios de validación/handlers.
7. **Editor UX (sin rehacer framework)**: añadir botón Validate, resaltar links rotos, autosave/backup al guardar, y documentar atajos. Mantener el estilo del editor existente; si se quiere converger con MainMenu (TIE-Wing) hacerlo como tarea de UI separada, no bloquea H8.

### Riesgos a vigilar
- `MissionEvent` con 20 strings sin tipo es propenso a errores; no añadir más nodos nuevos sobre `dataN` sin helpers/validación.
- `MissionFunctions` (~5k líneas) y `WindowFunctions` (~2.3k) ya son god-files: nuevos handlers en archivos `RPG/Missions/*Functions` invocados desde `RunEvent` para no engordar más.
- Nodos legacy sin handler (`loadsingleshiponground`, `fadeinfromcolour`, `fadetocolour`, etc.): ocultarlos/marcarlos como "no soportado" en el editor o implementar handlers antes de que un autor cree misiones rotas.
- Persistencia de misiones: el editor guarda en `Custom Missions/` (archivo del usuario); H8 necesita plantillas versionadas del proyecto (p. ej. `Resources/files/MissionTemplates/` o `missions/`) y IDs de instancia estables en save.
