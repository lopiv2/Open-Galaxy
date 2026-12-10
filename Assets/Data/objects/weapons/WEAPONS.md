# Armas a pie — combate a distancia + sandbox (LEER al añadir un arma)

Sistema de combate a pie con reticula centrada (como naves), lasers con
`VehicleLaserImpact` y persistencia sandbox independiente de misiones.

## 1. Estado actual (diciembre 2026)

- Arma: **BlasTech DH-17** (`type: dh17_blaster`).
  - FBX: `Assets/Data/objects/weapons/Blastech DH-17 Star Wars Blaster.fbx`
  - Texturas renombradas (ya no son genericas):
    - `Material_albedo.jpg` → `dh17_blaster_albedo.jpg`
    - `Material_AO.jpg` → `dh17_blaster_ao.jpg`
    - `Material_normal.png` → `dh17_blaster_normal.png`
    - `defaultMaterial_MR_metallic.png` → `dh17_blaster_metallic.png`
    - `defaultMaterial_MR_roughness.png` → `dh17_blaster_roughness.png`
    - Los `.meta` conservan su GUID (renombrado pareado archivo + `.meta`).
  - Material: `Assets/Data/objects/weapons/dh17_blaster.mat` (URP Lit, hecho en
    editor con `Shader.Find`: `_BaseMap` albedo, `_BumpMap` normal,
    `_MetallicGlossMap` metallic, `_OcclusionMap` AO; el FBX venia sin
    texturas asignadas. `roughness` queda sin empaquetar para futuro).
  - Prefab: `Assets/Resources/objects/weapons/dh17_blaster.prefab` (creado en
    editor, NUNCA a mano). Escala real: el FBX mide ~453 unidades de largo, se
    escala a 0,30 m (root a 0,00066). El canon del modelo corre en eje X del
    root: el root lleva yaw −90° en mano para cañon al frente (+Z mano) y
    grip abajo (verificado con capturas de Scene enfocada a la mano).
    Hijo `Muzzle` en la boca real `(234, 127.6, −22)` en unidades del root
    (~15 cm por delante del origen). `AttachWeapon` respeta el local
    transform del prefab (no lo resetea a identidad).
  - Catalogo: `Assets/Resources/files/WeaponTypes.json` (completo con municion).
  - Tipos C#: `Assets/Scripts/Scene/WeaponTypes.cs` (`FootWeaponType`).
  - Logica: `Assets/Scripts/Galaxy/FootWeaponCombat.cs` (auto-bootstrap).
  - Persistencia: `Assets/Scripts/Galaxy/GalaxySaveData.cs` (`galaxy_save.json`).
- Animaciones Mixamo en `Assets/Data/objects/readyrooms/characters/animations/`:
  - `Drawing Gun.fbx` y `Shooting.fbx` → **Humanoid** (`animationType 3`),
    clips con nombre definidos en el importador: `DrawingGun` (frames 0–60,
    2 s, `ClampForever`) y `Shooting` (frames 0–35, 1,17 s, `ClampForever`,
    one-shot a proposito: en loop el estado no saldria nunca).
- Animator `Assets/Data/objects/readyrooms/characters/animations/PlayerLocomotion.controller` (editado en
  editor): parametro `WeaponDrawn` (bool), estados `DrawingGun` y `Shooting`
  con sus clips, transicion `AnyState → DrawingGun` (`WeaponDrawn == true`),
  salidas con exit time `DrawingGun → Idle` y `Shooting → Idle` (0.85).
- Controles (decididos): **F** desenfundar/envainar (Y en mando),
  **click izquierdo / RT** disparar, **R** recargar (X en mando),
  **F5** guardado rapido sandbox. Reticula **centrada como naves**
  (se apunta con la camara, no con el raton).

## 2. Checklist para añadir un arma nueva (ej. E-11, DL-44)

1. **Modelo**: deja el FBX en `Assets/Data/objects/weapons/<Nombre>/`.
2. **Texturas**: renombra TODO lo generico con prefijo del arma
   (`<id>_blaster_albedo/ao/normal/metallic/roughness`). Renombra siempre el
   par archivo + `.meta` para conservar el GUID.
