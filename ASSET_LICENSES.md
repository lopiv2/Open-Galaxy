# ASSET_LICENSES.md — Auditoría de licencias y procedencia de assets (H0)

Fecha: 2026-12-19 · HEAD `d49c5e04` · Inventario máquina-legible: [`ASSET_LICENSES.csv`](ASSET_LICENSES.csv) (31 filas/grupos, ~6.336 archivos no-`.meta`, ~5,35 GB). Actualización 2026-12-19: los modelos 3D sin procedencia previa (MOD-05/06/07) quedan registrados con origen **Sketchfab** y licencia **CC-BY-NC / mixta** (solo uso no comercial); se mantiene su clasificación `BLOCKED` para release comercial. El modelo **Jawa** (`Assets/Data/objects/readyrooms/characters/jawa/jawa.fbx`) se atribuye a **Tegnemaskin**; sus materiales y texturas de la carpeta mantienen ese crédito.

> Alcance: inventario y clasificación de lo que **hay en el repositorio**. No se ha contactado a autores ni se han descargado licencias externas; cuando el repo no contiene autor/fuente/licencia/fecha, la fila lo marca explícitamente como **no documentado** y se clasifica `RESTRICTED` o `BLOCKED` por prudencia. Esto no es asesoramiento legal: antes de una publicación comercial hay que obtener permiso escrito o sustituir el asset.

## 1. Convenciones

| Estado | Significado |
|---|---|
| `APPROVED` | Licencia permisiva verificable en el repo (texto de licencia incluido) o contenido propio del proyecto; se puede distribuir respetando atribución/aviso. |
| `RESTRICTED` | Se usa en el proyecto con permiso declarado en créditos/README o con procedencia no documentada; **no hay licencia escrita por asset**. Uso en el proyecto permitido según el upstream, pero **uso comercial/redistribución deben confirmarse o sustituirse**. |
| `BLOCKED` | Riesgo de IP/marca (Star Wars) o licencia inexistente; **bloqueado para release comercial** hasta obtener licencia explícita o reemplazar por un asset propio. |

Resumen: **7 grupos `APPROVED`** (~299 archivos, 8,8 MB), **18 grupos `RESTRICTED`** (~2.077 archivos, 1.306 MB), **6 grupos `BLOCKED`** (~3.960 archivos, 4.038,5 MB). Los conteos incluyen el paquete de desarrollo `Packages/com.coplaydev.unity-mcp` (343 archivos) en `SRC-06`; no incluye `.meta`, `_Recovery` (autoguardados de Unity, no distribuir), `.env` ni carpetas fuera de Assets/Packages.

## 2. Inventario por grupo (detalle completo en `ASSET_LICENSES.csv`)

