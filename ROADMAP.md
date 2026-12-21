# ROADMAP.md — Milestone 00 (M01–M12 sequencing + MVP trace)

Principle: game stays playable after every milestone. Each milestone reuses a named foundation system
and extends `galaxy_save.json` monotonically (v1 → v2 → …). Milestones map 1:1 to master-plan §5.

## M01 — RPG Core (do first; unblocks everything)

- Build: `RPG/Core` (`PlayerProfile`, `GameEvent` bus, stable-ID registry) + `RPG/Progression` (attributes,
  XP/levels) + `RPG/Inventory` (generic items) + `RPG/Persistence` (**save v2**: slots, versioning, migration,
  autosave rotation) + quest-log shell + currency + reputation-data shell.
- Reuse: `GalaxySaveManager` pattern, `Export/ImportAmmo` idiom, `AddToMissionLog` channel.
- Depends on: nothing new. Reconcile uncommitted `GalaxyCharacterCreator/Screen/Preview` (commit or port tables to JSON).
- Acceptance: create profile → earn XP (POI visit hook) → level → save/Continue in slot → autosave fires; no regressions in space or planet play.
- MVP items unblocked: 10 (XP/level), 17 (save/resume foundation).

## M02 — Character Creation (data-driven)

- Build: `SpeciesTypes.json` + `ProfessionTypes.json` (port hardcoded tables), starting equipment/faction,
  add-without-code path (new JSON row + prefab path + validation tool).
- Reuse: `GalaxyModeScreen` dropdown rows + layer-30 preview; `GroundCharacterController` prefab select;
  `ApplyShipBonuses` multiplier pattern.
- Acceptance: add a new species/profession via JSON only; proxies explicitly flagged until models exist.
- MVP: 1 (create character), 2 (species/profession/faction).
- Status 2026-12-21: JSON catalogs wired (species/professions/attributes/kits). Modular character system
  landed: headless profession bodies (`twilek_explorer`, `zabrak_explorer`; BODY dropdown) × species heads
  attached to the Head bone at runtime (`twilek`, `zabrak`, `mon_calamari`, `rodian`; HEAD dropdown,
  per-species skin color slots). Remaining: female variants, NPC migration to the new prefabs, more
  species/bodies, Play-Mode validation pass. See CURRENT_SYSTEMS.md §3 and Trello Hito 3.

## M03 — Ground Combat (make foot play a real loop)

- Build: foot `Health` (player + enemy), personal shields, stamina/energy, sprint/jump (extend controller tuning),
  weapon handling/aim/shoot/reload/switch (extend catalog — do NOT rewrite bolt pipeline), damage/armor/
  resistance calc, **enemy AI** (extend ship-AI tag idiom to foot: patrol/engage/take-cover), death/respawn.
- Reuse: `FootWeaponCombat` pipeline, `VehicleLaserImpact` FX, `GroundCharacterController` cameras.
- Acceptance: duel loop vs armed ground AI with HP bars, ammo, death→respawn, F5/F-key test coverage.
- MVP: 8 (fight on foot).

## M04 — NPC System (talk before you trade)

- Build: `NPC` defs (JSON), spawner (extend POI creature/prop roster), factions/occupations, interaction entry,
  `Dialogue` manager + conditions (reputation/profession/quest flags), reputation-gated branches.
- Reuse: `PlanetNavigation` POI placement, `scene.objectPool`, mission-log channel, `GetHostility` inputs.
- Acceptance: approach NPC → dialogue → conditional branches → quest hook fires.
- MVP: 6 (interact with NPCs).

## M05 — Quest System (the Starfield half)

- Build: quest framework (types: combat/delivery/exploration/collection/escort/investigation/bounty/
  protection/infiltration; objectives/prereqs/rewards/failure/persistence), journal UI (menu-styled), integration
  with space + planet play.
- Reuse: `MissionEvent` idiom (new quest event types, NOT a `MissionManager` rewrite) + visited-POI objectives.
- Acceptance: accept → track → complete → reward across one space + one planet quest; progress survives save.
- MVP: 7 (accept missions), 16 (complete missions).

## M06 — Factions & Reputation (make choices stick)

- Build: faction defs (extend `Allegiances.json`), player standing map, inter-faction relations, hostility
  thresholds, NPC/access/mission gating, reward/penalty pipeline.
- Reuse: `GetHostility*` as sole oracle (add standing inputs), `SelectedFaction` picker, map coloring.
- Acceptance: standing changes alter NPC reactions, access, and spawn hostility; persisted in save.
- MVP: 15 (build reputation).

