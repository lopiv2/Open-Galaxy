# ARCHITECTURE.md — Milestone 00 (as-built + RPG layer rules)

## 1. As-built patterns (follow them, don't fight them)

1. **State holder + static Functions.** Every major feature is a `MonoBehaviour` data bag
   (`Ship`, `Scene`, `Hud`, `MainMenu`, `GroundCharacterController`) with logic in a static
   `*Functions` class. New RPG systems MUST use the same split (e.g. `PlayerProfile` + `PlayerProfileFunctions`)
   so future contributors recognize the code instantly.
2. **Data-driven via `Resources/*.json` + `JsonUtility`.** Catalogs (`ShipTypes`, `StarSystems`, `PlanetTypes`,
   `PlanetPOIs`, `VehiclesTypes`, `WeaponTypes`, `Allegiances`, `Menu`, `Settings`) are plain JSON DTOs with
   thin `[Serializable]` wrappers in `Scripts/Scene/*.cs`. The RPG layer MUST use the same mechanism
   (`Resources/files/SpeciesTypes.json`, `ProfessionTypes.json`, `ItemTypes.json`, …) — do NOT introduce
   ScriptableObjects or a second config dialect without a documented technical reason.
3. **Coroutine Tasks, not async/await.** `Utils/TaskManager.cs` (`new Task(IEnumerator)`) drives mission series,
   galaxy entry, test auto-enter, save apply. RPG async flows (dialogue sequences, mission stages, sim ticks)
   MUST use `Task`/coroutines for consistency.
4. **Single runtime `Scene` root with pools.** `Scene.cs` owns prefab pools + GO pools + script pools
   (`smallShips/largeShips/turrets`) and per-frame `RecenterScene/AllocateTargets/AvoidCollision`. RPG spawns
   (NPCs, pickups, traffic ships) MUST register in `scene.objectPool` and reuse `PoolUtils`, never ad-hoc
   `Instantiate` storms.
5. **Hostility = `Allegiances.json` enemy matrix.** `TargetingSystemFunctions.GetHostility` is the single
   friend/foe oracle for HUD tint, AI targeting, turrets. Reputation work MUST extend this file's inputs
   (standing map) rather than forking a second oracle.
6. **Menu = `Menu.json` + code-injected Galaxy branch.** `MainMenuFunctions` builds submenus from JSON and
   dispatches via `functions[string]`. New RPG screens MUST reuse `ContentButton02/GameButton02/ContentButton03`
   + `TIE-Wing` white-on-gray + `informationRight="» ACTUAL"` + dropdown rows (AGENTS.md contract) and the
   layer-30 3D-preview pattern from `GalaxyCharacterPreview`.
7. **Saves = pretty `JsonUtility` JSON in `persistentDataPath`.** `settings.json` + `galaxy_save.json` v1 are
   the templates: `{version, savedAt, …}` + `*Manager` static class + timeout-guarded applier coroutine.
   RPG persistence MUST extend `GalaxySaveData` fields (credits/inventory/quests/reputation) with a version
   bump + migration, not a parallel save file. Current schema is v5: 3 manual slots + auto, opaque
   `rpgJson`/`gameCoreJson`/`verticalSliceJson` sections, atomic write with temp file, rotating
   `.bak`/`.bak2` fallbacks and corruption/migration checks. v5 persists the player context
   (`onPlanet`/`onFoot`/landed + positions) so Continue restores space, planet ship or on-foot;
   returning to the main menu through the Escape menu saves the current Galaxy Mode state.
   Persistent entities use ids from `GameIdRegistry`, never object references.

## 2. Runtime topology (today)

```
StartGame (starfield, settings)
 └─ MainMenu (Menu.json + Galaxy branch)
     ├─ Classic: MissionBriefing/HangarLaunch → Scene + MissionManager.RunEventSeries → space combat
     └─ Galaxy: GalaxyModeScreen/CharacterCreator → GalaxyModeFunctions.RunGalaxyMode
         → Scene + GalaxyMapController + GalaxyPlanetEntry
             ├─ in space: ships, beacon, HUD, TargetingSystem
             └─ on planet: TerrainStreamer → SoftLanding → GroundCharacterController
                 → FootWeaponCombat / PilotableVehicle|Walker + PlanetNavigation (POIs)
                     → GalaxySaveManager (galaxy_save.json)
```

## 3. Where the RPG layer lives (new code only)

