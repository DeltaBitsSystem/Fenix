# Global Themes de KDE Plasma 6, window decorations e integración con toolkits no-KDE

Estado del arte a **2026-11-12**. Versión de referencia: **Plasma 6.8** (publicada el 2026-10-14, "30th Anniversary Edition") y rama `master` de los repositorios de KDE en la fecha de acceso. Todas las URLs se consultaron el **2026-11-12** salvo que se indique otra cosa.

Advertencia metodológica: buena parte del código citado proviene de `master`, que en noviembre de 2026 corresponde al desarrollo de la serie 6.9/6.10 y puede contener cambios no presentes en 6.8. Cuando ha sido posible se contrastó con la rama `Plasma/6.8` (por ejemplo, el archivo `defaults` de Breeze es idéntico en ambas). Los puntos no verificados contra una release se marcan explícitamente.

---

## ¿Cuál es el formato de un paquete Look-and-Feel (Global Theme), qué metadatos lleva y qué componentes puede aportar?

### Takeaway
Un Global Theme es un **paquete KPackage** de estructura `Plasma/LookAndFeel` con un `metadata.json` obligatorio y un archivo `contents/defaults` en formato KConfig que actúa como *tabla de mapeo* entre componentes y claves de configuración del sistema. No contiene los temas en sí: contiene **punteros** (nombres de esquema de color, de tema de iconos, de decoración, etc.) y, opcionalmente, artefactos propios (esquema de color, splash, layout de escritorio). Un paquete sin `contents/defaults` ni `contents/layouts` ni siquiera aparece en el KCM de Global Themes.

### Cited Findings

**Empaquetado y metadatos**

- En Plasma 6 todos los temas se manejan como `kpackage`: se exige un `manifest.json` con la clave `"KPackageStructure": "Plasma/LookAndFeel"`; sin ella el tema no aparece en "Global Themes" de System Settings — [Porting themes to Plasma 6](https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/).
- El mismo documento prohíbe los symlinks: "symlinks cannot be used to load a Plasma theme anymore", y fija las dos únicas ubicaciones válidas, `/usr/share/plasma/look-and-feel` y `~/.local/share/plasma/look-and-feel` — [Porting themes to Plasma 6](https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/).
- El `metadata.json` de Breeze (`org.kde.breeze.desktop`) declara `"KPackageStructure": "Plasma/LookAndFeel"`, un bloque `KPlugin` con `Id`, `Name`, `Description`, `Authors`, `License`, `Website`, `Keywords` (incluye `Desktop;Workspace;Appearance;Look and Feel;...`) y `"X-Plasma-APIVersion": "2"` — [metadata.json de Breeze](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/lookandfeel/org.kde.breeze/metadata.json).
- El `KPlugin.Id` coincide con el nombre del directorio del paquete (`org.kde.breeze.desktop`), que es también el identificador que se guarda en la configuración — [metadata.json de Breeze](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/lookandfeel/org.kde.breeze/metadata.json); [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- El KCM solo lista paquetes que aporten `defaults` o `layouts`: `availablePackages({u"defaults"_s, u"layouts"_s})` filtra por `pkg.filePath(component)` no vacío — [kcm.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/lookandfeel/kcm.cpp). Es decir, esos dos son los componentes mínimos para ser "instalable y visible"; todo lo demás es opcional.

**`contents/defaults`: el corazón del paquete**

- El archivo `contents/defaults` de Breeze 6.8, completo, es:

```ini
[kdeglobals][KDE]
widgetStyle=Breeze

[kdeglobals][General]
ColorScheme=BreezeLight

[kdeglobals][Icons]
Theme=breeze

[plasmarc][Theme]
name=default

[Wallpaper]
Image=Next

[kcminputrc][Mouse]
cursorTheme=breeze_cursors

[kwinrc][org.kde.kdecoration2]
library=org.kde.breeze
theme=Breeze

[ksplashrc][KSplash]
Theme=org.kde.breeze.desktop
```

  — [defaults de Breeze, rama Plasma/6.8](https://invent.kde.org/plasma/plasma-workspace/-/raw/Plasma/6.8/lookandfeel/org.kde.breeze/contents/defaults) (idéntico en `master`).
- La sintaxis es KConfig anidada: `[archivo][grupo]` o `[archivo][grupo][subgrupo]`, y el gestor la lee navegando la jerarquía de grupos (`KLookAndFeelManager::configValue` divide el path por `/` y desciende con `KConfigGroup(&cg, group)`) — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- El bloque `[Wallpaper] Image=Next` es la única entrada sin nombre de archivo `.rc`: es configuración de wallpaper leída por el shell, no una clave de `kdeglobals` ni de `kwinrc`. `Next` es el nombre del wallpaper por defecto de Breeze; no se verificó en código cómo lo traduce plasmashell (ver Gaps) — [defaults de Breeze](https://invent.kde.org/plasma/plasma-workspace/-/raw/Plasma/6.8/lookandfeel/org.kde.breeze/contents/defaults).

**Detección de componentes: la tabla real de `packageContents()`**

`KLookAndFeelManager::packageContents()` decide qué aporta un paquete leyendo exclusivamente `contents/defaults` y `contents/layoutdefaults`, más la presencia de ciertos archivos. Traducido a tabla:

| Componente (`ContentFlags`) | Se detecta si… |
|---|---|
| `Colors` | `kdeglobals/General/ColorScheme` no vacío **o** existe `contents/colors` |
| `WidgetStyle` | `kdeglobals/KDE/widgetStyle` |
| `Icons` | `kdeglobals/Icons/Theme` |
| `PlasmaTheme` | `plasmarc/Theme/name` |
| `Cursors` | `kcminputrc/Mouse/cursorTheme` |
| `Fonts` | alguna de `kdeglobals/General/{font,fixed,smallestReadableFont,toolBarFont,menuFont}` o `kdeglobals/WM/activeFont` |
| `WindowDecoration` | `kwinrc/org.kde.kdecoration2/{library,NoPlugin}` |
| `BorderSize` | `kwinrc/org.kde.kdecoration2/BorderSize` |
| `TitlebarLayout` | `layoutdefaults`: `kwinrc/org.kde.kdecoration2/{ButtonsOnLeft,ButtonsOnRight}` |
| `WindowPlacement` | `kwinrc/Windows/Placement` |
| `WindowSwitcher` | `kwinrc/WindowSwitcher/LayoutName` |
| `Wallpaper` | `[Wallpaper] Image` |
| `SplashScreen` | existe `contents/splash/` (`pkg.filePath("splashmainscript")`) |
| `DesktopLayout` | existe `contents/layouts/` |

  — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- El comentario del propio código deja un cabo suelto: "TODO: Currently managed together within the DesktopLayout content", referido a `WindowPlacement`/layout — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).

**Resto de componentes del paquete**

- `contents/layouts/org.kde.plasma.desktop-layout.js`: script de Plasma Scripting que recrea paneles y widgets; el gestor lo aplica vía D-Bus `org.kde.PlasmaShell.loadLookAndFeelDefaultLayout(packageId)` — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp); el script se documenta como "Panel Layout Template" en [Plasma themes and plugins](https://develop.kde.org/docs/plasma/).
- `contents/splash/`: pantalla de arranque QML; se instala en el paquete y se referencia con `ksplashrc [KSplash] Theme` — [defaults de Breeze](https://invent.kde.org/plasma/plasma-workspace/-/raw/Plasma/6.8/lookandfeel/org.kde.breeze/contents/defaults); [Plasma themes and plugins](https://develop.kde.org/docs/plasma/).
- `contents/previews/`: el KCM resuelve las miniaturas con `pkg.filePath("preview")` (miniatura de la lista) y `pkg.filePath("fullscreenpreview")` (vista previa a pantalla completa) — [kcm.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/lookandfeel/kcm.cpp).
- `contents/colors`: archivo `.colors` propio del paquete; si existe, se aplica con ese path en lugar de buscar el esquema por nombre (`package.filePath("colors")`) — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp). El KCM lo anuncia como "Plasma Style (and its Color Scheme)" — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/).
- `contents/layoutdefaults`: archivo KConfig adicional para ajustes de layout de KWin (`ButtonsOnLeft`, `ButtonsOnRight`, `BorderlessMaximizedWindows`); aparece en `master` y **no** está en el paquete Breeze de 6.8 — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp); [árbol del paquete Breeze 6.8](https://invent.kde.org/api/v4/projects/plasma%2Fplasma-workspace/repository/tree?path=lookandfeel/org.kde.breeze/contents&ref=Plasma%2F6.8).
- `contents/windowswitcher/WindowSwitcher.qml`: la documentación afirma que un Global Theme puede incluir el Task Switcher "like Breeze does" — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/). **Contradicción**: el árbol del paquete Breeze 6.8 solo contiene `defaults`, `layouts`, `previews` y `splash`; no hay `windowswitcher` — [árbol del paquete Breeze 6.8](https://invent.kde.org/api/v4/projects/plasma%2Fplasma-workspace/repository/tree?path=lookandfeel/org.kde.breeze/contents&ref=Plasma%2F6.8). Lo más probable es que la documentación esté desactualizada respecto a la migración a KPackage.
- `contents/lockscreen/LockScreen.qml`: la guía de porting describe ese path como el lugar de las lockscreens personalizadas de un tema — [Porting themes to Plasma 6](https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/). En la práctica, en Plasma 6.8 la lockscreen se carga desde un paquete **`Plasma/Shell`**, no desde el Look-and-Feel (ver sección de SDDM/lockscreen).
- Los Global Themes se distribuyen por la categoría 121 de KDE Store y se instalan en `~/.local/share/plasma/look-and-feel/` — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/).

