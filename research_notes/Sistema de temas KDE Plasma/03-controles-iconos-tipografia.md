# Controles, iconos, cursores y tipografía en KDE Plasma 6

**Alcance y versiones.** Notas sobre las partes no cromáticas del look de KDE: widget style, theming de Qt Quick/Kirigami, iconos, cursores, fuentes, densidad y HIG. Estado a **2026-11-12**. Referencias principales: **Plasma 6.8.x** (6.8.0 publicado el 2026-10-14; parches 6.8.2/6.8.3 en octubre-noviembre de 2026), **KDE Frameworks 6.32**, **Qt 6.12** y **Kirigami 6.x**. **Union** aparece como beta en Plasma 6.8 y no es el estilo por defecto. Todas las URLs fueron consultadas el **2026-11-12** salvo que se indique otra fecha.

**Corrección importante a la premisa.** La clave de widget style **no está en `kdeglobals [General]`**, sino en **`kdeglobals [KDE] widgetStyle`**. El platform theme de Plasma la lee explícitamente de `KConfigGroup("KDE")` con valor por defecto `"breeze"`; `[General]` se usa para fuentes y esquema de color, no para el estilo de widgets. Ver [khintssettings.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/khintssettings.cpp).

**Tesis transversal para Fenix.** Los hallazgos que más directamente aplican a un sistema de temas propio son: (1) separar **tokens semánticos** (superficies/colorSet, roles de texto), **métricas de densidad** (gridUnit 18, spacings 6/18, radios 4-5) y **motor de pintado**; (2) modelar iconos por **nombre lógico + rol + tamaño nominal + escala**, con variante symbolic; (3) tratar el cursor como **shape** en Wayland y como **tema Xcursor** en X11, con tamaño lógico y assets multi-escala; (4) fuentes por **rol**, no por DPI; (5) hacer que el motion sea **globalmente desactivable** y corto (100-200 ms); (6) documentar el formato de tema, porque la falta de documentación es una de las mayores fricciones del ecosistema KDE.

---

## 1. Breeze como QStyle: arquitectura técnica y selección de estilo

### Takeaway

Breeze es un **QStyle plugin completo** (no una hoja QSS): hereda de `QCommonStyle` —o de `KStyle` cuando se compila con soporte KStyle— y sobrescribe el pipeline entero de pintado (`polish`, `pixelMetric`, `styleHint`, `drawPrimitive`, `drawControl`, `drawComplexControl`, `sizeFromContents`, `standardIcon`). Trabaja con `QStyleOption`/`QPalette` y una tabla de métricas fija en C++, y añade animaciones por widget con motores de estado propios. La selección del estilo se centraliza en `kdeglobals [KDE] widgetStyle` (default `breeze`), que el platform theme expone como `QPlatformTheme::StyleNames`; `-style`, `QT_STYLE_OVERRIDE` y `QApplication::setStyle()` pueden desplazarla.

### Cited Findings