```
Assets/Scripts/RPG/            NEW — one folder per master-plan module:
  Core/          PlayerProfile(+Functions), StableId registry (H2 domain events now live in Scripts/GameCore; RPGEventBus remains the gameplay→RPG bridge)
  Character/     Attributes, Species/Profession catalogs (JSON-ify GalaxyCharacterCreator tables)
  Progression/   XP, levels, skill hooks (consume POI-visit / kill / mission events)
  Combat/        Foot Health (damage/death/respawn), armor/resistance calc (extend FootWeaponCombat damage path)
  Weapons/       Foot weapon catalog expansion (NO rewrite of bolt pipeline — extend FootWeaponType)
  Equipment/     Armor/clothing slots (extend pilot prefab accessory pattern)
  Inventory/     Generic items (extend Export/ImportAmmo pattern to item stacks)
  NPC/           NPC defs, spawner (extend PlanetPOIs creature/prop roster pattern), interaction entry
  Dialogue/      Manager + conditions (reputation/profession/quest flags) + mission-log channel reuse
  Missions/      Quest framework (extend MissionEvent idiom + visited-POI objective reuse; NOT a MissionManager rewrite)
  Factions/      Standing map (extend Allegiance DTO + GetHostility inputs)
  Economy/       Credits, pricing (supply/demand), merchant inventories, resource↔terrain abundance link
  GalaxySim/     Abstract traffic/fleet ticks (persist in save), physical spawn on approach (reuse LoadSingleShip)
  ProcGen/       Seeded mission/encounter/POI/resource placement (reuse FastNoiseLite + seed conventions)
  Stations/      Docking-adjacent services UI (reuse DockingFunctions.Start/EndDocking; stations stay LargeShips)
  Persistence/   Save v2+ migration, slots, autosave rotation (extend GalaxySaveManager, keep file name)
  Developer/     In-game RPG debuggers (extend Tools menu + F-key overlay idiom)
  Audio/         Voice/bark hooks (extend AudioFunctions pools; LLM optional — §5)
```

Folder names map 1:1 to the master plan §3 so reviewers can trace requirements to code. If the repo already
has a folder that fits (e.g. `Scripts/Scene/` DTOs), put DTOs there and logic in `RPG/` — never two homes.

## 3b. Game Core (H2)

`Assets/Scripts/GameCore/` owns the authoritative run state (`GameState`), the game clock (`GameClock`),
the instance-owned domain event bus (`GameEventBus`), the persistent `GameIdRegistry` (owned by `GameState`,
never a static global) and the single facade (`GameSessionFunctions`).
It must stay independent of UI, scenes, gameplay and RPG. Gameplay emits through the facade; save
integration embeds `GameCoreSnapshot` as one opaque field of `GalaxySaveData` (no second save file).
See `Assets/Scripts/GameCore/README.md` for lifecycle, time rules and event ids.

## 3c. Vertical slice (H1)

`Assets/Scripts/RPG/VerticalSlice/` owns the one-system scenario (`Tatooine System` + mining planet +
trade post, factions `rebel`/`imperial`, seed 1977). `VerticalSliceSession` is the state holder;
`VerticalSliceFunctions` is the facade, driven by `GameClock` ticks and RPG/gameplay events. The
market (`RPG/Economy`) and escort (`RPG/Missions`) are plain DTOs + static functions, reusing
`PlayerProfileFunctions`, `InventoryFunctions`, `ReputationFunctions` and `QuestLogFunctions`.

The scenario is reproducible from `GameRng` and seeded ids in `GameIdRegistry`. Prices are bounded
functions of stock, so pirate shocks move supply/safety without escaping the catalog band. The
trade/mission board reuses `GalaxyModeScreen`'s MainMenu-style shell via `OpenCustom`; no second UI
dialect. Save integration is one opaque `verticalSliceJson` field inside `GalaxySaveData` v5.

In-world first approximation: `RPG/NPC/` adds `NpcTypes.json` rows for the merchant (`tosche_merchant`)
and escort mission giver (`tosche_escort_officer`) at `TOSCHE STATION` on Tatooine. `PlanetNpcDirector`
spawns the unique character prefabs (`rebel_pilot`/`ithorian_rebel`, carrying the inert-by-default
`WorldNpcInteractable` component) when the planet atmosphere is active; standing near one shows a HUD
prompt and `Y` (gamepad D-pad up) opens the merchant or mission view via
`GalaxyModeScreen.OpenWorldCustom` (own overlay canvas, since MainMenu is destroyed in Galaxy Mode).
The MainMenu H1 screen remains only as a test shortcut.

## 3d. Character Creator (editor tool)