**Overrides por componente**

- El KCM expone una máscara de componentes (`selectedContents`) que el usuario puede desmarcar; al aplicar, `m_lnf->save(package, m_selectedContents | BlendChanges)` — [kcm.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/lookandfeel/kcm.cpp).
- Por defecto se seleccionan los contenidos que el paquete aporta, **excepto** el layout: `if (m_themeContents & AppearanceSettings) resetContents &= ~LayoutSettings;` — es decir, cambiar de Global Theme no rearrastra el layout de escritorio salvo petición explícita — [kcm.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/lookandfeel/kcm.cpp).
- `plasma-apply-lookandfeel --apply` usa por defecto `AppearanceSettings | BlendChanges` y solo añade `LayoutSettings` con `--resetLayout`; `--keep-auto` evita desactivar el modo automático — [lnftool.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/lookandfeel/tool/lnftool.cpp).
- La ausencia de una clave en `defaults` **no** borra ni revierte el componente: simplemente ese flag no se activa y el componente queda intacto. El "override por componente" en KDE es, por tanto, de tipo *opt-in*: lo que el tema no declara, no se toca — inferencia directa de `packageContents()` y de `itemsToApply = packageContents(package) & applyMask` — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- "Save current theme" no copia archivos: crea un manifiesto con `KLookAndFeelManifest::snapshot()` y lo escribe en `~/.local/share/plasma/look-and-feel/<name>` — [kcm.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/lookandfeel/kcm.cpp).
- `plasma-apply-lookandfeel` acepta también una **ruta absoluta** a un paquete instalado y valida que sea realmente un LookAndFeel comparando `p.metadata().pluginId()` con el path pedido — [lnftool.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/lookandfeel/tool/lnftool.cpp).

### Inferences
- El diseño de KDE separa **identidad** (nombres de tema, que apuntan a otros paquetes) de **contenido** (arte incluido). Eso permite que un Global Theme sea un manifiesto de 10 líneas, pero también es la raíz del "per-component drift": si el tema referenciado se actualiza o desaparece, el Global Theme queda apuntando a la nada sin fallar de forma visible.
- El par `defaults` + `layoutdefaults` funciona como una capa de *theme defaults* paralela a la configuración del usuario, lo que hace que el "tema aplicado" no sea un estado explícito completo sino un conjunto de claves ausentes que resuelven a defaults. Es elegante para cambiar de tema y frágil para auditar qué está aplicado.
- La regla "solo se lista si tiene `defaults` o `layouts`" convierte `defaults` en el requisito de facto, aunque la documentación pública no lo diga.

### Gaps
- No encontré documentación oficial que enumere exhaustivamente todos los paths de `contents/` para `Plasma/LookAndFeel` en Plasma 6; la lista anterior se reconstruyó desde código (KCM, `KLookAndFeelManager`), el árbol de Breeze 6.8 y documentación dispersa. La estructura KPackage completa (fichero de definición de estructura) no se localizó en el tiempo disponible.
- No pude verificar si `contents/layoutdefaults` está presente en alguna release publicada (6.7/6.8) o si es exclusivo de `master`.
- No hay documentación pública sobre el formato exacto esperado por `KLookAndFeelManifest` (el manifiesto que genera "Save current theme"); solo se observó su uso.

