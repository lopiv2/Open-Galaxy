# Vertical Slice (H1) — sistema minero de dos facciones

Escenario reproducible de un solo sistema: planeta minero (`Tatooine`), puesto comercial (`TOSCHE STATION` como `tosche_trade_post`) y dos facciones en disputa (`rebel` / `imperial`). Semilla fija `1977`. No añade galaxia infinita ni reescribe vuelo/combate/misiones.

## Archivos

| Archivo | Responsabilidad |
|---|---|
| `VerticalSliceSession.cs` | State holder `DontDestroyOnLoad`; solo datos (`VerticalSliceState`). |
| `VerticalSliceFunctions.cs` | Facade: instalación de hooks, reset sembrado, tick de simulación, snapshot JSON, apertura de pantalla. |
| `VerticalSliceState.cs` | DTO raíz: semilla, ids, RNG, mercado, escolta y último evento. |
| `VerticalSliceScreen.cs` | Pantalla de comercio/misiones sobre `GalaxyModeScreen.OpenCustom` (estilo MainMenu). |
| `../Economy/MarketResourceTypes.cs` + `Resources/files/MarketResourceTypes.json` | Catálogo de 5 recursos (ids de `ItemTypes.json`). |
| `../Economy/MarketState.cs` / `MarketFunctions.cs` | Stock, demanda, precios acotados y transacciones con créditos/inventario. |
| `../Missions/EscortState.cs` / `EscortFunctions.cs` | Oferta, aceptación, ataque pirata, éxito/fracaso y consecuencias. |
| `../../GameCore/GameRng.cs` | RNG xorshift32 serializado, reproducible desde semilla. |

## Flujo

1. `RPGBootstrap` crea la sesión y llama a `VerticalSliceFunctions.InstallHooks()`: tick de GameCore, `new_game_started`, `ship_killed` y hooks de guardado. El escenario se instala una vez en bootstrap y se reinicia con cada `new_game_started`.
2. `ResetScenario(1977)` fija sistema/planeta/estación, siembra IDs canónicos (`system:tatooine`, `planet:tatooine`, `station:tosche_trade_post`, convoy y amenaza), crea el mercado y genera la oferta de escolta.
3. Cada 10 ticks de `GameClock` (≈10 s) se ejecuta un paso abstracto: producción minera, demanda de la estación, recuperación de seguridad y progreso del convoy.
4. Al aceptar la escolta, el convoy llega en 12 ciclos; cuando quedan 10 ciclos unos piratas atacan: cae la oferta de mineral, sube su precio dentro de la banda del catálogo y baja la seguridad.
5. Un `ship_killed` del bus RPG durante la interdicción disuelve la amenaza: completa la misión, entrega créditos, ajusta reputación de ambas facciones y deja que precios/seguridad se recuperen gradualmente. Si el convoy expira antes, la misión falla y la reputación baja.
6. La pantalla muestra seguridad, créditos, reputación de Rebelde/Imperio, inventario por recurso y el resultado de la escolta; el botón «Actualizar estado» relee el estado tras avanzar el reloj.

## Comercio

Los cinco recursos son `scrap_metal`, `power_cell`, `bantha_hide`, `water_ration` y `data_spike`. El planeta produce mineral/pieles/raciones; la estación demanda celdas (combustible) y componentes (`data_spike`). Comprar y vender usa `PlayerProfileFunctions` e `InventoryFunctions`; el precio se calcula a partir de la desviación de stock respecto al baseline y nunca sale de `[minPrice, maxPrice]`.

## Guardado

`GalaxySaveData` v5 incluye `verticalSliceJson`. `ExportSnapshotJson`/`ImportSnapshotJson` usan `JsonUtility.FromJsonOverwrite` para conservar la instancia raíz y normalizan los DTOs al cargar. `ContinueGalaxyMode` restaura el slice antes y después de `StartGalaxyMode`, porque ese evento reinicia el escenario.

## Acceso y verificación

- **En mundo (primera aproximación M04/H1)**: en Tatooine, viaja a `TOSCHE STATION` (`x=600, z=-2200`), aterriza y baja a pie (`C`); cerca del puesto están **Marn Dax** (comerciante, `rebel_pilot`) y **Coordinadora Vex** (oferta de escolta, `ithorian_rebel`). Al acercarte aparece el prompt HUD y **Y** (o D-pad arriba) abre su vista de comercio o misión. El atajo de menú **Start Game → Galaxy Mode → 1. Vertical slice — mining station** se conserva como pantalla de prueba completa.
- **Datos**: `Resources/files/NpcTypes.json` define rol, prefab, planeta, POI, offsets y saludo; `PlanetNpcDirector` los instancia al entrar en la atmósfera y los limpia al salir. Los prefabs de personaje llevan `WorldNpcInteractable` desactivado por defecto para no afectar al jugador.

`Tools → Open Galaxy → Test Vertical Slice (H1)` ejecuta `VerticalSliceSelfTest.RunAll()`: determinismo del mercado con semilla fija, bandas de precio ante shocks y recuperación, stock/venta acotados, oferta de escolta reproducible y round-trip del snapshot. No requiere Play Mode; solo se verificó la compilación, en línea con `AGENTS.md`.

## Límites conocidos del slice

- La ruta del convoy y el ataque son abstractos (ticks de `GameClock`); las naves físicas de la escena siguen siendo la escolta/hostil ambientales existentes y cualquier `ship_killed` durante la interdicción resuelve la misión.
- Una partida resuelve una escolta; para repetirla se inicia una nueva partida o se usa el botón de test del menú de desarrollo.
- La persistencia se implementó y compila, pero las pruebas de ejecución en Play Mode quedan pendientes según la política de `AGENTS.md`.