| ID | Estado | Categoría | Archivos | MB | Autor / fuente resumida | Licencia / base |
|---|---|---|---:|---:|---|---|
| SRC-01 | APPROVED | Código | 173 | 2,9 | MichaelEGA + contribuidores + lopiv2 (Git history) | Apache-2.0 (`LICENSE`) |
| SRC-02 | APPROVED | Código editor | 18 | 0,5 | MichaelEGA + contribuidores + lopiv2 | Apache-2.0 |
| SRC-03 | APPROVED | Código terceros | 6 | 0,1 | Jordan Peck (FastNoiseLite) | MIT (`Assets/Scripts/Utils/fastnoise/LICENSE`) |
| SRC-04 | RESTRICTED | Código terceros | 1 | 0,0 | Ken Rockot (TaskManager; crédito en `Menu.json`) | Sin texto de licencia en repo |
| SRC-05 | RESTRICTED | Código/plugins terceros | 20 | 3,2 | gkngkc (StandaloneFileBrowser + plugins nativos) | Solo crédito; sin licencia en repo |
| SRC-06 | RESTRICTED | Dependencias de paquetes | 343 | 3,6 | Coplay (MCP for Unity 10.3.0) + paquetes UPM Unity | URL de licencia en `package.json`; UPM bajo términos Unity |
| DATA-01 | APPROVED | Datos/catálogos JSON | 40 | 1,5 | Proyecto/fork (`Resources/files/*.json`) | Apache-2.0; revisar nombres/marcas Star Wars |
| DATA-02 | APPROVED | Misiones JSON | 18 | 2,8 | Campañas ANA/SAS/TGS (upstream) | Apache-2.0; contenido con referencias IP |
| PROJ-01 | APPROVED | Escenas/config/shaders/prefabs propios | 42 | 0,7 | Proyecto + settings URP | Apache-2.0 / términos Unity; assets referenciados conservan su licencia |
| FONT-01 | APPROVED | Fuente | 2 | 0,3 | Unity TMP + Liberation Sans | OFL (`LiberationSans - OFL.txt`) + términos Unity |
| FONT-02 | RESTRICTED | Fuente | 8 | 0,6 | Neale Davidson / Pixel Saga (créditos `Menu.json`) | Freeware declarado; falta licencia en repo |
| FONT-03 | RESTRICTED | Fuente | 5 | 1,2 | Cinzel/Jost/Montserrat (presunto Google Fonts) | Presunta OFL; falta texto/procedencia |
| FONT-04 | RESTRICTED | Fuente | 1 | 0,1 | Desconocido (`Good Old DOS.ttf`) | No documentada |
| FONT-05 | BLOCKED | Fuente | 3 | 0,1 | `EPISODE1.TTF`, `SW_Font.ttf`, `TIE-Wing.ttf` (tema Star Wars) | No documentada; riesgo de marca/IP |
| ART-01 | RESTRICTED | Ilustración menú | 3 | 1,7 | Tegnemaskin (créditos `Menu.json`) | Usado con permiso; sin licencia escrita |
| UI-01 | RESTRICTED | Sprites/UI menús y HUD | 210 | 11,3 | Kenny.nl, Lyolya, Tegnemaskin + upstream | Permisos no documentados individualmente |
| ICON-01 | RESTRICTED | Iconos | 332 | 0,1 | Kenny.nl, Lyolya (créditos) | Sin licencia individual |
| AUD-01 | RESTRICTED | Audio (SFX/música) | 112 | 194,5 | First Strike Team, Humanoide_Media, Steve Oxen + upstream; `punch_normal.mp3` sin procedencia | "Used with permission"; sin licencias individuales |
| AUD-02 | RESTRICTED | Voces de misión | 396 | 175,0 | Eleven Labs según `README.md` (AI Disclosure) | Términos ElevenLabs; sin licencia escrita en repo |
| VID-01 | RESTRICTED | Vídeos de misión | 9 | 109,5 | Upstream, desconocido | No documentada |
| MOD-01 | BLOCKED | Modelos naves | 3178 | 2747,3 | BenDansie, Eville Jedi, Warb_Null, SkyLaneWalker, Jeroenimo, ArvisTaljiks, Emperor Niko, doclusifer2; First Strike/Original Trilogy/Galactic Conquest | "Used with permission"; diseños Star Wars → comercial bloqueado |
| MOD-02 | BLOCKED | Modelo Death Star | 66 | 101,0 | Quiznos323 (créditos) | "Used with permission"; IP Star Wars |
| MOD-03 | RESTRICTED | Modelos/texturas planetas | 195 | 458,9 | Shiny_Man (texturas solares) + upstream | Permiso declarado; sin licencia por asset |
| MOD-04 | RESTRICTED | Animaciones Mixamo | 21 | 35,4 | Adobe Mixamo (`PILOT_MIXAMO_RETARGET.md`) | Términos Adobe Mixamo; no redistribuir clips crudos |
| MOD-05 | BLOCKED | Personajes/criaturas | 132 | 223,4 | Tegnemaskin (`jawa.fbx`) + Sketchfab (autores por identificar en cada ficha) + upstream/community | CC-BY-NC / licencia mixta Sketchfab (no comercial) + IP Star Wars (Tusken, Bantha, droides…); Jawa (`jawa.fbx`) de Tegnemaskin (confirmar ficha/licencia) |
| MOD-06 | BLOCKED | Armas | 8 | 14,3 | Sketchfab (autor por identificar); DH-17 Blaster (`WEAPONS.md`) | CC-BY-NC / licencia mixta Sketchfab (no comercial) + IP Star Wars |
| MOD-07 | BLOCKED | Vehículos/edificios/hangares/cockpits/props/árboles | 573 | 952,4 | Sketchfab (autores por identificar) + upstream/community | CC-BY-NC / licencia mixta Sketchfab (no comercial) + IP Star Wars (X-34, AT-ST…) |
| MOD-08 | RESTRICTED | Terreno/tiles/hyperspace | 280 | 221,6 | Fork/upstream + texturas de apoyo sin procedencia | Presunto contenido propio Apache-2.0; verificar texturas |
| SKY-01 | RESTRICTED | Skyboxes | 21 | 62,8 | Upstream/desconocido | No documentada |
| FX-01 | RESTRICTED | FX/partículas/texturas | 119 | 26,8 | Upstream/posibles packs Unity | No documentada |
| SCR-01 | RESTRICTED | Capturas de pantalla | 1 | 0,1 | Captura del proyecto | Contenido propio pero muestra assets de terceros; no es asset de juego |