---

## ¿Cómo se aplica técnicamente un Global Theme y qué pasa si algo falla?

### Takeaway
La aplicación no escribe los valores del tema en la configuración del usuario: escribe esos valores en `~/.config/kdedefaults/<archivo>` y luego **borra** la clave correspondiente de la configuración viva (`revertToDefault`). El estado "tema aplicado" es, literalmente, un conjunto de claves ausentes que resuelven al default. Los fallos son en su mayoría silenciosos: cada setter retorna sin hacer nada si el valor está vacío o si el recurso no existe.

### Cited Findings

**El mecanismo `kdedefaults`**

- `writeNewDefaults()` escribe en `KConfig(QStandardPaths::GenericConfigLocation + "/kdedefaults/" + filename, KConfig::SimpleConfig)` y, solo en modo `Apply`, ejecuta `group.revertToDefault(key)` sobre el archivo real — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- Existe un modo alternativo, `KLookAndFeelManager::Mode::Defaults`, que "only set[s] up the options of the look and feel theme as new defaults without changing any active setting" — [klookandfeelmanager.h](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.h).
- Al terminar, se escribe el id del paquete en `~/.config/kdedefaults/package` (texto plano) — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- El tema activo se registra en `kdeglobals [KDE] LookAndFeelPackage` (default `org.kde.breeze.desktop`), junto a `DefaultLightLookAndFeel`, `DefaultDarkLookAndFeel`, `AutomaticLookAndFeel`, `AutomaticLookAndFeelOnIdle` y `AutomaticLookAndFeelIdleInterval` — [lookandfeelsettings.kcfg](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/lookandfeel/lookandfeelsettings.kcfg).
- `kde-gtk-config` reacciona a `kdeglobals [KDE] LookAndFeelPackage` ejecutando `applyAllSettings()`, con el comentario "update all settings, since global theme can include most of them" — [gtkconfig.cpp](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/kded/gtkconfig.cpp).

**Escrituras por componente (archivo, grupo, clave)**

| Componente | Destino |
|---|---|
| Widget style | `kdeglobals [KDE] widgetStyle` |
| Color scheme | `kdeglobals [General] ColorScheme` + volcado completo del esquema en `kdeglobals` |
| Iconos | `kdeglobals [Icons] Theme` |
| Fuentes | `kdeglobals [General] font|fixed|smallestReadableFont|toolBarFont|menuFont`; `kdeglobals [WM] activeFont` |
| Plasma Style | `plasmarc [Theme] name` |
| Cursores | `kcminputrc [Mouse] cursorTheme` |
| Window decoration | `kwinrc [org.kde.kdecoration2] library|theme|NoPlugin` |
| Botones | `kwinrc [org.kde.kdecoration2] ButtonsOnLeft|ButtonsOnRight` |
| Borde | `kwinrc [org.kde.kdecoration2] BorderSize` |
| Maximizado sin borde | `kwinrc [Windows] BorderlessMaximizedWindows` |
| Placement | `kwinrc [Windows] Placement` |
| Window switcher | `kwinrc [TabBox] LayoutName` |
| Splash | `ksplashrc [KSplash] Theme` + `Engine=KSplashQML` |

  — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp). Nótese la asimetría: el flag se llama `WindowSwitcher` pero la clave real está en `[TabBox] LayoutName`, mientras que la detección lee `kwinrc/WindowSwitcher/LayoutName` — una inconsistencia real del código, no un error de esta nota.

**Notificaciones en caliente**

- Colores y estilo: `notifyKcmChange(GlobalChangeType::PaletteChanged/StyleChanged)`; iconos: `KIconLoader::emitChange()` para todos los grupos; cursores: `CursorChanged` — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- Fuentes: señal D-Bus `org.kde.KDEPlatformTheme.refreshFonts` en `/KDEPlatformTheme` — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp); el portal la reenvía como cambio de `org.kde.kdeglobals.General.font` — [settings.cpp de xdg-desktop-portal-kde](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- KWin: una única señal `org.kde.KWin.reloadConfig` en `/KWin` si cambió algo de `KWinSettings` (switcher, decoración, placement, botones, borde) — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- Layout: D-Bus a `org.kde.plasmashell` `/PlasmaShell` `loadLookAndFeelDefaultLayout(packageId)` — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- Animación: antes de cambiar colores, se llama a `org.kde.KWin.BlendChanges.start` con 800 ms y **bloqueante**, "so that we ensure Kwin has processed the animation start event before we potentially trigger client side changes" — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp). El comentario del enum dice "this blocks for 300ms", lo que contradice el valor 800 enviado: documentación interna desactualizada — [klookandfeelmanager.h](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.h).

**Fallos y fallbacks**

- `setWidgetStyle` valida el estilo con `QStyleFactory::create(style)` y **retorna en silencio** si no está instalado: "Some global themes use styles that may not be installed" — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- Los colores tienen tres caminos: (1) `contents/colors` + nombre; (2) `contents/colors` sin nombre, usando el nombre del paquete; (3) sin archivo, resolviendo el nombre a un `.colors` por heurística de sufijo de filename. Si no se encuentra, no se aplica nada (`if (!path.isEmpty())`) — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- La resolución por nombre es explícitamente heurística: "the scheme theme name is an heuristic, there is no plugin metadata whatsoever. is based on the file name stripped from weird characters or the eventual id- prefix store.kde.org puts" — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- `NoPlugin` se escribe siempre (`true`/`false`) junto con `library` y `theme`, de modo que un tema puede declarar "sin decoración de servidor" — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- El comentario de `plasma-apply-lookandfeel` reconoce que `package.isValid()` no sirve como validación: "can't use package.isValid as lnf packages always fallback, even when not existing" — [lnftool.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/lookandfeel/tool/lnftool.cpp).
- `remove()` intenta borrar dependencias (estilo `.themerc`, `.colors`, directorio de desktoptheme, wallpaper y paquetes de window switcher) y luego el paquete completo — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- El KCM comprueba primero si Plasma está bloqueado por kiosk (`org.kde.PlasmaShell.immutable` por D-Bus) — [kcm.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/kcms/lookandfeel/kcm.cpp).