## M07 — Inventory & Economy (connect ground to galaxy)

- Build: item/resource defs, harvesting (link planetary abundance → `TerrainStreamer`/`PlanetPOIs` biomes),
  merchants, supply/demand pricing, currency flow, merchant inventories.
- Reuse: ammo stack pattern → generic stacks; footstep-texture → resource-abundance mapping.
- Acceptance: harvest → inventory → sell at merchant with dynamic prices; save round-trips.
- MVP: 9 (collect), 11 (improve equipment), 12 (trade).

## M08 — Space Stations (inspect first, then fill gaps)

- Inspect: `DockingFunctions` + stationary-`LargeShip` stations + `activatedocking`/`displayhangarlaunch` events
  (already complete physically).
- Build only the missing: docking UI flow, interiors, NPCs/merchants, mission boards, repair, faction services.
- Acceptance: dock → walk/service loop (trade, repair, board, missions) → undock; no physics regressions.
- MVP: 13 (visit station).

## M09 — Galactic Simulation (abstract far, physical near)

- Build: `GalaxySim` tick (civilian/cargo/passenger/patrol/pirate/fleet intents, commercial routes, cargo manifests),
  persisted sim state, spawn-physical-on-approach (reuse `LoadSingleShip`), despawn-to-abstract on leave.
- Acceptance: traffic visible near player, plausible totals far away, state survives save/load, no perf collapse.
- MVP: 14 (civilian + hostile encounters).

## M10 — Procedural Generation (seeded, consistent)

- Build: seeded generators for missions/encounters/POIs/resources/NPC placements/events/trade, conditioned on
  planet type × faction ownership × player level × galactic state.
- Reuse: `StarSystems.seed`, FastNoiseLite, POI roster weights.
- Acceptance: same seed → same content; content fits biome/faction/level; no floating/buried spawns (tile-height rule).

## M11 — AI Conversation & Voice (optional by design)

- Build: `ILLMProvider` abstraction + local stub, contextual NPC dialogue, personality/memory cache, TTS + optional STT.
- Hard rules: LLM never writes state; all mutations via validated `RPG/*Functions`; works fully offline without keys.
- Acceptance: with provider configured → contextual voiced dialogue; without → identical gameplay with canned lines.

## M12 — Testing & MVP Release

- Build: `RPG/Developer` menu (character/inventory/weapon/mission/faction/NPC/traffic/POI/economy debuggers,
  save/load tests) + automated gameplay tests (first real coverage in repo) + MVP checklist run.
- Acceptance: all 17 MVP items pass end-to-end (see trace), docs updated, no regressions.

## MVP trace (master-plan §7 → where each lands)

| # | MVP requirement | Lands in | Foundation today |
|---|---|---|---|
| 1 | Create a character | M02 | Screen + creator exist (hardcoded) |
| 2 | Select species/profession/faction | M02 | Picker exists; needs JSON-ify |
| 3 | Travel through the galaxy | — | DONE (map + hyperroutes) |
| 4 | Land on planets | — | DONE (entry + soft landing) |
| 5 | Explore planetary environments | — | DONE (terrain + POIs + vehicles) |
| 6 | Interact with NPCs | M04 | Ambient only → interaction |
| 7 | Accept missions | M05 | Scripted only → quest framework |
| 8 | Fight enemies on foot | M03 | One-way shooting → full combat |
| 9 | Collect resources | M07 | FX only → harvestable resources |
| 10 | Earn XP and level up | M01 | Missing → core |
| 11 | Improve equipment | M07 | 1 weapon → equipment/inventory |
| 12 | Trade resources | M07 | Missing → economy |
| 13 | Visit a space station | M08 | Docking physical only → services |
| 14 | Civilian + hostile spacecraft encounters | M09 | Spawns exist → sim |
| 15 | Build faction reputation | M06 | Static teams → standing |
| 16 | Complete missions | M05 | Scripted only → persistent quests |
| 17 | Save and resume | M01 | Single slot → slots/autosave/versioned |

## Stop-rules (from master plan §6, enforced per milestone)

1. Inspect relevant systems first. 2. Plan + files-to-touch + dependencies. 3. Implement. 4. Integrate.
5. Compile. 6. Run test tools. 7. Update docs. 8. Report done + remaining. Never start the next milestone
until acceptance passes; never rebuild an existing system without a documented technical reason.
