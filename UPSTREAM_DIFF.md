# UPSTREAM_DIFF.md — Fork vs `MichaelEGA/Open-Galaxy` (H0)

Fecha: 2026-12-18.

## 1. Identidades comparadas

| Ref | SHA | Fecha | Mensaje |
|---|---|---|---|
| Fork HEAD (`main`, `origin/main`) | `3be7af8447958e0c048d2fd3ddcb8d02196650a1` | 2026-12-10 | `Fixed sound when hitting npc` |
| Upstream HEAD (`MichaelEGA/Open-Galaxy` `main`, `refs/heads/main`) | `3c642b3eb29e20c63747b5dcb8f77078e3e6ce92` | 2026-12-09 | `Updated: unified ship script code` |
| Merge base común | `ece198f2cc` | 2026-11-12 | `Updated: hud prefab` |
| Remotes locales | `origin` = `https://github.com/lopiv2/Open-Galaxy.git` | — | No hay remote `upstream` configurado |

Método: el clon local es **shallow** (`.git/shallow` presente), por lo que `git merge-base` local no es fiable. La ascendencia se verificó con la **GitHub Compare API** (`MichaelEGA/Open-Galaxy` `3be7af8...main` y `lopiv2/Open-Galaxy` `ece198f2...main`) y con `git fetch --no-tags https://github.com/MichaelEGA/Open-Galaxy.git main` (solo para comparar, no se modificó historia ni remotes).

Resultado: **diverged** — fork **116 commits por delante** de `ece198f2` (0 detrás); upstream `main` **4 commits por delante** de `ece198f2` (0 detrás). Desde el merge base:

- Fork: `2.836` archivos cambiados, `+517.277 / -53.148` líneas (`git diff --shortstat ece198f2..HEAD`; 114 commits no-merge visibles localmente + merges).
- Upstream: `44` archivos cambiados, `+1.920 / -1.865` líneas (`git diff --stat ece198f2..FETCH_HEAD`).
- **16 archivos han sido tocados por ambos lados** (riesgo de conflicto si se intenta merge/cherry-pick).

## 2. Qué aporta el fork respecto al merge base (116 commits)

Áreas principales (ver `git log --oneline ece198f2..HEAD`):

- **Galaxy Mode / free roam**: mapa galáctico (`GalaxyMapController`, `GalaxyMap3DView`), hyperrutas (`GalaxyRoutes`), selección de facción/láser, entrada planetaria (`GalaxyPlanetEntry`), POIs (`PlanetNavigation`, `PlanetPOIs.json`, `LandingZone`).
- **Terreno y clima**: `TerrainGenerator`, `TerrainStreamer`, datos por planeta en `Assets/Resources/files/terrainData/*.json`, nubes/océano/día-noche/clima, vegetación/árboles/grass, viento.
- **A pie y vehículos**: `GroundCharacterController`, `FootWeaponCombat`, `PilotableVehicle`, `PilotableWalkerVehicle`, animaciones humanoides, S-foils/aterrizaje (`SoftLanding`).
- **Capa RPG y contenido nuevo (últimos commits, 2026-12-10)**:
  - `6a5b2ec` `Add RPG character creation and foot combat`: `Assets/Scripts/RPG/**` (M01 Core/Inventory/Progression/Persistence, M02 Character JSON, M03 Combat + NPCs), `SpeciesTypes.json`, `ProfessionTypes.json`, `ItemTypes.json`, `EnemyTypes.json`, `WeaponTypes.json` ampliado, pantalla de personaje (`GalaxyModeScreen`, `GalaxyCharacterCreator`, `GalaxyCharacterPreview`), animaciones de combate, save v2 (`GalaxySaveData`), hooks en `PlanetNavigation` y `DamageSystemFunctions`.
  - `2a2313d` `Fixed lifebars`, `a9817e6` `Added npc lifebar`, `3be7af8` `Fixed sound when hitting npc` (HUD/enemigos/melee/audio).
- **Persistencia**: `GalaxySaveData` v2 con 3 slots + auto, migración legacy v1→slot1 y `rpgJson` opaco; `galaxy_save.json` sigue existiendo como legacy de importación.
- **Docs de auditoría previa**: `PROJECT_AUDIT.md`, `CURRENT_SYSTEMS.md`, `ROADMAP.md`, `ARCHITECTURE.md`, `TECHNICAL_DEBT.md`, notas de aterrizaje/armas/mapa/retarget/allegiances.

## 3. Qué aporta upstream y el fork aún no tiene (4 commits)

| Commit | Fecha | Mensaje | Contenido principal |
|---|---|---|---|
| `1e910e98` | 2026-11-23 | `Fixed: missing cockpit texture` | Añade `cockpit.png` + meta y ajusta materiales `cockpit.mat` / `windows.mat` de la cabina X-Wing |
| `e96757ea` | 2026-12-07 | `Added: turn on and off controller vibration` | Vibración de mando en `OGInputFunctions`, settings (`OGSettings*`) y `AudioFunctions` |
| `69dbc43f` | 2026-12-07 | `Updated: vibration wont run when keyboard control is active` | Evita vibración cuando el input activo es teclado/ratón |
| `3c642b3e` | 2026-12-09 | `Updated: unified ship script code` | Refactor grande de naves: divide `LargeShip` en `FlightControlAI_Large(+Functions)` y `FlightControlSystem_Large(+Functions)`, mueve `TargetingSystem` a `SmallShip/`, toca `Ship`, `DamageSystem`, `EnergyWeapon`, `LaserTurret`, `Torpedo`, `Scene*`, `MissionFunctions`, `Hud*`, `DockingFunctions`, etc. |