### Inferences
- El modelo de aplicación es **transaccional solo a medias**: no hay rollback. Si el estilo no existe, ese componente se omite y el resto se aplica; el usuario queda con un híbrido sin aviso. La única señal es visual.
- Como el valor vive en `kdedefaults`, un `kwriteconfig6` posterior del usuario gana (escribe en el archivo real), pero cualquier `revertToDefault` posterior lo vuelve a perder. Esto explica la sensación de "el tema se come mis ajustes" y, en sentido inverso, de "mis ajustes se pierden al cambiar de tema".
- La animación bloqueante de 800 ms en el bus es un cuello de golpe real para un cambio de tema completo; cualquier reimplementación debería usar un modelo asíncrono con estado "aplicando".

### Gaps
- No se encontró documentación oficial del orden exacto de aplicación dentro de `save()` más allá de la lectura del código; el orden observado es: BlendChanges → layout → layoutdefaults → defaults (estilo, colores, iconos, plasma theme, cursores, switcher, placement, decoración, fuentes, borde, splash) → `kdedefaults/package` → reload de KWin.
- No hay información pública sobre qué ocurre si `kdedefaults/` es de solo lectura o el disco está lleno; el código no comprueba errores de escritura.

---

## ¿Cómo funcionan las window decorations de KWin en Plasma 6 (KDecoration3, Aurorae, Breeze, Wayland/X11)?

### Takeaway
KWin soporta dos familias: plugins C++ contra **KDecoration3** (Breeze es el de referencia) y el motor **Aurorae** basado en SVG/QML. La configuración vive en `kwinrc [org.kde.kdecoration2]` y el tamaño de borde se delega al plugin cuando `BorderSizeAuto=true`. El radio de esquina y la sombra no son ajustes de KWin: están dibujados en el SVG (Aurorae) o en el código del plugin (Breeze).

### Cited Findings

**KDecoration3**

- KDecoration3 se describe como "Plugin based library to create window decorations", con API pública (`Decoration`, `DecorationButton`, `DecorationSettings`, `DecorationShadow`, `DecoratedWindow`) y una API privada para el backend (el window manager) — [KDecoration3 API](https://api.kde.org/legacy/plasma/kdecoration/html/index.html).
- Se consume con `find_package(KDecoration3)` y `target_link_libraries(yourapp KDecoration3::KDecoration)`; el repositorio es `plasma/kdecoration` — [KDecoration3 API](https://api.kde.org/legacy/plasma/kdecoration/html/index.html).
- La página de Aurorae sigue enlazando la "KDecoration2 API" para decoraciones en C++ — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/). Es documentación desactualizada: el código de KWin 6 incluye `<KDecoration3/DecorationSettings>` y usa el namespace `KDecoration3` — [settings.cpp de KWin](https://invent.kde.org/plasma/kwin/-/raw/master/src/decorations/settings.cpp).
- KWin implementa el lado servidor de la API con `DecorationSettingsPrivateV2` y expone `DecorationSettings` a los plugins — [settings.cpp de KWin](https://invent.kde.org/plasma/kwin/-/raw/master/src/decorations/settings.cpp).

**Claves de configuración**

- Grupo `[org.kde.kdecoration2]` en `kwinrc`. Claves leídas por KWin: `ButtonsOnLeft`, `ButtonsOnRight`, `CloseOnDoubleClickOnMenu`, `AlwaysShowExcludeFromCapture`, `BorderSizeAuto`, `BorderSize` — [settings.cpp de KWin](https://invent.kde.org/plasma/kwin/-/raw/master/src/decorations/settings.cpp).
- Botones por defecto: izquierda `Menu, OnAllDesktops, ExcludeFromCapture` (letras `M S E`), derecha `ContextHelp, Minimize, Maximize, Close` (`H I A X`) — [settings.cpp de KWin](https://invent.kde.org/plasma/kwin/-/raw/master/src/decorations/settings.cpp).
- Mapa de letras a `DecorationButtonType`: `M` Menu, `N` ApplicationMenu, `S` OnAllDesktops, `H` ContextHelp, `I` Minimize, `A` Maximize, `X` Close, `F` KeepAbove, `B` KeepBelow, `E` ExcludeFromCapture, `_` Spacer — [settings.cpp de KWin](https://invent.kde.org/plasma/kwin/-/raw/master/src/decorations/settings.cpp).
- Valores válidos de `BorderSize`: `None`, `NoSides`, `Tiny`, `Normal`, `Large`, `VeryLarge`, `Huge`, `VeryHuge`, `Oversized`; cualquier otro valor se interpreta como `Normal` — [settings.cpp de KWin](https://invent.kde.org/plasma/kwin/-/raw/master/src/decorations/settings.cpp).
- `BorderSizeAuto` (default `true`) ignora `BorderSize` y usa `recommendedBorderSize()` del plugin; si el plugin no da uno válido, cae a `Normal` — [settings.cpp de KWin](https://invent.kde.org/plasma/kwin/-/raw/master/src/decorations/settings.cpp).
- El Look-and-Feel escribe `library`, `theme` y `NoPlugin` (además de `BorderSize` y botones si el tema los declara) — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).

**Aurorae (SVG/QML)**

- Estructura: una carpeta con `metadata.desktop`, `<Nombre>rc`, `decoration.svg` y un SVG por botón (`close.svg`, `maximize.svg`, `minimize.svg`, ...) — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/).
- `decoration.svg` usa IDs con sufijo de lado (`left`, `right`, `top`, `bottom`, `topleft`, `topright`, `bottomleft`, `bottomright`, `center`) y prefijos de estado (`decoration-inactive`, `decoration-opaque`, `decoration-opaque-inactive`, `decoration-maximized`, `mask` para blur, `innerborder`/`innerborder-inactive`) — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/).
- Si un botón no tiene SVG, el motor **no incluye** el botón: "There is no fallback to a default theme" — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/).
- Estados de botón: `active`, `inactive`, `hover`, `hover-inactive`, `pressed`, `pressed-inactive`, `deactivated`, `deactivated-inactive`; `active` es el fallback universal — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/).
- `[General]` del `.rc`: `TitleAlignment`, `TitleVerticalAlignment`, `Animation`, `ActiveTextColor`, `InactiveTextColor` (por defecto `0,0,0,255`), `UseTextShadow`, `ActiveTextShadowColor`, `InactiveTextShadowColor`, `TextShadowOffsetX/Y`, `HaloActive`, `HaloInactive`, `LeftButtons` (default `MS`), `RightButtons` (default `HIAX`), `Shadow` (default `true`), `DecorationPositon` — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/). Nótese la errata `DecorationPositon` en la documentación y en el formato real.
- `[Layout]`: `BorderLeft/Right/Bottom/Top`, `TitleEdge*`, `TitleEdge*Maximized`, `TitleBorder*`, `TitleHeight` (20), `ButtonWidth` (20) y variantes por acción, `ButtonHeight` (20), `ButtonSpacing` (5), `ButtonMarginTop`, `ExplicitButtonSpacer` (10), y `Padding*` para sombras — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/).
- Las sombras de Aurorae son, por tanto, **padding del SVG** con `Shadow=true`; no hay una clave de "shadow radius" en KWin — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/).
- Los colores del título pueden fijarse en el `.rc` o tomarse del esquema de color del sistema ("make use of colors from the system color scheme") — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/).
- Ubicaciones: `/usr/share/aurorae/themes/` y `~/.local/share/aurorae/themes/` — [Aurorae window decorations](https://develop.kde.org/docs/plasma/aurorae/); la documentación general dice que la carpeta de sistema "usually empty" — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/).

**Breeze y CSD**

- Breeze es una decoración C++ que implementa la API de KDecoration (la doc la describe como "C++ plugin implementing the KDecoration2 API", de nuevo desactualizado) — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/).
- Plasma 6.8 añadió "window rules that add desktop shadows, outlines, and rounded corners to client-side-decorated windows that can't provide these visual niceties themselves", con una regla incluida para Steam — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/). Es la primera vez que KWin puede "decorar" ventanas CSD sin dibujarles un frame completo.
- Plasma 6.8 inicia la retirada del soporte para **arrancar** sesiones X11 ("support for starting X11 sessions in Plasma is being retired"), manteniendo XWayland para apps X11 — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).

