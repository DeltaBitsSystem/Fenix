# Sistema de tema F# — plan de implementación

Estado: accepted (2026-11-12). ADR: `roadmap/decisions/theme-system.md`.

## Objetivo

Reemplazar el `ExtendedTheme` plano y fijo por un sistema de tema único, tipado y en F#, inspirado en la idea de Union (una sola fuente de estilos) pero sin CSS, paquetes ni capas de desktop environment. El tema debe cubrir color, tipografía, métricas, estados y chrome; debe poder cambiar entre Light y Dark, aceptar un acento y una densidad, y propagarse a `Paint`, controles, Diseñador, IDE y capturas.

## Fuera de alcance

CSS, parser de temas, archivos externos, Global Themes, icon theme spec, decoraciones de ventana, portales, SDDM/lockscreen, seguimiento automático del tema del sistema. Si se agrega un tema externo será un loader que produce el mismo `Theme`.

## Modelo

`Fenix.Dsl/Types.fs` define:

- `ThemeVariant = Light | Dark`
- `ThemeDensity = Comfortable | Compact`
- `ControlState = Normal | Hover | Pressed | Selected | Disabled`
- `StateStyle = { Background; Foreground; Border }`
- `ThemeControl = { Normal; Hover; Pressed; Selected; Disabled; Focus; Radius; Padding; MinHeight; MinWidth }`
- `ThemeColors` (tokens semánticos base)
- `ThemeChrome` (MenuBar, Toolbar, Sidebar, StatusBar, Canvas, Border)
- `ThemeTypography` (Display, Title, Heading, Body, Label, Caption, Code; familias UI/mono)
- `ThemeMetrics` (espaciados, radios, alturas, tamaños de control, foco, borde)
- `ThemeInput`, `ThemeSlider`, `ThemeInteractive` (compatibilidad y controles existentes)
- `ThemeDialog`, `ThemeScrollbar`, `ThemeTable`, `ThemeSyntax`, `ThemeDiff`, `ThemeOutput`, `ThemeIcons`, `ThemeFocus`
- `Theme` con todos los tokens y componentes; `Theme.Default = Themes.dark`
- `ThemeSettings = { Variant; Accent; Density }`
- Alias `ExtendedTheme = Theme`

`Fenix.Dsl/ThemeCatalog.fs`:

- `Themes.dark`, `Themes.light`
- `Themes.ofVariant`, `Themes.withAccent`, `Themes.withDensity`, `Themes.resolve`
- `Themes.defaultSettings`, `Themes.tryAccent`, `Themes.accentPresets`
- Helpers puros de mezcla/contraste para derivar hover, pressed, subtle y `OnAccent`.

## Fases

### Fase 0 — Modelo y catálogo

- [x] Agregar tipos y campos nuevos a `Types.fs` manteniendo los campos actuales.
- [x] Crear `ThemeCatalog.fs` y agregarlo al `.fsproj` antes de `Paint.fs`.
- [x] Definir `Themes.dark` (canónico) y `Themes.light` con contraste válido.
- [x] Implementar `withAccent`, `withDensity`, `resolve`, `tryAccent`, presets.
- [x] Tests: igualdad de `Theme.Default`/`Themes.dark`, variantes, acento, densidad, contraste mínimo de texto/fondo.

### Fase 1 — Runtime y precedencia

- [x] `Render.runWithTheme` con `theme: 'model -> Theme`; `run` delega con tema fijo.
- [x] `injectTheme` con precedencia `explícito > heredado > default`.
- [x] Invalidar layout cuando cambia el tema y sus métricas; repintar cuando cambian colores.
- [x] `IdeState.ThemeSettings`, `IdeState.Theme` derivado, mensaje `SetThemeSettings`.
- [x] Persistir `ThemeVariant`, `ThemeAccent`, `ThemeDensity` en `StudioLayout` y cargarlos al abrir.
- [x] Ajustes: selector Light/Dark, densidad y swatches de acento.
- [x] Tests: cambio en vivo, persistencia, precedencia de tema explícito.

### Fase 2 — Controles

- [x] `Paint`: botones, fondos, bordes, foco y texto desde `Theme`/`ThemeControl`.
- [x] `ToLayout`: paddings, alturas y tamaños por defecto desde `ThemeMetrics`.
- [x] Migrar `TextInput`, `Checkbox`, `RadioButton`, `Slider`, `ComboBox`, `TabControl`, `Menu`, `Dialog` a tokens/estados.
- [x] Crear `Scrollbar.fs` compartido y reemplazar los scrollbars hardcodeados de CodeEditor/DataGrid/ListView/TreeView.
- [x] `CodeEditor`: `ThemeSyntax` para token colors, gutter, línea actual y selección.
- [x] `DiffViewer`, `OutputPanel`, `DocumentTabs`, `Splitter`, `SearchPanel`, `ToolBar` a tokens.
- [x] Quitar colores/radios/tamaños hardcodeados de `Fenix.Controls` (excepto fallbacks de datos).
- [x] Tests de controles con `Themes.light` y `Themes.dark`.

### Fase 3 — Diseñador e IDE

- [x] `DesignerSurface`, `DesignerCanvas`, `ToolboxPalette`, `PropertyInspector`, `ComponentTree` reciben el tema activo.
- [x] El chrome del IDE usa `Theme.Chrome` y `Theme.Text`; eliminar la paleta estática `Theme.dark` de `View.fs`.
- [x] `StudioCapture` usa el tema del estado.
- [x] Codegen de samples usa `Themes.*` en lugar de `ExtendedTheme.Default`.

### Fase 4 — Samples, documentación y verificación

- [x] `Sample.Counter` con toggle Light/Dark real.
- [x] Captura headless de las variantes Light y Dark; `Sample.Counter` alterna ambos temas.
- [x] Actualizar `AGENTS.md` y `roadmap/architecture.md` con el sistema de tema.
- [x] `scripts/gates.sh` completo.
- [x] Capturas headless de `IdeView` en Light y Dark; verificar que no queden colores oscuros en Light.

## Criterios de aceptación

- Un solo `Theme` gobierna `Paint`, controles, Diseñador e IDE.
- `Themes.light` y `Themes.dark` no comparten colores hardcodeados fuera del catálogo.
- El IDE cambia de tema en vivo desde Ajustes y lo conserva al reiniciar.
- El acento cambia selección, foco, links y botones primarios sin recompilar.
- Los tests de contraste no fallan para texto normal (4.5:1) ni UI (3:1).
- `dotnet build`, todas las suites Expecto y `scripts/gates.sh` pasan.
- No se usa CSS, parser ni formato externo.

## Archivos principales

- `src/Fenix.Dsl/Types.fs`, `ThemeCatalog.fs`, `Paint.fs`, `ToLayout.fs`, `Props.fs`, `Fenix.Dsl.fsproj`
- `src/Fenix.Elmish/Render.fs`
- `src/Fenix.IDE/Model.fs`, `Update.fs`, `View.fs`, `LocalTools.fs`, `Program.fs`, `StudioCapture.fs`
- `src/Fenix.Controls/*.fs`
- `src/Fenix.Designer/*.fs`
- `tests/Fenix.Dsl.Tests`, `tests/Fenix.Controls.Tests`, `tests/Fenix.Elmish.Tests`, `tests/Fenix.IDE.Tests`, `tests/Fenix.Designer.Tests`
