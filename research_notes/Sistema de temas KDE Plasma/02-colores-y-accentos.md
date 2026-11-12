# Colores, acentos y modo claro/oscuro en KDE Plasma 6 (estado a 2026-11-12)

*Alcance: Plasma 6.8.x (última serie publicada en el archivo de anuncios: 6.8.3), KDE Frameworks 6.19–6.20, Qt 6.10–6.12. Todas las fuentes consultadas el 2026-11-12. Se marca explícitamente lo que es código en `master` (puede no coincidir con la versión estable), lo que proviene de documentación antigua y lo que no se pudo verificar.*

---

## ¿Qué es el formato `.colors` y cómo modela KColorScheme los color sets, estados y roles?

### Takeaway
Un `.colors` es un INI de KConfig con un grupo `[Colors:<Set>]` por cada color set; cada grupo guarda solo 2 backgrounds, 8 foregrounds y 2 decorations, y KColorScheme deriva el resto (backgrounds semánticos, shades y estados) en tiempo de lectura. El estado no se guarda como color: `Normal`/`Active`/`Inactive`/`Disabled` se aplican con `[ColorEffects:*]` y, opcionalmente, con un subgrupo `[Colors:<Set>][Inactive]`.

### Cited Findings

**Estructura del archivo**
- Un `.colors` real (Breeze Light) contiene los grupos `[ColorEffects:Disabled]`, `[ColorEffects:Inactive]`, `[Colors:Button]`, `[Colors:Complementary]`, `[Colors:Header]`, `[Colors:Header][Inactive]`, `[Colors:Selection]`, `[Colors:Tooltip]`, `[Colors:View]`, `[Colors:Window]`, `[General]`, `[KDE]` y `[WM]` — [BreezeLight.colors](https://raw.githubusercontent.com/KDE/breeze/master/colors/BreezeLight.colors).
- Cada `[Colors:*]` contiene exactamente: `BackgroundNormal`, `BackgroundAlternate`, `ForegroundNormal`, `ForegroundInactive`, `ForegroundActive`, `ForegroundLink`, `ForegroundVisited`, `ForegroundNegative`, `ForegroundNeutral`, `ForegroundPositive`, `DecorationFocus`, `DecorationHover` — [BreezeLight.colors](https://raw.githubusercontent.com/KDE/breeze/master/colors/BreezeLight.colors); la lista de claves que reescribe el KCM es idéntica — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).
- `[General]` lleva `ColorScheme=<id>` (p. ej. `BreezeLight`), `Name=` y traducciones `Name[xx]=`, y `shadeSortColumn=true`; `[KDE]` lleva `contrast=4`; `[WM]` lleva `activeBackground`, `activeForeground`, `inactiveBackground`, `inactiveForeground`, `activeBlend`, `inactiveBlend` — [BreezeLight.colors](https://raw.githubusercontent.com/KDE/breeze/master/colors/BreezeLight.colors).
- El archivo se abre con `KConfig::SimpleConfig` (sin cascada de configuración) para poder reescribir `Colors:Header` al cambiar de esquema — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).

**Los color sets**
- `View` (listas, árboles, campos de entrada), `Window` (menús y cromo de ventana), `Button` (botones y controles tipo botón, incluidos sliders y scrollbars), `Selection` (elementos seleccionados), `Tooltip`, `Complementary` (zonas invertidas: pantalla de bloqueo, logout, fullscreen; disponible desde KColorScheme 5.19) y `Header` (sin descripción en la API) — [KColorScheme](https://api.kde.org/kcolorscheme.html).
- Regla dura del API: los colores de un set no se combinan con los de otro; cada set es un "entorno" independiente — [KColorScheme](https://api.kde.org/kcolorscheme.html).
- `Selection` con la ventana inactiva o deshabilitada no usa `Colors:Selection`: KColorScheme usa `Colors:Window` (y lo tiñe con `Selection:BackgroundNormal` al 40 % si `ChangeSelectionColor` está activo), para que se vea que el widget no tiene foco — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp).
- `Header` no tiene defaults propios: si faltan claves, hereda de `Colors:Window` (colores y decorations) — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp). Esto explica que un esquema sin `[Colors:Header]` siga funcionando y que el KCM omita ese grupo si el esquema origen no lo trae — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).

**Backgrounds derivados (no están en el archivo)**
- Solo se leen `BackgroundNormal` y `BackgroundAlternate`. `ActiveBackground`, `LinkBackground`, `VisitedBackground`, `NegativeBackground`, `NeutralBackground` y `PositiveBackground` se calculan tiñendo `BackgroundNormal` con el foreground correspondiente (`KColorUtils::tint`) — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp); el KCM lo dice explícitamente: "excepto Normal y Alternate, estos colores no los elige el usuario, se determinan automáticamente" — [Colors KCM](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/colors/index.html).
- Los valores por defecto si falta una clave son los de Breeze Light, hardcodeados en `kcolorscheme.cpp` (p. ej. View `255,255,255` / `35,38,41`, Selection `61,174,233` / `255,255,255`), con `DecorationFocus=61,174,233` y `DecorationHover=147,206,233` — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp). Nótese que el `BreezeLight.colors` real trae `DecorationHover=61,174,233`, distinto del default del código: el archivo manda.

