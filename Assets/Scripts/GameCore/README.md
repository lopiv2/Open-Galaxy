# GameCore (H2) — estado, reloj y eventos de dominio

Capa base del juego, **independiente de UI, escenas y del layer RPG**. Sigue el patrón del proyecto: un state holder `MonoBehaviour` (`GameSession`) + lógica en una clase estática `GameSessionFunctions`, DTOs `[Serializable]` con arrays para `JsonUtility`, y eventos con ids `snake_case` y detalle en `string`.

## Archivos

| Archivo | Responsabilidad |
|---|---|
| `GameSession.cs` | Único poseedor del estado, reloj y bus. `Ensure()`, `Shutdown()`, `Update()` con ticks. |
| `GameSessionFunctions.cs` | Facade estática: acceso a estado/reloj, `Emit`/`Subscribe`, `EnterSystem`, flags, snapshot JSON. |
| `GameState.cs` | Estado autoritativo serializable (id de sesión, semilla, sistema/planeta actual, flags, sistemas visitados y registro de IDs estables). |
| `GameIdRegistry.cs` | Identidad persistente de entidades (`kind` + `key` → id guardado), sin registro estático ni referencias a `GameObject`. |
| `GameClock.cs` | Tiempo de juego, pausa, escalado, ticks de paso fijo y avance offline opcional/acotado. |
| `GameEvent.cs` / `GameEventBus.cs` / `GameEventId.cs` | DTO de evento, bus por instancia e ids canónicos. |
| `GameCoreSnapshot.cs` | Snapshot opaco para integrarlo en `GalaxySaveData` (un campo, sin archivo paralelo). |
| `GameCoreSelfTest.cs` | Comprobaciones puras sin NUnit (el assembly de tests llega en M12). |

## Ciclo de vida

1. `GameSession.Bootstrap()` (`RuntimeInitializeOnLoadMethod`, `BeforeSceneLoad`) llama a `Ensure()`.
2. `Ensure()` crea un GameObject `GameSession` con `DontDestroyOnLoad` y añade el componente; `Awake()` fija `Current`.
3. Cada frame, `Update()` usa `Time.unscaledDeltaTime` (no `Time.deltaTime`: `MissionFunctions` pone `Time.timeScale = 0` durante mensajes/hyperspace) y alimenta `GameClock.Advance()`. Los ticks se emiten en orden con `GameEventId.Tick`.
4. `Shutdown()` limpia los handlers, descarta `Current` y destruye el GameObject. `OnDestroy()` es la red de seguridad ante domain reload.

`GameSessionFunctions` es el **único** punto de acceso global nuevo. Ningún sistema de gameplay debe guardar referencias estáticas a `GameState`/`GameClock`; consúltalos a través del facade cada vez.

## Reglas de tiempo

- El reloj es tiempo de juego, no `Time.time`. Pausa y escalado son explícitos (`SetPaused`, `Configure`).
- `Advance(float)` separa el tiempo de frame del tiempo de simulación: acumula segundos y produce ticks fijos de 1 s (máx. 64 por llamada para evitar deuda tras un stall).
- `AdvanceOffline(seconds, allow)` es **opt-in**: por defecto `allow = false` no simula nada; cuando se activa, topa 8 h, actualiza reloj y contador de ticks y emite un único `offline_advanced` (sin ticks por evento).
- `Restore(...)` reinicia el acumulador, así que cargar partida no genera un tick gigante.

## Eventos de dominio

`GameEventId` define los ids: `player_entered_system`, `fleet_departed`, `trade_completed`, `faction_relation_changed`, `mission_state_changed`, más los de reloj (`clock_paused`, `clock_resumed`, `offline_advanced`, `state_restored`) y `game_tick`.

El bus es **de instancia** (propiedad de `GameSession`), no un nuevo singleton estático. `Subscribe`/`Unsubscribe`/`Emit` pasan por `GameSessionFunctions`. Los handlers se ejecutan sobre una copia de la lista, en orden de suscripción, y una excepción en un handler nunca rompe al emisor — igual que `RPGEventBus`.

`RPGEventBus` sigue siendo el puente `gameplay → RPG`; este bus es el canal de dominio `H2 → futuros sistemas (H6 economía, H7 facciones/flotas, H8 misiones)`. No hay dependencia en ninguna dirección entre ambos; la integración se hará con hooks en la capa de guardado/ensamblaje.

## Guardado

`GameSessionFunctions.ExportSnapshotJson()` / `ImportSnapshotJson(string)` usan `GameCoreSnapshot`. El guardado actual (`GalaxySaveData` schema v5) integra `rpgJson`, `gameCoreJson` y `verticalSliceJson` como campos opacos, sin crear un segundo archivo, además de `onPlanet`/`onFoot`/`shipLanded` y posiciones para restaurar espacio, nave en planeta o personaje a pie. `ApplyTo` copia valores en las instancias existentes para no invalidar referencias y llama a `GameState.Normalize()` para tolerar arrays nulos de saves antiguos. `GalaxySaveManager` usa escritura atómica (`.tmp` + `File.Replace`), rota `.bak`/`.bak2`, migra v1→v5 y prueba esos fallbacks si el archivo principal está corrupto. Al volver al menú desde Escape se guarda el estado Galaxy Mode actual (`SaveCurrentGalaxyMode`).

## IDs estables

`GameSessionFunctions.ResolveStableId(kind, key)` devuelve siempre el mismo id para la misma entidad lógica; la primera vez genera `kind:<guid>` y el mapeo se guarda dentro de `GameState.idRegistry`. `SeedStableId(kind, key, id)` registra ids canónicos para entidades autorales o escenarios con semilla fija (el mapeo existente nunca se reescribe). Los sistemas persistentes guardan ese `string`, nunca una referencia directa a `GameObject`/`Component`. `FindStableId(kind, key)` consulta sin crear. El registro viaja en `gameCoreJson`, sobrevive a cambios de escena y se normaliza al cargar.

## Verificación

`Tools → Open Galaxy → Test Game Core (H2)` ejecuta `GameCoreSelfTest.RunAll()`: pausa/escalado/ticks, política offline, arrays de estado, IDs estables, orden y aislamiento del bus y round-trip del snapshot. `Tools → Open Galaxy → Test Save Migration (H2)` ejecuta `GalaxySaveSelfTest.RunAll()`: migración v1→v5 (incluido `onPlanet` desde saves v4), snapshots dentro de `GalaxySaveData`, round-trip de contexto/posiciones, IDs estables y cadena de backups. No requieren play mode, en línea con `AGENTS.md`.

## Resultados de validación H2 (2026-12-19)

- Editor/self-tests puros: `GameCoreSelfTest.RunAll() == true` y `GalaxySaveSelfTest.RunAll() == true` (0 fallos).
- Pruebas de disco sobre carpeta temporal (sin tocar partidas reales):
  - migración de archivo v1→v5 y normalización de arrays/campos opacos: OK;
  - corrupción del archivo principal con fallback a `.bak`: OK;
  - corrupción de principal y `.bak` con fallback a `.bak2`: OK;
  - rechazo de versión futura `CurrentVersion + 1`: OK;
  - `WriteAtomic` tres generaciones: `main=GEN3, bak=GEN2, bak2=GEN1`, sin `.tmp` residual: OK.
- Guardado/Continue con contexto espacio / nave en planeta / personaje a pie verificado por el usuario en Play Mode: OK.
- Compilación Unity: 0 errores.
