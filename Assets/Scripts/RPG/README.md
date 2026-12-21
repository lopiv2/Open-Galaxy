# RPG layer — M01 Core (implementado)

Capa RPG independiente sobre el space sim + Galaxy Mode. Reglas de
`ARCHITECTURE.md`: state holder + `*Functions` estáticos, JSON en
`Resources/files/` + `JsonUtility`, coroutines/`Task`, eventos
gameplay → RPG. Ningún sistema de gameplay depende de `RPG/*`.

## Módulos M01

| Carpeta | Ficheros | Responsabilidad |
|---|---|---|
| `Core/` | `RPGEventBus`, `PlayerProfile` + `PlayerProfileFunctions`, `RPGBootstrap` | Bus de eventos, perfil runtime (singleton persistente), bootstrap idempotente |
| `Progression/` | `Progression` | Curva XP, niveles, fuentes M01 (POIs + kills) |
| `Inventory/` | `ItemTypes`, `InventoryFunctions`, `EquipmentFunctions` | Catálogo `ItemTypes.json`, stacks genéricos, slots arma/armadura |
| `Missions/` | `QuestLog`, `QuestLogFunctions` | Shell del quest log (datos + API + persistencia; framework en M05) |
| `Factions/` | `Reputation`, `ReputationFunctions` | Shell de reputación −100…+100 (efectos en M06) |
| `Persistence/` | `RPGSaveManager`, `RPGAutosave` | Hooks de snapshot, autosave 5 min al slot auto |

## Decisiones M01 (aprobadas)

- Saves: 3 slots manuales (`galaxy_save_slot1/2/3.json`) + auto (`galaxy_save_auto.json`).
  Legacy `galaxy_save.json` se importa una vez al slot 1 (sin borrarlo). F5 = slot actual.
- Atributos (7): Fuerza, Resistencia, Agilidad, Percepción, Inteligencia, Carisma, Técnica.
  Base 5 (rango 1–15), +1 punto libre por nivel (UI de gasto en M12).
- Quest log M01 = solo datos; visor en M05.
- XP: visita POI = 50; kill (víctima peleando contra el jugador) = 25/60/150/300
  según `shipClass` (fighter-small/medium/large/superlarge-station).
- Curva: coste(l→l+1) = floor(80·l^1.5); nivel máximo 50.

## Hooks en gameplay (3 ficheros, mínimos y documentados)

1. `Galaxy/GalaxySaveData.cs` — save v5: campos opacos `rpgJson`/`gameCoreJson`/`verticalSliceJson` + slots/auto + delegados `RpgSnapshotProvider/Consumer` + migración v1→v5 + import legacy + restauración de contexto (`onPlanet`/`onFoot`/aterrizado/posiciones). Guardado al volver al menú con Escape (`ExitMenu.ExitGame`). Cero referencias de tipos Galaxy → RPG.
2. `Galaxy/PlanetNavigation.cs` (`CheckArrival`) — `Emit("poi_visited")` solo en
   llegada real (`MarkVisited` de restore no emite: sin doble pago de XP).
3. `Ships/SmallShip/DamageSystemFunctions.cs` (`Explode_SmallShip`) —
   `Emit("ship_killed")` si `victim.targetingSystem.target == mainShip`.
4. `Menu/MainMenuFunctions.cs` — solo texto descriptivo del botón Continue.

## Probar (sin Unity a petición: pendiente de ejecución por el usuario)

1. `Tools/Open Galaxy/Test X-Wing en Tatooine` → volar a un POI → log `+50 XP`.
2. Destruir un caza que te ataca → log de kill XP.
3. F5 → existe `persistentDataPath/galaxy_save_slot1.json` con sección `rpgJson`.
4. `Continue Galaxy` → nivel/XP/créditos/inventario restaurados (log `profile_loaded` interno).
5. Esperar 5 min en partida → `galaxy_save_auto.json` + log `Autoguardado.`

## M02 - Character data-driven (implementado)

