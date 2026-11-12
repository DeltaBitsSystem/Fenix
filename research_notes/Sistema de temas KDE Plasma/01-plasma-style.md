# Plasma Style (Plasma desktop theme) en KDE Plasma 6 — notas de investigación

**Alcance:** estado de KDE Plasma 6 a fecha **2026-11-12**. Todas las URLs fueron consultadas el **2026-11-12** salvo que se indique otra cosa. La versión vigente en esa fecha es **Plasma 6.8**, publicado el **14 de octubre de 2026**.

**Convención de verificación usada en estas notas:**
- **(V)** = verificado en fuente oficial durante esta pasada (URL adjunta).
- **(NV)** = conocimiento de fondo plausible pero **no verificado** en esta pasada; se marca explícitamente para que el redactor no lo presente como hecho.
- **(INF)** = inferencia propia a partir de lo citado.

Las páginas `develop.kde.org` no publican fecha de autoría; se citan con "consultado 2026-11-12" y su pie de página "© 2026 The KDE Community".

---

## ¿Qué diferencia hay entre Plasma Style, Global Theme (Look-and-Feel), widget style, color scheme, icon theme y window decoration?

### Takeaway
Son **seis capas independientes** que el usuario percibe como una sola. El *Plasma Style* aporta únicamente los **SVG del shell** (paneles, popups, diálogos, widgets); el *Global Theme* es un **metapaquete** que selecciona valores de las otras capas; el *widget style* (QStyle/Union) pinta los controles de las apps; el *color scheme* es una paleta KConfig; el *icon theme* es un tema de iconos freedesktop; y la *window decoration* la implementa KWin (Aurorae o decoración QML). El propio `Plasma::Theme` advierte que **"no es un reemplazo de QStyle"**, sino que provee elementos estándar como fondos de caja — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/) (consultado 2026-11-12).

### Cited Findings

**Plasma Style (antes "Plasma desktop theme")**
- Provee "un conjunto común y estandarizado de elementos gráficos almacenados en formato SVG" para que los artistas creen "paquetes únicos de SVGs que afectarán el look and feel de todos los componentes del workspace" — [Plasma::Theme Class](https://api.kde.org/plasma-theme.html) (consultado 2026-11-12).
- Se instala en `/usr/share/plasma/desktoptheme/` (sistema/default) y `~/.local/share/plasma/desktoptheme/` (usuario); cada tema es una subcarpeta — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Categoría de KDE Store asociada: `https://store.kde.org/browse/cat/104/` — enlazada como "KDE Store Category" desde la misma página de docs (V).

**Global Theme (antes Look-and-Feel)**
- "Formerly called a 'Look and Feel', it bundles a Panel Layout Template, an Icon Theme, a Plasma Style (and its Color Scheme), a Task Switcher, a Splash Screen, a lock screen theme, or any combination thereof." — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/) (consultado 2026-11-12). Es decir: **el Global Theme no dibuja nada**, compone selecciones.
- El KCM "Global Theme" de System Settings enumera sus componentes como *Desktop Layout*, *Color Scheme*, *Application Style*, entre otros — [Global Theme — docs.kde.org, stable_kf6](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/lookandfeel/) (consultado 2026-11-12).
- En Plasma 6 un Global Theme **debe** ser un `kpackage` con `manifest.json` que incluya la clave `"KPackageStructure": "Plasma/LookAndFeel"`, o no aparecerá en el KCM — [Porting themes to Plasma 6](https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/).
- Los Global Themes de Plasma 6 deben residir en `/usr/share/plasma/look-and-feel` o `~/.local/share/plasma/look-and-feel`; **no se permiten symlinks** — ibid.

**Widget style (Application Style)**
- Es la capa QStyle: pinta botones, menús, scrollbars de las aplicaciones. `Plasma::Theme` "is not a replacement for QStyle" — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- En Plasma 6.8 el widget style por defecto sigue siendo Breeze; el nuevo motor **Union** se prueba aplicando "Breeze (Union)" en *System Settings → Colors & Themes → Application Style* — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/), 14 de octubre de 2026.

**Color scheme**
- Archivo en formato de color scheme de Plasma; en un Plasma Style se llama simplemente `colors` (sin extensión) y va en la raíz del tema — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Los schemes de usuario viven en `~/.local/share/color-schemes/[theme-name].colors` — ibid.
- Se puede obtener el scheme asociado a un tema vía `Theme::colorScheme()` → `KSharedConfigPtr`, "usable con KStatefulBrush y KColorScheme" — [Plasma::Theme](https://api.kde.org/plasma-theme.html).

**Icon theme**
- Es un tema de iconos estándar (freedesktop), seleccionable por el Global Theme; no forma parte del formato Plasma Style. El Global Theme lo incluye como componente — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/). (V para la composición; el formato de icon theme en sí queda fuera de alcance.)

**Window decoration**
- La implementa KWin. El motor clásico es **Aurorae**: "a theme engine for KWin window decorations… uses either SVG or QML to render the decoration and buttons, and there is a simple config file" — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/) (consultado 2026-11-12).
- Es una capa separada del Plasma Style: un Plasma Style **no** contiene la decoración de ventanas.

### Inferences
- (INF) La separación es deliberada y es la razón por la que un "tema" de KDE puede verse incoherente: el usuario puede mezclar Plasma Style de Autor A con color scheme B, iconos C y decoración D. El Global Theme existe precisamente para *fijar una combinación* coherente.
- (INF) Para Fenix, la lección estructural es separar **assets de chrome** (9-slice), **paleta** (color scheme), **iconografía** y **decoración de ventana** en contratos distintos, y ofrecer un "preset" que los combine — no un formato monolítico.

### Gaps
- No se verificó en esta pasada el listado exacto de claves del archivo `contents/defaults` de un Global Theme (qué grupos INI sobrescribe: `kdeglobals`, `plasmarc`, `kwinrc`, `ksplashrc`, `kscreenlockerrc`). **(NV)** por experiencia: usa formato KConfig con secciones tipo `[kdeglobals][KDE] widgetStyle=…`, `[kdeglobals][General] ColorScheme=…`, `[kdeglobals][Icons] Theme=…`, `[plasmarc][Theme] name=…`, `[kwinrc][org.kde.kdecoration2] theme=…`, más `[General] LookAndFeelPackage=…`. **No confirmado**: el redactor debería tratarlo como "estructura conocida pero no citada aquí".
- No se verificó el category ID de KDE Store para *Global Themes* (solo el 104 para Plasma Themes).

---

## ¿Cuál es la estructura en disco de un paquete Plasma Style y qué significan los prefijos SVG?

### Takeaway
Un Plasma Style es un **directorio suelto** (no un archivo comprimido en runtime) con `metadata.json` + `plasmarc` opcional + `colors` opcional + carpetas `widgets/`, `dialogs/`, `opaque/`, `translucent/`, `solid/`, `icons/`, `wallpapers/`. **Todos los SVG son opcionales**: lo que falte cae a Breeze. El sistema gráfico es un **modelo de 9 piezas ("frame")** donde las 8 piezas de borde se pintan a tamaño nativo y solo `center` se escala; los `hint-*` son **rectángulos portadores de métricas** (márgenes, sombras, tamaños) que el motor lee del propio SVG.

### Cited Findings

