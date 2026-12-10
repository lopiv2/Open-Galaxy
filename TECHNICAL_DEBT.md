# TECHNICAL_DEBT.md — Milestone 00 (known debt, ordered by RPG risk)

## P0 — Fix or route around before M01

1. **Uncommitted Galaxy work.** 9 modified + 6 untracked files (`GalaxyCharacterCreator/Screen/Preview`,
   `GalaxyModeFunctions`, `GroundCharacterController`, `FootWeaponCombat`, `GalaxySaveData`,
   `MainMenuFunctions`, `Menu.json`, `terrain.mat`). Risk: M01 builds on a moving base. Action: commit or
   stash-decide before M01; RPG must not fork copies of these files.
2. **158 ships with no `Allegiances.json` entry** (`PENDING_SHIP_ALLEGIANCES.md`: blacksun/cis/felempire/
   firstorder/kraytempire/mandalorian/misc/none/oldrepublic/sithempire). A `Default`-layer fallback prevents
   the old NRE crash, but mis-teamed ships fight wrong. M06 needs the mapping decisions
   (`sithempire→sith`, `kraytempire→krayt`, new vs reuse for the rest); M01–M05 must not add new allegiances.
3. **Single-slot unversioned-feeling save.** `galaxy_save.json` has `version=1` but no migration, no slots, no
   autosave rotation; vehicle entries keyed by `displayName` (fragile). M01's save v2 must fix keying
   (stable `type` IDs) + migrate v1.

## P1 — Will slow every milestone until addressed

4. **God files.** `MissionFunctions` (~4900 lines), `MainMenuFunctions` (~1800), `TargetingSystemFunctions`,
   `SceneFunctions` (~1400), `HudFunctions` (~2300), `GalaxyPlanetEntry` (~2050), `TerrainStreamer` (~1800).
   No unit seams. Rule: extend via new small `RPG/*Functions` files + new event/JSON types; never append more
   bulk to these files.
5. **Hardcoded character tables.** Species/professions live in `GalaxyCharacterCreator.cs`, not JSON — violates
   the project's own data-driven rule and blocks M02's "add without code". M02 must port, not duplicate.
6. **One foot weapon.** `WeaponTypes.json` has a single `dh17_blaster`; the pipeline is generic but unproven for
   N weapons. M03 must add 2–3 weapons before claiming "modular weapon system".
7. **Foot combat is one-sided.** No enemy HP/AI/damage/death. `VehicleLaserImpact` FX exists; damage model does not.
8. **No automated tests.** Test Framework package installed, zero game tests, one dead NUnit import. Manual gates
   only (`TestAwingTatooine`, combat F-keys, editor preview windows). M12 must add the first real coverage; each
   earlier milestone must at least record its manual test path.
9. **`terrain.mat` modified in working tree.** Terrain material churn + `TerrainStreamer` complexity = lighting/
   detail regressions risk for M07/M10. Freeze material changes except via `PlanetTerrainPreviewWindow`.

## P2 — Hygiene (fix opportunistically)

10. `cargo` is an opaque string; `era` unread; `independent` never hostile by matrix — fine for space sim,
    but M07/M09 need structured cargo manifests and era-aware spawns.
11. Menu Galaxy branch is code-injected parallel hierarchy — every new screen must update `ActivateParentMenu`
    or Back/Esc strands users.
12. Docs split across EN/ES feature notes (`README_Aterrizaje`, `INSTRUCCIONES_*`, `PILOT_MIXAMO_RETARGET`,
    `WEAPONS.md`, alliance log) with no index — these 5 milestone docs are now the index; link, don't duplicate.
13. `Temp.txt` + `SelectedFileNames.txt` + `Screenshots/` untracked clutter — decide keep/delete in M12 cleanup.
14. `GameObjectUtils.cs` dead NUnit import; `Hud_Old.cs` legacy file — remove or explicitly mark legacy in M12.
15. `MapDisplayOffsets` single-entry hack (Geonosis) — acceptable, but M09/M10 map work must generalize (zoom
    validation) rather than stacking offsets.

## What is NOT debt

- `JsonUtility` + `Resources/` instead of ScriptableObjects: deliberate, consistent, and sufficient — keep.
- `TaskManager` coroutines instead of async: consistent — keep.
- Stations-as-`LargeShip`s: sound reuse — keep, add services UI around it in M08.
- Spanish comments/logs in Galaxy code: working-language reality, not a defect — keep tone, write new docs in EN.