3. **Import FBX del arma**: `Rig = None` (es un prop, no un personaje).
4. **Prefab con MCP**: usa `unityMCP` (`execute_code` + `PrefabUtility`, como
   se hizo con la DH-17) para crear
   `Assets/Resources/objects/weapons/<id>.prefab` desde el FBX.
   NUNCA escribas el `.prefab` a mano en YAML (rompe la asset database).
   - **Comprueba la escala**: mide `sharedMesh.bounds` y escala a longitud real
     (~0,25–0,35 m en mano). La DH-17 venia de ~453 unidades → escala 0,00066.
   - **Comprueba la orientacion**: el canon del FBX puede apuntar a −Z. Rota el
     hijo del modelo 180° Y si hace falta (midiendo el eje del canon con `sharedMesh.bounds` en el frame del root) y rota el **root** en mano hasta dejar canon al frente y grip abajo, verificado con captura de Scene; pon el `Muzzle` en la boca real
     (geometria o captura para verificar; ver prefab DH-17 de referencia).
   - Hijo vacio `Muzzle` en la boca del canon (origen del rayo laser).
5. **Animaciones**: importa el FBX como **Humanoid** (`animationType 3`,
   `avatarSetup 1`) y define el clip con su nombre, frames y **loop en
   `ClampForever` (one-shot)**.
   - **Receta verificada de root** (pies plantados, medida en editor):
     `Root Transform Position (Y)` con *Based Upon: Feet*
     (`heightFromFeet: 1`); *Bake Into Pose* de XZ **desactivado**
     (`keepOriginalPositionXZ: 1`) para conservar la inclinacion natural
     (no hay desplazamiento porque el piloto lleva `ApplyRootMotion = false`).
     Resultado medido: `DrawingGun` −2 cm de cadera/pies clavados;
     `Shooting` postura tactica −9 cm de cadera con pies a 1 mm del `Idle`.
     No tocar sin re-medir caderas y pies (`mixamorig:Hips/Foot`) en play.
     OJO dedos al retargetear: el avatar del piloto mapea los 30 huesos de
     dedos y el clip trae sus curvas, pero el reposo (bind pose) de la mano
     del rebel_pilot NO es identico al del personaje Mixamo origen, asi que
     los mismos musculos normalizados caen en angulos absolutos distintos
     y el agarre se ve mas abierto. Medido a mitad de ShootFire:
     Middle.1 31,6 grados en origen vs 9,6 en piloto (Middle.2 totalmente
     doblado en ambos). No es fallo de mascara ni de clips. Si molesta en
     pantalla, opciones: compensar el clip de disparo (extraer .anim y
     amplificar el curl de proximales, solo afecta a ese gesto) o
     reconstruir el avatar igualando el reposo de dedos (global, validar
     Idle y Walk).
     EXPERIMENTO dic-2026 (ok, ADOPTADO): avatar reconstruido
     rebel_pilot_fingersAvatar.asset (30 huesos de dedos con el reposo
     del Mixamo origen). Medido en ShootFire nt=0,55: Middle.1 31,6
     grados en origen y adoptado (antes: 9,6). ADOPCION: el
     rebel_pilot.prefab original lleva ahora este avatar (override,
     reversible por control de versiones); la copia se elimino.
6. **Animator** (`Assets/Data/objects/readyrooms/characters/animations/PlayerLocomotion.controller`):
   - Capa base: `Idle`/`Walk`/`Run`/`Driving` + `DrawingGun` (trigger `Draw`
     desde `AnyState`) con salida a `Idle`; `Holster` (mismo clip a velocidad
     −1, sin transiciones: lo pilota el codigo con `Play("Holster",0,1)`).
   - Capa `Aim` (Override, mascara `AimUpperBody`: torso + brazos, sin
     piernas/root): `AimHold` (clip `Shooting` a velocidad 0 = primer
     fotograma congelado) y `ShootFire` (mismo clip a velocidad 1, vuelve
     solo a `AimHold`). Peso 0 desarmado / 1 armado (fundido 0,25 s).
   - Resultado: quieto = pose de apuntado; andando = piernas + brazos en
     tiro; disparar = `ShootFire` en la capa sin tocar las piernas.
   - Parametro bool `WeaponDrawn` (lo pone el codigo; reserva futura).
   - El codigo usa `CrossFade` solo si el estado existe (`HasState`), asi que
     el juego no rompe si el controller es anterior a la capa Aim.
   - Si algun dia hay locomocion armada dedicada, duplicar `Walk`/`Run` con
     layer superior + avatar mask de torso/brazos.