- El repositorio Breeze contiene el **application style** en `/kstyle`, además de colores, cursores, decoraciones de ventana y wallpapers; Breeze es el estilo por defecto de Plasma — [KDE/breeze README](https://github.com/KDE/breeze).
- `Breeze::Style` hereda de `ParentStyleClass`, que es `QCommonStyle` si no hay KStyle y `KStyle` si lo hay; declara `Q_CLASSINFO("X-KDE-CustomElements", "true")` para anunciar elementos de estilo propios — [breezestyle.h](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.h).
- Sobrescribe `polish(QWidget*)`, `unpolish`, `pixelMetric`, `styleHint`, `subElementRect`, `subControlRect`, `sizeFromContents`, `hitTestComplexControl`, `drawPrimitive`, `drawControl`, `drawComplexControl`, `drawItemText` y `standardIcon` — [breezestyle.h](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.h).
- En `polish()` registra cada widget en los subsistemas de **animaciones**, **window manager**, **frame shadows**, **MDI shadows**, **shadow helper**, **splitter factory** y **tools area manager**; activa `Qt::WA_Hover` para item views, spin boxes, checkboxes, combos, dials, line edits, push buttons, radio buttons, scrollbars, sliders, splitters, tab bars, text edits, tool buttons y `KTextEditor::View` — [breezestyle.cpp](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.cpp).
- El pintado se guía por **`QStyleOption`**: hace `qstyleoption_cast` a `QStyleOptionButton`, `QStyleOptionTab`, `QStyleOptionTabWidgetFrame`, `QStyleOptionTabBarBase`, `QStyleOptionMenuItem`, `QStyleOptionToolButton`, `QStyleOptionComboBox`, `QStyleOptionSpinBox` y `QStyleOptionSlider` (este último también para scrollbars); si no hay option, usa el `QWidget` — [breezestyle.cpp](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.cpp).
- Breeze reconoce controles de Qt Quick: `isQtQuickControl()` lee `option->styleObject->property("elementType")` y ajusta frames para `"edit"`, `"spinbox"` y `"combobox"`. Es el puente que usa **QQC2 Desktop Style** para pintar controles QML con el QStyle actual — [breezestyle.cpp](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.cpp), [KDE/breeze README](https://github.com/KDE/breeze).
- El color se resuelve por **roles de `QPalette`** (`Window`, `Base`, `Text`, `WindowText`, `Highlight`); en Qt 6 `HighlightColor` es `QPalette::Accent`; los estados disabled usan `Helper::disabledPalette()` y el hover mezcla con `Blend_Value = 0.3` — [breezestyle.cpp](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.cpp), [breezemetrics.h](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezemetrics.h).
- Define style hints/elementos custom: `SH_ArgbDndWindow`, `CE_CapacityBar` y `CE_IconButton`, creados con `newStyleHint()` y `newControlElement()` — [breezestyle.cpp](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.cpp).
- Los **standard pixmaps** pasan por `standardIconImplementation()`, que cachea un `QIcon` por `StandardPixmap` en `_iconCache`; Breeze dibuja él mismo los iconos de botones de titlebar y de extensión de toolbar, y usa primitives como `PE_IndicatorTabClose` y `PE_IndicatorArrow*` — [breezestyle.h](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.h), [breezestyle.cpp](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.cpp).
- Métricas exactas (rama master, pueden variar en 6.8): `Frame_FrameWidth=2`, `Frame_FrameRadius=5`, `Layout_TopLevelMarginWidth=10`, `Layout_ChildMarginWidth=6`, `Layout_DefaultSpacing=6`, `LineEdit_FrameWidth=6`, `ComboBox_FrameWidth=6`, `Button_MinWidth=80`, `Button_MarginWidth=6`, `CheckBox_Size=20`, `CheckBox_Radius=4`, `ScrollBar_Extend=21`, `ScrollBar_SliderWidth=8`, `Slider_ControlThickness=20`, `TabBar_TabMinHeight=30` (`StaticTabMinHeight=34`), `ToolTip_FrameWidth=3`, `Splitter_SplitterWidth=1`, `ProgressBar_Thickness=6`, `MenuItem_MarginWidth=4`, `MenuItem_MarginHeight=4` — [breezemetrics.h](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezemetrics.h).
- Los trazos usan `PenWidth::Symbol = 1.001`, `Frame = 1.001`, `Shadow = 1.001`; el mezclado hover/focus usa `Blend_Value = 0.3` — [breezemetrics.h](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezemetrics.h).
- **Animaciones**: `StyleConfigData::animationsEnabled()` y `animationsDuration()` controlan `SH_Widget_Animation_Duration`, que devuelve `0` si están desactivadas. Hay motores separados para estado de widget (`widgetStateEngine`), foco/hover de inputs (`inputWidgetEngine`), enabilidad (`widgetEnabilityEngine`) y busy indicator (`busyIndicatorEngine`); se animan opacidades de hover, foco, pressed y el giro del busy indicator — [breezestyle.cpp](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.cpp).
- **Sombras, translucidez y blur**: `ShadowHelper`, `FrameShadowFactory`, `MdiWindowShadowFactory`, `BlurHelper`; menús, tooltips y el contenedor de combo se marcan translúcidos; el blur solo se registra si hay alpha channel y `menuOpacity() < 100`; los DND windows reciben translucidez si hay compositing — [breezestyle.cpp](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.cpp).
- **Selección en KDE**: `KHintsSettings` lee `KConfigGroup("KDE")`, clave `widgetStyle`, default `"breeze"`; construye `StyleNames` con el estilo configurado primero y luego `breeze`, `oxygen`, `fusion`, `windows`; en `KGlobalSettings::StyleChanged` llama a `QApplication::setStyle(theme)` si el nombre actual difiere — [khintssettings.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/khintssettings.cpp).
- **Selección en Qt**: `-style` y `QT_STYLE_OVERRIDE` son los mecanismos de override documentados; `QApplication::setStyle()` fija el estilo de la aplicación — [Qt Style Reference](https://doc.qt.io/qt-6/style-reference.html). El platform theme de KDE entra en la cadena aportando `QPlatformTheme::StyleNames`; el orden exacto `-style` → `QT_STYLE_OVERRIDE` → platform theme es el documentado por Qt, aunque los detalles internos pueden variar entre versiones.
- **QQC2 Desktop Style** es el estilo por defecto de Qt Quick Controls para apps de escritorio KDE y “draws controls in QtQuick-based apps using the current application style”; **Breeze Style for QQC2** es el estilo que imita Breeze para Android/Plasma Mobile — [KDE/breeze README](https://github.com/KDE/breeze).
- **Union (2026)**: el platform theme mapea `widgetStyle == "union"` a `QQuickStyle "org.kde.union"` si el módulo existe; en caso contrario usa `org.kde.desktop`; para `QGuiApplication` usa `org.kde.breeze` si está instalado — [kdeplatformtheme.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/kdeplatformtheme.cpp).
- Union permite estilos CSS con `metadata.json`, `contents/css/style.css`, `contents/images/` y paquetes `.unionstyle`; se instalan con `union-styletool` y se puede forzar por app con `UNION_STYLE_NAME=<style id>` — [Union: Working with Styles](https://api.kde.org/working-with-styles.html).
- El autor de Union describe el QStyle como “9000 líneas” construidas desde `QCommonStyle`, con `QStyleOption` que “no necesariamente necesita existir”, documentación inexistente y nombres engañosos como `PM_MenuPanelWidth` — [Akseli Lahtinen, 2026-08-28](https://akselmo.dev/posts/union-qtwidgets/).

### Inferences

- Breeze demuestra que un look nativo coherente exige **motor de pintado + tabla de métricas + estados animados**, no solo tokens de color. Un sistema de temas para Fenix que quiera paridad con KDE debería separar `style engine`, `metrics/density` y `palette/tokens`.
- Las métricas están **hardcodeadas en C++** y no son configurables por el usuario: KDE tiene una sola densidad nominal, escalada por DPI/fuente. No hay “compact mode” en Breeze.
- `QStyleOption` es el contrato real de entrada; cualquier control nuevo de Fenix debería poder describirse como un “option” inmutable (estado, rect, features, palette) para que un theme lo pinte sin conocer la clase del widget.
- La existencia de `isQtQuickControl()` y de QQC2 Desktop Style confirma que KDE mantiene **dos rutas de pintado** (QStyle imperativo y QML declarativo) y las conecta por adaptador; Union intenta colapsarlas en una sola fuente CSS.

### Gaps

- No verifiqué el valor por defecto exacto de `animationsDuration` ni las curvas/easing de Breeze (`StyleConfigData` no estaba accesible en la ruta probada).
- Los valores de `breezemetrics.h` son de `master` al 2026-11-12; la rama 6.8 puede diferir en algunos píxeles.
- No pude confirmar si las distros compilan Breeze con `KStyle` o con `QCommonStyle` por defecto, lo que cambia la disponibilidad de custom elements.
- El orden exacto de resolución de Qt entre `-style`, `QT_STYLE_OVERRIDE` y `QPlatformTheme::StyleNames` no se verificó en el código de Qt 6.12, solo en documentación.

---

## 2. Qt Quick Controls 2 y Kirigami: cómo se tematizan en Plasma 6

### Takeaway

`Kirigami.Theme` es una **attached property** respaldada por un `PlatformTheme` que abstrae la paleta del sistema; expone `colorSet` (View, Window, Button, Selection, Tooltip, Complementary), herencia recursiva vía `inherit`, colores semánticos y fuentes. `Kirigami.Units` es el sistema de **tokens de densidad** (`gridUnit`, `smallSpacing`, `mediumSpacing`, `largeSpacing`, `cornerRadius`, `iconSizes`, duraciones). En Plasma de escritorio, QQC2 no pinta “a la Kirigami”: **QQC2 Desktop Style delega en el QStyle actual** (`org.kde.desktop`), mientras `PlasmaCore.Theme`/`PlasmaCore.Units` son la variante histórica de plasmashell.

### Cited Findings

- `Kirigami.Theme` es una attached property disponible en cualquier `Item`; sus propiedades incluyen todos los colores de la paleta y el `colorSet`. Los componentes Kirigami y QtQuick Controls ya la siguen por defecto; los primitivos (`Rectangle`) deben colorearse con ella — [Kirigami: Colors](https://develop.kde.org/docs/getting-started/kirigami/style-colors/).
- `colorSet` define un “color environment” para una región; los valores son **View**, **Window** (default), **Button**, **Selection**, **Tooltip** y **Complementary**. La documentación dice “5 diferentes color sets” pero enumera **6**; es una inconsistencia documental — [Kirigami: Colors](https://develop.kde.org/docs/getting-started/kirigami/style-colors/).
- `Theme.inherit` es `true` por defecto: al definir `colorSet` en un item, todos los hijos lo heredan recursivamente; se pone `false` para forzar un color set concreto — [Kirigami: Colors](https://develop.kde.org/docs/getting-started/kirigami/style-colors/), [Theme API](https://api.kde.org/qml-org-kde-kirigami-platform-theme.html).
- Propiedades de `Theme`: `backgroundColor`, `textColor`, `highlightColor`, `highlightedTextColor`, `disabledTextColor`, `focusColor`, `hoverColor`, `linkColor`, `visitedLinkColor`, `positive/neutral/negative TextColor`, `alternateBackgroundColor`, `activeBackgroundColor`, `frameContrast`, `lightFrameContrast`, `palette`, `defaultFont`, `fixedWidthFont`, `smallFont`, `useAlternateBackgroundColor` — [Theme API](https://api.kde.org/qml-org-kde-kirigami-platform-theme.html).
- `Theme.disabledTextColor` puede no venir del palette disabled: en la implementación Plasma se usa “Inactive Text Color” del palette activo — [Theme API](https://api.kde.org/qml-org-kde-kirigami-platform-theme.html).
- Tipografía: usar `Controls.Label` y `Kirigami.Heading` con `level`; el tamaño base se obtiene de `Kirigami.Theme.defaultFont.pointSize`. La guía no define tamaños fijos por componente; se derivan del tamaño base — [Kirigami: Typography](https://develop.kde.org/docs/getting-started/kirigami/style-typography/).
- `Kirigami.Units` expone `gridUnit`, `smallSpacing`, `mediumSpacing`, `largeSpacing`, `cornerRadius` (desde 6.2), `iconSizes` (`sizeForLabels`, `small`, `smallMedium`, `medium`, `large`, `huge`, `enormous`), `veryShortDuration`, `shortDuration`, `longDuration`, `veryLongDuration`, `humanMoment` y `toolTipDelay` — [Units API](https://api.kde.org/qml-org-kde-kirigami-platform-units.html).
- `iconSizes.sizeForLabels` es “el mayor icon size que cabe dentro de `fontMetrics.height`”; el resto está normalizado por DPI — [Units API](https://api.kde.org/qml-org-kde-kirigami-platform-units.html).
- La HIG fija `gridUnit` nominal en **18 px** y mapea: iconos de menú y botones elevados → `IconSizes.small`; botones planos/toolbar y list items sin subtítulo → `IconSizes.smallMedium`; list items con subtítulo → `IconSizes.medium` — [HIG: Layout and navigation](https://develop.kde.org/hig/layout_and_nav/).
- `PlasmaCore.Theme` contiene el palette del **Plasma Style** (`textColor`, `highlightColor`, `backgroundColor`, `linkColor`, `positive/neutral/negative`, `buttonTextColor`, `viewTextColor`, etc.) y hereda de `Plasma::Theme` (`defaultFont`, `smallestFont`, `palette`, `styleSheet`, `themeName`, `useGlobalSettings`) — [Plasma QML API](https://develop.kde.org/docs/plasma/widget/plasma-qml-api/).
- `PlasmaCore.Units`: `devicePixelRatio = QScreen::logicalDotsPerInchX / 96`; `smallSpacing = max(2, gridUnit/4)`; `largeSpacing = gridUnit`; `gridUnit` es el ancho de la “M” mayúscula; icon sizes **16, 22, 32, 48, 64, 128**; duraciones **50, 100, 200, 400 ms** escaladas por Animation Speed; `humanMoment = 2000 ms` — [Plasma QML API](https://develop.kde.org/docs/plasma/widget/plasma-qml-api/).
- La misma página advierte que **`Kirigami.Units` no usa exactamente la misma lógica que `PlasmaCore.Units`** — [Plasma QML API](https://develop.kde.org/docs/plasma/widget/plasma-qml-api/).
- Selección del estilo QQC2 en Plasma: si `QApplication` y `widgetStyle == "union"` → `org.kde.union`; si no → `org.kde.desktop`; si solo hay `QGuiApplication` → `org.kde.breeze` si está instalado. Se respeta un `QQuickStyle`/`QT_QUICK_CONTROLS_STYLE` explícito — [kdeplatformtheme.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/kdeplatformtheme.cpp).
- `main.cpp` del tutorial de Kirigami (pensado para que la app se vea bien en Windows/GNOME): `KIconTheme::initTheme()` **antes** de `QApplication`; `QApplication::setStyle("breeze")`; `QQuickStyle::setStyle("org.kde.desktop")` solo si `QT_QUICK_CONTROLS_STYLE` está vacío — [Kirigami: main.cpp](https://develop.kde.org/docs/getting-started/kirigami/advanced-maincpp/). En Plasma, forzar `setStyle("breeze")` anularía el estilo elegido por el usuario; debe condicionarse a que no haya un platform theme KDE.
- `PlasmaComponents3` extiende Qt Quick Controls 2 y usa los SVG del Plasma Style; `PlasmaComponents2` (Qt Quick Controls 1) fue eliminado en Plasma 6.0 — [Plasma QML API](https://develop.kde.org/docs/plasma/widget/plasma-qml-api/).

### Inferences

- Kirigami no es un renderer: es una **capa de tokens semánticos** sobre `QPalette`/`KColorScheme` y, en escritorio, el pintado real lo hace QStyle vía QQC2 Desktop Style.
- Para Fenix, `colorSet` + `inherit` es un patrón directamente trasladable: “superficie” (View/Window/Button/Selection/Tooltip/Complementary) como contexto de tema, con herencia por árbol y override explícito.
- `Units` es el equivalente KDE de una escala de densidad: `gridUnit` (18 px nominales), múltiplos para tamaños fijos, `small/medium/largeSpacing` para gaps, `cornerRadius` para radios e `iconSizes` para iconos. Es más útil que una escala tipográfica sola porque liga densidad a la fuente.
- La duplicación `Kirigami.Units` vs `PlasmaCore.Units` es deuda técnica de la migración Plasma 5 → 6; Fenix debería tener **una sola** implementación de Units.

### Gaps

- No encontré la fórmula exacta de `mediumSpacing` ni los valores numéricos por defecto de `gridUnit`/spacings en Kirigami 6.x (la API solo documenta su semántica).
- No verifiqué los valores numéricos del enum `colorSet` ni si `PlasmaCore.Theme` está deprecado o reimplementado bajo Union en 6.8.
- No pude confirmar si Kirigami 6.x cambió `gridUnit` para escalar con `QT_SCALE_FACTOR` o solo con la fuente; la HIG asume 18 px, pero el valor real es dependiente del sistema.
- La relación exacta entre `Kirigami.Theme` y el `KColorScheme` de `kdeglobals` en Plasma 6.8 no se inspeccionó en código.

---

## 3. Iconos: freedesktop, Breeze, symbolic y recoloreado

### Takeaway

KDE usa el **freedesktop icon theme spec** con `hicolor` como fallback obligatorio, cadenas `Inherits` y directorios por `Size`/`Scale`/`Type`. Breeze es un tema compatible con la spec que ofrece variantes **`-symbolic`** monocromas; `KIconLoader`/`KIconTheme`/`QIcon::fromTheme` resuelven nombre, tamaño y escala, y el recoloreado se hace inyectando colores en el **stylesheet del SVG** (o con `KIconColors`), con `KIconEngine` aplicando la paleta y los modos `Active`/`Selected`/`Disabled`. En QML, `Kirigami.Icon` expone `isMask` y `color` para el mismo efecto.

### Cited Findings

- Directorios base: `$HOME/.icons` (compatibilidad), `$XDG_DATA_DIRS/icons` y `/usr/share/pixmaps`; el tema `hicolor` debe existir y es el último fallback — [Icon Theme Specification 0.13](https://specifications.freedesktop.org/icon-theme-spec/latest/).
- `index.theme`: `Name`, `Comment`, `Inherits`, `Directories`, `ScaledDirectories`, `Hidden`, `Example`; por directorio: `Size`, `Scale`, `Context`, `Type` (`Fixed`, `Scalable`, `Threshold`), `MaxSize`, `MinSize`, `Threshold` — [Icon Theme Specification](https://specifications.freedesktop.org/icon-theme-spec/latest/).
- `Scale=2` significa que un icono con `Size=48` se almacena a 96×96 px pero se diseña con el nivel de detalle de 48×48; los directorios con `Scale != 1` deben ir en `ScaledDirectories` — [Icon Theme Specification](https://specifications.freedesktop.org/icon-theme-spec/latest/).
- Lookup: primero match exacto de tamaño en el tema actual; luego el más cercano; luego se repite recursivamente en los temas padre; `hicolor` al final. **Si hay cualquier tamaño en un tema, se detiene ahí**, aunque el tema heredado tuviera un tamaño más cercano — [Icon Theme Specification](https://specifications.freedesktop.org/icon-theme-spec/latest/).
- Formatos: PNG, XPM y SVG (SVG opcional); archivos `.icon` adjuntos con `DisplayName`, `EmbeddedTextRectangle`, `AttachPoints` — [Icon Theme Specification](https://specifications.freedesktop.org/icon-theme-spec/latest/).
- KDE documenta `QIcon::fromTheme` para QtWidgets y `Kirigami.Icon` para QtQuick; el fallback de nombres funciona por guiones (`document-open-recent` → `document-open` → `document`); Cuttlefish sirve para buscar iconos — [KDE Docs: Icons](https://develop.kde.org/docs/features/additional-features/icons/).
- La HIG exige respetar freedesktop icon theme y naming, usar `QIcon::fromTheme`/`icon.name`, no empaquetar pixmaps propios, usar `KStandardActions` y llamar `KIconTheme::initTheme()` antes de `QApplication` — [HIG: Icons](https://develop.kde.org/hig/icons/).
- **Symbolic**: se pide añadiendo el sufijo `-symbolic`; el loader devuelve la variante monocroma si el tema tiene ambas al tamaño pedido. Tamaños: `small` 16 → symbolic; `smallMedium` 22 → casi siempre symbolic; `medium` 32+ → full-color — [HIG: Icons](https://develop.kde.org/hig/icons/).
- Los iconos monocromos existen solo en **16 y 22 px**; 16 px no debe usar los 2 px superiores/inferiores, 22 px no debe usar los 3 px superiores/inferiores; emblemas en la esquina inferior derecha, mínimo 5×5 px y 1 px de separación — [HIG: Monochromatic Icons](https://develop.kde.org/hig/icons/monochrome/).
- La paleta monocroma es intencionalmente limitada: negro para acciones no destructivas, rojo para destructivas/error, naranja para warning, azul Plasma para selección/inserción/focus, verde para éxito — [HIG: Monochromatic Icons](https://develop.kde.org/hig/icons/monochrome/).
- `KIconLoader` carga el tema actual y todos sus temas base, cachea y aplica efectos; los grupos estándar son `Desktop`, `Toolbar`, `MainToolbar`, `Small`, `Panel`, `Dialog`, `User`; los `StdSizes` son **16, 22, 32, 48, 64, 128** — [kiconloader.h](https://invent.kde.org/frameworks/kiconthemes/-/blob/master/src/kiconloader.h).
- `KIconLoader::States`: `DefaultState`, `ActiveState`, `DisabledState`, `SelectedState`; `MatchType`: `MatchExact`, `MatchBest`, `MatchBestOrGreaterSize` (desde 6.0); `loadScaledIcon` acepta `scale` y `QSize` — [kiconloader.h](https://invent.kde.org/frameworks/kiconthemes/-/blob/master/src/kiconloader.h).
- `KIconLoader` desaconseja usarse directamente para la mayoría de casos: “For most icon loading use cases prefer using `QIcon::fromTheme`” — [kiconloader.h](https://invent.kde.org/frameworks/kiconthemes/-/blob/master/src/kiconloader.h).
- Recoloreado: `setCustomPalette(const QPalette&)` define “the colors that will be used for the svg stylesheet in case the loaded icons are svg-based”; `resetPalette()` vuelve a `QGuiApplication::palette()` y sigue sus cambios; hay `loadScaledIcon(..., const std::optional<KIconColors>&)` desde 5.88 — [kiconloader.h](https://invent.kde.org/frameworks/kiconthemes/-/blob/master/src/kiconloader.h).
- El platform theme crea `KIconEngine(iconName, KIconLoader::global())` para `QIcon`; el tema de iconos sale de `[Icons] Theme` (default `breeze`), el fallback de `hicolor`, y los search paths de `~/.local/share/icons` y `~/.icons`; `IconPixmapSizes` = 512, 256, 128, 64, 32, 22, 16, 8 — [khintssettings.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/khintssettings.cpp), [kdeplatformtheme.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/kdeplatformtheme.cpp).
- `Kirigami.Icon`: `source` acepta nombre del tema, URL, archivo local, `qrc:` o image provider; `fallback` default `"unknown"`; `isMask` reemplaza **todos los colores no transparentes** por `color`; si `color` no se define o es transparente usa el color de texto o el de texto seleccionado según `selected`; `active`/`selected` usan los modos `QIcon::Active`/`Selected`; `roundToIconSize` default `true` — [Kirigami Icon API](https://api.kde.org/qml-org-kde-kirigami-primitives-icon.html).
- Breeze-icons es un tema freedesktop completo, con categorías Actions, Animations, Applets, Apps, Categories, Devices, Emblems, Emotes, Mimetypes, Places, Preferences y Status; licencia LGPLv3; el catálogo público muestra pares `foo`/`foo-symbolic` en 16, 24 y 32 px — [Breeze Icons](https://develop.kde.org/frameworks/breeze-icons/).
- En **KF 6.32** se corrigió el blur/pixelado y el “wiggle” de iconos con factores de escala no enteros en Plasma y apps Kirigami (bugs 522336, 527335; Kirigami MR 2225) — [This Week in Plasma, 2026-11-07](https://blogs.kde.org/2026/11/07/this-week-in-plasma-widgets-widgets-widgets/).

### Inferences

- El pipeline de recoloreado de KDE es **“SVG como máscara + colores inyectados”**, no un filtro de color post-rasterizado. Eso preserva nitidez y permite que un mismo `-symbolic` sirva para texto normal, seleccionado, hover y disabled.
- Para Fenix, el icono debería describirse por **nombre lógico + rol semántico** (`textColor`, `highlightedTextColor`, `disabledTextColor`), no por archivo; el tema resuelve nombre, tamaño nominal, escala y variante symbolic.
- La regla “16/22 symbolic, 32+ full-color” es una guía de **tamaño de presentación**, no del archivo: el mismo nombre puede tener ambas variantes y el loader elige.
- `KIconLoader` está en modo compatibilidad: la API recomendada es `QIcon::fromTheme`, con `KIconEngine`/platform theme por debajo. Fenix debería imitar la API simple (`fromTheme(name, size, scale, state)`) y esconder el cache/loader.
- Los iconos son un punto crítico de escalado fraccionario: si el tema no tiene el tamaño físico exacto, cada toolkit escala distinto (borroso, pixelado o “wiggle”).

### Gaps

- No inspeccioné la estructura interna de los SVG symbolic de Breeze (si usan `currentColor`, clases CSS o `fill` plano), ni qué selectores reemplaza exactamente `KIconEngine`.
- No verifiqué si `-symbolic` tiene fallback automático para todos los nombres o solo cuando el tema define ambas variantes.
- No pude confirmar el estado exacto de `KIconLoader`/`KIconTheme` en KF 6.32 (partes marcadas deprecated desde 6.31) ni si `KIconTheme::initTheme()` sigue siendo necesario en Flatpak.
- La spec no cubre el “recoloreado”; el comportamiento concreto es una extensión KDE, no estándar freedesktop.

---

## 4. Cursores: Xcursor, Breeze, configuración y Wayland

### Takeaway

KDE configura el cursor con **`kcminputrc [Mouse] cursorTheme`** y **`cursorSize`** (defaults `breeze_cursors` y `24` px lógicos), y el platform theme los expone a Qt como `QPlatformTheme::MouseCursorTheme`/`MouseCursorSize`. En X11 se usa **Xcursor** (tema + tamaño físico, fallback `"default"`); en Wayland la dirección correcta es **`cursor-shape-v1`**: la app pide una forma y el compositor dibuja el cursor, evitando que cada toolkit lo escale a su manera. Los problemas de tamaño vienen del modelo “nominal size vs image size” de Xcursor y de la escala fraccionaria.

### Cited Findings

- `KHintsSettings::updateCursorTheme()` lee `kcminputrc`, grupo `Mouse`: `cursorTheme` default `"breeze_cursors"`, `cursorSize` default `24`; los publica como `MouseCursorTheme` y `MouseCursorSize` — [khintssettings.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/khintssettings.cpp).
- En X11, `updateX11CursorTheme()` llama `XcursorSetTheme()` y `XcursorSetDefaultSize()`; si el tema es nulo usa `"default"` — [khintssettings.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/khintssettings.cpp).
- El tutorial de KDE describe el formato Xcursor: imágenes PNG por tamaño/hotspot, archivo `.cursor` con `(resolution) (hotspot-x) (hotspot-y) (filename) (animation-time)`, `xcursorgen`, carpeta `cursors/`, symlinks por nombre de `X11/cursorfont.h`, `index.theme` con `Name` **exactamente igual** al nombre de la carpeta e `Inherits=breeze_cursors` — [KDE Docs: Mouse cursor](https://develop.kde.org/docs/features/additional-features/cursor/).
- Breeze provee cursores en **16, 22, 32, 48, 64, 128 y 256 px** — [KDE Docs: Mouse cursor](https://develop.kde.org/docs/features/additional-features/cursor/).
- Plasma 6.0 dejó de exportar `XCURSOR_THEME`/`XCURSOR_SIZE` porque `XCURSOR_SIZE` es **físico en X11 pero lógico en Wayland** y no puede ser correcto para ambos a la vez; Qt/KDE apps lo obtienen del platform plugin de Plasma, GTK4 de `~/.config/gtk-4.0/settings.ini`, y Flatpak GTK del **XDG Settings Portal** (se recomienda instalar `xdg-desktop-portal-gtk`) — [KDE Blog: Cursor Size Problems in Wayland, 2024-10-09](https://blogs.kde.org/2024/10/09/cursor-size-problems-in-wayland-explained/).
- Breeze añadió tamaños físicos correspondientes a tamaño lógico 24 para todas las escalas globales que Plasma permite (0.5× a 3×): 12, 18, 24… hasta 72. Solo funciona con el tamaño 24; con otro tamaño y escala 3× el tamaño físico requerido (p. ej. 108) no existe — [KDE Blog: Cursor Size Problems](https://blogs.kde.org/2024/10/09/cursor-size-problems-in-wayland-explained/).
- “Nominal size” es el tamaño que se elige en la UI y se pasa en `XCURSOR_SIZE`; “image size” es el tamaño real de la imagen. Breeze usa image size mayor que nominal (por el “badge”); GTK4 4.16 lo interpretaba mal y mostraba cursores gigantes; GTK3 exige que image size sea múltiplo entero de la escala y, si no, cae a un cursor más pequeño — [KDE Blog: Cursor Size Problems](https://blogs.kde.org/2024/10/09/cursor-size-problems-in-wayland-explained/).
- `cursor-shape-v1` evita que las apps dibujen el cursor: solo piden la forma y el compositor lo dibuja, garantizando consistencia. A la fecha del artículo (2024), Qt y Electron lo soportaban, GTK no; el artículo lo describe como “el fix correcto” — [KDE Blog: Cursor Size Problems](https://blogs.kde.org/2024/10/09/cursor-size-problems-in-wayland-explained/), [cursor-shape-v1](https://wayland.app/protocols/cursor-shape-v1).
- Metabug de KDE sobre tamaños inconsistentes en Wayland: los temas Xcursor no soportan HiDPI nativamente, el compositor y las apps multiplican por la escala, y cada uno usa una estrategia distinta cuando falta el tamaño pedido — [KDE Bug 459161](https://bugs.kde.org/show_bug.cgi?id=459161).
- Reportes de usuarios en 2025-2026 siguen mostrando cursores rotos o de tamaño incorrecto tras actualizar Plasma 6.5/6.6; son foros, no fuentes primarias, y deben tratarse como señal anecdótica — [openSUSE Forum](https://forums.opensuse.org/t/broken-cursor-in-wayland-after-update-to-plasma-6-5/189263), [CachyOS Forum](https://discuss.cachyos.org/t/keyboard-and-mouse-issues-after-plasma-update-to-6-6-0-fixed-but-was-it-fixed-the-right-way/23344).

### Inferences

- El cursor es el caso más claro de **“tamaño lógico vs físico”**: Fenix debería pedir siempre tamaño lógico al sistema y resolver el asset físico con `scale`, nunca exportar `XCURSOR_SIZE` a la ligera.
- En Wayland, la estrategia correcta es **no dibujar cursores estándar**: usar `cursor-shape-v1` y dejar el tema al compositor; solo dibujar cursores custom (p. ej. herramientas de canvas) y hacerlo con el tamaño lógico × escala.
- El fallback real es: tema configurado → temas heredados (`Inherits`) → `"default"` en X11; en Wayland, la forma la resuelve KWin con su propio tema y tamaño.
- Un tema de cursor “completo” debe incluir muchos tamaños físicos o SVG; el modelo Xcursor nominal no alcanza para escalas fraccionarias.

### Gaps

- No verifiqué la lista exacta de tamaños que ofrece la UI de Plasma 6.8 ni si Breeze usa ya cursores SVG por defecto en 2026.
- No pude confirmar el estado de soporte de `cursor-shape-v1` en GTK4 en 2026 (el artículo de 2024 decía que no).
- No encontré la cadena exacta de fallback de KWin/Wayland cuando el tema no tiene la forma o el tamaño pedido.
- Los reportes de fallos 2025-2026 son anecdóticos y no permiten concluir una regresión general.

---

## 5. Fuentes, DPI y escalado

### Takeaway

KDE configura fuentes **por rol**, no con una sola familia: `kdeglobals [General]` contiene `font`, `fixed`, `toolBarFont`, `menuFont`, `taskbarFont` y `smallestReadableFont`, y `[WM]` contiene `activeFont`. El platform theme las mapea a los roles de `QPlatformTheme` (`SystemFont`, `MenuFont`, `TitleBarFont`, `SmallFont`, `FixedFont`, `ToolButtonFont`). Plasma 6 escala la UI con **escala global por pantalla** (Wayland fraccionaria incluida) y mantiene `forceFontDPI` solo como mecanismo de compatibilidad discutido; GTK se integra vía xsettingsd, no vía `GDK_SCALE`.

### Cited Findings

- `KFontSettingsData` define los defaults y claves exactas: `[General] font` = Noto Sans 10; `[General] fixed` = Hack 10; `[General] toolBarFont` = Noto Sans 10; `[General] menuFont` = Noto Sans 10; `[WM] activeFont` = Noto Sans 10; `[General] taskbarFont` = Noto Sans 10; `[General] smallestReadableFont` = Noto Sans 8 — [kfontsettingsdata.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/kfontsettingsdata.cpp).
- Las fuentes se serializan con `QFont::fromString()`; para Qt < 6.11 se truncan a 17 campos porque el formato de font string cambió en Qt 6.11 — [kfontsettingsdata.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/kfontsettingsdata.cpp).
- En sandbox (Flatpak/Snap) las fuentes se leen vía **XDG Settings Portal** (`org.kde.kdeglobals.General`); si no, directamente de `kdeglobals`. El platform theme escucha la señal DBus `refreshFonts` y, al recibirla, llama a `QApplication::setFont()`/`QGuiApplication::setFont()` — [kfontsettingsdata.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/kfontsettingsdata.cpp).
- Mapeo de roles Qt: `SystemFont` → General; `MenuFont`/`MenuBarFont`/`MenuItemFont` → Menu; `TitleBarFont`/`MdiSubWindowTitleFont`/`DockWidgetTitleFont` → WindowTitle; `SmallFont`/`MiniFont` → SmallestReadable; `FixedFont` → Fixed; `ToolButtonFont` → Toolbar; el resto → General — [kdeplatformtheme.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/kdeplatformtheme.cpp).
- El KCM de fuentes de KDE describe los grupos: General, Fixed width, Small, Toolbar, Menu, Window title, Taskbar y Desktop, más “Adjust All Fonts” y “Force fonts DPI” — [KDE Docs: Fonts](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/fonts/index.html).
- La página de Fonts de docs.kde.org está fechada en **Plasma 5.20 (2021)** y sigue describiendo “Force fonts DPI”; un hilo de KDE Discuss afirma que Plasma 6 eliminó el ajuste por DPI de fuentes. **Hay conflicto**: tratar `forceFontDPI` como legado, no como API estable — [KDE Docs: Fonts](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/fonts/index.html), [KDE Discuss](https://discuss.kde.org/t/return-dpi-resolution-adjustments-in-font-settings-support/11860).
- ArchWiki: Plasma permite ajustar font, icon y widget scaling desde System Settings; la escala global afecta Qt y GTK; Plasma 5.27 dejó de usar `GDK_SCALE`/`GDK_DPI_SCALE` y pasó a **xsettingsd**; en X11 Plasma ignora el scaling de Qt salvo `PLASMA_USE_QT_SCALING=1` — [ArchWiki: HiDPI](https://wiki.archlinux.org/title/HiDPI).
- Ajustes separados: “Force fonts DPI” en Fonts; icon scaling en Icons → Advanced; panel scaling manual con la altura del panel — [ArchWiki: HiDPI](https://wiki.archlinux.org/title/HiDPI).
- Qt: `QT_SCALE_FACTOR` escala todo, `QT_SCREEN_SCALE_FACTORS` por pantalla, `QT_FONT_DPI` solo fuentes; en X11/XWayland Qt 5 redondea escalas fraccionarias salvo `QT_SCALE_FACTOR_ROUNDING_POLICY=PassThrough`; Qt 5 no soporta `wp_fractional_scale_v1` en Wayland y KWin cae a renderizar a 2× y bajar — [ArchWiki: HiDPI](https://wiki.archlinux.org/title/HiDPI).
- La HIG de accesibilidad pide probar con **tamaño de fuente global 14** y verificar que no se corta texto ni se rompen relaciones visuales; también pide desactivar animaciones globalmente y comprobar que todo transiciona instantáneamente o muestra un estado estático — [HIG: Accessibility](https://develop.kde.org/hig/accessibility/).
- `Kirigami.Theme` expone `defaultFont`, `fixedWidthFont` y `smallFont`; el tamaño base se lee de `Theme.defaultFont.pointSize` — [Theme API](https://api.kde.org/qml-org-kde-kirigami-platform-theme.html), [Kirigami: Typography](https://develop.kde.org/docs/getting-started/kirigami/style-typography/).
- `PlasmaCore.Units.devicePixelRatio` se documenta como `logicalDotsPerInchX / 96`; en versiones antiguas de Kirigami, un comentario de `units.cpp` decía que en Plasma se basaba en la fuente y que la fuente escala con el sistema. **No pude verificar si ese comentario sigue vigente**, pero la discrepancia histórica existe — [Plasma QML API](https://develop.kde.org/docs/plasma/widget/plasma-qml-api/).
- Plasma 6.8 retira el inicio de sesiones X11 y pasa a Wayland por defecto; las apps KDE siguen soportando X11 — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).

### Inferences

- El modelo de fuentes de KDE es **role-based**: familia y tamaño por contexto, no una sola escala global. Fenix debería replicar roles (body, fixed, small, toolbar, menu, title, taskbar) y derivar tamaños relativos.
- No conviene implementar “font DPI” como mecanismo principal: duplica el escalado y rompe la relación 1 pt = 1/72 in. La vía correcta es escala por pantalla + fuentes en puntos + assets multi-escala.
- El test de accesibilidad “fuente 14” es un criterio concreto y verificable para el layout: a 14 pt no debe haber clipping ni solapamientos.
- La integración GTK ya no pasa por `GDK_SCALE`; si Fenix necesita coherencia con GTK, debe leer/escribir xsettingsd o el portal, no variables de entorno globales.

### Gaps

- No pude determinar si Plasma 6.8 conserva “Force fonts DPI” en el KCM o solo como clave legada; las fuentes oficiales y los reportes de usuarios se contradicen.
- No verifiqué el valor/ubicación exactos de `forceFontDPI` en Plasma 6.8 (`kdeglobals [General]` vs `kcmfonts`).
- No encontré la fórmula exacta con la que Kirigami calcula `gridUnit` a partir de la fuente, ni si cambia con `QT_SCALE_FACTOR`.
- No verifiqué el comportamiento de `QT_SCALE_FACTOR_ROUNDING_POLICY` en Qt 6.12 en Wayland (solo la nota de ArchWiki para X11/Qt5).

---

## 6. HIG, densidad, radios, elevación y motion; refresco 2025-2026

### Takeaway

La HIG de KDE es **token-based**, no una tabla de píxeles por control: `gridUnit` (18 px nominales), `smallSpacing`/`mediumSpacing`/`largeSpacing`, `cornerRadius` e `IconSizes`. La densidad real la impone Breeze con métricas fijas (checkbox 20, botón mínimo 80 px de ancho, tabs 30/34, scrollbar 21, slider 20). La elevación no tiene “niveles” formalizados: se resuelve con sombras, translucidez y blur del style/compositor. El cambio de rumbo documentado en 2026 es **Union** (alpha en 6.7, beta en 6.8): una fuente CSS única para QtWidgets y QtQuick, aún no por defecto, más pulido incremental de Breeze y fixes de escalado de iconos en KF 6.32.

### Cited Findings

- HIG, tabla de spacings/sizes: título→subtítulo `0`; grupo título/subtítulo→contenido `smallSpacing`; items relacionados o controls del mismo grupo `smallSpacing`; grupos de controls/texto `largeSpacing`; items de toolbar `mediumSpacing`; padding borde→vista frameless `0`; borde→resto `largeSpacing`; radio de esquinas `cornerRadius`; elementos de tamaño fijo `gridUnit` (18 px) multiplicado; iconos de menú/botones elevados `IconSizes.small`; toolbar/list items sin subtítulo `smallMedium`; list items con subtítulo `medium` — [HIG: Layout and navigation](https://develop.kde.org/hig/layout_and_nav/).
- HIG, layout: toolbar arriba en desktop y abajo en móvil; sidebar liderando el contenido; menubar sobre toolbar; tab bar sobre contenido en desktop y debajo en móvil; status bar solo en desktop; `Kirigami.GlobalDrawer` con `modal: false` para sidebar permanente; detectar tablet con `Kirigami.Settings.tabletMode` y móvil con `isMobile` — [HIG: Layout and navigation](https://develop.kde.org/hig/layout_and_nav/).
- HIG, menús: hamburger menu solo si hay ~15 items o menos; si hay más, menubar real; no poner “Quit”/“Minimize” en el hamburger — [HIG: Layout and navigation](https://develop.kde.org/hig/layout_and_nav/).
- Métricas reales de Breeze (ver Q1): `Frame_FrameRadius=5`, `CheckBox_Radius=4`, `CheckBox_Size=20`, `Button_MinWidth=80`, `Button_MarginWidth=6`, `TabBar_TabMinHeight=30`/`StaticTabMinHeight=34`, `ScrollBar_Extend=21`, `Slider_ControlThickness=20`, `ToolTip_FrameWidth=3`, `Splitter_SplitterWidth=1`, `ProgressBar_Thickness=6`, `Shadow_Overlap=2` — [breezemetrics.h](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezemetrics.h).
- Elevación: Breeze usa `ShadowHelper`/`FrameShadowFactory`/`MdiWindowShadowFactory` para sombras de ventanas/frames, `BlurHelper` para blur de menús/tooltips cuando hay alpha y `menuOpacity() < 100`, y `setTranslucentBackground()` para menús, tooltips y contenedores de combo — [breezestyle.cpp](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.cpp).
- Motion: `Kirigami.Units` ofrece `veryShortDuration`, `shortDuration`, `longDuration`, `veryLongDuration`; `humanMoment` se documenta como el “momento humano” y **no debe usarse como duración de animación**; `toolTipDelay` existe como token — [Units API](https://api.kde.org/qml-org-kde-kirigami-platform-units.html). `PlasmaCore.Units.humanMoment` fija ese valor en **2000 ms** — [Plasma QML API](https://develop.kde.org/docs/plasma/widget/plasma-qml-api/).
- `PlasmaCore.Units` fija 50/100/200/400 ms para veryShort/short/long/veryLong, escalados por Animation Speed — [Plasma QML API](https://develop.kde.org/docs/plasma/widget/plasma-qml-api/).
- Breeze respeta `animationsEnabled`/`animationsDuration`; `SH_Widget_Animation_Duration` devuelve 0 si están desactivadas — [breezestyle.cpp](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezestyle.cpp).
- En Qt 6.12, `[KDE] AnimationDurationFactor == 0` se mapea a `Qt::MotionPreference::ReducedMotion`; el platform theme lo expone y lo actualiza en runtime — [khintssettings.cpp](https://invent.kde.org/plasma/plasma-integration/-/blob/master/qt6/src/platformtheme/khintssettings.cpp).
- HIG: desactivar animaciones globalmente y verificar que todo transiciona instantáneamente o muestra un estado estático; evitar parpadeos salvo el cursor de texto — [HIG: Accessibility](https://develop.kde.org/hig/accessibility/).
- **Plasma 6.8** (2026-10-14, “30th Anniversary Edition”) introduce **Union beta**: estiliza Qt Quick y ahora también QtWidgets (Dolphin, Kate, Konsole); se prueba aplicando “Breeze (Union)” en Application Style; **no es el estilo por defecto** — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).
- Union nació como alpha en **Plasma 6.7** (“four months ago” respecto a 6.8) y en 6.8 llega a beta con soporte QtWidgets — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).
- Union usa CSS como fuente única: `style.css`, imports, imágenes relativas, `metadata.json`, paquete `.unionstyle`, `union-styletool` y `UNION_STYLE_NAME` para override por app — [Union: Working with Styles](https://api.kde.org/working-with-styles.html).
- El autor de Union reconoce “visual bugs and oddities” y que la CSS de Breeze está pensada para QtQuick, por lo que en QtWidgets puede verse rara; QtWidgets y QtQuick “likely never look the exact same” — [Akseli Lahtinen, 2026-08-28](https://akselmo.dev/posts/union-qtwidgets/).
- **KF 6.32** corrigió blur/pixelado y wiggle de iconos a escalas no enteras — [This Week in Plasma, 2026-11-07](https://blogs.kde.org/2026/11/07/this-week-in-plasma-widgets-widgets-widgets/).
- **Plasma 6.9** (en desarrollo a 2026-11-12) sigue puliendo widgets: tamaño inicial útil, animación de botones del Calculator al teclado, list views actualizadas, esquinas de paneles, System Monitor — [This Week in Plasma, 2026-11-07](https://blogs.kde.org/2026/11/07/this-week-in-plasma-widgets-widgets-widgets/).
- Plasma 6.8 añade reglas de ventana para poner sombra, outline y esquinas redondeadas a ventanas con **client-side decorations** que no las aportan (ej. Steam) — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).
- La filosofía de Breeze se describe como “sense of wonder and optimism”; no es un sistema de design tokens formal, sino una identidad visual mantenida por el Visual Design Group — [KDE Community Wiki: Breeze](https://community.kde.org/Get_Involved/Design/Breeze).

### Inferences

- KDE no tiene “compact/comfortable” ni una escala de elevación tipo Material: tiene **una densidad nominal derivada de `gridUnit`** y elevación por sombras/translucidez. Un theme de Fenix puede ofrecer densidades, pero para “parecer KDE” debe conservar 18 px de grid, checkbox 20, radios 4-5 y gaps 6/18.
- Los radios son deliberadamente pequeños y consistentes (5 px frames, 4 px checkbox, `cornerRadius` como token); no hay radios grandes estilo web.
- Motion es corto (100-200 ms), globalmente desactivable y con `ReducedMotion` a nivel Qt; no hay curvas públicas documentadas.
- Union es la evolución lógica: **una fuente CSS única** para widgets y QML. Para Fenix, un formato de tema tipo CSS con tokens y selectores por control es más futuro que un conjunto de constantes C++.
- El “refresco visual 2025-2026” no es un rediseño total de Breeze: es Union + pulido incremental + fixes de HiDPI. No encontré evidencia de un “Breeze 2” o cambio masivo de formas.

### Gaps

- La HIG no publica alturas explícitas de controles (botón, input, combo); solo da `gridUnit` y spacings. Las alturas reales hay que inferirlas de `breezemetrics.h` y del `sizeFromContents` de Breeze.
- No hay una escala oficial de elevación (niveles, blur radius, shadow offsets); solo helpers internos.
- No hay guía pública de curvas/easing; solo duraciones.
- No encontré un anuncio o blog de 2025 sobre un refresco visual de Breeze; el cambio grande documentado es Union en 2026.
- No verifiqué si Plasma 6.9 cambia métricas o radios respecto de 6.8.

---

## 7. Pain points e inconsistencias actuales

### Takeaway

Las inconsistencias vienen de la **arquitectura dual** (QStyle imperativo vs QQC2/Kirigami declarativo), del modelo Xcursor de tamaño nominal vs imagen, del escalado fraccionario y de la deuda de documentación/API. Union intenta resolver la dualidad, pero en 6.8 es beta y arrastra bugs visuales. Los problemas de cursores e iconos a escalas no enteras son los más visibles para el usuario; los de fuentes/DPI son los más confusos para el desarrollador.

### Cited Findings

- El autor de Union afirma que la documentación de QStyle “Does Not Exist”, que los nombres de la API son engañosos (`PM_MenuPanelWidth` no es el ancho del panel) y que `QStyleOption` puede faltar; describe el trabajo como ingeniería inversa y 9000 líneas de boilerplate — [Akseli Lahtinen, 2026-08-28](https://akselmo.dev/posts/union-qtwidgets/).
- El mismo autor dice que QtWidgets y QtQuick “likely never look the exact same” y que la CSS de Breeze está orientada a QtQuick, por lo que QtWidgets puede verse “odd” — [Akseli Lahtinen, 2026-08-28](https://akselmo.dev/posts/union-qtwidgets/).
- La página de colores de Kirigami dice “5 diferentes color sets” y enumera 6 (View, Window, Button, Selection, Tooltip, Complementary): inconsistencia documental — [Kirigami: Colors](https://develop.kde.org/docs/getting-started/kirigami/style-colors/).
- `PlasmaCore.Units` y `Kirigami.Units` no usan la misma lógica; la propia documentación lo advierte — [Plasma QML API](https://develop.kde.org/docs/plasma/widget/plasma-qml-api/).
- Cursores: bug metabug 459161; GTK4 4.16 cursores gigantes; GTK3 cursores más pequeños; la solución de Breeze solo cubre tamaño 24 y no se puede aplicar a temas de terceros sin SVG — [KDE Blog: Cursor Size Problems](https://blogs.kde.org/2024/10/09/cursor-size-problems-in-wayland-explained/), [KDE Bug 459161](https://bugs.kde.org/show_bug.cgi?id=459161).
- Plasma 6.0 dejó de exportar `XCURSOR_THEME`/`XCURSOR_SIZE`; apps Qt5 y apps de terceros que no leen el platform theme ni el portal pueden quedar con el cursor incorrecto; Flatpak GTK necesita `xdg-desktop-portal-gtk` — [KDE Blog: Cursor Size Problems](https://blogs.kde.org/2024/10/09/cursor-size-problems-in-wayland-explained/), [KDE Discuss: Qt5 apps wrong cursor](https://discuss.kde.org/t/qt5-apps-using-wrong-cursor-on-plasma-6-wayland/6850).
- Iconos a escalas no enteras: blur/pixelado y wiggle corregidos recién en **KF 6.32** (noviembre 2026), con bugs 522336/527335 y Kirigami MR 2225 — [This Week in Plasma, 2026-11-07](https://blogs.kde.org/2026/11/07/this-week-in-plasma-widgets-widgets-widgets/).
- Fuentes: la documentación oficial de Fonts está fechada en Plasma 5.20 y describe “Force fonts DPI”, mientras que reportes de usuarios dicen que Plasma 6 lo eliminó; hay conflicto y riesgo de doble escalado — [KDE Docs: Fonts](https://docs.kde.org/stable_kf6/en/plasma-workspace/kcontrol/fonts/index.html), [KDE Discuss](https://discuss.kde.org/t/return-dpi-resolution-adjustments-in-font-settings-support/11860).
- Breeze no ofrece densidad configurable: las métricas son constantes de C++ y no encontré una opción de densidad en la documentación ni en el KCM de Application Style — [breezemetrics.h](https://invent.kde.org/plasma/breeze/-/blob/master/kstyle/breezemetrics.h).
- Plasma 6.8 necesita **reglas de ventana** para dar sombra/outline/esquinas a ventanas CSD de terceros (Steam), señal de que la decoración no es consistente entre toolkits — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).
- Union beta tiene “visual bugs and oddities” y aún no es el estilo por defecto; se espera que apps QtWidgets se vean “casi” como Breeze, no idénticas — [Akseli Lahtinen, 2026-08-28](https://akselmo.dev/posts/union-qtwidgets/), [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).
- La HIG se declara a sí misma “not an ironclad law code” y en evolución; no es una especificación congelada — [KDE HIG](https://develop.kde.org/hig/).

### Inferences

- La inconsistencia más profunda es **arquitectónica**, no cosmética: QStyle pinta imperativamente y QQC2/Kirigami describen declarativamente; QQC2 Desktop Style es un adaptador, y Union es el primer intento de colapsarlas en una fuente única.
- Los problemas de cursores/iconos son consecuencia del **modelo de tamaño nominal de Xcursor** + escalado fraccionario del compositor; la solución de fondo es `cursor-shape-v1` + SVG/multi-size.
- La deuda documental (QStyle, Fonts KCM, color sets) tiene costo real: los desarrolladores copian patrones de Breeze por ingeniería inversa.
- Fenix puede evitar la mayoría de estos problemas si define desde el inicio: (a) un token source único, (b) assets multi-escala o vectoriales, (c) roles de fuente, (d) delegación del cursor al compositor en Wayland, (e) una API de iconos por nombre+rol.
- La ausencia de density modes en KDE es una **oportunidad de diferenciación** para un IDE como Fenix, siempre que la densidad “default” reproduzca la métrica KDE.

### Gaps

- No hay una encuesta cuantitativa de frecuencia de estas inconsistencias; la evidencia es cualitativa (blogs, bugs, foros).
- No encontré un documento oficial de KDE que reconozca y priorice estos pain points de forma agregada.
- No pude verificar el estado de Union en Plasma 6.9/6.10 ni si reemplazará a Breeze como default.
- No verifiqué si la retirada de X11 en Plasma 6.8 deja obsoletos los workarounds de `XCURSOR_*` o de `forceFontDPI` en 2026.

---


