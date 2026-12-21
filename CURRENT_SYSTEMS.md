# CURRENT_SYSTEMS.md — Milestone 00 (what exists, file by file)

> **Nota de vigencia (2026-12-18):** snapshot histórico del Milestone 00 en `865b6af9`. Para el estado actual en HEAD `3be7af84` (capa RPG M01–M03 y entregables H0) ver [`AUDIT.md`](AUDIT.md).

Conventions: `Functions` suffix = static logic; plain name = `MonoBehaviour` state holder.
Data lives in `Assets/Resources/files/*.json` (+ `terrainData/<Planet>.json`), parsed with `JsonUtility`.
All paths relative to repo root unless marked absolute.

## 1. Space sim (complete)

- `Assets/Scripts/Ships/Ship.cs` — flyable/AI small-ship hub (stats mirror `ShipTypes.json`: ratings for
  accel/speed/maneuver/hull/shield/systems/laser/wep/torpedo, `torpedoType`, `allegiance`, `era`, `cargo="no cargo"`).
  Logic delegated to systems below.
- `Ships/SmallShip/FlightControlSystem_Small(.cs)` + `FlightControlAI_Small(.cs)` + `EnergyManagementSystem` +
  `DamageSystem` + `WingSystems` — flight model, AI tags, power triangle, hull/shield damage, S-foils.
- `Ships/LargeShip/LargeShip(.cs)` + `LargeShipFunctions` + `LargeShipAIFunctions` — capitals/stations, tag AI
  (`movetowaypoint`, `circletarget`, speed presets, `targetsmallshipsonly`, turret modes/accuracy).
- `Ships/TargetingSystem(.cs)` — player targeting (next/closest/ahead/waypoint, autoaim) + AI allocation +
  `GetHostility` vs `Allegiances.json`. `dontSelectLargeShips` mission-settable.
- `Ships/ShipSystem(.cs)` — sub-targetable systems; mission event `activatesystemstargeting`.
- `Ships/DockingPoint.cs` + `DockingFunctions.cs` — **complete physical docking**: auto-find `*docking*`
  children (fallback synthesis), closest-free-point selection (`ls`-suffix filtering), `StartDocking` coroutine
  (thrust lock, wing/gear anim, rotation→position lerp, rumble + `clank01`), `EndDocking` ejection vectors,
  `CancelDocking`. Stations are stationary `LargeShip`s (e.g. `azzameen_station` hull 28500/shield 24000);
  **no station services UI**.
- `Weapons/EnergyWeapon(.cs)` — forward lasers (single/dual/all, charge, `CalculateWeaponDamage(power,rating)`,
  red/green/yellow pipeline, collision-layer management).
- `Weapons/TorpedoSystem(.cs)` + `Torpedo.cs` + `TorpedoTypes.cs` — lock-on ordnance; catalog
  `TorpedoTypes.json` (concussion/proton/heavy rocket).
- `Weapons/LaserTurret(.cs)` + `TurretTypes.cs` — capital turrets (placement limits, LOS `ClearToFire`, damage).
- `Weapons/WeaponManagement(.cs)` — selector (`lasers|ion|torpedos|plasma`, `single`, rapid-fire flag);
  mission hooks `activaterapidfire`, `setweaponselectiononplayership`.

## 2. Scripted missions (complete, space-only)

- `Scripts/Mission/Mission.cs` — `MissionEvent{eventID,eventType,conditionTime,conditionLocation,x/y/z,
  rot...,data1-20,nextEvent1-4,nodePosX/Y}` graph; untyped string data fields.
- `Mission/MissionData(.cs)` — campaign registry (`campaigns/descriptions/dates`, main + custom lists);
  internal `Resources/missions/*.json` + external `<persistentDataPath>/Custom Missions/*.json`, date-sorted.
- `Mission/MissionManager.cs` + `MissionFunctions.cs` (~4900 lines) — event-series interpreter:
  `RunMission` (build scene → preload locations/ships/planets/asteroids/tiles → one `Task` per
  `starteventseries` → `RunEvent` dispatch of ~70 types: docking, hyperspace, AI tags, spawn/load variants,
  `if*` branches incl. disable/scan/distance/cargo checks, choice nodes, objectives, camera/HUD/waypoint,
  music/video/VO queue, `savestring[100]` per-run memory, `exitmission/loadnext`). Proven by 18 shipped
  missions (disable-not-destroy capture loops, waypoint chases, hyperspace transitions).
- `Scripts/Hud/Hud(.cs)` (~2300 lines w/ functions) ? radar, braces/arrows, shield arcs + per-type icons,
  front/rear shield % readouts, energy management (allocation bars + throttle status gauge + key icons),
  crosshair speed/laser arch gauges anchored to reticle, waypoint, objectives, mission log, and weapon
  info buttons (WPN/MDE/NUM/MSP/WEP) synced to active weapon state. Skipped on foot
  (foot uses `GroundCompass`).
