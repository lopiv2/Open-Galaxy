# PROJECT_AUDIT.md — Milestone 00 (Open Galaxy RPG)

> **Nota de vigencia (2026-12-18):** este documento es el snapshot histórico del Milestone 00 en `865b6af9`. El estado actual en HEAD `3be7af84` (incluye capa RPG M01–M03) está en [`AUDIT.md`](AUDIT.md); entregables H0: `UPSTREAM_DIFF.md`, `MISSION_EDITOR_AUDIT.md`, `BASELINE.md` y `ASSET_LICENSES.md`/`.csv`.

Date: 2026-12-10. Scope: full repository at `G:\Unity Projects\Open-Galaxy`, branch `main`, HEAD `865b6af9`.
Rule for this milestone: **no gameplay modifications** — audit and docs only.

## 1. What this project is

Open Galaxy is a Unity **X-Wing / TIE-Fighter style space sim** (Apache 2.0) built as a platform for
single-player scripted missions, plus a newer **Galaxy Mode free-roam layer** (fork work, partly
uncommitted) that adds: galaxy map → planet selection → atmospheric entry → procedural terrain →
soft landing → on-foot character + foot shooter → pilotable ground vehicles → POI exploration → single-slot sandbox save.

It is **not** an RTS and it is **not yet** an RPG. The RPG layer from the master plan (stats, XP,
inventory, dialogue, quests, reputation, economy, trading, NPCs) does **not exist yet** and must be
built on top — which is exactly what milestones 01–12 are for.

## 2. Verified baseline

| Item | Evidence |
|---|---|
| Unity | `ProjectSettings/ProjectVersion.txt`: `6000.6.8f1` |
| Render pipeline | `Packages/manifest.json`: URP `17.6.0`; `Assets/UniversalRenderPipelineGlobalSettings.asset` |
| Input | InputSystem `1.20.1` (`Assets/Scripts/Input/OGInput*.cs`); KBM + gamepad paths verified in code |
| Code size | ~175 `*.cs` files, ~79k lines (measured); ~55 `*.json` data files |
| Data format | `Resources/files/*.json` loaded via `Resources.Load` + `JsonUtility` (NOT ScriptableObjects): `ShipTypes`, `StarSystems`, `PlanetTypes`, `PlanetTerrainData` overlays (`terrainData/<Planet>.json`), `PlanetPOIs`, `PropsTypes`, `VehiclesTypes`, `WeaponTypes` (foot), `TorpedoTypes`, `Allegiances`, `Menu`, `Settings` |
| Missions | 18 mission JSON in `Assets/Resources/missions/` = 3 campaigns × 6 (`ANA`, `SAS`, `TGS`); external custom missions in `<persistentDataPath>/Custom Missions/` |
| Scenes | Single runtime scene `Assets/Scenes/MainScene.unity` + `MainScene/` lighting data; everything else is spawned at runtime from `Resources/` prefabs |
| Saves | `Application.persistentDataPath/galaxy_save.json` (v1, sandbox) + `settings.json`; no PlayerPrefs |
| Working tree | `git status`: 9 modified + 6 untracked files — all Galaxy Mode / menu / save work in progress (see §5) |

## 3. System inventory (complete / partial / missing)

**Complete and playable:** space flight + combat (small ships + large ships + turrets), energy/shield/hull/damage,
targeting + HUD, scripted mission engine (~70 event types, branching, capture/disable logic), mission editor +
ship/prop/vehicle creator windows, galaxy map + atmospheric entry + cloud/weather/day-night/ocean, procedural
terrain streaming (FastNoiseLite tiles, overlays/roads, vegetation/grass/wind, footstep audio by texture),
soft landing (Z, S-foil fold), on-foot controller (walk/run/aim cameras, boarding ring, vehicle enter/exit),
foot shooter (draw/holster/fire/reload, 1 weapon type, ammo persisted), pilotable speeder + walker with turrets,
POI navigation (beacons, waypoint, visited tracking), character setup screen (name/species/profession/faction/
ship/laser/planet + 3D preview), sandbox save v1 + F5 quicksave + Continue, settings persistence, audio/music
managers, camera stack, test harnesses (`GalaxyPlanetTestTool`, `CombatTestTool`).