## 3. `APPROVED` — obligaciones al distribuir

- **Código y datos propios (SRC-01, SRC-02, DATA-01, DATA-02, PROJ-01)**: conservar `LICENSE` (Apache 2.0) y avisos de copyright/atribución. Aunque los datos/campañas tengan licencia clara, **los nombres, naves, personajes y marcas Star Wars siguen siendo riesgo de IP/marca** para un producto comercial (ver §4).
- **FastNoiseLite (SRC-03)**: mantener `Assets/Scripts/Utils/fastnoise/LICENSE` (MIT, Jordan Peck y contribuidores) y el aviso de copyright.
- **Liberation Sans / TextMesh Pro (FONT-01)**: conservar `Assets/TextMesh Pro/Fonts/LiberationSans - OFL.txt` (SIL OFL 1.1) y cumplir los términos de Unity/TextMesh Pro para el runtime del motor.
- Los **paquetes UPM de Unity** (`Packages/manifest.json`: URP, InputSystem, Cinemachine, Timeline, etc.) se rigen por los términos de Unity y no se redistribuyen como assets independientes; el paquete `com.coplaydev.unity-mcp` es una herramienta de desarrollo (revisar si se excluye de builds de distribución).

## 4. `BLOCKED` para release comercial — lista de bloqueos

Estos grupos pueden usarse para el prototipo/fork actual con los créditos existentes, pero **no publicar comercialmente sin licencia explícita o reemplazo**:

1. **Naves/Death Star (MOD-01, MOD-02)**: diseños 3D derivados de Star Wars; los créditos de la comunidad no ceden marca/copyright de Lucasfilm/Disney.
2. **Personajes/criaturas (MOD-05)**: Tusken Raider, Bantha, droides, pilotos y **Jawa (`jawa.fbx`, modelo FBX de Tegnemaskin, crédito registrado; confirmar URL/fecha/licencia)**; además solo hay 2 prefabs de especie jugable (`rebel_pilot`, `ithorian_rebel`) con procedencia individual no documentada. Los modelos antes sin procedencia están en Sketchfab bajo licencia **CC-BY-NC/mixta**: solo uso no comercial.
3. **Arma DH-17 (MOD-06)** y **vehículos/edificios/cockpits/props/árboles (MOD-07)** con diseños reconocibles de Star Wars (X-34, AT-ST, etc.); sus modelos antes sin procedencia también proceden de Sketchfab con licencia **CC-BY-NC/mixta** (no comercial).
4. **Fuentes `EPISODE1.TTF`, `SW_Font.ttf`, `TIE-Wing.ttf` (FONT-05)**: sustituir por fuentes OFL propias para el release comercial (la UI MainMenu usa `TIE-Wing` según `AGENTS.md`, por lo que habrá que planificar sustitución + prueba visual).
5. **Datos/campañas**: renombrar referencias a naves/personajes/lugares protegidos si el producto comercial no tiene licencia; el texto de misión y nombres de sistemas/facciones también deben revisarse.

## 5. `RESTRICTED` — acciones para poder reclamar uso comercial/redistribución