- `Scripts/Input/OGInput(.cs)` — unified KBM + gamepad (deadzones, expo curves, auto device-swap, rumble);
  `shipInputLocked` zeroes ship input while on foot.

## 3. Galaxy free-roam (complete as traversal prototype)

- `Scripts/Galaxy/GalaxyModeFunctions.cs` (821 lines) — static flow: flyable-ship scan
  (`scriptType==smallship && cockpitPrefab!=none`), 40 curated `StartPlanets`, `RunGalaxyMode` coroutine
  (spawn `MissionManager`+`GalaxyMapController`+`GalaxyPlanetEntry`, skybox/planet/suns/ships/beacon),
  faction/ship/laser/character setters, `MapDisplayOffsets` (Geonosis only).
- `Scripts/Galaxy/GalaxyModeScreen.cs` (958, untracked/new) + `GalaxyCharacterCreator.cs` (303, untracked/new)
  + `GalaxyCharacterPreview.cs` (355, untracked/new) — dedicated character screen (MainMenu-styled dropdown
  rows, 3D preview on isolated layer 30): name (16-char trim, randomizer), species/professions from the JSON
  catalogs (not hardcoded), faction/ship/laser/planet. **Modular bodies+heads (2026-12-21):** the BODY is
  chosen by profession (`ProfessionTypes.json` `bodyPrefabResource`/`bodyOptions`, dropdown BODY) and the
  HEAD by species (`SpeciesTypes.json` `headOptions`, dropdown HEAD): headless body prefabs under
  `Resources/objects/characters/` (`twilek_explorer`, `zabrak_explorer`) carry `CharacterHeadSlot`, which
  hangs the species head prefab (`heads/*_head_01`) from the `mixamorig:Head` bone; `CharacterHeadData`
  (reference bone lossy/height/rotation) normalizes scale/offset across rigs. Species with heads today:
  `twilek`, `zabrak`, `mon_calamari`, `rodian` (+ legacy integrated-head `human`/`ithorian`/`jawa`;
  `wookiee` still proxy). Per-species skin `colorSlots` tint by material name (`skin`/`head`→skin;
  `eye`/`cornea`/`horn` never tint). Prefabs are (re)built by editor menu
  `Galaxy > Build Explorer Body+Head Test Prefabs` (`Assets/Editor/GalaxyTwilekPrefabBuilder.cs`); choices
  persist as `headId`/`bodyId` in `galaxy_save.json`. Pending: female bodies/heads, NPC migration to the
  new prefabs, Play-Mode validation of preview/spawn combos.
- `Scripts/Galaxy/GalaxyPlanetEntry.cs` (~2050 lines) — space↔planet gateway: X near `navbuoy` beacon (150 m)
  or surface → fade → hide distant sphere → radius 15→60 km → spawn `TerrainStreamer` + hybrid clouds
  (3–6 shells + billboard puffs + horizon wall + whiteout) + weather/day-night/ocean/clock; `MinClearance=25 m`
  clamp; exit at AGL 1500 m. `ForceEnterForTest`, `ExitForHyperspace`, `GetActivePlanet`.
- `Scripts/Scene/TerrainGenerator.cs` (466) — pure FastNoiseLite mesher (8 noises + biome blend + cliffs/mesas/
  canyons, vertex-color masks, bilinear `GetHeightAtLocalPosition`).
- `Scripts/Scene/TerrainStreamer.cs` (~1800) — tile streaming (1 km tiles, 3 km + 8 km rings), per-tile
  materials (ground/detail/cliff/overlay modes incl. A* roads), vegetation/grass/wind, footstep-by-texture,
  water level/color/opacity, `TryGetFootstep`.
- `Scripts/Galaxy/PlanetNavigation.cs` (968) + `LandingZone.cs` (281) — POI system from `PlanetPOIs.json`:
  entry gate, per-POI beacon pillars, HUD waypoint (`TargetingSystem.waypoint`), H/Q/E cycling,
  arrival = `max(poi.radius,50)`, props/sites towns via `PlanetContentUtility`, pilotable spawns, R-target
  registration, ocean skip, creature herds. Visited set = closest analog to quest objectives (persisted).
- `Scripts/Galaxy/SoftLanding.cs` — Z to land/take off (≤250 m, hover 2 m, S-foil fold, engine mute, marker).
- `Scripts/Galaxy/GroundCharacterController.cs` (1083) — on-foot singleton: C near landed ship spawns
  `objects/characters/*` pilot, WASD+mouse third-person / over-shoulder aim cams, `CharacterController` +
  tile raycast stick, ship lock (`shipInputLocked`, flight off, `SoftLanding.suspended`), vehicle enter/exit,
  `EnterFootModeForTest`. **No health/damage/death.**
- `Scripts/Galaxy/FootWeaponCombat.cs` (1189) — foot shooter: F/Y draw/holster, LMB/RT fire, R/X reload,
  center-ray aim, shared ship bolt pipeline + tracer + muzzle light, animator layers, crosshair reuse,
  vehicle interlock, F5 quicksave. Catalog `WeaponTypes.json` — **currently 1 entry (`dh17_blaster`)**.
  Holstering plays the draw clip in reverse (manual normalized-time scrub with the Animator paused — the
  speed=-1 `Holster` state does not run backwards via `Play`) and then returns to Idle.