### Inferences
- El "radio de esquina" no es una propiedad del tema a nivel de sistema: es arte. Un tema que quiera esquinas de 8 px debe redibujar el SVG (Aurorae) o recompilar/parametrizar el plugin (Breeze). Para Fenix, esto sugiere separar "geometría del frame" (parámetros) de "arte del frame" (assets), o se hereda el problema de KDE.
- `NoPlugin=true` es el único mecanismo declarativo para decir "esta configuración no pone frame de servidor"; no existe un equivalente para "usa CSD pero con sombra del servidor" hasta las window rules de 6.8.
- El desfase documental (KDecoration2 vs 3, `contents/windowswitcher` inexistente, `DecorationPositon`) indica que el ecosistema de theming se mantiene por código y no por especificación; cualquier diseño equivalente en Fenix debería publicar un esquema versionado y validable.

### Gaps
- No se localizó una especificación pública del `metadata.json` de un plugin de decoración KDecoration3 (service types, claves requeridas). El `metadata.json` de Breeze no está en la ruta esperada (`breeze/kdecoration/metadata.json` devuelve 404) y no se localizó en el tiempo disponible.
- No hay cifras oficiales de cuántas decoraciones de terceros siguen siendo Aurorae vs plugins C++; KDE Store solo muestra categorías y tags — [KDE Store, Plasma Window Decorations](https://store.kde.org/browse/cat/114/).
- No se verificó el comportamiento exacto de `NoPlugin` en Wayland con clientes que no implementan CSD (si KWin deja la ventana sin frame o aplica un fallback).

---

## ¿Cómo sincroniza `kde-gtk-config` colores, fuentes, iconos y cursores a GTK 2/3/4 y Flatpak?

### Takeaway
`kde-gtk-config` es un módulo KDED (`org.kde.GtkConfig`) que observa `kdeglobals`, `kwinrc`, `kcminputrc` y `breezerc`, y escribe en tres canales: XSettings (X11), GSettings (Wayland) y archivos `settings.ini`/`.gtkrc-2.0`. Los **colores** solo se sincronizan de verdad para el tema Breeze GTK, mediante CSS inyectado; el resto de temas GTK recibe como mucho la preferencia claro/oscuro.

### Cited Findings

- El daemon corre en background y es "a core of the whole ecosystem"; vigila archivos de configuración de Plasma y aplica los cambios a GTK — [README de kde-gtk-config](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/README.md).
- Sincroniza: fuente de UI, tema de iconos, cursor y tamaño, iconos en botones, iconos en menús, estilo de toolbar, comportamiento de scrollbar, preferencia de tema oscuro, orden de botones de decoración (todos los temas GTK) y apariencia de estos (solo Breeze GTK), animaciones y esquema de color (solo Breeze GTK) — [README de kde-gtk-config](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/README.md).
- Canales: en X11 usa principalmente `xsettingsd`, más `settings.ini` y `.gtkrc-2.0` para lo que XSettings no cubre; en Wayland usa GSettings — [README de kde-gtk-config](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/README.md).
- Escribe `~/.config/gtk-3.0/settings.ini` y `~/.config/gtk-4.0/settings.ini`, grupo `[Settings]`, con `KConfig` y `KConfig::NoGlobals` — [settings_ini.cpp](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/kded/config_editor/settings_ini.cpp).
- El daemon se registra en D-Bus como `org.kde.GtkConfig` en `/GtkConfig` y exporta slots scriptables — [gtkconfig.cpp](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/kded/gtkconfig.cpp).
- En Wayland, si `GTK_USE_PORTAL != "1"`, arranca un `GSDManager` (gestor de settings daemon de GNOME) — [gtkconfig.cpp](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/kded/gtkconfig.cpp). Es un detalle poco conocido: sin portal, KDE necesita un puente tipo gsd para que GTK4/libadwaita reaccione.
- Colores: `setColors()` añade el módulo `colorreload-gtk-module`, espera 200 ms ("modulesChanged signal will take some time to reach a GTK app") y luego `CustomCssEditor::setColors(colors)` — [gtkconfig.cpp](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/kded/gtkconfig.cpp).
- Preferencia oscura: escribe `gtk-application-prefer-dark-theme` en `settings.ini` y el enum `org.gnome.desktop.interface color-scheme` con `1` (prefer dark) o `2` (prefer light) — [gtkconfig.cpp](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/kded/gtkconfig.cpp).
- Decoración: solo si `gtkTheme() == "Breeze"` inyecta imágenes de botones vía `CustomCssEditor::setCustomClientSideDecorations`; en cualquier otro caso las desactiva — [gtkconfig.cpp](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/kded/gtkconfig.cpp).
- Orden de botones: `org.gnome.desktop.wm.preferences button-layout` + `settings.ini gtk-decoration-layout` — [gtkconfig.cpp](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/kded/gtkconfig.cpp).
- Disparadores: cambios en `kdeglobals [General] ColorScheme` o `AccentColor` reejecutan colores, preferencia oscura y apariencia de decoración; cambios en `kwinrc [org.kde.kdecoration2] theme` reejecutan la apariencia de decoración — [gtkconfig.cpp](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/kded/gtkconfig.cpp).
- `frameContrast` en `kdeglobals [KDE]` también reejecuta colores — [gtkconfig.cpp](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/kded/gtkconfig.cpp).

### Inferences
- La sincronización es **por evento y por archivo**, no por un bus de temas: cada KCM escribe su config y el daemon reacciona. Eso hace que cualquier escritura fuera de los archivos vigilados (por ejemplo, un tema aplicado por script que no toque `kdeglobals`) no propague nada a GTK.
- El hecho de que solo Breeze GTK reciba colores convierte al "Global Theme completo" en algo dependiente de qué tema GTK esté seleccionado: un Global Theme que no sea Breeze deja a GTK con colores ajenos.
- El retardo de 200 ms y el `GSDManager` son parches de sincronización; confirman que no existe un protocolo de "tema del sistema" que GTK consuma de forma nativa.

### Gaps
- No se verificó qué archivos escribe exactamente `CustomCssEditor` (se infiere `~/.config/gtk-3.0/colors.css` y `gtk.css` por la documentación general, que menciona `~/.config/gtk-3.0/colors.css` — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/), pero no se leyó el .cpp).
- No hay datos oficiales sobre tasas de fallo de sincronización; solo reportes de usuario.