**Estructura de directorios**
- Raíz del tema: `metadata.json`, `plasmarc` (opcional), `colors` (opcional) — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Subcarpetas documentadas: `dialogs/`, `icons/` (opcional), `widgets/`, `opaque/` (opcional, "non-compositing environments"), `translucent/` (opcional, "when background contrast and blur effect is supported"), `wallpapers/` — ibid.
- Existe además una carpeta `solid/` documentada en la referencia de elementos ("opaque/solid/translucent folders") — [Theme elements reference](https://develop.kde.org/docs/plasma/theme/theme-elements/).
- "All SVG files should be in either `.svg` or `.svgz` format" — ibid.
- "All SVG images are optional. If a theme is missing an SVG file, it will fall back to the default Breeze theme." — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).

**metadata.json (Plasma 6)**
- Ejemplo oficial: objeto `KPlugin` con `Authors[{Name,Email}]`, `Name`, `Description`, `Id`, `Version`, `Category`, `EnabledByDefault`, `License`, `Website`, más `"X-Plasma-API": "5.0"` — ibid.
- "The `Id` entry should match the name of the theme folder name." — ibid.
- "If you do changes to SVG files in your theme, make sure to update the 'Version' so Plasma can properly refresh its cache." — ibid. **(clave para caché)**
- **Deprecación:** "Prior to KDE Frameworks 6, themes used a `metadata.desktop` file instead of `metadata.json` + `plasmarc`." — ibid. Es decir, `metadata.desktop` es **legado**; el par `metadata.json` + `plasmarc` es el vigente.