### Archivos upstream (44, `git diff --name-status ece198f2..FETCH_HEAD`)

```
M  Assets/Data/objects/cockpit/xwing/cockpit.mat
A  Assets/Data/objects/cockpit/xwing/cockpit.png (+ .meta)
M  Assets/Data/objects/cockpit/xwing/windows.mat
M  Assets/Scripts/Audio/AudioFunctions.cs
M  Assets/Scripts/Hud/HudFunctions.cs
M  Assets/Scripts/Hud/HudFunctions_Old.cs
M  Assets/Scripts/Input/OGInputFunctions.cs
M  Assets/Scripts/Mission/MissionFunctions.cs
M  Assets/Scripts/OGCamera/OGCamera.cs
M  Assets/Scripts/OGCamera/OGCameraFunctions.cs
M  Assets/Scripts/Scene/Scene.cs
M  Assets/Scripts/Scene/SceneFunctions.cs
M  Assets/Scripts/Settings/OGSettings.cs
M  Assets/Scripts/Settings/OGSettingsClass.cs
M  Assets/Scripts/Settings/OGSettingsFunctions.cs
M  Assets/Scripts/Ships/DockingFunctions.cs
A  Assets/Scripts/Ships/LargeShip/FlightControlAI_Large.cs (+ .meta)
A  Assets/Scripts/Ships/LargeShip/FlightControlAI_LargeFunctions.cs (+ .meta)
R  Assets/Scripts/Ships/LargeShip/LargeShip.cs -> FlightControlSystem_Large.cs (R053)
A  Assets/Scripts/Ships/LargeShip/FlightControlSystem_LargeFunctions.cs (+ .meta)
D  Assets/Scripts/Ships/LargeShip/LargeShip.cs.meta
D  Assets/Scripts/Ships/LargeShip/LargeShipAIFunctions.cs (+ .meta)
D  Assets/Scripts/Ships/LargeShip/LargeShipFunctions.cs (+ .meta)
M  Assets/Scripts/Ships/Ship.cs
M  Assets/Scripts/Ships/ShipSystemFunctions.cs
M  Assets/Scripts/Ships/SmallShip/AvoidCollisionsFunctions.cs
M  Assets/Scripts/Ships/SmallShip/DamageSystemFunctions.cs
M  Assets/Scripts/Ships/SmallShip/FlightControlAI_SmallFunctions.cs
R  Assets/Scripts/Ships/TargetingSystem.cs -> Assets/Scripts/Ships/SmallShip/TargetingSystem.cs
R  Assets/Scripts/Ships/TargetingSystemFunctions.cs -> Assets/Scripts/Ships/SmallShip/TargetingSystemFunctions.cs
M  Assets/Scripts/Weapons/EnergyWeaponFunctions.cs
M  Assets/Scripts/Weapons/LaserTurret.cs
M  Assets/Scripts/Weapons/LaserTurretFunctions.cs
M  Assets/Scripts/Weapons/Torpedo.cs
M  Assets/Scripts/Weapons/TorpedoSystemFunctions.cs
```

### Archivos modificados por ambos lados (16 — conflictos previsibles)

`cockpit.mat`, `windows.mat`, `AudioFunctions.cs`, `HudFunctions.cs`, `HudFunctions_Old.cs`, `OGInputFunctions.cs`, `MissionFunctions.cs`, `OGCameraFunctions.cs`, `SceneFunctions.cs`, `OGSettingsFunctions.cs`, `DockingFunctions.cs`, `LargeShip/LargeShipFunctions.cs` (eliminado en upstream, modificado en fork), `DamageSystemFunctions.cs`, `EnergyWeaponFunctions.cs`, `LaserTurretFunctions.cs`, `TorpedoSystemFunctions.cs`.

> **Estado (2026-12-18):** los 4 commits están integrados en la rama local `upstream-sync` (integrados sobre `main` vía fast-forward, sin push): cherry-picks de `1e910e98`, `e96757ea`, `69dbc43f` y `3c642b3` con resolución de conflictos en `AudioFunctions`, `TargetingSystemFunctions` y `cockpit.mat`, más adaptaciones del fork a la nueva arquitectura (`Ship` + `FlightControlSystem_Large`/`FlightControlAI_Large`) en HUD, `ShieldVisual(s)`, `GalaxyModeFunctions`, `GalaxyPlanetEntry` y `CombatTestTool`, con guards de nulos en `EnergyManagementSystemFunctions.GetInput` y `ShieldVisualFunctions.UpdateIntensity`. Verificado: compilación limpia y smoke de combate capital/beacon sin errores nuevos.

## 4. Recomendación

- **No hacer merge ciego** de upstream `main`: el refactor de naves (`3c642b3`) choca con Galaxy Mode/RPG y con la capa de daño/hostilidad del fork; además el fork depende de `Ship.cs`, `DamageSystemFunctions`, `TargetingSystemFunctions`, `MissionFunctions`, etc.
- Cuando se decida integrar upstream, hacerlo por partes y con smoke test tras cada una:
  1. `1e910e98` (textura de cabina X-Wing) — bajo riesgo; cherry-pick o tomar `cockpit.png`/materiales.
  2. `e96757ea` + `69dbc43f` (vibración de mando + guard keyboard gating) — bajo riesgo; revisar ajuste en `OGInputFunctions`/settings.
  3. `3c642b3e` (unified ship script code) — **alto riesgo**; tratar como tarea propia post-H0, comparar `LargeShip`/`SmallShip`/`TargetingSystem`/`DamageSystem` y ejecutar regresión espacial completa antes de aceptar.
- Mientras tanto, documentar en el tablero/roadmap que el fork está 4 commits detrás en upstream y que el H0 no requiere integrarlos todavía.