**Estados (Normal/Active, Inactive, Disabled)**
- `KColorScheme` se construye con `(QPalette::ColorGroup, ColorSet, KSharedConfigPtr)`; `QPalette::Normal` es sinónimo de `Active` — [KColorScheme](https://api.kde.org/kcolorscheme.html), [QPalette](https://doc.qt.io/qt-6/qpalette.html#ColorGroup-enum).
- El grupo `[ColorEffects:Disabled]` se aplica siempre por defecto (`Enable` default `true` para Disabled); `[ColorEffects:Inactive]` solo si `Enable=true` (en Breeze Light: `Enable=false`, `ChangeSelectionColor=true`) — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp), [BreezeLight.colors](https://raw.githubusercontent.com/KDE/breeze/master/colors/BreezeLight.colors).
- Claves de efecto: `Enable`, `ChangeSelectionColor`, `IntensityEffect`, `IntensityAmount`, `ColorEffect`, `ColorAmount`, `Color`, `ContrastEffect`, `ContrastAmount` — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).
- Enums internos: intensidad `NoEffect|Shade|Darken|Lighten`; color `NoEffect|Desaturate|Fade|Tint`; contraste `NoEffect|Fade|Tint`. Defaults de Disabled: `Darken 0.10`, color sin efecto, `Fade 0.65`; de Inactive (si se habilita): `Desaturate -0.9` y `Tint 0.25` — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp).
- Un subgrupo `[Colors:Header][Inactive]` permite colores explícitos para la cabecera inactiva; si existe, se usa tal cual y no se aplican los efectos de estado — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp), [BreezeLight.colors](https://raw.githubusercontent.com/KDE/breeze/master/colors/BreezeLight.colors).
- El KCM expone los efectos como pestaña "Disabled" con sliders de Intensity/Color/Contrast y una opción "Apply effects to inactive windows"; advierte que solo funcionan en apps KDE — [Colors KCM](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/colors/index.html).

**Roles y decorations**
- Foreground roles: `NormalText`, `InactiveText`, `ActiveText`, `LinkText`, `VisitedText`, `NegativeText`, `NeutralText`, `PositiveText`; `InactiveText` no es "NormalText en estado Inactive", es un rol semántico propio — [KColorScheme](https://api.kde.org/kcolorscheme.html).
- Decoration roles: `FocusColor` y `HoverColor`; no son foreground ni background y no debe pintarse texto encima — [KColorScheme](https://api.kde.org/kcolorscheme.html).
- Shade roles (calculados, no almacenados): `LightShade`, `MidlightShade`, `MidShade`, `DarkShade`, `ShadowShade`; el algoritmo invierte la dirección en bases muy oscuras o muy claras para que todos los shades contrasten con la base — [KColorScheme](https://api.kde.org/kcolorscheme.html), [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp).
- `KStatefulBrush` es la clase recomendada cuando se quiere un brush que resuelva el estado (active/inactive/disabled) automáticamente, en lugar de instanciar KColorScheme por estado — [KColorScheme](https://api.kde.org/kcolorscheme.html).

**Descubrimiento e identidad**
- Los esquemas se buscan en `QStandardPaths::GenericDataLocation` + `color-schemes/<id>.colors` — [accentColorService.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/accentColorService/accentColorService.cpp); Breeze instala solo `BreezeClassic.colors`, `BreezeDark.colors` y `BreezeLight.colors` en `colors/` — [árbol de plasma/breeze](https://invent.kde.org/api/v4/projects/plasma%2Fbreeze/repository/tree?path=colors).
- El "id" del esquema es el nombre base del archivo; `UiSettings/ColorScheme` guarda el id (hasta KF 6.16 guardaba el nombre) — [kcolorschememanager.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschememanager.cpp).
- `KColorScheme::isColorSetSupported(config, set)` permite saber si un esquema trae un set antes de pedirlo — [KColorScheme](https://api.kde.org/kcolorscheme.html).

### Inferences
- Para Fenix, el formato es un buen precedente de "pocos colores fuente + derivación determinista": 2 backgrounds y 2 decorations por set, con 8 foregrounds semánticos. La derivación de backgrounds semanticos (tint del foreground sobre el background normal) es replicable y evita que un esquema tenga 40 colores incoherentes.
- El hecho de que `Header` herede de `Window` y `Selection` inactive herede de `Window` demuestra que KDE prioriza coherencia sobre exhaustividad: los sets pueden ser parciales. Un sistema Fenix debería permitir lo mismo (sets opcionales con fallback declarado), no exigir los 7 sets completos.
- El estado no es un eje de almacenamiento sino de transformación: eso simplifica el archivo, pero hace que "inactive" y "disabled" sean irreproducibles sin el algoritmo exacto (amounts, enums). Si Fenix quiere interoperar o replicar, debe portar `StateEffects` (shade/darken/lighten, desaturate/fade/tint) con los mismos amounts.

### Gaps
- No encontré especificación formal del formato (no hay XSD ni documento normativo); todo se deduce de código y del archivo Breeze. La documentación de desarrollador que se sugiere (`develop.kde.org/docs/color-schemes/`) devuelve 404.
- No verifiqué si `[Colors:Header]` tiene semántica especial en KWin/Aurorae más allá de `[WM]`; solo confirmé el fallback a Window.
- El significado exacto de `activeBlend`/`inactiveBlend` en `[WM]` no está documentado en las fuentes consultadas.

---

## ¿Cómo implementa Plasma 6 los accent colors?

### Takeaway
El accent no vive en el `.colors`: vive en `kdeglobals [General] AccentColor` y el KCM lo "aplana" reescribiendo todos los grupos `Colors:*` de `kdeglobals` con el acento inyectado en Active/Link/Decoration y en `Selection:BackgroundNormal`. Por eso las apps no "leen un accent": leen un esquema ya materializado, y reaccionan al cambio de paleta.

### Cited Findings

**Dónde se guarda**
- `kdeglobals [General]` define `ColorScheme` (string, default `BreezeLight`), `AccentColor` (Color, default `transparent`), `LastUsedCustomAccentColor` (Color, default `transparent`) y `accentColorFromWallpaper` (bool, default `false`) — [colorssettings.kcfg](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorssettings.kcfg).
- El KCM ofrece tres modos: "From current color scheme" (no fija accent global), "From current wallpaper" y "Custom" (predefinidos o color a medida) — [Colors KCM](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/colors/index.html).
- Opciones adicionales por esquema, también en `[General]` del archivo o de `kdeglobals`: `TintFactor`, `TitlebarIsAccentColored` (con fallback legacy `accentActiveTitlebar`) y `ColorSchemeHash` (SHA-1 del archivo aplicado) — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).
- `hasAccent` es verdadero solo si `AccentColor` no es `transparent` y además existe la clave en `kdeglobals` (o se pasó un accent explícito) — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).

**Cómo se aplica (flattening)**
- `applyScheme(path, configOutput, flags, accentColor)` borra cada grupo `Colors:*` del config de salida y lo reescribe clave por clave desde el `.colors`, inyectando el accent — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).
- El accent se escribe en `ForegroundActive`, `ForegroundLink`, `DecorationFocus` y `DecorationHover` de **todos** los sets — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).
- `ForegroundLink` no se escribe crudo: si `contrastRatio(background, accent) < 5.0`, se aclara u oscurece el accent **una sola vez** según la luma — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).
- `Selection:BackgroundNormal` y `BackgroundAlternate` = `accentBackground(accent, View:BackgroundNormal)`, que es el accent con alpha 0.7 compuesto sobre el background — [colorsapplicator.h](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.h).
- `Selection:ForegroundNormal` y `ForegroundInactive` = `accentForeground(bg, true)`: blanco si `contrastRatio(accent, white) >= 4.5`, si no negro; en inactivo el color se aplica con alpha 0.6 y se compone sobre el fondo — [colorsapplicator.h](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.h).
- `Button:BackgroundAlternate` = `accentBackground(accent, Button:BackgroundNormal)` — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).
- "Tint all colors with accent color": si existe `TintFactor` (default 0.15), cada clave se recalcula con `tintColor(base, accent, factor)`; la función convierte a OKLab y interpola **solo a y b**, dejando L intacta, para no oscurecer temas claros ni aclarar oscuros — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp), [colorsapplicator.h](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.h).
- `TitlebarIsAccentColored`: `Colors:Header:BackgroundNormal` = accentBackground, `ForegroundNormal` = accentForeground; la variante `[Inactive]` usa el window background tintado — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp). Además se escriben `[WM] activeBackground/activeForeground/inactiveBackground/inactiveForeground` para KWin — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).
- El KCM describe las opciones como "Tint all colors with accent color" (con slider de fuerza) y "Make window titlebars accent-colored" — [Colors KCM](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/colors/index.html).