7. **JSON**: añade la entrada en `Assets/Resources/files/WeaponTypes.json`
   (campos abajo). `prefab` = nombre del prefab en `Resources/objects/weapons/`
   SIN extension. `handAnchor`: `mixamorig:RightHand` (Mixamo) o `RightHand`.
8. **Mano**: el codigo busca `handAnchor`, fallback `RightHand`. Si el rig del
   piloto cambia de nombres, actualiza `handAnchor` en el JSON, no el codigo.
9. **Probar**: menu `Tools > Test a pie en Tatooine (aterrizado)`, luego F para
   desenfundar y click para disparar contra el suelo/rocas del AT-ST cercano.
10. **Persistencia**: el arma aparece sola en el save (municion por `type`).
    Para que empiece desbloqueada, añadela a `unlockedWeapons` o entregala por
    script con `FootWeaponCombat.Instance.ImportAmmo(...)`.

## 3. Campos del JSON (`FootWeaponType`)

| Campo | Ejemplo DH-17 | Notas |
| --- | --- | --- |
| `type` | `dh17_blaster` | Id unica, minusculas + `_` |
| `displayName` | `BlasTech DH-17` | Nombre visible |
| `prefab` | `dh17_blaster` | En `Resources/objects/weapons/` |
| `handAnchor` | `mixamorig:RightHand` | Hueso mano |
| `muzzleName` | `Muzzle` | Vacio = punta estimada |
| `drawClip` / `drawTime` | `DrawingGun` / `0.45` | `drawTime` = segundos hasta que aparece en mano |
| `shootClip` | `Shooting` | Clip por disparo |
| `fireInterval` | `0.25` | Segundos entre disparos |
| `boltSpeed` | `60` | m/s lento estilo cine (a 160 el rayo avanza ~2.7 m/fotograma y a corta distancia nace en el objetivo sin verse salir del arma) |
| `boltColor` | `red` | `red`/`green`/`yellow` (materiales + tinte impacto) |
| `damage` | `12` | Reservado (sin NPC con vida aun) |
| `range` | `300` | Metros del rayo centrado |
| `magazineSize` / `startReserve` | `20` / `120` | Municion |
| `reloadTime` | `1.6` | Segundos, tecla R |
| `infiniteReserve` | `false` | `true` = reserva infinita |
| `fireAudio` / `dryAudio` / `reloadAudio` / `drawAudio` | `weapon02_xwinglaser` / `beep05_error` | Clips en `Resources/audio/audioclips` |

## 4. Reticula, lasers e impactos (reutilizacion)

- Reticula: el `Crosshair` de las naves (`Hud.prefab`). Propiedad por modo:
  en nave lo gestiona `Hud.DisplayCrosshair`; a pie con arma fuera lo
  fuerza `FootWeaponCombat` al centro y lo tine por `boltColor`; al volante
  de un vehiculo lo gestiona `PilotableWalkerVehicle` (sigue al raton).
  `FootWeaponCombat` SOLO lo toca a pie (`LateUpdate` sale sin tocarlo si
  no hay modo a pie o si se pilota: antes lo apagaba tambien en nave y la
  dejaba sin reticula). `GroundCompass` lo oculta al bajar y lo restaura
  al subir.
- Disparo: rayo desde el centro de la camara (`GetCenterAim`, ignora personaje
  y arma), bolt con el mismo pipeline de particulas que `PilotableWalkerVehicle`
  (mesh `particles/models/laser`, materiales `laser_material_*`, lights).
  Ademas cada disparo dibuja una trazadora `LineRenderer` boca->impacto
  (0.09 s) + fogonazo de luz en la boca: a corta distancia el rayo ya nace
  en el objetivo y sin esto no se veria salir del arma.
