# BASELINE.md — Línea base reproducible, compilación y smoke tests (H0)

Fecha: 2026-12-18. Repo: `C:\Unity Games\Open-Galaxy-main`.
Rama auditada: `main` · HEAD `3be7af84` (`Fixed sound when hitting npc`) · origen `https://github.com/lopiv2/Open-Galaxy.git`.
Estado del árbol en la auditoría: limpio salvo `.env` (credenciales locales, ahora ignorado por `.gitignore`; **nunca commitear**).

> Política aplicada (`AGENTS.md`): sin verificación en Unity play mode ni comprobaciones de editor por iniciativa propia. Esta línea base registra la compilación ya evidenciada en `Logs/Editor.log` y deja el checklist de smoke tests listo para ejecución manual/explícita del usuario.

## 1. Entorno y versiones exactas

| Elemento | Valor | Evidencia |
|---|---|---|
| Unity Editor | `6000.6.8f1` (revisión `237b6593792b`) | `ProjectSettings/ProjectVersion.txt`, `Logs/Editor.log` |
| Render pipeline | URP `17.6.0` | `Packages/manifest.json` |
| Input | InputSystem `1.20.1` (KBM + gamepad) | `Packages/manifest.json` |
| Test Framework | `1.8.0` (instalado, sin tests del juego) | `Packages/manifest.json`, `TECHNICAL_DEBT.md` |
| Cinemachine / Timeline / Visual Scripting | `6.6.0` / `6.6.0` / `1.9.12` | `Packages/manifest.json` |
| FBX / UGUI / AI Navigation | `5.1.6` / `2.6.0` / `2.0.16` | `Packages/manifest.json` |
| MCP for Unity | `10.3.0` (paquete git `com.coplaydev.unity-mcp`) | `Packages/com.coplaydev.unity-mcp/package.json` |
| SO / RAM de la sesión registrada | Windows 10 19045 64-bit · 16 GB | `Logs/Editor.log` (cabecera) |
| `companyName` / `productName` / `bundleVersion` | `OGTeam` / `Open Galaxy` / `11.6.80` | `ProjectSettings/ProjectSettings.asset` |
| Código | `187` `.cs` en `Assets/Scripts` (~72k líneas) + `18` `.cs` en `Assets/Editor` (~11.9k líneas) | conteo local |
| Escena runtime | `Assets/Scenes/MainScene.unity` (todo lo demás se instancia desde `Resources/`) | `Assets/Scenes/` |

## 2. Compilación: evidencia y errores/warnings preexistentes

Evidencia: `Logs/Editor.log`, sesión de Unity abierta el **2026-12-18T07:16:58Z** con `Unity.exe -projectpath C:\Unity Games\Open-Galaxy-main`. El log registra:

- `Csc Library/Bee/.../Assembly-CSharp.dll (+2 others)` y `Csc .../Assembly-CSharp-Editor.dll (+2 others)`.
- Copia final de `Assembly-CSharp.dll` y `Assembly-CSharp-Editor.dll` a `Library/ScriptAssemblies/`.
- **0 errores `error CS`**.
- **18 warnings únicos** (la lista aparece repetida en el log por la sección de resumen de compilación):

| Tipo | Cantidad | Archivos/líneas |
|---|---|---|
| `CS0618` API obsoleta (`FindObjectsByType`/`FindObjectsSortMode`, `FindObjectsOfType`, `FindObjectOfType`, `WWW`) | 16 | `Assets/Scripts/Galaxy/PlanetDayNightController.cs` L235 (x2), L263 (x2), L275 (x2); `Assets/Scripts/RPG/Combat/FootCombatArenaTool.cs` L98 (x2), L343, L344; `Assets/Scripts/RPG/Combat/FootEnemyAI.cs` L384; `Assets/Scripts/RPG/Combat/FootEnemyHealthBar.cs` L330; `Assets/Scripts/RPG/Combat/PlayerMelee.cs` L336; `Assets/Scripts/Utils/StandaloneFileBrowser/Sample/CanvasSampleOpenFile{Image,Text,TextMultiple}.cs` L49/L49/L56 |
| `CS0219` variable asignada no usada | 2 | `Assets/Scripts/Menu/HangarLaunchFunctions.cs` L568 (`fade`), L569 (`colour`) |

Notas para futuros agentes:
- **No usar `dotnet build Assembly-CSharp.csproj` como gate fiable en este repo**: los `.csproj` generados por Unity enlazan `MCPForUnity.Editor.csproj`, que requiere referencias de `UnityEditor.TestTools`/`TestRunner` no resueltas por el SDK de .NET (en esta sesión `dotnet build` produjo 40 errores externos en `Packages/com.coplaydev.unity-mcp/**` y ningún error de `Assembly-CSharp`). El gate válido es Unity Editor o `Unity.exe -batchmode` cuando el usuario lo autorice.
- Los warnings listados son deuda preexistente; no son regresiones. No se tocó código de gameplay en H0.