**plasmarc (INI) — claves verificadas**
- `[Settings] FallbackTheme=oxygen` — permite declarar un tema de respaldo distinto de Breeze — ibid.
- `[ContrastEffect] enabled=true / contrast=0.3 / intensity=1.9 / saturation=1.9` — pide al compositor el efecto Background Contrast (**desactivado por defecto**) — ibid.
- `[BlurBehindEffect] enabled=false` — desactiva el blur (que está **activado por defecto** desde Frameworks 5.57) — ibid.
- `[Wallpaper] defaultWallpaperTheme=… / defaultFileSuffix=… / defaultWidth=… / defaultHeight=…` — ibid.
- `[AdaptiveTransparency] enabled=true` — leída por `Theme::adaptiveTransparencyEnabled()` — [Plasma::Theme](https://api.kde.org/plasma-theme.html).

**Gramática de los element IDs**
- Un ID se compone de hasta **seis partes** separadas por guiones; cada parte puede ser prefijo, sufijo o afijo — [SVG elements and Inkscape](https://develop.kde.org/docs/plasma/theme/theme-svg/).
- "Plasma effectively does not care about the placement of elements in an SVG" — solo importa que el elemento **exista**, en el **archivo con cierto nombre**, con el **ID correcto** y **el tamaño en píxeles correcto** — ibid.
- "If the element does not match the attributes that Plasma searches for, it will simply be ignored." — ibid. (permite dejar notas de texto dentro del SVG).
- En Inkscape hay que fijar `id` y `label` = `#<id>` — ibid.

**Las 9 posiciones (`[position]`)**
- `top`, `topright`, `right`, `bottomright`, `bottom`, `bottomleft`, `left`, `topleft`, `center`.
- "all of which will be painted at the *native* size (and therefore be bitmaps), except for `center` which will be scaled" — [Background SVG format](https://develop.kde.org/docs/plasma/theme/background-svg/).
- `center` "should be an actual SVG element" porque se escala — ibid.

**Direcciones cardinales (`[cardinaldirection]`)**
- `north`, `east`, `south`, `west`; se combinan como `[cardinaldirection]-[position]` (ej. `west-topleft`, `north-center`) — ibid.
- Sirven para que un panel se vea distinto según el borde de pantalla, reutilizando el mismo archivo (ej. `widgets/panel-background.svg`) — ibid.
- "Shadows and background masks cannot use cardinal directions." — ibid.

**`shadow-` y `mask-`**
- `shadow-[position]`: frame de sombra, puede usar gradientes y alfa — ibid.
- `mask-[position]`: "all elements for the mask should be black" — ibid.

**Hints de render (`[hint]`)**
- `hint-stretch-borders`: los bordes no se tilean, se estiran — ibid.
- `hint-tile-center`: el centro se tilea en vez de escalarse (desde 4.1) — ibid.
- `hint-no-border-padding`: no se añade padding por los bordes; el contenido llena toda el área — ibid.
- `hint-apply-color-scheme`: el SVG se colorea con el color scheme del usuario, "at 100%, with tapered lines off, HSV value/intensity 127" — ibid.
- `hint-compose-over-border`: el `center` se dibuja al tamaño completo, compuesto **debajo** de los bordes y recortado por el alpha mask (el mask debe existir) — ibid.
- `hint-[direction]-shadow`: tamaño de la sombra; se usa el **height** del hint para top/bottom y el **width** para left/right — ibid.
- `[prefix]-hint-[direction]-margin`: márgenes distintos al tamaño del borde; "height of these hints are used, for the left and right margins, the width" — ibid.

**Overlay**
- Elemento `overlay` (o `[prefix]-overlay`), pintado como marca de agua, con hints **mutuamente excluyentes**: `hint-overlay-random-pos` (solo applet backgrounds), `hint-overlay-tile`, `hint-overlay-stretch`, `hint-overlay-pos-right`, `hint-overlay-pos-bottom` — ibid.

**`current-color-scheme`**
- "if it exists, it is replaced by a CSS style with colors from the current color scheme" — ibid.
- El SVG debe llevar `<style id="current-color-scheme">` dentro de `<defs>`; las clases soportadas son `ColorScheme-Text`, `-Background`, `-Highlight`, `-ViewText`, `-ViewBackground`, `-ViewHover`, `-ViewFocus`, `-ButtonText`, `-ButtonBackground`, `-ButtonHover`, `-ButtonFocus` — [System and accent colors](https://develop.kde.org/docs/plasma/theme/theme-colors/).
- Uso: `class="ColorScheme-Text"` + `fill="currentColor"` (o `stroke`, o `style="fill:currentColor"`); los gradientes no aceptan clase, hay que envolverlos en `<g class="…" fill="currentColor">` — ibid.
- `ColorScheme-Highlight` es especial: define qué elemento sigue el **accent color** elegido por el usuario; si no hay accent, se usa el azul característico de Breeze — ibid.

**Catálogo de archivos (no exhaustivo, verificado)**
- `dialogs/background.svg` — fondo genérico de diálogos, usado por widgets en panel, panel "Add Widget" y KRunner — [Theme elements reference](https://develop.kde.org/docs/plasma/theme/theme-elements/).
- `widgets/background.svg` — fondo genérico de widgets en el escritorio y en Edit Mode.
- `widgets/panel-background.svg` — "must have at least one frame and at most three frames"; admite `thick-*`, `shadow-*`, `mask-*`, prefijos cardinales, y `floating-center` + `floating-hint-[direction]-margin` para paneles flotantes.
- `widgets/button.svg` — gramática `[toolbutton/mask]-[state]-[position/hint]` con estados `normal|pressed|hover|focus|shadow`; hints `hint-*-margin`; hints opcionales `normal-hint-compose-over-border` y `pressed-hint-compose-over-border`.
- `widgets/frame.svg` — tres frames con prefijo `[3dlook]`: `sunken|plain|raised`.
- `widgets/lineedit.svg` — tres frames con prefijo `[state]`: `base|focus|hover`.
- `widgets/listitem.svg` — prefijos `normal|pressed|hover|section` + `hint-stretch-borders`, `hint-tile-center`, `separator`.
- `widgets/tabbar.svg` — `[cardinaldirection]-active-tab-[position/hint]`.
- `widgets/tasks.svg` — `[cardinaldirection]-[state]-[position]` con `normal|focus|hover|attention|minimized`; "if any of the 5 states is missing, that element will be not be drawn".
- `widgets/tooltip.svg`, `widgets/scrollbar.svg`, `widgets/slider.svg`, `widgets/checkmarks.svg`, `widgets/clock.svg`, `widgets/configuration-icons.svg`, `widgets/containment-controls.svg`, `widgets/pager.svg`, `widgets/plasmoidheading.svg`, `widgets/bar_meter_horizontal.svg`, `widgets/bar_meter_vertical.svg`, `widgets/action-overlays.svg`, `widgets/actionbutton.svg`, `widgets/glowbar.svg`, `widgets/media-delegate.svg`, `widgets/menubaritem.svg`, `widgets/monitor.svg`, `widgets/notes.svg`, `widgets/picker.svg`, `widgets/radiobutton.svg`, `widgets/scrollwidget.svg`, `widgets/toolbar.svg`, `widgets/toolbox.svg`, `widgets/branding.svg`, `widgets/busywidget.svg`, `widgets/arrows.svg`, `widgets/line.svg`, `widgets/margins-highlight.svg`, `widgets/calendar.svg`, `widgets/dragger.svg`, `widgets/identiconshapes.svg`, `widgets/identicontheme.svg`, `widgets/analog_meter.svg`, `widgets/plot-background.svg`, `widgets/timer.svg` — ibid.
- Reliquias KDE4 señaladas explícitamente por la doc: `widgets/analog_meter.svg` ("only used in plasma-sdk/themeexplorer"), `widgets/identiconshapes.svg`, `widgets/identicontheme.svg`, `widgets/toolbox.svg` ("probably a relic"), `widgets/calendar.svg` (ya no lo usa Plasma), `widgets/plot-background.svg` ("seems to be deprecated") — ibid.
- Elementos recomendados como mínimo viable: `dialogs/background`, `widgets/arrows`, `widgets/background`, `widgets/button`, `widgets/containment-controls`, `widgets/panel-background`, `widgets/plasmoidheading`, `widgets/tasks`, `widgets/tooltip` — ibid.

**`colors` (color scheme embebido)**
- Sigue "el formato estándar de color scheme de Plasma"; se puede crear en System Settings → Appearance → Colors y copiar el archivo quitando las secciones `[ColorEffects:Disabled]` y `[ColorEffects:Inactive]` — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Entradas principales usadas: `[Colors:Window] ForegroundNormal/BackgroundNormal/DecorationHover`, `[Colors:Button] ForegroundNormal/ForegroundActive/BackgroundNormal`, `[Colors:View] ForegroundLink/ForegroundVisited/ForegroundNormal/ForegroundInactive/DecorationFocus/DecorationHover`, `[Colors:Header]`, `[ColorsSelection]`, `[Colors:Tooltip]`, `[Colors:Complementary]` — ibid.
- Mapeo explícito a `Theme::ColorRole`: `ForegroundNormal` → `TextColor`, `BackgroundNormal` → `BackgroundColor`, `DecorationHover` → `HighlightColor` — ibid.

### Inferences
- (INF) El modelo de 9 piezas + hints es un **contrato de layout embebido en el asset**: el diseñador no solo dibuja, también declara métricas. Es lo que permite que un tema cambie el "grosor" del chrome sin tocar código.
- (INF) Que los bordes se pinten a tamaño nativo (pudiendo ser bitmaps) y solo el centro se escale es una decisión de **rendimiento y nitidez**: evita escalar esquinas con radios y sombras, que es donde el escalado se ve mal.
- (INF) `hint-apply-color-scheme` + `current-color-scheme` implementan "un asset, N paletas": el recoloreo ocurre en el rasterizado, no en el diseño. Esto es directamente trasladable a Fenix (tintar por paleta activa en vez de enviar variantes).
- (INF) La regla "elemento ignorado si el tamaño no coincide" convierte al SVG en un **namespace de elementos con contrato de tamaño**, no en un dibujo. Es más robusto que buscar por nombre de capa.

### Gaps
- No se verificó el contenido exacto de las carpetas `opaque/`, `solid/` y `translucent/` (qué archivos espera cada una, ni la regla de precedencia entre ellas y la raíz). La doc las enumera pero la sección de referencia quedó truncada en la captura.
- No se verificó si `metadata.json` requiere `X-Plasma-API` con valor `"5.0"` también en Plasma 6 o si es un remanente; el ejemplo oficial lo incluye.
- No se verificó el conjunto completo de claves de `plasmarc` más allá de las listadas (p. ej. claves de `[AdaptiveTransparency]` ya citada, o posibles `[Wallpaper]` adicionales).

---

## ¿Cómo resuelve Plasma::Theme / FrameSvg nombres, fallbacks, variantes de color, opacidad, DPR y caché?

### Takeaway
La resolución es **por nombre relativo** (`"widgets/background"`), no por ruta: `Plasma::Theme` traduce nombre → archivo y eso "no está garantizado que mapee a rutas literales en disco". El fallback tiene **tres niveles**: (1) archivo ausente → Breeze; (2) prefijo ausente → cadena de fallback declarada por el llamador (`["toolbutton-normal","normal"]`), con `usedPrefix` reportando cuál se usó; (3) `fromCurrentImageSet` distingue "está en el tema actual" de "se usó un fallback". El coloreo se hace **al rasterizar**, vía la paleta de la app o vía el stylesheet interno del SVG. La caché es **en disco, con `KImageCache`**, invalidada por la `Version` del tema.

### Cited Findings

**Resolución de nombres**
- "Theme elements can be accessed from C++ code by path. Whether this maps to literal paths on disk or not is not guaranteed and considered an implementation detail of `Plasma::Theme`." — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- `Theme::Theme(themeName)` crea una instancia de un tema concreto; `Theme::Theme()` usa "the global theme configured in plasmarc" — [Plasma::Theme](https://api.kde.org/plasma-theme.html).
- `Theme::setUseGlobalSettings(bool)` permite que una app siga los settings globales o los suyos propios — ibid. (útil para apps que quieren un tema fijo).
- `Theme::metadata()` devuelve `KPluginMetaData` con nombre, descripción, autor, website — ibid.

**Fallback de archivo**
- "All SVG images are optional. If a theme is missing an SVG file, it will fall back to the default Breeze theme." — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Un tema puede declarar su propio fallback: `[Settings] FallbackTheme=oxygen` en `plasmarc` — ibid. (oxygen aparece como ejemplo canónico de tema de respaldo).

**Fallback de prefijo (frame)**
- `FrameSvgItem.prefix` es `variant`: "prefix for the 9-piece SVG, like 'pushed' or 'normal' for a button… It can also be an array of strings, specifying a fallback chain in case the first element isn't found in the theme, eg `["toolbutton-normal", "normal"]` so it's easy to keep backwards compatibility with old themes" — [FrameSvgItem QML Type](https://api.kde.org/qml-org-kde-ksvg-framesvgitem.html) (consultado 2026-11-12).
- `FrameSvgItem.usedPrefix` (string): "the actual prefix that was used, if a fallback chain array was set as 'prefix'" — ibid.
- `FrameSvgItem.fromCurrentImageSet` (bool): "whether the current SVG is present in the currently-used theme and **no fallback is involved**" — ibid. Es el mecanismo para detectar temas incompletos.
- `FrameSvgItem.hasElement(name)` y `hasElementPrefix(prefix)`: permiten preguntar antes de pintar — ibid.

**Geometría expuesta por FrameSvg**
- `margins` (top/bottom/left/right/horizontal/vertical): "the frame's margins" — ibid.
- `fixedMargins`: "the fixed margins of the frame which are used **regardless of any margins being enabled or not**" — ibid.
- `inset`: "the frame's inset" — ibid.
- `mask` (`QRegion`): "the mask that contains the SVG's painted areas" — ibid.
- `minimumDrawingWidth` / `minimumDrawingHeight`: tamaño mínimo para dibujar correctamente el SVG — ibid.
- `enabledBorders` (`flags<KSvg::FrameSvg::EnabledBorder>`): qué bordes se muestran — ibid.

**Coloreo / variantes de color**
- KSvg "can re-color properly crafted svg shapes that include internal stylesheets. The default behavior is to re-color with the **application palette**, making it possible to create UI elements in SVG." — [KDE/ksvg README](https://github.com/KDE/ksvg) (consultado 2026-11-12).
- `FrameSvgItem.status` (`KSvg::Svg::Status`): "Normal: text's color is textColor, and background color is backgroundColor. Selected: text color becomes highlightedText and background color is changed to highlightColor." — [FrameSvgItem QML Type](https://api.kde.org/qml-org-kde-ksvg-framesvgitem.html).
- API C++ de color: `QColor Theme::color(Plasma::Theme::ColorRole role, Kirigami::Platform::PlatformTheme::ColorSet group = …::Window) const` — [Plasma::Theme](https://api.kde.org/plasma-theme.html).
- `Theme::ColorRole` completo (valores): `TextColor`=0, `BackgroundColor`=1, `HighlightColor`=2, `HoverColor`=3, `FocusColor`=4, `LinkColor`=5, `VisitedLinkColor`=6, `HighlightedTextColor`=7, `PositiveTextColor`=8, `NeutralTextColor`=9, `NegativeTextColor`=10, `DisabledTextColor`=11 (desde 5.64) — ibid.
- Estáticos: `Theme::globalColorScheme()` → `KSharedConfigPtr` y `Theme::globalPalette()` → `QPalette` — ibid.
- El accent color del usuario entra por `ColorScheme-Highlight`; si no hay accent seleccionado "the highlight is ignored and the characteristic Breeze blue is used instead" — [System and accent colors](https://develop.kde.org/docs/plasma/theme/theme-colors/).

**Opacidad / compositing**
- `opaque/`: imágenes "appropriate for non-compositing environments"; `translucent/`: "appropriate for when background contrast and blur effect is supported" — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- El tema **declara** sus necesidades de compositing en `plasmarc`: `[ContrastEffect] enabled/contrast/intensity/saturation` (Background Contrast, off por defecto) y `[BlurBehindEffect] enabled` (blur, on por defecto desde Frameworks 5.57) — ibid.
- `Theme::backgroundContrastEnabled()`, `backgroundContrast()`, `backgroundIntensity()`, `backgroundSaturation()`, `blurBehindEnabled()`, `adaptiveTransparencyEnabled()` exponen esos valores al runtime — [Plasma::Theme](https://api.kde.org/plasma-theme.html).
- `[AdaptiveTransparency] enabled=true` permite "always transparent, always opaque or only opaque when a window is maximized" — ibid.

**Device pixel ratio**
- **(NV)** No se encontró en esta pasada documentación oficial que describa el manejo de DPR en `KSvg::FrameSvg`. Lo que sí está verificado es que KSvg **cachea imágenes rasterizadas en disco con `KImageCache`** ([KDE/ksvg README](https://github.com/KDE/ksvg)), lo que implica que la clave de caché debe incorporar la escala para no reutilizar un raster de otra densidad — pero **la composición exacta de esa clave no está confirmada**.
- **(NV)** Es razonable asumir que `FrameSvg::paintFrame` recibe un `QPainter` ya escalado por Qt y que los `hint-*` se interpretan en unidades lógicas del device, pero **esto no se verificó**.

**Caché**
- KSvg: "Compared to plain QSvg, it caches the rendered images **on disk with KImageCache**" — [KDE/ksvg README](https://github.com/KDE/ksvg).
- Invalidación documentada **por versión del tema**: "If you do changes to SVG files in your theme, make sure to update the 'Version' so Plasma can properly refresh its cache." — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- **(NV)** Los nombres/rutas concretos de los archivos de caché (típicamente bajo `~/.cache/`, con nombres derivados del tema) **no se confirmaron** en esta pasada. No afirmar rutas exactas sin verificar.

**Selección de tema en runtime**
- El tema global se configura en `plasmarc` (sección `[Theme]`, clave `name`, **(NV)** el nombre exacto de la clave no se verificó; la doc solo dice "the global theme configured in plasmarc") — [Plasma::Theme](https://api.kde.org/plasma-theme.html).
- **(NV)** `kdeglobals` participa con `[KDE] widgetStyle`, `[General] ColorScheme`, `[Icons] Theme`; no verificado en esta pasada.

### Inferences
- (INF) La combinación "fallback chain declarada por el llamador + `usedPrefix` + `fromCurrentImageSet`" es un patrón muy superior al fallback silencioso: permite **compatibilidad hacia atrás sin ocultar la degradación**. Un toolkit que quiera temas de terceros debería copiarlo tal cual.
- (INF) Cachear rasterizados en disco y keyear por versión del tema es barato y efectivo, pero **frágil ante DPR**: si la clave no incluye escala y paleta, un cambio de monitor o de accent color sirve imágenes incorrectas. Fenix debería usar una clave compuesta explícita `(asset, prefix, palette-hash, scale, size)`.
- (INF) Separar `margins` (dependientes de qué bordes están activos) de `fixedMargins` (constantes) resuelve el caso de un frame al que se le desactiva un borde pero cuyo contenido debe seguir respetando el inset.

### Gaps
- **DPR: sin confirmación oficial.** Es el mayor hueco de estas notas.
- **Rutas y formato exacto de la caché** (`KImageCache` backing store, nombres de archivo, TTL): sin confirmar.
- No se verificó si `Plasma::Theme` en Plasma 6 sigue exponiendo `imagePath()`/`findInImageCache` o si eso quedó solo en `KSvg::Svg`.
- No se verificó el comportamiento exacto cuando `FallbackTheme` apunta a un tema también incompleto (¿cadena? ¿un solo salto?).

---

## ¿Qué cambió en Plasma 6.x (6.0 → 6.8, noviembre 2026) en theming?

### Takeaway
Dos arcos. **(1) 6.0 (febrero 2024)** fue una ruptura de *packaging*: Qt6/KF6, `metadata.json` + `plasmarc` en lugar de `metadata.desktop`, `kpackage` estricto con `manifest.json`, prohibición de symlinks y renombres masivos de imports QML. **(2) 6.7 → 6.8 (2026)** es la ruptura de *motor*: el sistema **Union** pasó de alpha (6.7) a beta pública (6.8), con soporte de Qt Quick primero y **Qt Widgets después**, camino de ser "a single source of truth for styling all of KDE's products". Plasma 6.8 se publicó el **14 de octubre de 2026** y además retiró las sesiones X11.

### Cited Findings

**Plasma 6.0 — packaging estricto (KF6)**
- "All themes are now handled as a `kpackage`, which means that a **manifest.json** file is required." — [Porting themes to Plasma 6](https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/).
- El `manifest.json` de un Global Theme necesita `"KPackageStructure": "Plasma/LookAndFeel"`, "otherwise it will not be shown in the Plasma 'Global Themes' settings" — ibid.
- "Due to the new kpackage format, **symlinks cannot be used** to load a Plasma theme anymore." — ibid.
- Renombres QML que rompen temas: `QtGraphicalEffects` → `Qt5Compat.GraphicalEffects`; `PlasmaCore.DataSource` → `org.kde.plasma.plasma5support.DataSource`; "there are many others" — ibid.
- `metadata.desktop` fue reemplazado por `metadata.json` + `plasmarc` "Prior to KDE Frameworks 6" — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Los layout scripts (`contents/layouts/…desktop-layout.js`) "have not changed very much"; `getApiVersion(1)` sigue igual, pero las opciones de configuración de paneles/widgets cambiaron (p. ej. floating panel) — [Porting themes to Plasma 6](https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/).
- Lock screen: `onPrompt` → `onPromptChanged`, `onInfoMessage`/`onErrorMessage` → `…Changed`; `tryUnlock()` → `startAuthenticating()`; `onPromptForSecret` → `onPromptForSecretChanged` — ibid.
- Window switcher (KWin TabBox): renombres propios, p. ej. `KWin.WindowThumbnailItem` → `KWin.WindowThumbnail` — ibid.

**Plasma 6.x — cambios de API de theming (frameworks)**
- `Theme::color()` pasó a tomar `Kirigami::Platform::PlatformTheme::ColorSet` como grupo, en lugar del `ColorGroup` clásico — [Plasma::Theme](https://api.kde.org/plasma-theme.html). (V por la firma actual; el cambio respecto de Plasma 5 es (INF) por comparación con la API histórica.)
- `Theme::defaultWallpaperTheme()` fue **introducida en 6.6** (versión de *framework*) — ibid.
- `DisabledTextColor` existe "since 5.64" — ibid.

**Plasma 6.7 — Union alpha**
- "Four months ago, Plasma 6.7 included an **alpha release** of the new Union theming system, demonstrating its ability to style **Qt Quick** applications." — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/), 14 de octubre de 2026.
- Dado que 6.8 se publicó el 2026-10-14 y el alpha fue "four months ago", **Plasma 6.7 se publicó alrededor de junio de 2026** (INF a partir de la cita; no se verificó la fecha exacta).

**Plasma 6.8 — Union beta + fin de X11**
- "Plasma 6.8 builds on this with a **beta release** of Union, including not only refinements for Qt Quick theming, but also the ability to style **Qt Widgets** applications! This includes KDE's more traditional desktop applications, such as Dolphin, Kate, and Konsole." — ibid.
- "While Union is not quite ready to be used by default, Plasma 6.8 brings it ever closer to being **a single source of truth** for styling all of KDE's products, and more." — ibid.
- Cómo probarlo: instalar el paquete `union`, aplicar "Breeze (Union)" en *System Settings → Colors & Themes → Application Style*, reiniciar apps — ibid.
- "Apps are expected to look nearly identical to how they do with the traditional Breeze theme." — ibid.
- Documentación para crear estilos: [Union — Working with Styles and Style Packages](https://api.kde.org/working-with-styles.html) — ibid.
- X11: "support for starting X11 sessions in Plasma is being retired"; XWayland sigue para apps legacy; "KDE applications will continue to support X11 for the foreseeable future" — ibid.
- Fecha y contexto: "Wednesday, 14 October 2026", "30th Anniversary Edition" — ibid.

**Union — formato de estilo (nuevo, paralelo a Plasma Style)**
- Un Union Style es un directorio cuyo **nombre es el style ID**, con `contents/` y un único `metadata.json` — [Working with Styles and Style Packages](https://api.kde.org/working-with-styles.html) (consultado 2026-11-12).
- Para estilos CSS: `contents/css/style.css` como entry point, `contents/images/` para imágenes referenciables como `url(../images/image.svg)` — ibid.
- Empaquetado: `.tar.gz` con extensión **`.unionstyle`** — ibid.
- Herramienta CLI: `union-styletool` con subcomandos `create`, `install`, `uninstall`, `update`, `package`, `list`, `inspect` — ibid.
- Override por app: variable de entorno `UNION_STYLE_NAME=<style id>` — ibid.
- Los estilos provistos por el sistema no se pueden desinstalar con `union-styletool` — ibid.

### Inferences
- (INF) **Plasma Style no está deprecado en 6.8**, pero su rol está siendo redefinido: Union apunta a ser el motor único que pinte Qt Quick *y* Qt Widgets, mientras el Plasma Style sigue siendo el formato de assets del *shell*. La convivencia ("Breeze (Union)" como aplicación opcional) sugiere una transición larga, no un reemplazo inmediato.
- (INF) Para Fenix el mensaje relevante es que KDE está migrando de **9-slice SVG con hints** a **CSS con variables** para el estilo de controles, pero **conserva** el modelo SVG para el chrome del shell. Son dos problemas distintos: "pintar un control" vs "estirar un marco".
- (INF) La ruptura de 6.0 fue de *herramientas y empaquetado*, no de formato gráfico: los SVG de Plasma 5 con IDs correctos siguen funcionando. Eso explica que la mayoría de los temas de terceros "casi" funcionen.

### Gaps
- **No se verificaron cambios específicos de theming en 6.1, 6.2, 6.3, 6.4, 6.5 ni 6.6.** No se encontró en esta pasada una fuente oficial que los enumere por versión. Cualquier afirmación del tipo "6.2 cambió X en theming" debe considerarse no verificada.
- No se verificó si Union tiene fecha de default ni si reemplazará formalmente a Plasma Style; la fuente solo dice "not quite ready to be used by default".
- No se verificó el estado de `plasma-framework`/`libplasma` como framework separado ni la numeración exacta de KF6 en noviembre 2026 (un índice de paquetes de distro mostraba `ksvg 6.31.0`, lo que sugiere KF 6.31, pero **no es fuente oficial KDE**).

---

## ¿Cómo se distribuyen los temas de terceros y qué rompe habitualmente en Plasma 6?

### Takeaway
La distribución principal es **KDE Store** (categoría 104 para Plasma Themes) más instalación desde archivo vía el KCM ("Get New…"), que internamente usa `kpackage`. En Plasma 6 lo que más rompe es **(a)** el empaquetado (`manifest.json` ausente, symlinks, `metadata.desktop` legado), **(b)** los imports QML renombrados, y **(c)** la expectativa de que "Breeze rellena lo que falte", que hace que temas incompletos parezcan funcionar hasta que cambia el color scheme o el accent color.

### Cited Findings

**Canales y ubicación**
- KDE Store, categoría de Plasma Themes: `https://store.kde.org/browse/cat/104/order/latest/` — enlazada desde [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Instalación de usuario: `~/.local/share/plasma/desktoptheme/<id>/`; sistema: `/usr/share/plasma/desktoptheme/<id>/` — ibid.
- Global Themes: `~/.local/share/plasma/look-and-feel/` y `/usr/share/plasma/look-and-feel`, **sin symlinks** — [Porting themes to Plasma 6](https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/).
- El `Id` del `metadata.json` "should match the name of the theme folder name" — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/). Un `Id` que no coincide con la carpeta es una causa obvia de "no aparece / no se aplica" (INF).

**Contrato de metadatos**
- `metadata.json` requiere el objeto `KPlugin` (`Name`, `Description`, `Id`, `Version`, `Category`, `EnabledByDefault`, `License`, `Website`, `Authors`) y, en el ejemplo oficial, `"X-Plasma-API": "5.0"` — ibid.
- Para Global Theme, `manifest.json` requiere `"KPackageStructure": "Plasma/LookAndFeel"` — [Porting themes to Plasma 6](https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/).
- La `Version` del tema es la **clave de invalidación de caché**: hay que subirla al cambiar SVG — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).

**Qué rompe (verificado)**
- Falta `manifest.json` → el Global Theme **no aparece** en el KCM — [Porting themes to Plasma 6](https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/).
- Symlinks → el tema **no carga** — ibid.
- `QtGraphicalEffects` sin portar → falla el QML del tema (splash, lockscreen, switcher) — ibid.
- `PlasmaCore.DataSource` sin portar → idem — ibid.
- Lock screen con `tryUnlock()` / `onPrompt` → no autentica — ibid.
- `KWin.WindowThumbnailItem` → el window switcher no renderiza thumbnails — ibid.

**Qué rompe (inferido / reportado, marcar como no verificado)**
- (INF) Tema que no define `colors` ni usa `hint-apply-color-scheme`: hereda el color scheme del usuario y puede quedar texto oscuro sobre fondo oscuro. La doc advierte que el uso más común del archivo `colors` "is to ensure that text is readable on various backgrounds" — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- (INF) Tema con colores Breeze hardcodeados en el SVG: no sigue el accent color del usuario, porque el accent solo entra por `ColorScheme-Highlight`/`currentColor` — [System and accent colors](https://develop.kde.org/docs/plasma/theme/theme-colors/).
- (INF) Tema que solo cubre los elementos "recomendados" y confía en Breeze para el resto: se ve bien en Breeze y mal cuando el usuario cambia de color scheme, porque el fallback mezcla dos paletas.
- (NV) No se verificó una lista oficial de "known issues" de temas de terceros en Plasma 6; las anteriores son inferencias a partir del contrato documentado.

### Inferences
- (INF) El ecosistema de temas de KDE tiene **dos clases de fallo** con causas distintas: *fallo de descubrimiento* (packaging/metadata: el tema ni siquiera aparece) y *fallo de coherencia* (el tema aparece pero se mezcla con Breeze o con la paleta del usuario). Un toolkit que copie el modelo debería instrumentar ambos por separado — p. ej. un `hasElementPrefix`/`fromCurrentImageSet` que alimente un validador.
- (INF) La página de porting es, en la práctica, la lista de breakages reales: todo lo que documenta como "cambió" es exactamente lo que rompió a los temas de Plasma 5.
- (INF) Que KDE Store sea el canal y a la vez no haya validación de esquema obligatoria explica la heterogeneidad de calidad; el `themeexplorer` de `plasma-sdk` existe justamente como herramienta de inspección — [Theme elements reference](https://develop.kde.org/docs/plasma/theme/theme-elements/) menciona `plasma-sdk/themeexplorer` para elementos legados.

### Gaps
- No se verificó el flujo exacto de instalación (`kpackagetool6 --type Plasma/Theme --install`, o el botón "Install from File…" del KCM) ni el nombre canónico del tipo de paquete. **(NV)** probablemente `Plasma/Theme` y `Plasma/LookAndFeel`.
- No se verificó si KDE Store aplica alguna validación de `metadata.json` al subir.
- No se verificó el estado de disponibilidad de temas históricos (Oxygen, Air) para Plasma 6 en KDE Store.
- No se verificaron tasas de ruptura ni estadísticas; no hay datos cuantitativos en estas notas.

---

## ¿Qué APIs y contratos usan los desarrolladores de apps?

### Takeaway
Hay **cuatro contratos** según el nivel: C++ `Plasma::Theme` (colores y metadata) y `KSvg::Svg`/`KSvg::FrameSvg` (assets); QML `org.kde.ksvg` (`Svg`, `FrameSvgItem`) y `org.kde.kirigami` (`Kirigami.Theme`); componentes de alto nivel `org.kde.plasma.components` / `org.kde.plasma.extras`; y, para apps nuevas, `Kirigami.Theme` como capa de color independiente del Plasma Style. La regla de oro documentada: **acceder por nombre relativo, nunca por ruta**.

### Cited Findings

**C++ — `Plasma::Theme`**
- Header `#include <Plasma/Theme>`; CMake `find_package(Plasma REQUIRED)` + `target_link_libraries(mytarget PRIVATE Plasma::Plasma)` — [Plasma::Theme](https://api.kde.org/plasma-theme.html).
- Propiedades: `themeName`, `useGlobalSettings`, `palette`, `backgroundContrast`, `backgroundIntensity`, `backgroundSaturation` — ibid.
- Métodos: `color(role, group)`, `colorScheme()`, `metadata()`, `palette()`, `setThemeName()`, `setUseGlobalSettings()`, `adaptiveTransparencyEnabled()`, `backgroundContrastEnabled()`, `blurBehindEnabled()`; estáticos `globalColorScheme()`, `globalPalette()` — ibid.
- Uso canónico documentado:
  ```cpp
  Plasma::Theme theme;
  Plasma::Svg svg("dialogs/background");
  svg.resize(size());
  ```
  "By using KSvg::Svg, changes to the theme are automatically picked up." — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Nota: en Plasma 6 el ejemplo usa `KSvg::Svg`, no `Plasma::Svg` — ibid. (el namespace migró a KSvg).

**C++ — `KSvg`**
- "KSvg provides both C++ classes and QtQuick components to render svgs based on image packs… caches the rendered images on disk with KImageCache, and can re-color properly crafted svg shapes that include internal stylesheets." — [KDE/ksvg README](https://github.com/KDE/ksvg).
- Provee `Svg`, `FrameSvg`, `ImageSet` (image packs) — ibid. (V para `Svg`/`FrameSvg` por las páginas de API; `ImageSet` es (NV) el nombre del contenedor de packs).

**QML — `org.kde.ksvg`**
- `FrameSvgItem`: `imagePath` ("Example: 'widgets/background'"), `prefix` (variant, admite array de fallback), `usedPrefix`, `fromCurrentImageSet`, `enabledBorders`, `margins`, `fixedMargins`, `inset`, `mask`, `minimumDrawingWidth`, `minimumDrawingHeight`, `status`, métodos `hasElement()`, `hasElementPrefix()` — [FrameSvgItem QML Type](https://api.kde.org/qml-org-kde-ksvg-framesvgitem.html).
- `KSvg::Svg::Status`: `Normal` / `Selected`, que remapean `textColor`/`backgroundColor` y `highlightedText`/`highlightColor` — ibid.

**QML — `Kirigami.Theme`**
- **(NV)** No se consultó la página de `Kirigami.Theme` en esta pasada. Por conocimiento general: expone `Kirigami.Theme.textColor`, `backgroundColor`, `highlightColor`, `activeTextColor`, `linkColor`, `visitedLinkColor`, `negativeTextColor`, `neutralTextColor`, `positiveTextColor`, `disabledTextColor`, y `colorSet` (`Window`, `View`, `Button`, `Selection`, `Tooltip`, `Complementary`, `Header`). **Tratar como no verificado**; el vínculo conceptual con `Theme::ColorRole` sí está verificado (los roles coinciden en nombre y semántica con los de `Plasma::Theme`).
- El `group` de `Theme::color()` es precisamente `Kirigami::Platform::PlatformTheme::ColorSet`, lo que confirma que Kirigami es la capa de color compartida en Plasma 6 — [Plasma::Theme](https://api.kde.org/plasma-theme.html).

**QML — `PlasmaExtras` / `org.kde.plasma.components`**
- **(NV)** No verificado en esta pasada. Por conocimiento general: `PlasmaExtras.Heading`, `PlasmaExtras.Highlight`, `PlasmaExtras.Representation`, `PlasmaExtras.PlasmoidHeading`, `PlasmaExtras.ScrollArea`; y `PlasmaComponents3`/`org.kde.plasma.components` con `Button`, `TextField`, `ScrollView`, `TabBar`, `ToolButton`, `Label`, `Switch`, `Slider`, `BusyIndicator`, `Menu`, `Dialog`. No citar como hecho sin verificar.
- El template oficial de plasmoid está en `plasma-framework/template/qml-plasmoid` — [C++ API (Plasma widget)](https://develop.kde.org/docs/plasma/widget/c-api/) (consultado 2026-11-12).

**Acceso a assets: la regla**
- "Theme elements can be accessed from C++ code by path. Whether this maps to literal paths on disk or not is not guaranteed and considered an implementation detail of `Plasma::Theme`." — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Es decir: **el contrato es el nombre lógico** (`"dialogs/background"`, `"widgets/background"`), no el filesystem.

### Inferences
- (INF) El contrato real que una app consume es sorprendentemente pequeño: *"dame un color por rol"* + *"dame un frame por nombre + prefijo"*. Todo lo demás (9-slice, hints, fallback, caché, DPR) queda encapsulado en `FrameSvg`. Ese es el diseño que Fenix debería imitar: una superficie de API mínima sobre un motor de assets complejo.
- (INF) `Kirigami.Theme` como capa de color desacoplada permite que una app Kirigami se vea coherente **sin** usar el Plasma Style; es la vía que KDE recomienda para apps.
- (INF) Que `KSvg::Svg` "automatically picks up changes" implica un mecanismo de suscripción (señal `frameSvgChanged` / `repaintNeeded` en Plasma 5). No verificado el nombre exacto en KF6.

### Gaps
- No se verificaron las firmas de `KSvg::FrameSvg` en C++ (`setElementPrefix`, `paintFrame`, `contentsRect`, `frameSvgChanged`): la página `classKSvg_1_1FrameSvg.html` devolvió 404 y solo se pudo usar la página QML equivalente.
- No se verificó `Kirigami.Theme` ni `PlasmaExtras` en fuente oficial durante esta pasada.
- No se verificó el nombre/estabilidad de `KSvg::ImageSet` como API pública.

---

## ¿Cómo se ven Breeze, Breeze Dark, Oxygen y un tema custom en la práctica?

### Takeaway
**Breeze** es a la vez el *Plasma Style* por defecto y el **destino de todos los fallbacks**; **Breeze Dark** no es un motor distinto sino Breeze con un color scheme oscuro y (probablemente) un directorio de tema propio; **Oxygen** sobrevive como el ejemplo canónico de `FallbackTheme` en la documentación, no como tema por defecto; un **tema custom** es un directorio con `metadata.json` + un puñado de SVG + opcionalmente `plasmarc` y `colors`.

### Cited Findings

**Breeze**
- "If a theme is missing an SVG file, it will fall back to the **default Breeze theme**." — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/). Breeze es, por tanto, la referencia normativa del set completo.
- En Plasma 6.8 el estilo por defecto de aplicaciones sigue siendo Breeze; Union se prueba como "Breeze (Union)" y "Apps are expected to look nearly identical to how they do with the traditional Breeze theme" — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).
- El azul característico de Breeze es el color que se usa cuando el usuario no ha elegido accent color: "otherwise the highlight is ignored and the characteristic Breeze blue is used instead" — [System and accent colors](https://develop.kde.org/docs/plasma/theme/theme-colors/).
- El script `apply-stylesheet.sh` de `plasma-framework` reemplaza "certain colors (by default from the **Breeze palette**)" por las clases de stylesheet correspondientes — ibid. Es decir, Breeze es también la paleta de referencia para migrar un SVG a coloreo dinámico.

**Breeze Dark**
- **(NV)** No se verificó en esta pasada que exista un directorio `/usr/share/plasma/desktoptheme/breeze-dark/`. Lo que sí está verificado es el mecanismo: un tema puede traer su propio archivo `colors` para garantizar legibilidad, y Breeze Dark se distribuye típicamente como *color scheme* (`breezedark.colors`) más un Plasma Style asociado. **No afirmar la ruta sin verificar.**
- El color scheme es una capa separada y seleccionable de forma independiente: "Color Scheme: Color palette used throughout Plasma and applications" — [Global Theme — docs.kde.org](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/lookandfeel/).

**Oxygen**
- Aparece documentado como valor de ejemplo de fallback: `[Settings] FallbackTheme=oxygen` — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Es un tema heredado de la era KDE4/Plasma 5; la documentación lo usa como ejemplo de "tema al que puedo caer si el mío está incompleto", lo que implica que se espera que esté instalado y completo. **(NV)** su disponibilidad y port a Plasma 6 no se verificaron.

**Tema custom (walkthrough mínimo, todo verificado)**
1. Crear `~/.local/share/plasma/desktoptheme/electrostorm/`.
2. Escribir `metadata.json` con `KPlugin.Id = "electrostorm"` (debe coincidir con la carpeta), `Name`, `Version`, `License`, `Authors` — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
3. Añadir `plasmarc` si se necesita `FallbackTheme`, `ContrastEffect`, `BlurBehindEffect`, `AdaptiveTransparency` o `[Wallpaper]` — ibid.
4. Añadir `colors` copiando un scheme propio **sin** `[ColorEffects:Disabled]` ni `[ColorEffects:Inactive]` — ibid.
5. Crear `widgets/` y `dialogs/` con los SVG; usar los IDs de la referencia; como mínimo `dialogs/background`, `widgets/background`, `widgets/panel-background`, `widgets/button`, `widgets/arrows`, `widgets/containment-controls`, `widgets/plasmoidheading`, `widgets/tasks`, `widgets/tooltip` — [Theme elements reference](https://develop.kde.org/docs/plasma/theme/theme-elements/).
6. Para que siga el color scheme: **no** incluir `colors` y poner un elemento `hint-apply-color-scheme`, o usar `<style id="current-color-scheme">` con clases `ColorScheme-*` y `currentColor` — [System and accent colors](https://develop.kde.org/docs/plasma/theme/theme-colors/).
7. Para accent color: incluir `ColorScheme-Highlight` en el `<style>` y aplicarlo al elemento con `class="ColorScheme-Highlight" fill="currentColor"` — ibid.
8. Al cambiar cualquier SVG, **subir `Version`** en `metadata.json` para invalidar caché — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).

**Ejemplo de custom con prefijos (botón)**
- `normal-topleft`, `toolbutton-hover-bottom`, `pressed-bottomright`, `mask-normal-center`, `hover-hint-top-margin`, `toolbutton-pressed-hint-left-margin` son todos IDs válidos según la tabla oficial — [Theme elements reference](https://develop.kde.org/docs/plasma/theme/theme-elements/).

### Inferences
- (INF) "Breeze como fallback universal" es elegante para el usuario (nunca ve un hueco) y peligroso para el autor del tema (nunca ve su propio hueco). `fromCurrentImageSet` existe exactamente para poder auditar eso.
- (INF) Breeze Dark demuestra que la combinación correcta es *mismo set de assets + distinta paleta*, no *distinto set de assets*. Eso abarata enormemente el mantenimiento de variantes.
- (INF) Oxygen demuestra el riesgo del fallback: si `FallbackTheme=oxygen` y Oxygen no está instalado, el comportamiento es incierto (¿cae a Breeze? ¿falla?). Ver Gap.

### Gaps
- No se inspeccionaron los archivos reales de Breeze ni de Breeze Dark en esta pasada (no hay acceso al filesystem de un Plasma 6 instalado en este entorno). Todo lo dicho sobre ellos deriva de documentación, no de inspección directa.
- No se verificó si `breeze-dark` existe como directorio de Plasma Style separado o si es solo un color scheme.
- No se verificó el estado de Oxygen en Plasma 6 (instalado por defecto, paquete opcional, o no portado).
- No se verificó qué ocurre cuando `FallbackTheme` apunta a un tema ausente.

---

## ¿Qué puede tomar Fenix de todo esto?

### Takeaway
Fenix debería copiar **cuatro ideas concretas** y evitar **dos trampas**. Ideas: (1) el **frame de 9 piezas con bordes a tamaño nativo y centro escalable**; (2) los **hints como métricas embebidas en el asset**; (3) el **coloreo en rasterizado por rol semántico**, no por variantes de archivo; (4) la **cadena de fallback explícita con reporte de degradación**. Trampas: la caché sin clave compuesta (DPR/paleta) y el fallback silencioso que oculta temas incompletos.

### Cited Findings
- Modelo de frame: 8 posiciones a tamaño nativo + `center` escalado — [Background SVG format](https://develop.kde.org/docs/plasma/theme/background-svg/).
- Hints de margen/sombra leídos como geometría del propio SVG — ibid.
- Recoloreo por `ColorScheme-*` + `currentColor`, con `ColorScheme-Highlight` siguiendo el accent del usuario — [System and accent colors](https://develop.kde.org/docs/plasma/theme/theme-colors/).
- Cadena de fallback declarativa `["toolbutton-normal","normal"]` + `usedPrefix` + `fromCurrentImageSet` — [FrameSvgItem QML Type](https://api.kde.org/qml-org-kde-ksvg-framesvgitem.html).
- Caché en disco con `KImageCache`, invalidada por `Version` del tema — [KDE/ksvg README](https://github.com/KDE/ksvg) y [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/).
- Direcciones cardinales para adaptar un asset a la posición del panel — [Background SVG format](https://develop.kde.org/docs/plasma/theme/background-svg/).
- Declaración de necesidades de compositing en el paquete (`ContrastEffect`, `BlurBehindEffect`, `AdaptiveTransparency`) — [Understanding Plasma Styles](https://develop.kde.org/docs/plasma/theme/theme-details/) y [Plasma::Theme](https://api.kde.org/plasma-theme.html).
- Tendencias 2026: Union mueve el estilo de controles a CSS, pero el shell sigue en SVG — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/) y [Union — Working with Styles](https://api.kde.org/working-with-styles.html).

### Inferences
- (INF) **Mapeo directo a Fenix:** un `Element` con `Frame`/`NinePatch` como `Prop`; los `hint-*` como un `Map<string, Rect>` cargado junto al asset; el `colors` como `ColorScheme` record con roles (`Text`, `Background`, `Highlight`, `Hover`, `Focus`, `Link`, `Visited`, `Positive`, `Neutral`, `Negative`, `Disabled`); el accent color como un rol `Highlight` sobrescribible.
- (INF) **No copiar** la parte de "el tema es un directorio suelto sin validación": Fenix debería tener un esquema de paquete validable (JSON Schema) y un comando de auditoría que reporte qué elementos faltan y de dónde se cayó al fallback.
- (INF) **Caché:** usar clave `(assetId, prefix, paletteHash, scale, w, h)` y persistir en disco; sin `paletteHash` ni `scale` el modelo de KDE sería incorrecto en multi-monitor o al cambiar accent color.
- (INF) **Hints:** son la pieza más barata de copiar y la de mayor retorno: permiten que un diseñador ajuste el "aire" del chrome sin recompilar. Vale la pena aunque Fenix no adopte SVG.
- (INF) **Cardinal directions:** en Fenix, un `Edge`/`Placement` en el `Prop` del frame que seleccione el prefijo (`north-`, `west-`) resuelve paneles en cualquier borde con un solo asset.
- (INF) **Union** sugiere que a mediano plazo el estilo de *controles* irá a CSS/variables; Fenix, siendo un toolkit propio, puede saltarse esa transición y diseñar desde el inicio un sistema de tokens (color/spacing/radius) + assets 9-slice, que es el destino al que KDE está llegando por partes.

### Gaps
- No se investigó el estado de `KIconThemes`/icon theme format ni el de las window decorations de KWin más allá de Aurorae; quedan fuera de estas notas.
- No se investigó el rendimiento real de `KImageCache` ni el coste de rasterizar SVG en Plasma 6; no hay datos cuantitativos.
- No se investigó si Fenix (WebGPU) puede reutilizar el pipeline de rasterizado de KSvg (que es QPainter/QSvg); probablemente no directamente, pero no se evaluó.

---

## Fuentes consultadas (todas el 2026-11-12)

| Fuente | URL | Tipo | Fecha |
|---|---|---|---|
| Understanding Plasma Styles | https://develop.kde.org/docs/plasma/theme/theme-details/ | Doc oficial KDE | © 2026 KDE |
| Theme elements reference | https://develop.kde.org/docs/plasma/theme/theme-elements/ | Doc oficial KDE | © 2026 KDE |
| Background SVG format | https://develop.kde.org/docs/plasma/theme/background-svg/ | Doc oficial KDE | © 2026 KDE |
| SVG elements and Inkscape | https://develop.kde.org/docs/plasma/theme/theme-svg/ | Doc oficial KDE | © 2026 KDE |
| System and accent colors | https://develop.kde.org/docs/plasma/theme/theme-colors/ | Doc oficial KDE | © 2026 KDE |
| Porting themes to Plasma 6 | https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/ | Doc oficial KDE | © 2026 KDE |
| Plasma themes and plugins (índice) | https://develop.kde.org/docs/plasma/ | Doc oficial KDE | © 2026 KDE |
| Plasma::Theme Class | https://api.kde.org/plasma-theme.html | API reference | KF6 actual |
| FrameSvgItem QML Type | https://api.kde.org/qml-org-kde-ksvg-framesvgitem.html | API reference | KF6 actual |
| Union — Working with Styles and Style Packages | https://api.kde.org/working-with-styles.html | API/doc oficial | 2026 |
| KDE/ksvg README | https://github.com/KDE/ksvg | Repo oficial (mirror) | consultado 2026-11-12 |
| Plasma 6.8 announcement | https://kde.org/announcements/plasma/6/6.8.0/ | Anuncio oficial | 2026-10-14 |
| Global Theme KCM | https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/lookandfeel/ | Doc oficial KDE | stable_kf6 |
| Aurorae window decorations | https://develop.kde.org/docs/plasma/aurorae/ | Doc oficial KDE | © 2026 KDE |
| C++ API (Plasma widget) | https://develop.kde.org/docs/plasma/widget/c-api/ | Doc oficial KDE | © 2026 KDE |

**Fuentes que fallaron (404/403) y por tanto no se citan como hechos:**
- `https://develop.kde.org/docs/plasma-theme/` → 404 (ruta antigua; la vigente es `/docs/plasma/theme/`).
- `https://api.kde.org/frameworks/plasma-framework/html/classPlasma_1_1Theme.html` → 404 (ruta antigua).
- `https://api.kde.org/classKSvg_1_1FrameSvg.html` → 404 (no se pudo verificar el contrato C++ de `FrameSvg`).
- `https://community.kde.org/Plasma/LookAndFeel` y `https://userbase.kde.org/Plasma/Create_a_Global_Theme_Package` → 403 (no se pudo verificar el archivo `contents/defaults`).
- `https://kde.org/announcements/plasma/6/6.0.0/` → sin contenido en esta captura (no se pudo citar el anuncio de 6.0 directamente).