- `Scripts/Galaxy/PilotableVehicle.cs` (671) + `PilotableWalkerVehicle.cs` (1069) — drivable speeder (hover
  physics, dust, engine loop) + walker (terrain clamp, step block, reticle turrets, Q/Tab weapon cycle);
  definitions in `VehiclesTypes.json` (speeds, sounds, turret mounts).
- `Scripts/Galaxy/PlanetWeatherController` / `PlanetOceanController` / `PlanetDayNightController` /
  `PlanetClockHud` / `PlanetAltimeter` / `GroundCompass` / `GroundFootprints` / `VehicleDustTrail` /
  `ShipLandingDust` / `VehicleLaserImpact` — atmosphere + HUD + FX satellites (all complete, reusable).
- `Scripts/Galaxy/GalaxyRoutes.cs` + `GalaxyMapController` + `GalaxyMap3DView` — map + hyperroute stops
  (`hyperrouteStops[{route,order}]` in `StarSystems.json`).

## 4. Data catalogs (all JSON, all `JsonUtility` DTOs in `Scripts/Scene/*.cs`)

`ShipTypes` (100s of ships, small/large/stationary), `StarSystems` (1000s of systems: coords/seed/suns/
planetType/faction/relief/water/cliffs/vegetation/skybox/clouds/weather/time), `PlanetTypes` (city/desert/
forest/grasslands/ice/redplanet/tropical/volcanic/barren visuals), `terrainData/<Planet>.json` per-planet
overrides, `PlanetPOIs` (Tatooine: MOS EISLEY/ANCHORHEAD/TOSCHE/Mos Espa + Sandcrawler/X34/ATST + house sites +
Bantha/Tusken herds), `PropsTypes`, `VehiclesTypes`, `WeaponTypes` (foot, 1 entry), `TorpedoTypes` (3 entries),
`Allegiances` (16 factions, `enemy01-10` matrix), `Menu` (1508-line menu tree), `Settings`.

## 5. Menus, settings, save, audio, testing (complete for current scope)

- `Scripts/Menu/MainMenu(.cs)` + `MainMenuFunctions.cs` (~1800) — data-driven menu (`Menu.json` → submenus +
  button prefabs `ContentButton02/GameButton02/ContentButton03`, `TIE-Wing` white-on-gray style, dispatch via
  `functions[string]→Delegate`); Galaxy submenus are code-injected parallel hierarchy. `HangarLaunch`,
  `MissionBriefing`, `ExitMenu`, `StartGame` (starfield + settings load + window mode).
- `Scripts/Settings/OGSettings(.cs)` — `Resources/files/Settings.json` → `<persistentDataPath>/settings.json`
  (res, sensitivity, invert, autoaim, damage, quality, camera, window mode) with sanitize + apply.
- `Scripts/Galaxy/GalaxySaveData.cs` (328) — `galaxy_save.json` v1: planet/ship/faction/laser/name/species/
  profession, transforms, `onFoot+characterPos/Yaw`, ammo+unlocks, `visitedPois`, vehicle poses, `timeOfDay`/
  `weatherSeed`; `Save/LoadData/HasSave/Delete/ContinueGalaxyMode` + timeout-guarded `SaveApplier`. F5 +
  landing hooks. Single slot, no migration.
- `Scripts/Audio|Music|OGCamera|Particles|Utils` — pooled audio/VO/music crossfade, 4-camera URP stack
  (starfield/planet/cockpit), explosions, `TaskManager` coroutines, pool/JSON/material/noise/file-browser utils.
- Testing: **no automated tests** (Test Framework package present but unused; stray NUnit import in
  `GameObjectUtils.cs` is dead). De-facto harness: `GalaxyPlanetTestTool` (X-Wing/Tatooine space + on-foot
  incl. AT-ST teleport/land/board sequence) + `CombatTestTool` (fighter/capital, F5 reset, F6 freeze, F7 AI,
  F8 overlay) + `Tools/Open Galaxy/*` editor menus + `PlanetTerrainPreviewWindow` (terrain/POI/JSON editor).
- `Assets/Editor/` (20 tools): ship/vehicle/prop creators + JSON generators, planet-adder, map preview,
  terrain preview, scatter/tiler/material/rename/file-list utilities.

## 6. Explicitly missing (verified by grep + class survey)

No: generic inventory/items/loot, armor/equipment beyond one foot weapon, currency/credits, XP/levels/skills,
quest log/objective tracker, dialogue/choices/conditions, NPC definitions/spawning/interaction, merchants/
trade/market/pricing, resource harvesting, reputation/standing, traffic/simulation persistence, procedural
missions/encounters, LLM/TTS/STT layer, RPG developer debuggers. `cargo` is an opaque string; `era` is unread;
`Allegiances` is team-only, not standing.