- Especies y profesiones viven en `Resources/files/SpeciesTypes.json` y
  `ProfessionTypes.json` (mismos multiplicadores que la tabla hardcodeada +
  modificadores de atributo, equipo/créditos/reputación inicial).
- **Profesiones cerradas (7, en inglés):** `pilot` (Pilot), `mercenary`
  (Mercenary), `bounty_hunter` (Bounty hunter), `diplomatic` (Diplomatic),
  `engineer` (Engineer), `smuggler` (Smuggler), `explorer` (Explorer).
  La antigua `commando` es ahora `mercenary` (alias para saves antiguos).
- Especie única por tipo. **Cuerpo por profesión, cabeza por especie**
  (2026-12-21): los prefabs de cuerpo van sin cabeza (`twilek_explorer`,
  `zabrak_explorer`, con `CharacterHeadSlot`) y la cabeza de la especie se
  cuelga del hueso `mixamorig:Head` al instanciar (`heads/*_head_01` +
  `CharacterHeadData` de normalización). Dropdowns BODY (profesión:
  `bodyOptions`) y HEAD (especie: `headOptions`); femeninas pendientes
  (fallback a macho). Registro completo en Trello (Hito 3) y CURRENT_SYSTEMS.md §3.
- `RPG/Character/`: DTOs (`SpeciesType`, `ProfessionType`), `CharacterCatalogFunctions`
  (carga + validación + `ApplyStartingAttributes/Kit`), `RPGNewGame` (evento `new_game_started`).
- `GalaxyCharacterCreator` mantiene su API pública; ahora mapea el catálogo (fallback legacy si falta el JSON).
- `GalaxyModeScreen`: notas de solo-lectura ATRIBUTOS + EQUIPO INICIAL.
- `StartGalaxyMode` emite `new_game_started` (Continue no) → resetea perfil y otorga el kit.

### Añadir una especie (sin tocar código)

1. Añade una fila en `SpeciesTypes.json` (`type` único en minúsculas).
2. `prefabResource`: ruta bajo `Resources/` del modelo. Si no existe, pon `"isProxy": true`
   y un `prefabResource` existente: el validador lo fuerza igualmente con un warning.
   Con cabeza modular: prefab en `Resources/objects/characters/heads/` +
   fila en `headOptions` (y `colorSlots` de piel si aplica); hornear con el
   menú `Galaxy > Build Explorer Body+Head Test Prefabs`.
3. Atributos entre −3 y +3 (se suman a la base 5), multiplicadores entre 0.5 y 2.0.
4. Al arrancar, el log avisa de filas inválidas (se saltan, no rompen el juego).

### Añadir una profesión (sin tocar código)

1. Añade una fila en `ProfessionTypes.json` (`type` único).
2. `startingItems`: `[{"itemId": "...", "count": N}]` con ids de `ItemTypes.json`.
3. `startingWeapons`: ids de `WeaponTypes.json` (la primera se equipa; las demás se desbloquean).
4. `startingArmor`: id de `ItemTypes.json` con `category: "armor"` (se añade y se equipa).
5. `startingStanding`: `[{"faction": "...", "standing": N}]` (−100…+100).
6. `startingCredits` ≥ 0.

## M03 - Ground Combat (implementado)

- `RPG/Combat/`: `FootVitals` (HP/escudo/estamina + muerte/respawn sin penalización),
  `CombatCalc` (fórmula documentada), `FootEnemy` + `FootEnemyAI` + `FootEnemyDirector`
  (Tusken cuerpo a cuerpo, data-driven vía `EnemyTypes.json`), `FootStatusHUD`
  (barras + XP + nivel).
- XP por kill a pie (`foot_kill`), salto (Espacio/mando Sur), sprint con estamina,
  cambio de arma (rueda/1-5/D-pad), `dl44_heavy` como 2ª arma del catálogo.
- Armadura activa: `protection` + `shieldBonus` en `ItemTypes.json` (2 armaduras).
- Snapshot perfil v2 (HP + escudo; v1 migra a lleno). Enemigos no persisten.
- Añadir enemigo = fila en `EnemyTypes.json` + prefab en `objects/creatures/`.