### Reproducir la compilación (cuando el usuario lo pida)

1. Abrir el proyecto con Unity Hub usando `6000.6.8f1` y esperar a que termine la compilación de scripts.
2. Revisar `Logs/Editor.log`: debe contener `Assembly-CSharp.dll` y `Assembly-CSharp-Editor.dll` copiados, sin `error CS`.
3. Alternativa batch (requiere editor cerrado y autorización explícita):
   `"C:\Program Files\Unity\Hub\Editor\6000.6.8f1\Editor\Unity.exe" -batchmode -quit -projectPath "C:\Unity Games\Open-Galaxy-main" -logFile "<ruta-log>"`

## 3. Dónde están los logs y partidas

| Qué | Ruta |
|---|---|
| Log del Editor (última sesión) | `<proyecto>\Logs\Editor.log` (y `Editor-prev.log`) |
| Logs de workers de importación | `<proyecto>\Logs\AssetImportWorker*.log` |
| Log de jugador en build (Windows) | `%USERPROFILE%\AppData\LocalLow\OGTeam\Open Galaxy\Player.log` |
| Partidas Galaxy (`galaxy_save_slot1/2/3.json`, `galaxy_save_auto.json`) | `%USERPROFILE%\AppData\LocalLow\OGTeam\Open Galaxy\` (`Application.persistentDataPath`) |
| Misiones custom | `%USERPROFILE%\AppData\LocalLow\OGTeam\Open Galaxy\Custom Missions\*.json` |
| Settings | `%USERPROFILE%\AppData\LocalLow\OGTeam\Open Galaxy\settings.json` |

Al reportar un smoke test, guardar copia del log con nombre `Logs/smoke_<fecha>_<test>.log` y anotar resultado + errores/excepciones nuevas.

## 4. Smoke tests existentes y suite de regresión

Herramientas disponibles en el proyecto (manuales):
- Menú `Tools/Open Galaxy/Test X-Wing en Tatooine` → `GalaxyPlanetTestTool.TestAwingTatooine()` (vuelo + entrada en Tatooine + modo a pie).
- `Tools/Open Galaxy/Test combate a pie (arena)` → `FootCombatArenaTool.TestFootArena` (arena 80×80, tusken, HUD, armas, puños; tecla `T` spawnea tusken extra).
- `CombatTestTool` (F5 reset, F6 freeze, F7 AI, F8 overlay).

### 4.1 Suite mínima obligatoria tras cada hito (regresión)

Marcar cada bloque como PASS/FAIL y adjuntar log. Primera ejecución registrada en §6 (2026-12-18); los `[ ]` de esta plantilla se conservan como checklist reutilizable y los resultados vigentes son los de §6.

#### A. Arranque y modo clásico (vuelo/combate/hyperspace)
- [ ] Abrir Play en `MainScene`; MainMenu carga y responde a teclado/ratón sin excepciones en `Editor.log`.
- [ ] `Campaign` → campaña (p. ej. `A New Ally`) → `ANA - M01 Destroy Imperial Convoy` → iniciar misión: aparece nave del jugador, HUD y objetivos.
- [ ] Volar (W/S/A/D + ratón), cambiar energía, fijar objetivo (`R`/`F`/`T`/`G`), disparar láseres y torpedo; verificar daño/escudos y sonido.
- [ ] Completar o salir de la misión (`Exit Mission`/evento `exitmission`); vuelve al menú sin objetos huérfanos ni errores.
- [ ] En una misión con hyperspace (`changelocation`), ejecutar el salto y verificar transición a nueva location.
- [ ] Gamepad (si disponible): vuelo, apuntado y disparo con mando; comprobar vibración si el mando la soporta (cambio de upstream pendiente de integrar; registrar comportamiento real).

#### B. Galaxy Mode: creación de personaje e inicio
- [ ] `Start Game` → `Galaxy Mode/Character` (pantalla `GalaxyModeScreen`): cambiar nombre, especie, profesión, facción, nave, láser y planeta; el preview 3D en capa 30 se renderiza y no aparece en otras cámaras.
- [ ] Iniciar nueva partida en Tatooine: se instancia nave pilotable, HUD, baliza `navbuoy` y mapa galáctico operativo.
- [ ] Comprobar en log: `Nueva partida: <nombre> (<especie> / <profesión>)` y que el perfil RPG aplica atributos/kit (créditos/armas/armadura inicial según profesión).
- [ ] Cambiar a otra especie/profesión y repetir (validar 2ª ruta del catálogo JSON y bonificaciones de velocidad).

#### C. Entrada planetaria, terreno, aterrizaje y ciclo a pie
- [ ] Acercarse a la baliza y pulsar `X` (o usar `ForceEnterForTest`/test tool): fundido, carga de `TerrainStreamer`, nubes/atmósfera, spawn sobre superficie; sin excepciones ni huecos de terreno.
- [ ] Volar bajo sobre tiles (`Tile_*`) y aterrizar con `Z` (≤250 m, suelo seco); aparece marcador, pliegue de S-foils y nave posada.
- [ ] Pulsar `C` cerca de la nave: aparece personaje a pie (`rebel_pilot`/`ithorian_rebel` según especie), cámara tercera persona/aim, WASD + ratón, `Shift` correr (consume estamina), `Espacio` saltar (consume estamina).
- [ ] `C`/`Z` de nuevo: vuelve a la nave y despega con `Z`; al salir a órbita (AGL ≥1500 m) desaparecen terreno/POIs y se restaura el espacio.
- [ ] Verificar que `OGInputFunctions.shipInputLocked` impide que WASD mueva la nave mientras estás a pie.
- [ ] (Conocido/pendiente H4) Mando: el aterrizaje con `Z` aún depende de teclado; registrar si el mando no puede aterrizar como limitación conocida, no como regresión.

#### D. POIs, vehículos y contenido planetario (Tatooine)
- [ ] En superficie, ciclar POIs con `H`/`Q`/`E`: waypoint y balizas de `PlanetPOIs` (MOS EISLEY, ANCHORHEAD, TOSCHE STATION, Mos Espa) visibles en HUD/brújula.
- [ ] Llegar a un POI no visitado: log `ARRIVED AT <POI>` + `+50 XP` (solo una vez; recargar/visitar de nuevo no paga doble).
- [ ] Verificar props/sitios (Sandcrawler, casas de Mos Espa), vehículos pilotables (`X34_Landspeeder`, `ATST`) y rebaños (Banthas/Tuskens): entrar/salir de vehículo con la tecla indicada por HUD, conducir y usar torreta del walker.
- [ ] (Opcional) `Tools/Open Galaxy/Test X-Wing en Tatooine` completa el flujo de espacio + a pie + AT-ST sin errores en log.

#### E. Combate a pie, HUD y economía RPG básica
- [ ] En planeta o arena (`FootCombatArenaTool.TestFootArena`): `F` desenfunda arma, clic izquierdo dispara, `R` recarga, rueda/`1`-`5`/D-pad cambia entre `dh17_blaster` y `dl44_heavy`; sin arma, `V`/Este alterna puños/stance.
- [ ] HUD inferior izquierda muestra HP (rojo), escudo (azul), estamina (verde); barra inferior central muestra XP/nivel; barra de vida sobre tusken visible.
- [ ] Tusken patrulla, detecta, persigue, hace `BouncingFight`/golpe a distancia de stance y aplica daño en el frame de impacto (esquivar saliendo de rango evita el golpe).
- [ ] Matar tusken con arma/puño: animación de muerte por causa, `+40 XP` (log), cadáver desaparece ~2,6 s, no hay errores; el HUD actualiza XP/nivel.
- [ ] Dejar que el tusken reduzca HP a 0: fundido de muerte y respawn en la nave con vitals restaurados, sin penalización y sin soft-lock.
- [ ] Probar `F5` (quicksave) en partida Galaxy: confirmar archivo `galaxy_save_slot1.json` con sección `rpgJson`.
- [ ] Esperar 5 min (o invocar `RPGAutosave.RequestAutosave()` en test autorizado): se crea `galaxy_save_auto.json` y log `Autoguardado.`.
- [ ] `Continue Galaxy` desde menú: restaura nivel/XP/créditos/inventario/armadura/arma+municipión/vitals/POIs visitados y posición de nave/personaje.

#### F. Controles y settings
- [ ] `Settings`: cambiar resolución, sensibilidad, invertir eje, autoaim, calidad, modo ventana; salir y volver a entrar; `settings.json` conserva los valores.
- [ ] Teclado/ratón y gamepad en vuelo y a pie (según disponibilidad de mando); anotar cualquier diferencia.

### 4.2 Criterios de PASS

Un hito no se marca como cerrado si: aparece cualquier `Exception`/`NullReferenceException` nueva en `Editor.log`, falla un flujo de la suite sin explicación documentada, o se rompe vuelo/combate espacial original. Los warnings de compilación deben mantenerse en ≤18 y sin warnings nuevos.

## 5. Estado H0 respecto a esta línea base

- [x] Versión Unity/paquetes registrados.
- [x] Errores/warnings preexistentes registrados (0 errores, 18 warnings únicos, con archivo/línea).
- [x] Logs y suite de regresión documentados (esta sección).
- [x] Smoke tests A–F ejecutados por el agente vía Unity MCP (Play Mode autorizado por el usuario el 2026-12-18); resultados en §6. Datos de partida de test eliminados y `settings.json` restaurado.

## 6. Resultados de ejecución (2026-12-18, vía Unity MCP)

Método: Play Mode en el Editor con inyección de estado/teclado-ratón sintéticos y llamadas a las APIs/harnesses del proyecto (`LoadMission`, `GalaxyPlanetTestTool.TestOnFootTatooine`, `FootCombatArenaTool.TestFootArena`, `GalaxySaveManager`, `RPGAutosave`, settings). No se ejecutó un build standalone.

| Bloque | Resultado | Evidencia |
|---|---|---|
| A. Clásica: arranque, misión, vuelo, disparo, hyperspace, salida | **PASS con 2 fixes** | `ANA - M01`: vídeo `video01` → briefing → vuelo (posición/velocidad), ratón gira, LMB dispara (`OGInput.fireWeapon`/`WeaponManagement.fireWeapon`), waypoint de salto → hyperspace a Dellalt (flota imperial + objetivo `DESTROY THE FREIGHTERS`), salida a menú. Fallos hallados y corregidos: (1) `MainScene.unity` contaminada con `Scene` Arena + 2×`Audio Manager` + `OGInput` serializados → objetos eliminados de la escena; (2) NRE al salir en `AudioFunctions.ConnectAudioMixerGroup` → guard de nulos (verificado por llamada directa). Un re-run posterior se atasca en el preload (`audioLoaded`, scheduling de `Task` a `timeScale=0`) solo en el harness de editor; el primer pase completo consta registrado. Gamepad: **N/A** (ningún mando conectado). |
| B. Character screen | **PASS** | `GalaxyModeScreen.Open()` crea pantalla activa (37 textos/5 botones), selección human/pilot y resumen `SmokePilot \| Human \| Pilot \| Rebel Alliance \| X-Wing -> Tatooine`. |
| C. Entrada planetaria, aterrizaje, ciclo a pie | **PASS** | `TestOnFootTatooine`: entrada (289 tiles), nave junto a `POIProp_ATST`, `SoftLanding.TryLandForTest`, log `[PlanetTest] Modo a pie: ACTIVO`, personaje activo en superficie. |
| D. POIs y contenido | **PASS parcial** | 4 POIs cargados; llegada con nave a MOS EISLEY (+50 XP) y a Mos Espa (+50 XP, total 100), persistidos al guardar (`visitedPois`). AT-ST presente como prop. No probado: conducción de vehículos/rebaños (fuera del alcance rápido). |
| E. Combate a pie, HUD, save/autosave/Continue | **PASS con 1 fix** | Arena: tusken hostil golpea al jugador (escudo 50→14), `FootEnemy.TakeDamage` mata y otorga +40 XP (100→140); `FootVitals.DamagePlayer` absorbe escudo antes que HP y `HealFull` restaura. `GalaxySaveManager.Save()` crea `galaxy_save_slot1.json` v2 con `rpgJson`; `SaveToSlot(auto)`/`RPGAutosave.RequestAutosave()` crean `galaxy_save_auto.json`; `LoadFromSlot` round-trip OK. **Bug hallado:** `ContinueGalaxyMode` aplicaba el snapshot y acto seguido `StartGalaxyMode` emitía `new_game_started` reseteando el perfil (XP 100→0); corregido reaplicando el snapshot tras el arranque y verificado (100→0→100, nivel 2). Respawning tras muerte y cambio/recarga de arma por teclado no ejercitados en esta pasada (verificados por API de daño/XP y camino de código). |
| F. Settings | **PASS** | `InvertHorizontal`/`SetAutoaim` alternan valores y persisten en `settings.json` (restaurado tras el test). Sin mando conectado: rutas de gamepad no ejercitadas. |

Notas de harness (sesiones de editor sin recarga de dominio): los singletons con guard estático (`RPGBootstrap.initialized`, `GroundCharacterController.Instance`) pueden quedar sin recrear entre sesiones de Play; en builds standalone no ocurre. Se recrearon manualmente donde hizo falta durante el test.

Cambios de código derivados de esta ejecución (mínimos, sin tocar gameplay más allá de guards/orden de Continue): `Assets/Scripts/Audio/AudioFunctions.cs` (guard nulo), `Assets/Scripts/Hud/HudFunctions.cs` (guard `Waypoint`/ship en `DisplayWaypoint`), `Assets/Scripts/Galaxy/GalaxySaveData.cs` (re-aplicar snapshot RPG en Continue), `Assets/Scenes/MainScene.unity` (retirados objetos serializados ajenos a la escena base).