**Accent desde el wallpaper**
- El servicio KDED `org.kde.plasmashell.accentColor`, objeto `/AccentColor`, método `setAccentColor(unsigned rgba)`, solo actúa si `accentColorFromWallpaper` es true — [accentColorService.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/accentColorService/accentColorService.cpp).
- Antes de aplicar, lanza `org.kde.KWin.BlendChanges.start(300)` de forma **bloqueante** para que KWin empiece la animación antes de que cambien los colores de las apps; después fija `AccentColor`, llama a `applyScheme(..., KConfig::Notify, color)`, guarda y emite `notifyKcmChange(PaletteChanged)` — [accentColorService.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/accentColorService/accentColorService.cpp).
- El color extraído del wallpaper se persiste como un `AccentColor` normal (no hay un "modo wallpaper" en el esquema): el flag `accentColorFromWallpaper` solo decide si el servicio acepta updates — [accentColorService.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/accentColorService/accentColorService.cpp), [colorssettings.kcfg](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorssettings.kcfg).

**Reacción de apps y QML**
- `KColorScheme::createApplicationPalette` pone `QPalette::Accent` = background de `Selection` (rol introducido en Qt 6.6) — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp), [QPalette](https://doc.qt.io/qt-6/qpalette.html#ColorRole-enum).
- Kirigami mapea `highlightColor` a `QPalette::Highlight` **y** `QPalette::Accent` a la vez, y `highlightedTextColor` a `HighlightedText` — [platformtheme.cpp](https://invent.kde.org/frameworks/kirigami/-/raw/master/src/platform/platformtheme.cpp).
- `Kirigami.Theme.highlightColor` es "the background color for selected areas"; los controles QtQuick Controls ya lo siguen por defecto — [Kirigami Theme API](https://api.kde.org/qml-org-kde-kirigami-platform-theme.html), [Kirigami colors](https://develop.kde.org/docs/getting-started/kirigami/style-colors/).
- El cambio se propaga como cambio de paleta: `ApplicationPaletteChange`/`QGuiApplication::paletteChanged`; Kirigami emite `colorsChanged`/`paletteChanged` y los items con `Kirigami.Theme` se actualizan en vivo — [platformtheme.cpp](https://invent.kde.org/frameworks/kirigami/-/raw/master/src/platform/platformtheme.cpp), [Kirigami colors](https://develop.kde.org/docs/getting-started/kirigami/style-colors/).
- El portal KDE deriva `accent-color` de `QGuiApplication::palette().highlight()` (no de `AccentColor` ni de `QPalette::Accent`) y emite `SettingChanged` en `paletteChanged` — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).

**Interacción con claro/oscuro y contraste**
- El accent no se "adapta" al tema por sí mismo: se compone contra el `View:BackgroundNormal`/`Button:BackgroundNormal` del esquema en vigor (`accentBackground`), de modo que el mismo accent produce selecciones distintas en Breeze Light y Breeze Dark — [colorsapplicator.h](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.h).
- El texto sobre accent se elige por contraste WCAG 4.5:1 contra blanco, no contra el fondo final; luego se compone con alpha 0.6 en estado inactivo — [colorsapplicator.h](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.h).
- El umbral 5.0 para links se justifica en el código como "around the AA level ratio mentioned in WCAG", aunque AA para texto normal es 4.5:1 — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).

### Inferences
- La decisión arquitectónica clave es que el accent es un **input de generación**, no un rol consultable en runtime. Esto evita que cada toolkit tenga que implementar la mezcla, pero obliga a reescribir `kdeglobals` entero y hace que el `.colors` deje de ser la fuente de verdad.
- Para Fenix, un modelo mejor es guardar el accent como token de primer nivel y derivar `selection`, `link`, `focus` y `hover` en el resolver, con el mismo criterio (alpha 0.7 sobre background; texto blanco/negro por 4.5:1). Así el accent sobrevive a cambios de esquema sin reescribir 7 sets.
- El uso de OKLab interpolando solo a/b es un detalle de calidad: preserva la luminosidad percibida del tema. Es replicable en F# con las matrices de Ottosson que usa KDE.

### Gaps
- No pude verificar en qué versión exacta aparecieron los accent colors. La guía del KCM con sección "Accent Color" está revisada como Plasma 5.27, lo que sugiere que ya existían en 5.27, pero no encontré el anuncio de release que lo confirme.
- No verifiqué si Plasma 6.8 conserva exactamente este código; trabajé sobre `master` (post-6.8) y sobre el kcfg, que no tiene dates de versión.
- No encontré documentación pública de `LastUsedCustomAccentColor` más allá del propio kcfg; su semántica exacta (restaurar al salir de "wallpaper") es inferencia del label.

---

## ¿Cómo funciona el cambio automático claro/oscuro en Plasma 6?

### Takeaway
Desde Plasma 6.5 hay un programador día/noche que cambia de **Global Theme** (no solo el color scheme) según ubicación solar o horas fijas, configurado en `knighttimerc`; desde 6.7 el cambio ocurre a mitad de camino entre civil dawn–sunrise y sunset–civil dusk. Las apps no reciben un evento nuevo: ven el cambio como un cambio de paleta/esquema, y el portal lo expone como `org.freedesktop.appearance color-scheme`.

### Cited Findings

**Qué existe y desde cuándo**
- "You can now have Plasma automatically switch to a different Global Theme at night" — feature mergeada para Plasma 6.5.0, por Vlad Zahorodnii (bug 408563); el mismo post anuncia elegir qué Global Themes aparecen en Quick Settings y activar el cambio día/noche desde ahí — [KDE Blogs, 2025-08-02](https://blogs.kde.org/2025/08/02/this-week-in-plasma-day/night-theme-switching/).
- El componente de Bugzilla es `plasmashell / Day/night schedule`; el bug 511973 se reportó contra 6.5.1/6.5.2 y se cerró como `RESOLVED FIXED` con `Version Fixed/Implemented In: 6.7.0` — [bug 511973](https://bugs.kde.org/show_bug.cgi?id=511973).
- El cambio es de Global Theme, lo que arrastra color scheme, Plasma Style, decorations, iconos y posiblemente wallpaper, no solo colores — [KDE Blogs](https://blogs.kde.org/2025/08/02/this-week-in-plasma-day/night-theme-switching/).

**Configuración**
- Archivo `knighttimerc` (KConfig). `[General] Source` = `Location` | `Times` (default `Location`). `[Location] Automatic` (bool, default true), `Latitude`, `Longitude`. `[Times] SunsetStart` (default 18:00), `SunriseStart` (default 06:00), `TransitionDuration` (uint segundos, default 1800) — [nighttimesettings.kcfg](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/nighttime/nighttimesettings.kcfg).
- El KCM es `kcms/nighttime` (`kcm_nighttime.json`) y registra los tipos QML `DarkLightSchedulePreview`, `SunPathChart` y `DashedBackground` — [kcm.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/nighttime/kcm.cpp).
- El autoswitcher real vive en `kcms/lookandfeel/kded/lookandfeelautoswitcher.cpp`; los commits de corrección de 6.7 modifican ese archivo y `startkde/startplasma.cpp` — [bug 511973, comentarios 15–20](https://bugs.kde.org/show_bug.cgi?id=511973).

**Cuándo dispara**
- Comportamiento original: "transition times are synchronized to sunrise and civil dawn"; en la práctica esperaba a que el sol estuviera completamente puesto, mientras la UI mostraba el inicio del sunset — [bug 511973](https://bugs.kde.org/show_bug.cgi?id=511973).
- Fix en 6.7.0: la transición ocurre a mitad de camino entre civil dawn y sunrise, y entre sunset y civil dusk — [bug 511973, comentario 15](https://bugs.kde.org/show_bug.cgi?id=511973).
- Usuarios reportaron que el cambio llegaba ~30 minutos tarde y que la única solución era mover manualmente las coordenadas hacia el este — [bug 511973, comentarios 3–5](https://bugs.kde.org/show_bug.cgi?id=511973).
- En el arranque de sesión también se evalúa el tema correspondiente (`startplasma.cpp`), no solo por el timer del KDED — [bug 511973, comentarios 18–20](https://bugs.kde.org/show_bug.cgi?id=511973).

**Wallpaper dinámico (feature separada)**
- Plasma 6.5 permite elegir variantes light/dark de wallpapers que incluyen ambas, y que la coloración dinámica siga el color scheme, la hora del día, siempre claro o siempre oscuro — [KDE Blogs](https://blogs.kde.org/2025/08/02/this-week-in-plasma-day/night-theme-switching/).
- Plasma ya soportaba cambiar wallpapers compatibles entre su versión light y dark según el ciclo día/noche desde 6.4/6.5 — [KDE Blogs, 2025-05-24](https://blogs.kde.org/2025/05/24/this-week-in-plasma-day-time-of-day-wallpapers/).

**Qué observan las apps**
- No hay D-Bus de "modo oscuro": el theme switch aplica un esquema y escribe `kdeglobals`/config con notificación; las apps KDE reaccionan por `PaletteChanged` (ver la pregunta de consumo) — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- Qt expone `QStyleHints::colorScheme` desde 6.5 y `colorSchemeChanged`; al cambiar, "Qt will read the system palette and update the default palette, but won't overwrite palette entries explicitly set by the application" — [QStyleHints](https://doc.qt.io/qt-6/qstylehints.html#colorScheme-prop).
- `KColorSchemeManager` escucha `QStyleHints::colorSchemeChanged` y `QAccessibilityHints::contrastPreferenceChanged` para reelegir esquema automático — [kcolorschememanager.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschememanager.cpp).

**Portal `org.freedesktop.appearance`**
- Especificación: `color-scheme` (u): `0` no preference, `1` prefer dark, `2` prefer light; `accent-color` ((ddd)) RGB sRGB en [0,1]; `contrast` (u): `0` normal, `1` higher; `reduced-motion` (u): `0`/`1`. Valores desconocidos se tratan como `0` — [xdg-desktop-portal Settings](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.Settings.html).
- xdg-desktop-portal-kde implementa `color-scheme` calculándolo desde `QApplication::palette().window()`: `qGray < 192` → `1` (dark), si no `2` (light); nunca devuelve `0` — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- Implementa `accent-color` como `palette().highlight()` en floats; `reduced-motion` como `kdeglobals [KDE] AnimationDurationFactor == 0`; **no** implementa la clave `contrast` — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- Emite `SettingChanged` para `color-scheme` y `accent-color` en `QGuiApplication::paletteChanged`; para `reduced-motion` usa un `KConfigWatcher` sobre `kdeglobals` — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- Además expone el namespace `org.kde.kdeglobals` con todos los grupos de `kdeglobals` como `org.kde.kdeglobals.<Group>`, y emite `General/ColorScheme` al recibir `PaletteChanged` — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- El método `Read` está deprecado; la versión 2 del interface añade `ReadOne` — [xdg-desktop-portal Settings](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.Settings.html).

### Inferences
- El "modo oscuro" de Plasma no es un flag global: es un efecto emergente de qué color scheme está aplicado. Eso explica por qué el portal tiene que inferirlo de la luminancia del background y por qué un esquema oscuro con fondo claro rompería la señal.
- Para Fenix, conviene separar tres conceptos que KDE mezcla: (a) `appearance` preference (light/dark/auto), (b) color scheme concreto, (c) trigger del cambio (hora/ubicación). KDE solo tiene (b) y (c); (a) se deriva.
- Si Fenix corre en Plasma, la integración correcta es leer el portal (`ReadOne("org.freedesktop.appearance", "color-scheme")` + `SettingChanged`) y, en paralelo, `kdeglobals` para colores exactos. Si corre en otro DE, el portal es la única fuente portable.

### Gaps
- No pude verificar la etiqueta exacta de UI del KCM (¿"Nighttime", "Day/Night Cycle"?) ni si en 6.8 sigue en System Settings → Colors & Themes o se movió; el nombre interno es `kcm_nighttime`.
- No encontré confirmación de que el autoswitcher use `TransitionDuration` para un crossfade real; el kcfg lo define, pero no leí `lookandfeelautoswitcher.cpp` completo. El único dato firme es el `BlendChanges` de 300 ms del accent service, que es otro flujo.
- No verifiqué si el cambio de Global Theme por día/noche también actualiza `kdeglobals [General] ColorScheme` de forma atómica o si deja ventanas con el esquema viejo hasta reiniciar; el bug menciona apps "waiting on the hint from Plasma", lo que sugiere que sí se propaga en vivo, pero no lo confirmé en código.

---

## ¿Cómo consumen colores las apps KDE y qué pasa con apps Qt no-KDE?

### Takeaway
Hay dos capas: `KColorScheme` (semántica KDE: sets, roles, estados, shades) y `QPalette` (contrato Qt). `plasma-integration` construye la `QPalette` desde `kdeglobals`; `KColorSchemeManager` permite a una app sustituir el esquema y seguir el sistema; `Kirigami.Theme` es la fachada QML sobre lo mismo. Fuera de Plasma, `KColorSchemeManager` cae a Breeze/Breeze Dark según `QStyleHints::colorScheme`.

### Cited Findings

**KColorScheme**
- Framework propio (`find_package(KF6 COMPONENTS ColorScheme)`, `KF6::ColorScheme`), separado de KConfigWidgets en KF6 — [KColorScheme](https://api.kde.org/kcolorscheme.html).
- API: `background(role)`, `foreground(role)`, `decoration(role)`, `shade(role)`, `contrastF()`, `frameContrast()` (desde 6.20), `createApplicationPalette()`, `adjustBackground()`, `adjustForeground()`, `isColorSetSupported()` — [KColorScheme](https://api.kde.org/kcolorscheme.html).
- `adjustBackground`/`adjustForeground` reemplazan un `QPalette::ColorRole` en los tres estados a la vez, para no depender de los ColorGroup — [KColorScheme](https://api.kde.org/kcolorscheme.html).
- Si no se pasa config, usa "the application's color scheme (either the system default or one set by KColorSchemeManager)" — [KColorScheme](https://api.kde.org/kcolorscheme.html).

**KColorSchemeManager**
- Modelo de todos los esquemas (`KColorSchemeModel`), con nombre en `DisplayRole`, preview en `DelegateRole` y path en `UserRole`; la entrada "system" tiene path vacío — [KColorSchemeManager](https://api.kde.org/kcolorschememanager.html).
- `activateScheme()` instala el esquema como `QApplication::palette()`; un índice inválido vuelve al esquema del sistema (desde 5.67) — [KColorSchemeManager](https://api.kde.org/kcolorschememanager.html).
- `activateSchemeInternal` fija primero la property `KDE_COLOR_SCHEME_PATH` en `qApp` (hint para plasma-integration/KWin) y después `qApp->setPalette(KColorScheme::createApplicationPalette(...))`; con path vacío hace `setPalette(QPalette())` — [kcolorschememanager.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschememanager.cpp).
- Persiste en `UiSettings/ColorScheme` (id) salvo `setAutosaveChanges(false)`; desde 6.6 hay `instance()` y `activeSchemeName()`; desde 6.19 `activateSchemeId()` y `saveSchemeIdToConfigFile()` — [KColorSchemeManager](https://api.kde.org/kcolorschememanager.html), [kcolorschememanager.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschememanager.cpp).
- `automaticColorSchemeId()`: si el platform theme es `kde` (o `xdgdesktopportal` con `XDG_CURRENT_DESKTOP=KDE`), o ya hay `KDE_COLOR_SCHEME_PATH`, no fuerza nada; si `HighContrast`, tampoco; si `styleHints()->colorScheme()==Dark` elige el esquema dark, si no el light — [kcolorschememanager.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschememanager.cpp).
- En plataformas no-KDE, eso significa que una app que use KColorSchemeManager obtiene Breeze o Breeze Dark automáticamente según la preferencia del sistema — [kcolorschememanager.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschememanager.cpp).

**QPalette / platform theme**
- `createApplicationPalette` mapea: `Window`/`WindowText` ← Window set; `Base`/`Text` ← View; `Button`/`ButtonText` ← Button; `Highlight`/`HighlightedText` ← Selection; `ToolTipBase`/`ToolTipText` ← Tooltip (con colores Active para todos los estados); `PlaceholderText` ← `InactiveText` de View; `Accent` ← Selection background; `Light/Midlight/Mid/Dark/Shadow` ← shades del Window set; `AlternateBase`, `Link`, `LinkVisited` ← View — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp).
- `QPalette::Accent` existe desde Qt 6.6 y "unless explicitly set, it defaults to Highlight" — [QPalette](https://doc.qt.io/qt-6/qpalette.html#ColorRole-enum).
- `KColorScheme::defaultConfig()` cachea el `KSharedConfig` por path; si `KDE_COLOR_SCHEME_PATH` está vacío usa `openConfig()` (es decir, `kdeglobals`) — [kcolorschemehelpers_p.h](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschemehelpers_p.h).
- Si la app no define esquema y la preferencia es HighContrast, `defaultConfig()` devuelve null y KColorScheme se inicializa desde `qApp->palette()` (`initFromSystemPalette`) — [kcolorschemehelpers_p.h](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschemehelpers_p.h), [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp).

**KConfigWatcher**
- `KConfigWatcher::create(KSharedConfig::openConfig("kdeglobals"))` + señal `configChanged(group, names)` es el mecanismo usado por el portal para reaccionar a `kdeglobals` — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- El portal además escucha `org.kde.KGlobalSettings.notifyChange(int,int)` en `/KGlobalSettings`, con `PaletteChanged=0`, `FontChanged=1`, `StyleChanged=2`, etc. — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- El accent service usa `notifyKcmChange(GlobalChangeType::PaletteChanged)` tras aplicar el esquema — [accentColorService.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/accentColorService/accentColorService.cpp).

**Kirigami.Theme**
- Attached property disponible en cualquier `Item`; propiedades de color: `backgroundColor`, `alternateBackgroundColor`, `textColor`, `disabledTextColor`, `highlightColor`, `highlightedTextColor`, `activeBackgroundColor`, `activeTextColor`, `linkColor`, `linkBackgroundColor`, `visitedLinkColor`, `visitedLinkBackgroundColor`, `negative/neutral/positive Text|Background`, `focusColor`, `hoverColor`, `palette`, `colorSet`, `colorGroup`, `inherit`, `frameContrast`, `lightFrameContrast` — [Kirigami Theme API](https://api.kde.org/qml-org-kde-kirigami-platform-theme.html).
- Los color sets de Kirigami son `View`, `Window`, `Button`, `Selection`, `Tooltip`, `Complementary`; la guía dice "5 different color sets" pero enumera 6 (inconsistencia documental) — [Kirigami colors](https://develop.kde.org/docs/getting-started/kirigami/style-colors/), [Kirigami Theme API](https://api.kde.org/qml-org-kde-kirigami-platform-theme.html).
- `inherit: true` por defecto: los hijos heredan el `colorSet` del padre; `inherit: false` se usa para forzar un set — [Kirigami colors](https://develop.kde.org/docs/getting-started/kirigami/style-colors/).
- En la implementación Plasma, `disabledTextColor` puede no venir del palette Disabled: se usa "Inactive Text Color" del palette activo — [Kirigami Theme API](https://api.kde.org/qml-org-kde-kirigami-platform-theme.html).
- `frameContrast` default 0.2, y `lightFrameContrast = frameContrast/2`; el código comenta que podría devolver contraste completo si la opción de alto contraste estuviera activa, pero no lo hace — [platformtheme.cpp](https://invent.kde.org/frameworks/kirigami/-/raw/master/src/platform/platformtheme.cpp).

**Apps Qt no-KDE**
- Con platform theme `xdgdesktopportal`, Qt obtiene `colorScheme` del portal (Qt 6.5+) y, al cambiar, relee el palette del sistema sin pisar overrides de la app — [QStyleHints](https://doc.qt.io/qt-6/qstylehints.html#colorScheme-prop).
- `KColorSchemeManager` detecta explícitamente ese caso (`XDG_CURRENT_DESKTOP=KDE` + platform theme `xdgdesktopportal`) y trata la plataforma como KDE — [kcolorschememanager.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschememanager.cpp).
- Una app que use `KColorScheme` sin scheme path lee `kdeglobals`; en un DE no-KDE sin `kdeglobals` obtiene los defaults Breeze Light hardcodeados — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp).
- El accent se puede obtener sin KDE Frameworks vía portal Settings (`org.freedesktop.appearance`, `accent-color`) — [KDE Discuss](https://discuss.kde.org/t/is-there-a-way-to-programatically-determine-the-plasma-accent-color/19060), [xdg-desktop-portal Settings](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.Settings.html).

### Inferences
- La separación `KColorScheme` (semántica) / `QPalette` (contrato) / `Kirigami.Theme` (QML) es exactamente la que Fenix necesita replicar: un resolver semántico, un adaptador al backend de render, y una fachada para el DSL/Elmish.
- `KColorSchemeManager` resuelve el problema de "app que quiere un tema propio sin romper el sistema" con un override por app (`KDE_COLOR_SCHEME_PATH`) y un autosave. Fenix podría ofrecer lo mismo con un "theme scope" por ventana/árbol.
- Para apps no-KDE, el único contrato estable es el portal; `kdeglobals` es un detalle de implementación de Plasma. Fenix debería leer ambos, con el portal como fallback.

### Gaps
- No verifiqué si Qt construye un palette completo (no solo `colorScheme`) desde el portal en 6.10/6.12; la doc solo garantiza la propiedad y la relectura del palette del sistema.
- No investigué `kde-gtk-config` ni cómo se traduce el esquema KDE a GTK; queda fuera de alcance.
- No confirmé el comportamiento de `KColorScheme::initFromSystemPalette` en Linux (el comentario del código dice "supposed to be done if high-contrast mode is active (on Windows)"), así que su uso real en Plasma es dudoso.

---

## ¿Qué accesibilidad de color existe (alto contraste, contraste, daltonismo, WCAG, forced colors)?

### Takeaway
KDE no tiene un "modo alto contraste" único: tiene un slider `contrast` (0–10) que afecta shades/frames, un `frameContrast` aparte desde KF 6.20, un path de fallback a `QPalette` cuando Qt reporta preferencia de alto contraste, y la app Kontrast para verificar WCAG y deficiencias de visión cromática. Los umbrales WCAG aparecen en el código del accent (4.5:1 y 5.0:1), no en la HIG.

### Cited Findings

**Contraste como configuración**
- `KColorScheme::contrastF()` lee `[KDE] contrast` (default 7 si falta) y devuelve `0.1 * valor`, es decir 0.0–1.0 — [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp), [KColorScheme](https://api.kde.org/kcolorscheme.html).
- `BreezeLight.colors` trae `[KDE] contrast=4`, no 7: el archivo Breeze usa 0.4, mientras el default del código es 0.7 — [BreezeLight.colors](https://raw.githubusercontent.com/KDE/breeze/master/colors/BreezeLight.colors), [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp).
- El KCM expone "Contrast" como slider que controla "the contrast of shaded elements, such as frame borders and the '3D' effects" — [Colors KCM](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/colors/index.html).
- `frameContrast()` (KF 6.20) lee `[KDE] frameContrast`, default 0.2, clamp 0.0–1.0, y "will override the contrast of frames in using styles (Breeze)" — [KColorScheme](https://api.kde.org/kcolorscheme.html), [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp).
- Kirigami replica el default 0.2 y deriva `lightFrameContrast = frameContrast/2` — [platformtheme.cpp](https://invent.kde.org/frameworks/kirigami/-/raw/master/src/platform/platformtheme.cpp).

**Alto contraste**
- `KColorSchemeManager` consulta `qGuiApp->styleHints()->accessibility()->contrastPreference()`; si es `HighContrast`, no aplica ningún esquema y deja que KColorScheme use el palette del sistema — [kcolorschememanager.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschememanager.cpp).
- `QStyleHints::accessibility()` y `QAccessibilityHints` existen desde Qt 6.10; encapsulan "whether the user wishes the application to be in high contrast or not" — [QStyleHints](https://doc.qt.io/qt-6/qstylehints.html#accessibility-prop).
- El código de Kirigami deja un comentario explícito de que `lightFrameContrast` "can be utilized to return full contrast if high contrast accessibility setting is enabled", pero la implementación no lo hace — [platformtheme.cpp](https://invent.kde.org/frameworks/kirigami/-/raw/master/src/platform/platformtheme.cpp).
- No encontré un esquema "High Contrast" instalado por Breeze: `plasma/breeze/colors/` solo contiene Classic, Dark y Light — [árbol de plasma/breeze](https://invent.kde.org/api/v4/projects/plasma%2Fbreeze/repository/tree?path=colors).

**WCAG y verificación**
- `accentForeground` usa 4.5:1 contra blanco para decidir texto blanco o negro, citando `https://www.w3.org/TR/WCAG/#contrast-minimum` — [colorsapplicator.h](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.h).
- El ajuste de `ForegroundLink` usa 5.0 como umbral, con el comentario "that around the AA level ratio mentioned in WCAG" — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).
- Kontrast es un "color contrast checker" que dice si las combinaciones son "accessible for people with color vision deficiencies" — [Kontrast README](https://invent.kde.org/accessibility/kontrast/-/raw/master/README.md), [apps.kde.org/kontrast](https://apps.kde.org/kontrast/).
- La guía de Kirigami recomienda Kontrast para colores custom y exige WCAG compliance; también prohíbe hardcodear `black` sobre `Kirigami.Theme.backgroundColor` porque rompe en dark — [Kirigami colors](https://develop.kde.org/docs/getting-started/kirigami/style-colors/).
- La HIG de accesibilidad no da cifras de contraste: solo pide "change the system-wide color scheme to something other than what you regularly use" y verificar que todo se adapte — [KDE HIG Accessibility](https://develop.kde.org/hig/accessibility/).

**Daltonismo y forced colors**
- Kontrast está orientado a "color vision deficiencies" — [Kontrast README](https://invent.kde.org/accessibility/kontrast/-/raw/master/README.md).
- No encontré en las fuentes consultadas un simulador de daltonismo a nivel de sistema ni un modo "forced colors" de KDE/Plasma.
- El portal KDE expone `reduced-motion`, pero no `contrast`; la spec del portal sí define `contrast` — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp), [xdg-desktop-portal Settings](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.Settings.html).

### Inferences
- El "alto contraste" de Plasma es hoy más una preferencia de plataforma que un tema: no hay un scheme High Contrast en Breeze y el KCM no ofrece un toggle de alto contraste, solo el slider. Eso deja el camino real (Qt 6.10 `contrastPreference`) dependiente del platform theme, que en Plasma no verifiqué que lo alimente.
- Para Fenix, es más robusto modelar `contrast` como un eje numérico (0–1) que como un booleano, y derivar frames/shades de él, como hace KDE. El `frameContrast` separado demuestra que "contraste de bordes" y "contraste de texto" son ejes distintos.
- Los umbrales WCAG deben ser parte del resolver (4.5:1 para texto normal, 3:1 para texto grande/UI), no una recomendación de documentación. KDE ya lo hace para accent, pero no para todos los pares fondo/texto del esquema.

### Gaps
- No pude verificar qué componente de Plasma alimenta `QAccessibilityHints::contrastPreference()` en Linux/Plasma 6.8; el código de KColorScheme sugiere que en Windows sí se usa, pero en Plasma el camino queda opaco.
- No encontré un esquema Breeze High Contrast actual; puede haberse eliminado o vivir en otro repo/paquete. Sin fuente, no afirmo que exista.
- No encontré documentación KDE sobre "forced colors" ni sobre filtros de daltonismo del compositor; la ausencia de resultados no prueba que no existan.
- La HIG no publica objetivos WCAG numéricos; si Fenix los necesita, habrá que adoptar WCAG 2.2 AA por cuenta propia.

---

## ¿Cuáles son los pain points, inconsistencias y bugs conocidos del theming de color en Plasma 6?

### Takeaway
Los problemas se concentran en tres ejes: (1) el accent se materializa reescribiendo `kdeglobals`, lo que hace frágil la precedencia y imposibilita un palette tonal; (2) el cambio día/noche llegaba tarde y cambia un Global Theme completo, no solo colores; (3) la documentación y las señales de accesibilidad van por detrás del código (KCM con revisión 5.27, `contrast` no implementado en el portal, `frameContrast` sin uso de alto contraste).

### Cited Findings

**Día/noche**
- El cambio ocurría al final del sunset, no al inicio, mientras la UI mostraba la hora de inicio; usuarios lo describen como "~30 minutos tarde" y algunos mueven las coordenadas para compensar — [bug 511973](https://bugs.kde.org/show_bug.cgi?id=511973).
- Se reportó contra 6.5.1 y se arregló en 6.7.0 (commits de junio de 2026), es decir estuvo presente en 6.5.x y 6.6.x — [bug 511973](https://bugs.kde.org/show_bug.cgi?id=511973).
- El cambio es de Global Theme, así que puede arrastrar iconos, decorations y wallpaper además de colores — [KDE Blogs](https://blogs.kde.org/2025/08/02/this-week-in-plasma-day/night-theme-switching/).
- El bug también reporta que Night Light perdió los límites manuales de hora y quedó atado a "Always off / Always on / Sunrise and sunset" — [bug 511973, comentario 6](https://bugs.kde.org/show_bug.cgi?id=511973).

**Accent**
- No hay palette tonal: el accent es un único color que se inyecta en 4 roles por set; un pedido de la comunidad es generar 4–6 colores derivados "a la Android/MD3" y que los plasmoids los consuman — [KDE Discuss, Better Accent Color Integration](https://discuss.kde.org/t/better-accent-color-integration/16546). (Es un hilo de brainstorm de 2024, no una decisión de diseño.)
- Los plasmoids por defecto no seguían el accent en 2024, según el autor del hilo; otro participante afirma que "Plasma already picks up the accent color for apps and applets" — [KDE Discuss](https://discuss.kde.org/t/better-accent-color-integration/16546). Las dos afirmaciones conviven sin resolución en el hilo.
- Antes de que se documentara el portal, no había forma evidente de obtener el accent desde una app: el autor del hilo de 2024 no lo encontró en env, filesystem ni búsquedas; la respuesta fue usar el Settings portal — [KDE Discuss](https://discuss.kde.org/t/is-there-a-way-to-programatically-determine-the-plasma-accent-color/19060).
- El ajuste de contraste del link es de un solo paso (`lighten`/`darken` una vez), así que un accent con luminancia extrema puede seguir por debajo de 5.0 tras el ajuste — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp) (inferencia a partir del código).
- `applyScheme` borra y reescribe todos los grupos `Colors:*` de `kdeglobals`; cualquier color puesto a mano ahí se pierde al cambiar de esquema o de accent — [colorsapplicator.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/colorsapplicator.cpp).
- El portal reporta el accent desde `palette().highlight()`, no desde `AccentColor` ni `QPalette::Accent`; si una app KDE cambia solo `QPalette::Accent`, el portal no lo verá — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).

**Documentación y modelo**
- La página del KCM en docs.kde.org para `stable_kf6` sigue con "Revision Plasma 5.27 (2023-01-29)" y no menciona el cambio día/noche — [Colors KCM](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/colors/index.html).
- La guía de Kirigami dice "5 different color sets" y luego lista 6 (View, Window, Button, Selection, Tooltip, Complementary) — [Kirigami colors](https://develop.kde.org/docs/getting-started/kirigami/style-colors/).
- `KColorScheme::ColorSet::Header` aparece en la API sin descripción, a diferencia del resto de sets — [KColorScheme](https://api.kde.org/kcolorscheme.html).
- La HIG no tiene una página de color con objetivos numéricos; la de accesibilidad solo pide probar con otro esquema — [KDE HIG Accessibility](https://develop.kde.org/hig/accessibility/).
- Breeze Light declara `contrast=4` mientras el default del código es 7; un esquema que omita la clave se verá más contrastado que Breeze — [BreezeLight.colors](https://raw.githubusercontent.com/KDE/breeze/master/colors/BreezeLight.colors), [kcolorscheme.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorscheme.cpp).
- El portal KDE no implementa `contrast` aunque la spec lo define; tampoco `color-scheme=0` (siempre devuelve 1 o 2) — [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp), [xdg-desktop-portal Settings](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.Settings.html).

**Acoplamiento y propagación**
- El accent service hace una llamada D-Bus **bloqueante** a KWin para arrancar `BlendChanges(300)` antes de cambiar colores; si KWin no responde, la aplicación del accent se bloquea — [accentColorService.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/colors/accentColorService/accentColorService.cpp).
- `KColorScheme` no tiene una señal propia de cambio: relee el config en cada construcción y depende de que el consumidor reconstruya el palette; `KConfigWatcher`/`notifyChange` son los mecanismos externos — [kcolorschemehelpers_p.h](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschemehelpers_p.h), [settings.cpp](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- Cambiar de esquema con una app que fijó `KDE_COLOR_SCHEME_PATH` no la afecta: es un override por app y el manager no lo pisa (`m_activatedScheme` no vacío) — [kcolorschememanager.cpp](https://invent.kde.org/frameworks/kcolorscheme/-/raw/master/src/kcolorschememanager.cpp).

### Inferences
- La deuda principal es de modelo: KDE confunde "preferencia de apariencia", "esquema" y "accent" en un solo archivo plano (`kdeglobals`), y compensa con reescrituras. Eso funciona, pero hace imposible tener dos acentos (p. ej. por ventana), paletas tonales o overrides sin perder el esquema.
- Para Fenix, la lección es guardar el esquema como datos inmutables + un `ColorResolver` puro, y publicar eventos de cambio explícitos (`ThemeChanged`, `AccentChanged`, `ContrastChanged`) en vez de depender de que cada consumidor relea un INI.
- La otra lección es de compatibilidad: si Fenix quiere integrarse en Plasma, debe escribir/leer `kdeglobals` y respetar `ColorScheme`/`AccentColor`, pero no debe usar ese archivo como modelo interno.

### Gaps
- No hay una lista exhaustiva de bugs de theming; solo verifiqué bug 511973 y dos hilos de Discuss. No revisé Bugzilla por "accent", "color scheme" o "dark mode" de forma sistemática.
- No pude verificar si el problema de "plasmoids no siguen el accent" sigue vigente en 6.8; el hilo es de 2024 y no encontré seguimiento.
- No encontré el estado actual de `BreezeHighContrast` ni confirmación de si existe un scheme de alto contraste en 6.8.
- No verifiqué si `lookandfeelautoswitcher` usa transición gradual o cambio instantáneo; el `TransitionDuration` del kcfg sugiere que sí, pero no leí el código del switcher.