| Prioridad | Grupos | Acción concreta |
|---|---|---|
| Alta | MOD-05, MOD-06, MOD-07 (modelos Sketchfab) | Identificar la ficha/URL, autor y fecha de cada modelo en Sketchfab (licencia CC-BY-NC/mixta, solo no comercial) y guardar el registro; para el modelo Jawa (`jawa.fbx`), autor **Tegnemaskin**, confirmar ficha/URL/fecha y licencia; obtener licencia comercial o sustituir los modelos antes de publicar. |
| Alta | SRC-04 (TaskManager), SRC-05 (StandaloneFileBrowser), SRC-06 (MCP) | Añadir el texto de licencia original de cada repo o confirmar términos por escrito; los plugins nativos (`Ookii.Dialogs`, `System.Windows.Forms.dll`, `.so`/`.bundle`) requieren revisión individual. |
| Alta | AUD-01 (música/SFX), AUD-02 (voces ElevenLabs), VID-01 | Reunir permisos escritos de autores/equipos (First Strike, Humanoide_Media, Steve Oxen, etc.), identificar `punch_normal.mp3` y guardar términos/plan de ElevenLabs; confirmar que las pistas no infringen composiciones protegidas. |
| Alta | FONT-02/03/04 | Adjuntar licencia de Aurebesh (Pixel Saga) y de Cinzel/Jost/Montserrat (OFL) con su texto; identificar o sustituir `Good Old DOS.ttf`. |
| Media | ART-01, UI-01, ICON-01 | Guardar permisos escritos de Tegnemaskin (arte de menú y modelo Jawa), Kenny.nl y Lyolya y de los contribuidores UI; si no existen, reemplazar por arte propio. |
| Media | MOD-03 (planetas), MOD-08 (terreno), SKY-01, FX-01 | Documentar autor/fuente/licencia de cada textura/skybox/partícula; usar bancos con licencia explícita (CC0/CC-BY/OFL equivalente) o reemplazar las de procedencia desconocida. |
| Media | MOD-04 (Mixamo) | Confirmar cuenta/plan Adobe Mixamo y que los 17 FBX se usaron bajo sus términos; no distribuir los clips como assets sueltos. |
| Media | SCR-01, `_Recovery`, `Screenshots` | No incluir en builds; para marketing, comprobar que los assets mostrados estén aprobados. |

## 6. Créditos actuales vs créditos pendientes

**Ya presentes** (fuente: `README.md` + `Menu/Credits` en `Assets/Resources/files/Menu.json`):
- Código/juego: MichaelEGA (creador y programador), comunidad Open Galaxy (Apache 2.0).
- Arte de menú: Tegnemaskin (usado con permiso).
- Modelo Jawa (`jawa.fbx`) y materiales/texturas de su carpeta: Tegnemaskin (crédito registrado; confirmar licencia/URL/fecha).
- Naves/modelos: BenDansie, Eville Jedi, Warb_Null, SkyLaneWalker, Jeroenimo, ArvisTaljiks, Emperor Niko, doclusifer2; First Strike Team (Dnamro), Original Trilogy Mod Team (WookieJedi, Warfull), Galactic Conquest Mod Team (Jay Biggs), Quiznos323 (Death Star).
- Texturas planetarias/solares: Shiny_Man.
- Música: First Strike Team, Humanoide_Media, Steve Oxen.
- Fuentes: Pixel Saga's Freeware Fonts (Neale Davidson, Aurebesh).
- Voces: Eleven Labs; herramienta de tareas: Ken Rockot; Standalone File Browser: gkngkc; iconos de menú: Kenny.nl, Lyolya.
- FastNoiseLite: Jordan Peck (MIT; crédito no listado en `Menu.json` — añadir a créditos/About).

**Pendientes de completar en créditos/legal (no bloquean H8, sí release H11):**
- Registrar la ficha/URL de Sketchfab, autor y fecha de cada modelo de MOD-05/06/07 (licencia CC-BY-NC/mixta) y comprobar si alguno tiene licencia comercial distinta. Del modelo Jawa (`jawa.fbx`) ya consta el autor (Tegnemaskin); faltan URL/fecha/licencia concreta.
- Enlazar cada crédito con su licencia/permiso escrito y fecha (tabla `ASSET_LICENSES.csv`).
- Añadir créditos de FastNoiseLite, TaskManager, StandaloneFileBrowser, Mixamo/Adobe, Unity/URP/TextMesh Pro, paquetes usados y autores de fuentes de `Data/fonts`.
- Sustituir o licenciar los grupos `BLOCKED` (arte/fuentes Star Wars) antes de cualquier build comercial.