`Assets/Editor/CharacterCreatorWindow.cs` (`Tools → Open Galaxy → Character Creator`) crea
personajes sin IA ni edición manual de YAML: parte de un modelo FBX/prefab o de los pilotos base
(`rebel_pilot` / `ithorian_rebel`), añade/completa `Animator` + `CharacterController` +
`GroundFootprints` + `WorldNpcInteractable`, asigna el `Animator Controller` elegido (por defecto
`PlayerLocomotion.controller`, el controlador único del proyecto) y guarda el prefab en
`Assets/Resources/objects/characters/<type>.prefab`. El mismo prefab puede registrarse en uno o ambos catálogos:
- **Playable** → actualiza `Resources/files/SpeciesTypes.json` (aparece en Galaxy Mode como especie seleccionable).
- **NPC** → actualiza `Resources/files/NpcTypes.json` (rol comerciante/ofercedor, planeta, POI, offsets, rango y saludo;
  `PlanetNpcDirector` lo instancia y `WorldNpcInteractable` abre su vista con `Y`).
`WorldNpcInteractable` queda inerte en la instancia del jugador (`Awake` lo desactiva sin `NpcType` configurado) y solo
se activa cuando el director configura una instancia NPC; por eso `rebel_pilot`/`ithorian_rebel` ya sirven a ambos roles.

**Importador GLB/glTF**: `Packages/com.unity.cloud.gltfast` (Unity glTFast 6.8.0, embebido en el repo para no depender
del login del Hub) importa `.glb`/`.gltf` como modelos/prefabs utilizables directamente como `source` del Character
Creator (cualquier `.glb`/`.gltf` importado bajo `Assets/Data/...`). Parche local mínimo en
`Runtime/Scripts/Material/MaterialGenerator.cs`: si un material referencia un tercer UV set (`texCoord >= 2`), URP
solo expone UV0/UV1; se registra un warning y se usa el canal por defecto en lugar de abortar la importación.

**Extractor GLB**: `Assets/Editor/GlbMaterialExtractorWindow.cs` (`Tools → Open Galaxy → Extract GLB Materials &
Textures`) lee el contenedor GLB, guarda las imágenes originales (`.png`/`.jpg`) en `<glb>/Textures` y crea materiales
`.mat` independientes en `<glb>/Materials` (shader glTFast + texturas reasignadas y flags normal/linear correctos).
Se ejecutó sobre un GLB de prueba: 4 `.mat` y 13 texturas extraídas. El modelo Jawa del proyecto es `Assets/Data/objects/readyrooms/characters/jawa/jawa.fbx` (FBX de Tegnemaskin, no GLB).

## 4. Dependency rules

- `RPG/*` may depend on: `Scene` pools, `Allegiances`/`GetHostility`, `HudFunctions.AddToMissionLog`,
  `GalaxySaveManager`, `PlanetNavigation` visited events, `FootWeaponCombat` catalog/ammo, `DockingFunctions`,
  `AudioFunctions`/`MusicFunctions`, `TaskManager`.
- Gameplay systems (`Ships`, `Mission`, `Galaxy`, `Hud`, `Menu`) MUST NOT depend on `RPG/*` — RPG hooks in via
  events (`GameEvent` bus) and save-field extensions. This keeps every milestone playable with RPG disabled.
- No new third-party dependencies without a milestone-plan entry: current stack (URP, InputSystem, NavAI
  package, Cinemachine, Timeline, VisualScripting) already covers needs through MVP.

## 5. AI-integration constraint (Milestone 11, design now)

The LLM layer MUST be: (a) optional (game fully playable without keys/services), (b) behind an abstraction
(`ILLMProvider`, local stub default), (c) **never writing game state directly** — it proposes dialogue text;
all stat/quest/inventory/faction mutations go through validated `RPG/*Functions` calls. TTS/STT are output/input
sinks only. No network calls from gameplay threads; cache personalities/memories as data, not code.

## 6. What NOT to do

- Do not rewrite `MissionManager`, `TargetingSystem`, `TerrainStreamer`, `FootWeaponCombat` bolt pipeline,
  or the menu dispatcher — extend via events, new event types, new JSON rows, new `RPG/` callers.
- Do not write raw `.prefab`/`.unity` YAML by hand — use Unity MCP `manage_asset` (AGENTS.md).
- Do not add a second save file, second faction oracle, second menu framework, or second JSON dialect.
- Do not verify in Unity play mode unless the user explicitly asks (AGENTS.md) — compile-check + test-tool
  paths (`GalaxyPlanetTestTool.TestAwingTatooine()`) are the default gates.