**Partial (usable foundation, needs extension):**
- Character: name/species/profession exist but as **hardcoded C# tables** (`GalaxyCharacterCreator`), only 2 real
  character prefabs (3 species are proxies), bonuses are movement/ship-speed multipliers only.
- Factions: 16-entry static enemy matrix (`Allegiances.json`) drives combat targeting, but there is **no standing/
  reputation value** and 158 ships across 10 allegiances have no entry (`PENDING_SHIP_ALLEGIANCES.md`).
- Docking/stations: physical docking (`DockingFunctions`) is complete and mission-scriptable; stations are just
  stationary `LargeShip`s — **no interiors, merchants, mission boards, repair/trade UI**.
- Ground combat: player can shoot; there is **no enemy AI, no health/damage on foot, no death/respawn**.
- NPCs/creatures: ambient herds + static props only; no interaction.
- Persistence: single slot, no versioning/migration beyond `version=1`, no slots/autosave rotation.

**Missing (must be built in M01–M12):** player profile/attributes/XP/levels, generic inventory/items/loot,
equipment/armor, currency, quest log + mission framework beyond scripted events, dialogue manager + conditions,
NPC definitions/spawning/interaction, faction relationships + reputation effects, supply/demand pricing +
merchants, resources/trade goods, space traffic / galactic simulation, procedural missions/encounters, LLM
abstraction + TTS/STT, developer RPG debuggers, automated tests.

## 4. How the two game modes relate

- **Classic mode:** `MainMenu → Campaign → MissionBriefing/HangarLaunch → MissionManager.RunEventSeries` on a
  space `Scene`. Stateless per run.
- **Galaxy Mode (new):** `MainMenu → Start Game → Galaxy Mode/Character/Map → GalaxyModeFunctions.RunGalaxyMode`
  → free-roam `Scene` + `GalaxyMapController` + `GalaxyPlanetEntry` + `PlanetNavigation` + `SoftLanding` +
  `GroundCharacterController` + `FootWeaponCombat` + `GalaxySaveManager`. Persistent via `galaxy_save.json`.
- Both share: `Scene`/`SceneFunctions` spawning, `Ship` systems, `TargetingSystem`, `Hud`, `OGInput`,
  `Audio/Music`, `OGCamera`, `Allegiances` hostility.

## 5. Uncommitted work (in progress at audit time)

Modified: `AGENTS.md`, `Resources/files/Menu.json`, `Resources/objects/terrain/material/terrain.mat`,
`Scripts/Galaxy/{FootWeaponCombat,GalaxyModeFunctions,GalaxyPlanetTestTool,GalaxySaveData,GroundCharacterController}.cs`,
`Scripts/Menu/MainMenuFunctions.cs`.
Untracked: `zabrak_pilot.meta`, `Screenshots/`, `Scripts/Galaxy/{GalaxyCharacterCreator,GalaxyCharacterPreview,GalaxyModeScreen}.cs` (+metas).
Interpretation: the dedicated Galaxy character screen + preview + species/profession model is **new, unreviewed
work**. Milestone 01+ must either commit or reconcile it — not fork around it.

## 6. Acceptance of Milestone 00

- [x] Full repo inspected (code, data, scenes, docs, packages, settings).
- [x] No gameplay code modified (only these 5 new `*.md` files).
- [x] Reusable systems identified; duplication risks flagged (see `ARCHITECTURE.md`, `TECHNICAL_DEBT.md`).
- [x] Roadmap sequenced so the game stays playable after every milestone (see `ROADMAP.md`).
- [x] MVP criteria traced to existing vs. missing systems (see `ROADMAP.md` §MVP trace).