- Impacto: `VehicleLaserImpact.Schedule(pos, normal, collider, dist/boltSpeed,
  tinte)` → flash `laser_splash_fx`, **mancha negra** (scorch 18 s),
  **chispas** en metal/roca, **polvo/humo** segun superficie, audio
  `impact01_laserhitshield`. El humo sale de aqui, no hace falta sistema aparte.

## 5. Persistencia sandbox (mundo completo)

- Fichero: `<persistentDataPath>/galaxy_save.json` (fuera de `Resources`, por
  perfil de SO). Independiente de misiones custom/scripted.
- Guarda (v1): planeta, nave (tipo/faccion/laser/pos/rot/landed), a pie (pos/yaw),
  arma equipada + `magazine`/`reserve` por arma, armas desbloqueadas, POIs
  visitados, vehiculos pilotables (tipo/pos/rot), hora/clima. NO guarda decals
  transitorios (scorch, huellas, polvo).
- Menu: `Start Game > Galaxy Mode > 0. Continuar Galaxia (sandbox)` →
  `GalaxySaveManager.ContinueGalaxyMode()` (registrada en
  `MainMenuFunctions.CreateFunctionDictionary`). Sin save, avisa en el log.
- Guardado: `GalaxySaveManager.Save()` (F5 a pie/en nave en modo galaxia).
  TODO: autosave al salto hiperespacial y al aterrizar (hook pendiente).
- `PlanetNavigation.MarkVisited()` existe para restaurar visitados del save.

## 6. Validado en editor (diciembre 2026, `TestOnFootTatooine`)

- Desenfunde: arma instanciada como hija de `mixamorig:RightHand`, pose
  `DrawingGun` visible, `WeaponDrawn=true`. Captura:
  `Assets/Screenshots/screenshot-20261205-123104.png` (DH-17 en mano alzada,
  reticula roja centrada, AT-ST al fondo).
- Reticula: `alpha=1` y centrada con el arma fuera. OJO: el walker aparcado
  (`PilotableWalkerVehicle.UpdateVehicleCrosshair`) fuerza `alpha=0` cada frame
  mientras `onFoot`; por eso `FootWeaponCombat` repinta en `LateUpdate`.
- Disparo: `magazine` 20→19, bolt emitido por el pipeline compartido y
  `VehicleLaserSplash` + `VehicleLaserScorch` generados en el punto de impacto.
- Save: `galaxy_save.json` con planeta/nave/a pie/arma 19-120/1 POI/2 vehiculos.
- Consola limpia (sin excepciones de `FootWeapon*` ni `GalaxySave*`).
- Incidencias del entorno (no del sistema de armas):
  - `GalaxyPlanetTestTool` AutoEnter caduca (60 s) si la carga supera el minuto;
    el TestOnFoot funciono al reintentar con la cache caliente.
  - No recompilar scripts en pleno play mode: deja singletons a null hasta
    reentrar en play (los bootstraps `RuntimeInitializeOnLoad` solo corren al entrar).
  - Nota: el clip `Shooting` DEBE ser one-shot (`loop=false` + transicion de
    salida a `Idle`): en loop el estado no sale nunca y el personaje se queda
    clavado en pose de disparo.
- Nota 2 (bucle de desenfunde, superado por capas): la transicion
  `AnyState → DrawingGun` usa el trigger `Draw`, no el bool. Al terminar va a
  `Idle` de base y la pose de apuntado la sostiene la capa `Aim` (`AimHold`
  congelado): no hay re-entrada posible.
- Validado dic-2026 (capa Aim): base Idle + AimHold al desenfundar;
  Walk en base + AimHold andando; ShootFire al disparar con vuelta
  sola a AimHold; Holster en reverso y vuelta a Idle sin re-entrada.
  Municion 20-19 por disparo.
- Validado dic-2026 (reticulas, tras la regresion del LateUpdate que
  apagaba la de la nave): en nave alpha=1 volando; a pie desarmado
  oculta; armado centrada y tenida; subido al AT-ST visible siguiendo
  al raton (la gestiona el walker) y auto-envainado al abordar.
  Sin errores en consola.