---

## ¿Cómo adoptan el tema las apps no-KDE (Qt, GTK, Electron, Flatpak) y dónde están los huecos?

### Takeaway
Qt nativo lo resuelve con el platform theme `plasma-integration` leyendo `kdeglobals`; GTK lo resuelve con archivos y GSettings; Electron/Chromium y Flatpak dependen de una mezcla de ambos más el **Settings portal** de xdg-desktop-portal-kde, que expone `org.freedesktop.appearance` (`color-scheme`, `accent-color`, `reduced-motion`) derivado de la **paleta Qt en memoria**, no de la configuración.

### Cited Findings

- El portal implementa `org.freedesktop.appearance` con `color-scheme`, `accent-color` y `reduced-motion`; `color-scheme` se calcula con `qGray(palette.window().color().rgb())`: si el gris < 192 → `1` (prefer dark), si no → `2` (prefer light) — [settings.cpp de xdg-desktop-portal-kde](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- `accent-color` se toma de `qGuiApp->palette().highlight().color()` y se devuelve como estructura `(ddd)` con componentes 0-1 — [settings.cpp de xdg-desktop-portal-kde](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- `reduced-motion` se deriva de `kdeglobals [KDE] AnimationDurationFactor == 0` — [settings.cpp de xdg-desktop-portal-kde](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- El portal expone además `org.kde.kdeglobals.*`: reproduce todos los grupos de `kdeglobals` con prefijo `org.kde.kdeglobals.` (por ejemplo `org.kde.kdeglobals.General`, `org.kde.kdeglobals.Icons`) — [settings.cpp de xdg-desktop-portal-kde](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- Traduce señales de KDE a cambios de portal: `PaletteChanged` → `General.ColorScheme`, `StyleChanged` → `KDE.widgetStyle`, `IconChanged` → `Icons.Theme`, `ToolbarStyleChanged` → `Toolbar style.ToolButtonStyle`, `FontChanged` → `General.font` — [settings.cpp de xdg-desktop-portal-kde](https://invent.kde.org/plasma/xdg-desktop-portal-kde/-/raw/master/src/settings.cpp).
- Plasma 6.7 incluyó un **alpha** del sistema de theming "Union" para Qt Quick; 6.8 incluye una **beta** que además estiliza Qt Widgets (Dolphin, Kate, Konsole), descrito como "a single source of truth for styling all of KDE's products, and more". Se prueba aplicando "Breeze (Union)" en Application Style y reiniciando apps — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).
- Los Union Styles son directorios con `metadata.json` y `contents/`; los estilos basados en CSS llevan `contents/css/style.css` como entry point, y se empaquetan como `.tar.gz` con extensión `.unionstyle`. Existe `union-styletool` (`create`, `install`, `uninstall`, `update`, `package`, `list`, `inspect`) y la variable `UNION_STYLE_NAME=<style id>` para forzar un estilo por app — [Working with Styles and Style Packages](https://api.kde.org/working-with-styles.html).
- Estado declarado por KDE: Union "is not quite ready to be used by default" en 6.8 — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).

### Inferences
- El portal es el único contrato **estable y multiplataforma** que KDE ofrece a apps de terceros; todo lo demás (kdeglobals, gtk.css, xsettingsd) es específico de toolkit. Un sistema de temas para Fenix debería exponer un contrato tipo portal y tratar los archivos como implementación interna.
- Que `color-scheme` se derive de la luminancia de la paleta y no de `ColorScheme` explica la clase de bug "tengo tema oscuro pero una app cree que es claro": basta con que la paleta Qt no se haya recargado.
- Electron y Flatpak no aparecen en ninguna ruta de código de KDE: su integración es indirecta (portal + GTK settings + variables de entorno), y por eso es donde más se reportan inconsistencias.

### Gaps
- No se encontró documentación oficial de KDE sobre integración de Electron/Chromium más allá de la existencia de `GTK_USE_PORTAL`; no hay guía mantenida.
- No se localizó una lista oficial de "lo que no sincroniza" en `kde-gtk-config`; el README solo enumera lo que sí hace.
- No hay datos públicos de cuántas apps Flatpak consumen `org.freedesktop.appearance` en la práctica.
- No se verificó el estado de Union en `master` a noviembre de 2026 (¿sigue en beta? ¿previsto para 6.9/7.0?). La única fuente es la nota de 6.8.

---

## ¿Qué papel juegan SDDM, splash screen, lock screen y wallpaper en el "tema completo"?

### Takeaway
Solo el splash y el wallpaper forman parte del Global Theme de forma nativa. SDDM es un KCM aparte con su propio formato de tema, y la lock screen se carga desde el paquete **`Plasma/Shell`**, no desde el Look-and-Feel: un Global Theme de Plasma 6 no puede vestir el login ni, en la práctica, la pantalla de bloqueo.

### Cited Findings

- Splash: el paquete aporta `contents/splash/` y el `defaults` fija `ksplashrc [KSplash] Theme`; el gestor además fuerza `Engine=KSplashQML`. Si el tema no declara `Theme`, se usa el `packageId` como nombre del splash — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).
- El splash se documenta como QML con PNG/SVG/GIF en `/usr/share/plasma/lookandfeel/<theme>/contents/splash/` — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/).
- SDDM: los temas viven en `/usr/share/sddm/themes/`, con el ejemplo Breeze en `plasma-desktop/sddm-theme`; se prueba con `sddm-greeter --test-mode --theme ...`. La propia documentación advierte: "Despite the visual similarity of their Breeze themes, SDDM is not the lock screen" — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/).
- SDDM se documenta como componente de theming **aparte**, con su propia ubicación, su propio formato y su propio flujo de prueba; no forma parte del paquete Look-and-Feel — [Plasma themes and plugins](https://develop.kde.org/docs/plasma/). En System Settings aparece como una página propia ("Login Screen (SDDM)") dentro de Colors & Themes; esta nota no verificó el código de ese KCM.
- Lock screen: el greeter de `kscreenlocker` carga un paquete `Plasma/Shell` (`KPackage::PackageLoader::loadPackage("Plasma/Shell")`), toma `lockscreenmainscript` de él y, si el QML falla, cae a `qrc:/fallbacktheme/LockScreen.qml` para "not lock the user out of the system" — [greeterapp.cpp](https://invent.kde.org/plasma/kscreenlocker/-/raw/master/greeter/greeterapp.cpp).
- Ese paquete `Plasma/Shell` es `org.kde.plasma.desktop`, cuyo `contents/lockscreen/` está en el repositorio `plasma-desktop` (`desktoppackage/contents/lockscreen`) — [árbol de desktoppackage](https://invent.kde.org/api/v4/projects/plasma%2Fplasma-desktop/repository/tree?path=desktoppackage/contents&ref=master).
- El fondo de la lock screen es independiente: se carga un paquete `Plasma/Wallpaper` según `wallpaperPluginId()` de la configuración del greeter, con su propio `KConfigPropertyMap` bajo `[Greeter][Wallpaper][<plugin>]` — [greeterapp.cpp](https://invent.kde.org/plasma/kscreenlocker/-/raw/master/greeter/greeterapp.cpp).
- El greeter valida la API del paquete: exige `X-Plasma-APIVersion >= 2` y, si no, cae a `org.kde.plasma.desktop` — [greeterapp.cpp](https://invent.kde.org/plasma/kscreenlocker/-/raw/master/greeter/greeterapp.cpp).
- Wallpaper: Breeze declara `[Wallpaper] Image=Next` en `defaults`; el gestor tiene un flag `Wallpaper` y una ruta de borrado (`~/.local/share/wallpapers/<image>`), pero **no** hay un setter de wallpaper en `KLookAndFeelManager`: el fondo se aplica a través del layout de escritorio y de la configuración del containment — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp); [defaults de Breeze](https://invent.kde.org/plasma/plasma-workspace/-/raw/Plasma/6.8/lookandfeel/org.kde.breeze/contents/defaults).
- Un Global Theme puede declarar `BorderlessMaximizedWindows`, y si no lo declara el gestor escribe `false` explícitamente "to prevent issues" — [klookandfeelmanager.cpp](https://invent.kde.org/plasma/plasma-workspace/-/raw/master/libklookandfeel/klookandfeelmanager.cpp).

### Inferences
- El "tema completo" de KDE es completo **dentro de la sesión**, no en la pantalla de login. Para Fenix, si el objetivo es coherencia de extremo a extremo, el login es el primer sitio donde el modelo se rompe.
- La lockscreen pasó de ser parte del Look-and-Feel (documentación de Plasma 5/porting) a ser parte del shell (código de Plasma 6). Es un caso claro de deriva entre documentación y arquitectura.
- El wallpaper se aplica por una vía distinta (layout/containment) que el resto de componentes, lo que explica que sea el componente que más se "pierde" al cambiar de tema y el que más depende del script de layout.

### Gaps
- No se encontró confirmación oficial de que un Global Theme de Plasma 6 pueda seguir aportando `contents/lockscreen` y ser usado; la guía de porting lo sugiere, pero el greeter de 6.8 carga desde `Plasma/Shell`. No se pudo determinar si existe una ruta de compatibilidad.
- No se verificó si el KCM de SDDM consume algún campo del Global Theme (por ejemplo, un `contents/sddm/`); no hay evidencia de ello en el código revisado.
- No se localizó el punto exacto del código de plasmashell que traduce `[Wallpaper] Image=` a la configuración del containment.

---

## ¿Cuáles son los pain points actuales de los Global Themes en Plasma 6?

### Takeaway
Los problemas se agrupan en cuatro familias: (1) roturas de compatibilidad Plasma 5 → 6 por el cambio a KPackage y los renombrados de QML; (2) temas de terceros que son un agregado de descargas independientes y dejan residuos; (3) aplicación parcial silenciosa que produce estados híbridos; (4) fragmentación de mecanismos (SDDM, lockscreen, GTK, Union) que impide que "un tema" sea realmente uno.

### Cited Findings

- La guía de porting enumera las roturas de Plasma 6: manifiesto obligatorio, prohibición de symlinks, renombrados de imports (`QtGraphicalEffects` → `Qt5Compat.GraphicalEffects`, `PlasmaCore.DataSource` → `org.kde.plasma.plasma5support.DataSource`), cambios en la API del `authenticator` de la lockscreen (`onPrompt` → `onPromptChanged`, `tryUnlock()` → `startAuthenticating()`) y renombrados de KWin (`KWin.WindowThumbnailItem` → `KWin.WindowThumbnail`) — [Porting themes to Plasma 6](https://develop.kde.org/docs/plasma/theme/theme-porting-to-plasma6/).
- Usuarios reportan que "Saving custom global theme is broken" en Plasma 6.7: el esquema de color no se guarda al crear un tema propio, y al volver desde otro Global Theme "colour scheme from my previous theme remained" (hilo de junio de 2026) — [KDE Discuss, tema 47929](https://discuss.kde.org/t/47929.json).
- Hilos de soporte describen los temas de terceros como "often broken since plasma 5 to plasma 6 transition" y "notorious for not fully deleting themselves when uninstalled" — [KDE Discuss, búsqueda "global theme broken"](https://discuss.kde.org/search.json?q=global%20theme%20broken).
- La instalación de un tema desde la Store se describe como una cacería: "download the global theme, then scroll through the description hunting for links to the matching icon pack, color scheme, Aurorae window decoration, Konsole color scheme, Kvantum theme, cursors… each one a separate download" — [KDE Discuss, tema 48350](https://discuss.kde.org/search.json?q=global%20theme%20broken) (hilo "KDE Theme Installer", julio de 2026).
- Hay reportes de fallos de instalación desde la Store que no dependen del tema sino de la red/autenticación ("KDE store won't install themes unless if a VPN is activated", marzo de 2026) — [KDE Discuss, búsqueda "global theme broken"](https://discuss.kde.org/search.json?q=global%20theme%20broken).
- El propio KDE reconoce la fragmentación y propone Union como "single source of truth"; en 6.8 sigue en beta y no es el default — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/).
- Plasma 6.8 inicia la retirada de las sesiones X11, lo que a medio plazo elimina la vía `xsettingsd` para GTK y deja GSettings/portal como única ruta — [Plasma 6.8 announcement](https://kde.org/announcements/plasma/6/6.8.0/); [README de kde-gtk-config](https://invent.kde.org/plasma/kde-gtk-config/-/raw/master/README.md).

### Inferences
- La causa estructural del "per-component drift" no es la falta de un formato, sino que el formato **no es cerrado**: un Global Theme declara solo lo que quiere, el resto queda como estaba, y no hay registro de intención ni de versión de esquema por componente.
- La combinación "kdedefaults + revertToDefault" hace que el tema sea indistinguible de "valores por defecto del sistema"; eso impide ofrecer al usuario un "restablecer solo este componente" fiable.
- La ausencia de un `apiVersion` por componente (solo hay `X-Plasma-APIVersion` global) es lo que convierte cada release en una lotería para temas de terceros.
- Union ataca la fragmentación de *estilo de widgets*, pero no la de *empaquetado de temas*: el Global Theme sigue siendo un manifiesto de punteros. Si Fenix copia el modelo, debería cerrar ambas cosas a la vez.

### Gaps
- No se encontraron métricas públicas de cuántos Global Themes de la Store están rotos en Plasma 6.8; la evidencia es cualitativa (hilos, comentarios).
- No hay un bug tracker consultado con cifras; no se hizo búsqueda sistemática en Bugzilla por límite de tiempo.
- No se pudo confirmar el estado de Union más allá de 6.8 (¿6.9? ¿7.0?), ni si reemplazará a los Plasma Styles y esquemas de color o convivirá con ellos.

---

## ¿Qué debería copiar y qué evitar Fenix de este modelo?

### Takeaway
KDE demuestra que un "tema completo" se puede construir como un **manifiesto de punteros + defaults por componente + arte opcional**, pero también expone los tres fallos que Fenix debería evitar: ausencia de estado explícito, fallos silenciosos y múltiples canales de sincronización sin contrato común.

### Cited Findings
- No aplica: esta sección no introduce hechos nuevos; sintetiza los hallazgos citados en las secciones anteriores. Cada afirmación sobre KDE que aparece abajo está respaldada allí.

### Inferences (derivadas de los hallazgos citados arriba; no son afirmaciones sobre KDE)

1. **Estado explícito, no "claves ausentes".** El equivalente a `kdedefaults` de KDE hace que el tema aplicado sea un conjunto de huecos. Fenix debería guardar un registro (`appliedTheme`, `componentVersions`, `sourcePackage`, `appliedAt`) para poder auditar, revertir por componente y detectar drift.
2. **Un solo contrato de publicación.** En KDE conviven `kdeglobals`, `kwinrc`, `plasmarc`, `kcminputrc`, `ksplashrc`, `gtk-3.0/settings.ini`, GSettings, `xsettingsd`, `colors.css`, el portal y el paquete `Plasma/Shell` para la lockscreen. Fenix puede definir un único `ThemeDescriptor` versionado y generar las proyecciones que necesite (archivos, portal, env vars), en lugar de tener N fuentes de verdad.
3. **Validación antes de aplicar, y resultado por componente.** KDE valida el widget style con `QStyleFactory::create` y descarta el resto en silencio; el usuario no sabe qué se aplicó. Un `apply` de Fenix debería devolver `Result<Applied, ApplyReport>` con el detalle por componente (aplicado, omitido, recurso ausente, incompatible por versión).
4. **Fallback declarado, no heurístico.** La resolución de esquemas de color por sufijo de filename ("id- prefix store.kde.org puts") es frágil. Mejor: IDs estables + versión + hash, y fallback explícito en el descriptor.
5. **La decoración es geometría + arte.** KDE no tiene "corner radius" configurable: está en el SVG o en el plugin. Fenix, que dibuja su propio frame, puede parametrizar radio, borde, sombra y alto de titlebar como parte del tema, y usar arte solo para lo que no sea parametrizable.
6. **Login y lockscreen fuera del tema en KDE; dentro en Fenix si se quiere coherencia real.** Si el objetivo es "tema completo" de extremo a extremo, el contrato debe cubrir la pantalla de login/bloqueo desde el principio, o documentar explícitamente que no lo hace.
7. **Los toolkits ajenos solo aceptan un contrato estándar.** Lo único que GTK/Flatpak/Electron consumen de forma razonable es `org.freedesktop.appearance` (color-scheme, accent-color, reduced-motion). Fenix debería publicar ese portal y tratar GTK/Qt como adaptadores, no como ciudadanos de primera.
8. **Cambio de tema como transacción visible.** El `BlendChanges` bloqueante de 800 ms y el `QTimer::singleShot(200)` de GTK son síntomas de no tener un estado "aplicando". Un modelo con estados (`Idle → Applying → Applied/Failed`) y notificación al final es más robusto y más depurable.