## M03b - Animaciones de combate (verificado en vivo)

- Arena de test: `FootCombatArenaTool.TestFootArena` (menú Tools o
  `Tools/Open Galaxy/Test combate a pie (arena)`): suelo 80x80 con colliders
  (tiles `Tile_Arena_*`), muros invisibles, cámara + OGCamera + audio,
  tusken instanciado delante. Sin planeta ni carga de galaxia.
- Puños del jugador (V / Este mando, sin arma): alternan PunchRight/PunchLeft,
  daño 6+FUE, alcance 3.2 m. Muerte por causa: melee→DyingMelee,
  pesado (dl44+)→FlyingBack, pistola→FallingBack. Hit: HitAim (apuntando) /
  HitBody (cuerpo a cuerpo). Salto: Pistol_jump. Tusken: Attack/HitBody/
  muertes por causa + DyingMelee.
- M03c - Stance cuerpo a cuerpo: V / Este alterna el modo (solo con arma
  envainada); en stance cada click / gatillo es PunchLeft. El tusken entra en
  `BouncingFight` a `stanceRange` (8 m, data-driven) y golpea alternando
  `PunchLeft` / `Attack` (50/50). Sonido `punch_normal` en cada puño (jugador
  y tusken). Daño del golpe en el fotograma de impacto (`strikeDelay` 0.45 s;
  salir del alcance lo esquiva).
- Clips pendientes del usuario: loop `MeleeStance` del jugador (se usa
  `Idle.anim` como placeholder); `Reload` sin clip.
- Timing de impacto: `strikeDelay` por tipo (tusken 0.45 s): el gesto sale
  al instante, el daño cae en el fotograma de contacto; salir del alcance
  durante el windup esquiva el golpe (tolerancia x1.3).
- ¡Ojo! Los takes reales dentro de cada FBX (verificado por nombre, no por
  orden): `Punching.fbx`=`Punching_Left`, `Punching_2.fbx`=`Punching_Right`
  (estados cruzados a propósito), muertes/punch con preview `__preview__`
  como primer sub-asset (asignar siempre por nombre de take).
- `Dying_melee` vive como take dentro de `Dying Backwards.fbx` (el usuario
  tenía razón). Pendiente (sin clip): `Reload`.
- Nota técnica: el prefab del tusken trae escala x30 de importación; el
  collider de `FootEnemy` compensa `lossyScale` (sin esto, hitbox gigante).
- Controllers en un solo sitio: `Data/.../readyrooms/characters/animations/`
  (`PlayerLocomotion` + máscara + `Driving.anim` movidos fuera de `Resources/`;
  cada prefab lleva su controller asignado, sin carga por `Resources`).

- Estados añadidos por editor (no YAML a mano): jugador `HitBody/PunchRight/
  PunchLeft/FlyingBack/FallingBack/DyingMelee/Jump` (+ capa Aim `HitAim`);
  tusken `Attack/HitBody/FlyingBack/FallingBack/DyingMelee`.
- Puños del jugador (V / Este mando, sin arma): alternan puños, daño 6+FUE.
- Muerte por causa: melee→`DyingMelee`, pesado (dl44 25)→`FlyingBack`,
  pistola (dh17 12)→`FallingBack`. Todo con fallback si falta el estado.
- Pendiente (sin clip): `Reload`. `DyingMelee` usa `Dying Backwards.fbx`:
  si el clip bueno es otro archivo, cambiar 2 líneas del script de estados.

## Deuda / diferido (no es olvido)

- UI de jugador por milestone (decisión confirmada): M02 hoja de personaje,
  M03 HUD completo (vida/escudo/estamina + barra XP/nivel), M04 diálogo,
  M05 diario, M07 inventario/comercio, M12 debuggers. Estilo MainMenu (AGENTS.md).

- Atribución precisa de kills (último golpe) → M03.
- Efectos de armadura/resistencias → M03. Efectos de reputación → M06.
- Framework de quests + diario UI → M05. Intervalo de autosave configurable → M12.
- Tests automatizados del RPG (dev menu + asserts) → M12.
