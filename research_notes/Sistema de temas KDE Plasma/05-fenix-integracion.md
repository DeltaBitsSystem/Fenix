# Integración de un sistema de temas inspirado en KDE Plasma en Fenix — superficie actual y puntos de enchufe

> **Alcance y método.** Investigación exclusivamente local sobre `/home/pablo/Projects/Fenix`. No hay código de KDE/Plasma en el repositorio; la terminología KDE se toma de las notas hermanas `research_notes/Sistema de temas KDE Plasma/01-04`. Cada afirmación sobre Fenix lleva `ruta:línea`. Lo marcado **PROPUESTA** es diseño propuesto, no comportamiento existente.
>
> **Convención de fuentes.** `src/...:línea` o `tests/...:línea` se refiere al estado del repo en el commit `6a91995` (2026-11-12). Las rutas son relativas a `/home/pablo/Projects/Fenix`.

---

## ¿Dónde están hoy los tipos de tema y los defaults?

### Takeaway

Fenix tiene un único tipo de tema "grande", `ExtendedTheme`, definido en `Fenix.Dsl` con 15 campos planos y un `Default` oscuro; la IDE construye encima un `Theme.dark` interno con otra paleta y la fuente Inter, mientras el Diseñador usa `ExtendedTheme.Default` y paletas hardcodeadas. No existe catálogo de variantes, ni tema claro, ni tokens de tipografía/espaciado/elevación separados de los colores.

### Cited Findings

#### 1. Núcleo del tema en `Fenix.Dsl`

- `ThemeTextStyle` tiene exactamente cinco campos: `FontFamily`, `Size`, `Color`, `Bold`, `Italic` — `src/Fenix.Dsl/Types.fs:7-12`.
- `ThemeText` agrupa tres estilos: `Primary`, `Secondary`, `OnAccent` — `src/Fenix.Dsl/Types.fs:14-17`.
- `ThemeBorder` es solo `{ Default: Color; Width: float32 }` — `src/Fenix.Dsl/Types.fs:19`.
- `ThemeAccent` tiene `Primary`, `Hover`, `Subtle` — `src/Fenix.Dsl/Types.fs:21-24`.
- `ThemeInput` tiene `Background`, `Border`, `Text`, `Placeholder`, `Caret` — `src/Fenix.Dsl/Types.fs:26-31`.
- `ThemeSlider` tiene `Track`, `Fill`, `Thumb` — `src/Fenix.Dsl/Types.fs:33-36`.
- `ThemeInteractive` tiene `HoverBackground`, `PressedBackground`, `HoverBorder`, `PressedBorder`, `DisabledBackground`, `DisabledForeground` — `src/Fenix.Dsl/Types.fs:38-44`.
- `ExtendedTheme` es un record plano con `Background`, `Surface`, `SurfaceRaised`, `Accent`, `Text`, `Border`, `BorderWidth`, `Danger`, `Success`, `Warning`, `CornerRadius`, `Gap`, `Input`, `Slider`, `Interactive` — `src/Fenix.Dsl/Types.fs:46-61`.
- `ExtendedTheme.Default` fija todos los valores — `src/Fenix.Dsl/Types.fs:63-115`.
- `toTextStyle` convierte `ThemeTextStyle` a `TextStyle` campo a campo — `src/Fenix.Dsl/ThemeUtils.fs:8-13`.

#### 2. Valores del default actual (`ExtendedTheme.Default`)

| Token | Valor RGB / hex | Línea |
|---|---|---|
| `Background` | `15,23,42` / `#0F172A` | `src/Fenix.Dsl/Types.fs:64` |
| `Surface` | `30,41,59` / `#1E293B` | `src/Fenix.Dsl/Types.fs:65` |
| `SurfaceRaised` | `51,65,85` / `#334155` | `src/Fenix.Dsl/Types.fs:66` |
| `Accent.Primary` | `37,99,235` / `#2563EB` | `src/Fenix.Dsl/Types.fs:68` |
| `Accent.Hover` | `29,78,216` / `#1D4ED8` | `src/Fenix.Dsl/Types.fs:69` |
| `Accent.Subtle` | `30,58,138` / `#1E3A8A` | `src/Fenix.Dsl/Types.fs:70` |
| `Text.Primary` | Arial 16, `230,230,230` / `#E6E6E6` | `src/Fenix.Dsl/Types.fs:73-77` |
| `Text.Secondary` | Arial 14, `160,174,194` / `#A0AEC2` | `src/Fenix.Dsl/Types.fs:78-83` |
| `Text.OnAccent` | Arial 14, blanco | `src/Fenix.Dsl/Types.fs:84-89` |
| `Border.Default` | `71,85,105` / `#475569` | `src/Fenix.Dsl/Types.fs:91` |
| `BorderWidth` | `1f` | `src/Fenix.Dsl/Types.fs:93` |
| `Danger` | `239,68,68` / `#EF4444` | `src/Fenix.Dsl/Types.fs:94` |
| `Success` | `34,197,94` / `#22C55E` | `src/Fenix.Dsl/Types.fs:95` |
| `Warning` | `234,179,8` / `#EAB308` | `src/Fenix.Dsl/Types.fs:96` |
| `CornerRadius` | `6f` | `src/Fenix.Dsl/Types.fs:97` |
| `Gap` | `8f` | `src/Fenix.Dsl/Types.fs:98` |
| `Input.Background` | `30,41,59` | `src/Fenix.Dsl/Types.fs:100` |
| `Input.Border` | `71,85,105` | `src/Fenix.Dsl/Types.fs:101` |
| `Input.Text` | `230,230,230` | `src/Fenix.Dsl/Types.fs:102` |
| `Input.Placeholder` | `160,174,194` | `src/Fenix.Dsl/Types.fs:103` |
| `Input.Caret` | `230,230,230` | `src/Fenix.Dsl/Types.fs:104` |
| `Slider.Track` | `51,65,85` | `src/Fenix.Dsl/Types.fs:106` |
| `Slider.Fill` | `37,99,235` | `src/Fenix.Dsl/Types.fs:107` |
| `Slider.Thumb` | blanco | `src/Fenix.Dsl/Types.fs:108` |
| `Interactive.HoverBackground` | `51,65,85` | `src/Fenix.Dsl/Types.fs:110` |
| `Interactive.PressedBackground` | `30,41,59` | `src/Fenix.Dsl/Types.fs:111` |
| `Interactive.HoverBorder` | `96,165,250` / `#60A5FA` | `src/Fenix.Dsl/Types.fs:112` |
| `Interactive.PressedBorder` | `37,99,235` | `src/Fenix.Dsl/Types.fs:113` |
| `Interactive.DisabledBackground` | `24,33,48` / `#182130` | `src/Fenix.Dsl/Types.fs:114` |
| `Interactive.DisabledForeground` | `100,116,139` / `#64748B` | `src/Fenix.Dsl/Types.fs:115` |

#### 3. El tema de la IDE: `Theme.dark`

- `module internal Theme` vive en `src/Fenix.IDE/Model.fs:392`; por ser `internal`, no lo pueden reutilizar `Fenix.Designer` ni los samples.
- `Theme.dark` parte de `ExtendedTheme.Default` y solo cambia tres grupos: `Surface = 23,34,53` (`#172235`), `Border.Default = 48,65,88` (`#304158`) y `FontFamily = "Inter"` en los tres estilos de texto — `src/Fenix.IDE/Model.fs:393-405`.
- `Theme.dark` **no** cambia `Input.Background`, `Input.Border`, `Slider.*` ni `Interactive.*`; esos siguen con los valores del default — `src/Fenix.IDE/Model.fs:397-405` frente a `src/Fenix.Dsl/Types.fs:99-115`.
- La IDE añade alias planos fuera de `ExtendedTheme`: `menuBar = dark.Background`, `menuBarBorder = dark.Border.Default`, `toolbar = 30,41,59`, `surface = 23,34,53`, `surfaceBorder = 48,65,88`, `canvas = 15,23,42`, `sidebar = surface`, `statusBar = dark.Background`, `textSecondary = 156,163,175`, `textMuted = 107,114,128`, `textDim = 200,200,200`, `accentBlue = dark.Accent.Primary`, `accentGreen = dark.Success`, `dangerRed = dark.Danger` — `src/Fenix.IDE/Model.fs:407-423`.
- Hay por tanto dos "oscuros" con superficies distintas: `ExtendedTheme.Default.Surface = #1E293B` (`src/Fenix.Dsl/Types.fs:65`) y `Theme.dark.Surface = #172235` (`src/Fenix.IDE/Model.fs:398`); además `Theme.toolbar = #1E293B` (`src/Fenix.IDE/Model.fs:409`) y `Theme.textSecondary = #9CA3AF` (`src/Fenix.IDE/Model.fs:418`) no coinciden exactamente con `Theme.dark.Text.Secondary = #A0AEC2` (`src/Fenix.Dsl/Types.fs:81`).

#### 4. Otras definiciones de tema/color fuera de `ExtendedTheme`

- El Diseñador tiene su propia paleta hardcodeada: selección `37,99,235` y texto `209,213,219` sobre fondo `24,24,27`, borde `45,45,50`, radio 3/6 — `src/Fenix.Designer/ComponentTree.fs:29`, `:43`, `:57`, `:60`, `:32`, `:61`.
- `ToolboxPalette` usa `ExtendedTheme.Default.SurfaceRaised`, `Default.Surface` y `Default.Border.Default`, pero también texto `224,224,224` y encabezado `59,130,246` hardcodeados, con radios 4/6 — `src/Fenix.Designer/ToolboxPalette.fs:31-41`, `:56-64`, `:66-79`.
- `PropertyInspector` usa siempre `let theme = ExtendedTheme.Default` — `src/Fenix.Designer/PropertyInspector.fs:199`; sus radios salen de `theme.CornerRadius` (`:77`, `:121`), pero el botón de borrar usa `theme.Danger` como fondo (`:150`).
- `CodeEditor` tiene una paleta de sintaxis hardcodeada: `Keyword 86,156,214`, `StringLiteral 214,157,133`, `Comment 87,166,74`, `NumberLiteral 181,206,168`, `TypeName 78,201,176`, `FunctionName 220,220,170`, `Operator 212,212,212`, `Punctuation 160,160,160`, `Attribute 216,160,223`, `MultiLineComment 87,166,74`, `MultiLineString 214,157,133`, `QuotedIdentifier 220,220,170` — `src/Fenix.Controls/CodeEditor.fs:413-427`.
- `CodeEditor` también hardcodea el gris de números de línea `110,110,110` (`:695`, `:731`, `:916`), el resaltado de línea actual `255,255,255,15` (`:734`, `:917`), el track `255,255,255,10` y el thumb `180,190,205,110` de su scrollbar (`:895-897`).
- `Dialog` hardcodea el scrim `0,0,0,160` — `src/Fenix.Controls/Dialog.fs:118`.
- `DesignerSurface` hardcodea la grilla `148,163,184,28` y el drop target `59,130,246,32` — `src/Fenix.Designer/DesignerSurface.fs:283`, `:342`.
- El overlay de depuración tiene su propia pareja fondo/texto: `0,0,0,180` y `0,255,0` — `src/Fenix.Elmish/DebugOverlay.fs:32-33`.
- El generador de código emite `ExtendedTheme.Default` y un clear color `30,30,30` — `src/Fenix.Designer/CodeGenerator.fs:313`, `:340`.
- `Sample.Counter` define un `lightTheme` manual con `{ darkTheme with ... }` que solo cambia `Background`, `Surface`, `SurfaceRaised`, `Text` y `Border` — `samples/Sample.Counter/Program.fs:23-51`.
- `Sample.HelloWorld` y `Sample.TodoApp` usan paletas crudas (`Color.rgb`) en el propio `view` — `samples/Sample.HelloWorld/Program.fs:17-70`, `samples/Sample.TodoApp/Program.fs:19-74`.
- `Sample.Dashboard` es solo layout (`Fenix.Core` + `Fenix.Layout`) y no tiene tema — `samples/Sample.Dashboard/Sample.Dashboard.fsproj:1-12`, `samples/Sample.Dashboard/Program.fs:1-80`.

#### 5. Inventario de campos y consumidores

| Campo de `ExtendedTheme` | Definición / default | Consumidores representativos | Cobertura |
|---|---|---|---|
| `Background` | `Types.fs:47`, `#0F172A` | `CodeEditor.fs:767`, `:905`; `DocumentTabs.fs:194`; `DesignerSurface.fs:269`; `Model.fs:412` (`Theme.canvas`) | 2 controles + designer + IDE/samples |
| `Surface` | `Types.fs:48`, `#1E293B` | `Dialog.fs:75`; `ListView.fs:141`; `Menu.fs:44`; `TabControl.fs:116`; `ToolBar.fs:130`; `DataGrid.fs:322`; `SearchPanel.fs:70`; `PropertyInspector.fs:73`, `:117`; `TaskPanel.fs:176` | 29 referencias |
| `SurfaceRaised` | `Types.fs:49`, `#334155` | `Checkbox.fs:77`; `ComboBox.fs:235`; `Dialog.fs:103`; `Menu.fs:82`; `ScrollContainer.fs:167`; `OutputPanel.fs:249`; `TaskPanel.fs:83`, `:108`; `View.fs:367` | 11 referencias |
| `Accent.Primary/Hover/Subtle` | `Types.fs:21-24`, `#2563EB/#1D4ED8/#1E3A8A` | `Paint.fs:384` (focus ring); `Checkbox.fs:70-71`, `:83`; `RadioButton.fs:64`, `:81-82`; `Slider.fs:146`; `TabControl.fs:114`; `TextInput.fs:234` (selección); `DataGrid.fs:344`; `TreeView.fs:185`; `DesignerCanvas.fs:72`, `:80`, `:85`; `DesignerSurface.fs:302`; `View.fs:224`, `:242` | 25/13/16 referencias |
| `Text.Primary/Secondary/OnAccent` | `Types.fs:14-17`, `#E6E6E6/#A0AEC2/#FFFFFF` | `Paint.fs:293`; `ToLayout.fs:51`; default de casi todos los controles; `View.fs` 13 usos de `Text.Primary` y 43 de `Text.Secondary`; `TaskPanel.fs` 43 usos de `Theme.dark` | 137 referencias a `Text.*` |
| `Border.Default` | `Types.fs:19`, `#475569` | `Paint.fs:245`, `:252`; `Splitter.fs:37-38`; `Checkbox.fs:84`; `ComboBox.fs:197`; `DataGrid.fs:374`, `:440`; `Dialog.fs:107`; `DocumentTabs.fs:271`; `Menu.fs:85`; `TextInput.fs:195`; `ToolBar.fs:138` | 30 referencias |
| `BorderWidth` | `Types.fs:53`, `1f` | `Paint.fs:245`, `:252`; `Checkbox.fs:91`; `ComboBox.fs:204`; `DataGrid.fs:373`, `:439`; `Dialog.fs:106`; `Menu.fs:84`; `TextInput.fs:208`; `ToolBar.fs:137`; `PropertyInspector.fs:75`, `:119` | 14 referencias |
| `Danger/Success/Warning` | `Types.fs:54-56`, `#EF4444/#22C55E/#EAB308` | `Dialog.fs:54` (fondo del botón cerrar); `DiffViewer.fs:13-15`; `OutputPanel.fs:62-64`; `TaskPanel.fs:30-34`; `PropertyInspector.fs:150` | 7/5/6 referencias |
| `CornerRadius` | `Types.fs:57`, `6f` | `Checkbox.fs:88`; `ComboBox.fs:201`; `Dialog.fs:108`; `Menu.fs:81`; `TextInput.fs:205`; `ToolBar.fs:80`; `PropertyInspector.fs:75`, `:121` | 8 referencias |
| `Gap` | `Types.fs:58`, `8f` | 0 usos en `src`; `samples/Sample.Counter/Program.fs:68`, `:96`; `samples/Sample.TaskTracker/Program.fs:239` | prácticamente muerto |
| `Input.Background` | `Types.fs:100`, `#1E293B` | `TextInput.fs:199`; `ComboBox.fs:191` | usado |
| `Input.Border` | `Types.fs:101`, `#475569` | ninguno | muerto |
| `Input.Text` | `Types.fs:102`, `#E6E6E6` | solo `tests/Fenix.Dsl.Tests/SemanticsTests.fs:153` | muerto en producción |
| `Input.Placeholder` | `Types.fs:103`, `#A0AEC2` | solo `tests/Fenix.Dsl.Tests/SemanticsTests.fs:154`; el placeholder real usa `theme.Text.Secondary.Color` en `TextInput.fs:160` | muerto en producción |
| `Input.Caret` | `Types.fs:104`, `#E6E6E6` | `TextInput.fs:248`; `CodeEditor.fs:882` | usado |
| `Slider.Track/Fill/Thumb` | `Types.fs:105-108` | `Slider.fs:130`, `:147`, `:158` | usado |
| `Interactive.*` | `Types.fs:109-115` | `Paint.fs:199-253`, `:297`; `Checkbox.fs:67-111`; `ComboBox.fs:188-197`; `RadioButton.fs:61-99`; `Slider.fs:127-158`; `TextInput.fs:192-201` | 44 referencias |

**Tokens muertos o casi muertos:** `Gap` (0 en `src`), `Input.Border` (0), `Input.Text` (solo test), `Input.Placeholder` (solo test). El placeholder real se pinta con `Text.Secondary` — `src/Fenix.Controls/TextInput.fs:154-160`.

**Alias de la IDE además de `ExtendedTheme`:** `menuBar`, `menuBarBorder`, `toolbar`, `surface`, `surfaceBorder`, `canvas`, `sidebar`, `sidebarBorder`, `statusBar`, `statusBarBorder`, `textSecondary`, `textMuted`, `textDim`, `accentBlue`, `accentGreen`, `dangerRed` — `src/Fenix.IDE/Model.fs:407-423`. Son tokens de aplicación que no existen en el DSL y que los samples/Designer no pueden reutilizar.

### Inferences

- El modelo actual es un **tema de colores plano**, no un sistema de temas: mezcla roles (ventana, superficie, texto), estados (hover/pressed/disabled) y métricas (radio, gap, borde) en un solo record, sin distinguished sets ni estados de ventana inactiva.
- La duplicación `Theme.dark` vs `ExtendedTheme.Default` crea dos paletas oscuras con superficies y tipografías declaradas distintas; cualquier migración debe unificar el catálogo, no solo mover campos.
- `ThemeTextStyle` duplica exactamente `TextStyle` (`src/Fenix.Dsl/Types.fs:7-12` frente a `src/Fenix.Core/Types.fs:114-119`); cada propiedad tipográfica nueva hay que añadirla en dos tipos y en `toTextStyle` (`src/Fenix.Dsl/ThemeUtils.fs:8-13`).
- Los tokens de componente no existen: `ThemeInput.Text`, `ThemeInput.Border` y `ThemeInput.Placeholder` están definidos pero no se consumen; no hay `Button`, `Tab`, `Menu`, `Table`, `Scrollbar`, `Tooltip`, `Dialog` ni `Syntax` como grupos de tokens.

### Gaps

- No hay tema claro ni alto contraste en `src/`; el único claro es el `lightTheme` manual de `Sample.Counter` (`samples/Sample.Counter/Program.fs:25-51`).
- No hay catálogo público de temas: `Theme` es `internal` de `Fenix.IDE` (`src/Fenix.IDE/Model.fs:392`) y `ExtendedTheme.Default` es el único tema público.
- No hay separación entre "paleta base", "tokens semánticos" y "métricas de componente"; todo está en `ExtendedTheme`.
- No hay tokens de tipografía (tamaños, line-height, letter-spacing, pesos numéricos), espaciado, densidad, elevación, iconos, cursores ni movimiento.
- No hay tokens de estados de ventana (activa/inactiva) ni de selección inactiva, a diferencia de los color sets/estados de KDE (ver notas hermanas `02-colores-y-accentos.md:15-16`, `:21-24`, `:39-40`).

---

## ¿Cómo consumen los elementos el tema?

### Takeaway

El consumo está partido en tres caminos incompatibles: (1) `Paint` resuelve `element.Theme` por elemento con fallback a `ExtendedTheme.Default`; (2) muchos controles capturan el `theme` recibido en el constructor dentro de su `RenderCallback` y lo usan como closure; (3) el resto de la UI resuelve colores al construir props (`background { Color = theme... }`). `Render.injectTheme` sobrescribe `Element.Theme` en todo el árbol, por lo que `Props.theme` queda muerto en runtime y los controles con closure no reaccionan a un cambio de tema.

### Cited Findings

#### 1. Cadena de resolución

- `Element.Theme: ExtendedTheme option` es un campo del record `Element` — `src/Fenix.Dsl/Types.fs:249`; su default es `None` — `src/Fenix.Dsl/Types.fs:287`.
- `Props.theme (t: ExtendedTheme)` asigna `Theme = Some t` — `src/Fenix.Dsl/Props.fs:269`.
- `Paint.paint` usa `element.Theme |> Option.defaultValue ExtendedTheme.Default` — `src/Fenix.Dsl/Paint.fs:191`; el focus ring vuelve a resolver el tema en `:371`.
- El texto sin `TextStyle` se pinta con `toTextStyle theme.Text.Primary` — `src/Fenix.Dsl/Paint.fs:291-293`.
- `ToLayout.toLayoutNode` usa el tema solo para elementos `Text`: `element.TextStyle |> Option.orElse (element.Theme |> Option.map (fun theme -> toTextStyle theme.Text.Primary))` — `src/Fenix.Dsl/ToLayout.fs:46-52`.
- Para `Button`, `ToLayout` mide solo si hay `element.TextStyle` explícito — `src/Fenix.Dsl/ToLayout.fs:102-104`; no hay fallback al tema. Un `button "Go" []` sin `textStyle` puede medir 0 de ancho, aunque `Paint` luego pinte el texto con el estilo del tema.
- Los controles reciben `theme: ExtendedTheme` como primer argumento y lo guardan en `Element.Theme`, por ejemplo `TextInput.create` — `src/Fenix.Controls/TextInput.fs:73-79`, `:338`; `Checkbox.create` — `src/Fenix.Controls/Checkbox.fs:23-29`, `:133`; `Splitter.create` — `src/Fenix.Controls/Splitter.fs:20-46`; `Dialog.create` — `src/Fenix.Controls/Dialog.fs:16-23`, `:93`.
- Dentro de los `RenderCallback`, el color se resuelve con el `theme` de la closure, no con `element.Theme`: `TextInput.fs:145` (`let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)`), `Checkbox.fs:55`, `Slider.fs:68-...`, `ComboBox.fs:173`, `DataGrid.fs:311`, `OutputPanel.fs:106`, `TreeView.fs:159`, `ListView.fs:149`.
- `Paint` también tiene un camino especial para `Button`: sin `Background`/`Gradient` explícitos, un botón normal no pinta fondo ni borde; solo al hacer hover/pressed usa `Interactive.*` — `src/Fenix.Dsl/Paint.fs:216-256`. No existe un `Button.Background`/`Button.Border` por defecto en `ExtendedTheme`.

#### 2. Inyección posterior: `injectTheme` sobrescribe

- `Render.injectTheme` hace `{ element with Theme = Some theme }` para **todos** los elementos y recursa — `src/Fenix.Elmish/Render.fs:13-17`.
- Se aplica en cada frame: `let themedView = injectTheme theme stateView` — `src/Fenix.Elmish/Render.fs:556`.
- Consecuencia: el `theme` que pase un elemento vía `Props.theme` (`src/Fenix.Dsl/Props.fs:269`) o el que pongan los controles (`TextInput.fs:338`, etc.) es reemplazado por el tema global del `Render.run`. `Props.theme` solo tiene efecto en rutas que no pasan por `Render.run`, por ejemplo la geometría/preview del Diseñador (`src/Fenix.Designer/DesignerCanvas.fs:113`) o tests de `Paint`.
- El `theme` de `Render.run` se captura una vez en la firma — `src/Fenix.Elmish/Render.fs:59-67` (`theme: ExtendedTheme` en `:63`) — y no hay ningún `Msg`/servicio para cambiarlo.

#### 3. Qué es semántico y qué está hardcodeado

**Semántico (sale de `ExtendedTheme` o alias de la IDE):**
- Fondos de ventana/superficie/superficie elevada, texto primario/secundario/on-accent, acento y sus variantes, borde y ancho de borde, peligro/éxito/aviso, radio, fondo/caret de input, slider e interacción — ver tabla anterior.
- La IDE añade alias de aplicación (`menuBar`, `toolbar`, `sidebar`, `statusBar`, `textMuted`, etc.) — `src/Fenix.IDE/Model.fs:407-423`.

**Hardcodeado representativo (no sale del tema):**

| Valor / familia | Dónde | Qué es |
|---|---|---|
| `37,99,235` (`#2563EB`) | `ComponentTree.fs:29` | acento hardcodeado fuera de `Accent.Primary` |
| `59,130,246` (`#3B82F6`) | `ToolboxPalette.fs:62`; `DesignerSurface.fs:342`; `DesignerTypes.fs:87` | encabezado de sección / drop target / botón por defecto |
| `30,41,59` (`#1E293B`) | `DesignerDocument.fs:33` | `BgColor` por defecto del documento (coincide con `Default.Surface`) |
| `24,24,27` (`#18181B`) | `ComponentTree.fs:57` | fondo del árbol de componentes |
| `45,45,50` (`#2D2D32`) | `ComponentTree.fs:60` | borde del árbol |
| `209,213,219` (`#D1D5DB`) | `ComponentTree.fs:43`; `HelloWorld/Program.fs:52`, `:60` | texto claro hardcodeado |
| `224,224,224` (`#E0E0E0`) | `ToolboxPalette.fs:38`; `DesignerTypes.fs:85` | texto de ítems / color por defecto de documento |
| `0,0,0,160` | `Dialog.fs:118` | scrim modal |
| `148,163,184,28` | `DesignerSurface.fs:283` | grilla del canvas |
| `110,110,110` | `CodeEditor.fs:695`, `:731`, `:916` | números de línea |
| `255,255,255,15` | `CodeEditor.fs:734`, `:917` | línea actual |
| `255,255,255,10` / `180,190,205,110` | `CodeEditor.fs:895-897`; `DataGrid.fs:472-474`; `ListView.fs:191-193` | track/thumb de scrollbars no tematizados |
| `0,255,0` sobre `0,0,0,180` | `DebugOverlay.fs:32-33` | overlay de depuración |
| `0,0,0,120` | `View.fs:372` | sombra del menú |
| `30,30,30` | `CodeGenerator.fs:340` | clear color del app generado |
| paleta de sintaxis (12 colores) | `CodeEditor.fs:415-427` | tokens F# |
| `#0F172A`, `#1E293B`, etc. | `Sample.HelloWorld/Program.fs:17-70`; `Sample.TodoApp/Program.fs:19-74` | paletas de samples |

**Tipografía hardcodeada:**
- Familias usadas: `Arial` 10 veces, `Inter` 4, `JetBrains Mono` 3, `Consolas, Courier New, monospace` 1, `Consolas, monospace` 1 — `grep` en `src/Fenix.Controls`, `src/Fenix.Designer`, `src/Fenix.IDE`.
- `ExtendedTheme.Default` usa `Arial` (`src/Fenix.Dsl/Types.fs:73`), `Theme.dark` usa `Inter` (`src/Fenix.IDE/Model.fs:395`), `CodeEditor` usa `JetBrains Mono` (`src/Fenix.Controls/CodeEditor.fs:686`, `:693`), `Paint.paintTextBlock` usa `Consolas, Courier New, monospace` (`src/Fenix.Dsl/Paint.fs:58-60`).
- `Font.tryResolve` normaliza y mapea familias UI (`inter`, `systemui`, `arial`, `helvetica`, `segoeui`, `ubuntu`, `roboto`, `cantarell`, `notosans`, `liberationsans`, `dejavusans`, `sansserif`, `sans`) a Inter, y familias mono (`jetbrainsmono`, `monospace`, `consolas`, `cascadiacode`, `menlo`, `couriernew`, `liberationmono`, `dejavusansmono`, `sfmono`) a JetBrains Mono — `src/Rendering/Fenix.Render.WebGPU/Font.fs:267-298`, `:312-320`. Es decir, muchas familias son alias de dos caras embebidas; no hay registro público de fuentes nuevas.
- Tamaños en `src/Fenix.Controls` + `src/Fenix.Designer` + `src/Fenix.IDE`: 23 usos de `12f`, 20 de `11f`, 9 de `10f`, 7 de `14f`, 5 de `13f`, 2 de `16f`, 2 de `8f`, 1 de `9f`, `15f`, `18f`, `6f`. No hay escala tipográfica.
- `TextStyle` solo tiene `Bold`/`Italic`; `Font.styleName` solo genera Regular/Bold/Italic/BoldItalic — `src/Fenix.Core/Types.fs:114-119`, `src/Rendering/Fenix.Render.WebGPU/Font.fs:302-307`. No hay peso numérico, `line-height` ni `letter-spacing` en `TextStyle`.

**Espaciado / densidad hardcodeados:**
- En `src/Fenix.Controls`, `src/Fenix.Designer` y `src/Fenix.IDE`: `gap 4f` 22 veces, `gap 8f` 12, `gap 2f` 10, `gap 6f` 6, `gap 10f` 6, `padding 8f` 10, `padding 4f` 8, `padding 12f` 6, `padding 10f` 3, `padding 16f` 2, `padding 24f` 1, `padding 14f` 1.
- `ToLayout` hardcodea métricas de control: `TextInput` altura 32 y padding 8/4; `Checkbox`/`RadioButton` 20x20; `Slider` altura 6; `ComboBox` 32 y padding 8/4; `Button` padding por defecto 12 — `src/Fenix.Dsl/ToLayout.fs:87-145`.
- No hay modo compacto/cómodo ni escala de densidad; `Theme.Gap` existe pero no se usa en `src` — `src/Fenix.Dsl/Types.fs:58`, `:98`.

**Radios / bordes / elevación hardcodeados:**
- Radios: 3f (`ComponentTree.fs:32`), 4f (`CodeEditor.fs:909`; `PropertyInspector.fs:149`; `ToolboxPalette.fs:33`), 5f (`TaskPanel.fs:81`), 6f (`ComponentTree.fs:61`; `ToolboxPalette.fs:76`; `View.fs:371`), 8f/16f en samples (`HelloWorld/Program.fs:49`; `Counter/Program.fs:81`).
- Anchos de borde: 0.5f (`DesignerSurface.fs:282`), 1f (múltiples), 2f (`Paint.fs:383` focus ring; `DesignerCanvas.fs:71`; `RadioButton.fs:74`).
- Sombras: `Shadow.Drop` hardcodeado en `View.fs:372` y samples (`Counter/Program.fs:80`, `:100`, `:112`, `:124`; `TaskTracker/Program.fs:148`, `:265`, `:299`); no hay `Theme.Elevation` ni `Shadow.Small/Medium/Large`.
- El focus ring usa 2f de ancho, 1f de inset y `theme.Accent.Primary` — `src/Fenix.Dsl/Paint.fs:373-384`; no hay token de foco separado.

#### 4. Consumo por control (resumen)

| Control | Tokens que usa | Hardcodeos relevantes |
|---|---|---|
| `TextInput` | `Text.Primary`, `Text.Secondary` (placeholder), `Input.Background`, `Input.Caret`, `Accent.Subtle` (selección), `Border.Default`, `Interactive.*`, `CornerRadius`, `BorderWidth` — `TextInput.fs:145-248` | padding 8f (`:13`), altura 32 vía `ToLayout.fs:119-126` |
| `Checkbox` | `Text.Primary`, `Text.OnAccent`, `SurfaceRaised`, `Accent.*`, `Border.Default`, `Interactive.*`, `CornerRadius`, `BorderWidth` — `Checkbox.fs:55-111` | caja 16f (`:56`), marca 12f (`:105`) |
| `RadioButton` | `Text.Primary`, `Border.Default`, `Accent.*`, `Interactive.*` — `RadioButton.fs:55-99` | borde 2f (`:74`) |
| `Slider` | `Slider.*`, `Interactive.*`, `Accent.Hover` — `Slider.fs:127-158` | altura 6 vía `ToLayout.fs:135-137` |
| `ComboBox` | `Text.Primary`, `Input.Background`, `Border.Default`, `SurfaceRaised`, `Accent.Subtle/Primary`, `Interactive.*`, `CornerRadius`, `BorderWidth` — `ComboBox.fs:173-235` | altura 32/padding 8/4 vía `ToLayout.fs:138-145`; flecha 12f (`:218`) |
| `TabControl` | `Text.Primary`, `Accent.Primary`, `Surface` — `TabControl.fs:106-116` | — |
| `Menu` | `Surface`, `SurfaceRaised`, `Border.Default`, `CornerRadius`, `BorderWidth`, `Text.Secondary` — `Menu.fs:11-85` | — |
| `ToolBar` | `Surface`, `Border.Default`, `Text.Secondary`, `Accent.Subtle`, `Text.OnAccent`, `CornerRadius`, `BorderWidth` — `ToolBar.fs:18-138` | textos 12f (`:31`, `:69`) |
| `TreeView` | `Text.Primary`, `Surface`, `Accent.Subtle`, `Border.Default` — `TreeView.fs:159-198` | borde 1f (`:197`) |
| `ListView` | `Text.Primary`, `Surface`, `Accent.Subtle` — `ListView.fs:141-168` | scrollbar 255/180 (`:191-193`) |
| `DataGrid` | `Text.Primary`, `Surface`, `SurfaceRaised`, `Accent.Subtle`, `Border.Default`, `BorderWidth` — `DataGrid.fs:311-440` | header 32/row 28; texto 13f (`:312`); scrollbar hardcodeado (`:472-474`) |
| `Dialog` | `Surface`, `SurfaceRaised`, `Border.Default`, `BorderWidth`, `CornerRadius`, `Danger`, `Text.Primary` — `Dialog.fs:44-108` | scrim `0,0,0,160` (`:118`); título/cierre 14f (`:57`) |
| `DocumentTabs` | `Text.Secondary`, `Text.Primary`, `Surface`, `Background`, `Accent.Primary`, `Warning`, `Border.Default` — `DocumentTabs.fs:141-271` | close 16f, dirty dot 6f (`:17-19`), texto 10f (`:175`) |
| `OutputPanel` | `Text.Primary`, `Text.Secondary`, `Surface`, `SurfaceRaised`, `Border.Default`, `Danger`, `Warning`, `Success`, `Accent.Primary` — `OutputPanel.fs:59-250` | tamaños 11/12/13f (`:108-118`); scrollbar 6/3 (`:30-32`) |
| `SearchPanel` | `Surface`, `Border.Default`, `Text.Secondary` — `SearchPanel.fs:70-104` | textos 12f (`:93`, `:103`) |
| `ScrollContainer` | `SurfaceRaised`, `Text.Secondary` (scrollbar) — `ScrollContainer.fs:167-168` | scrollbar 8f/3f (`:22-25`) |
| `Splitter` | `Border.Default` (divisor) — `Splitter.fs:37-38` | divisor 4f |
| `CodeEditor` | `Text.Primary/Secondary`, `Background`, `Input.Caret` — `CodeEditor.fs:423`, `:688`, `:714`, `:767`, `:882`, `:905` | paleta de sintaxis (`:415-427`), números (`:695`), línea actual (`:734`), scrollbar (`:895-897`), `JetBrains Mono` (`:686`), `lineH = fontSize + 8f` (`:681`), `lineNumberWidth 48f` (`:682`) |
| `StudioIcon` | color recibido por parámetro; `ImageOptions.Tint` — `StudioIcon.fs:141-164` | 7 iconos embebidos; tamaño 24f (`:143`); fallback de líneas (`:131-139`) |
| `PropertyInputs` | `Text.Secondary`, `Surface`, `Border.Default` — `PropertyInputs.fs:32-79` | — |

### Inferences

- Un cambio de tema global en runtime **no** actualiza los controles que capturaron `theme` en su closure; solo actualizaría lo que se pinte por `Paint` con `element.Theme`. Para que un cambio de tema se vea en todos los controles hay que reconstruir la vista con el nuevo `theme` (Elmish ya lo hace cuando cambia el modelo) **y** evitar que `injectTheme` lo sobrescriba con el tema viejo.
- El diseño más económico para scoping es cambiar `injectTheme` para que resuelva `Theme = element.Theme |> Option.defaultValue inherited` y recursa con el tema resuelto: así un `theme` explícito en un subárbol gana y los hijos lo heredan. Hoy el explícito se pierde.
- La tipografía no gobierna el layout de forma uniforme: solo `Text` usa el tema para medir (`ToLayout.fs:46-52`), mientras `Button` exige `TextStyle` explícito (`:102-104`). Un cambio de tamaño de fuente del tema puede cambiar el paint pero no el tamaño medido de botones.
- Los controles que pintan con `RenderCallback` son el punto más caro de migrar: hay que hacer que lean `element.Theme` (o un `theme` resuelto por frame) o aceptar que el tema solo cambia al reconstruir la vista.

### Gaps

- No hay contrato de "theme provider" ni de herencia/anidamiento; `Element.Theme` es un `option` por elemento y `injectTheme` lo pisa.
- No hay tokens de componente (fondo/borde/padding de botón, tabs, menú, tabla, scrollbar, tooltip, diálogo); cada control decide con una mezcla de tokens generales y constantes.
- No hay medición tipográfica consistente para todos los elementos con texto.
- No hay auditoría de que todos los controles consuman el tema: `ComponentTree`, `ToolboxPalette` y `PropertyInspector` no reciben `theme` y usan `Default`/hardcodeos.
- No hay forma de que un control pinte distinto según `Semantics.Role` o `Semantics.Invalid`; `Paint` no lee `Semantics` (`src/Fenix.Dsl/Paint.fs:182-385`).

---

## ¿Cómo se inyecta el tema en runtime? `ControlState`, cambio en vivo y persistencia

### Takeaway

El tema se pasa como argumento fijo a `Render.run`, se inyecta a todo el árbol en cada frame y nunca cambia durante la vida del proceso. No hay cambio en vivo, no hay detección de tema del sistema y no hay persistencia de tema; solo se persisten ratios de paneles, tamaño de fuente del editor y modo de workspace en `.fenix/studio.json`.

### Cited Findings

#### 1. `Render.run` y `injectTheme`

- Firma: `Render.run (window) (presenter) (clearColor: Color) (theme: ExtendedTheme) (mapInputToMsg) (view) (program)` — `src/Fenix.Elmish/Render.fs:59-67`.
- `theme` es un parámetro inmutable de la clausura; no hay `mutable theme`, ni `IObservable`, ni `Msg` asociado — `src/Fenix.Elmish/Render.fs:59-67`, `:556`.
- `injectTheme` copia todo el árbol y asigna `Theme = Some theme` a cada elemento — `src/Fenix.Elmish/Render.fs:13-17`.
- La vista se reconstruye solo si cambia el modelo (`viewDirty`) — `src/Fenix.Elmish/Render.fs:544-554`; el `theme` no forma parte de `viewDirty`.
- El layout se reconstruye solo si cambia el tamaño/métricas o la identidad del elemento sin tema: `cachedElement` guarda `stateView` (sin theme) y `cachedLayoutNode` se construye desde `themedView` — `src/Fenix.Elmish/Render.fs:561-575`.
- El resultado de layout se recalcula solo si `metricsChanged || elementChanged` — `src/Fenix.Elmish/Render.fs:577-603`.
- El clear color es independiente del tema: se pasa aparte a `Render.run` y la IDE usa `Theme.canvas` — `src/Fenix.IDE/Program.fs:163`.

#### 2. `ControlState` no tiene tema

- `ControlStateStore` es un diccionario de estado de controles por ejecución — `src/Fenix.Dsl/ControlState.fs:6-39`.
- `StateCell` liga una celda a un `ControlStateStore` y a una clave resuelta — `src/Fenix.Dsl/ControlState.fs:41-55`.
- `ControlState.attach` añade `ElementKeys.StateBinder` — `src/Fenix.Dsl/ControlState.fs:61-63`.
- `ControlState.resolve` asigna claves por `Element.Key` explícita o por path del árbol, y hace `Retain` de las claves vivas — `src/Fenix.Dsl/ControlState.fs:68-95`.
- `Render.run` crea un `ControlStateStore` por ejecución (`src/Fenix.Elmish/Render.fs:78`) y resuelve la vista con `KeyboardNavigation.withKeysIn controlState` (`:112`, `:551`).
- Controles que enlazan estado: `TextInput` (`TextInput.fs:103`), `Splitter` (`Splitter.fs:126`), `DataGrid` (`DataGrid.fs:234`), `ListView` (`ListView.fs:112`), `OutputPanel` (`OutputPanel.fs:92`), `ScrollContainer` (`ScrollContainer.fs:183`).
- `ControlState` **no** guarda ni resuelve colores; es estado de interacción (sesión de edición, scroll, drag, sort). El tema es ortogonal.

#### 3. Cambio en vivo: qué existe hoy

- No hay `Msg` de tema en `IdeMsg` — `src/Fenix.IDE/Model.fs:231-390`; el único mensaje de apariencia es `SetEditorFontSize` — `src/Fenix.IDE/Model.fs:314`.
- `SettingsPanel` muestra el texto fijo `"Inter · JetBrains Mono · Tema oscuro"` — `src/Fenix.IDE/View.fs:1493-1498`; no hay selector de tema, solo botones de tamaño de fuente (`:1498-1500`).
- `IdeState` no tiene campo de tema — `src/Fenix.IDE/Model.fs:166-229`.
- La IDE pasa `Theme.dark` a `Render.run` — `src/Fenix.IDE/Program.fs:163`; la verificación nativa también — `src/Fenix.IDE/StudioVerification.fs:703-704`.
- `Sample.Counter` sí tiene `Model.Theme` y `ToggleTheme` (`samples/Sample.Counter/Program.fs:16-62`), pero `Render.run` recibe siempre `darkTheme` (`:148`). El toggle cambia los colores explícitos que el `view` toma de `t` (`:65-132`), pero `injectTheme` vuelve a poner `darkTheme` en todos los `Element.Theme`; por eso los defaults de `Paint` (hover/pressed/disabled, focus ring, texto sin estilo) no cambian. Además `lightTheme` no redefine `Input`, `Slider`, `Interactive` ni `Accent` (`:25-51`).
- El roadmap lo dice explícitamente: "theme is fixed per run (no theme-change path) so nothing else invalidates layout" — `roadmap/plan/01-platform-runtime.md:46` (P1.T9).
- No hay `ThemeChanged` en `WindowEvent` ni en `ApplicationEvent` — `src/Platform/Fenix.Platform/Contracts.fs:20-33`, `:110-127`; no hay servicio de tema/accento del sistema.

#### 4. Persistencia y configuración

- `StudioLayout` (por proyecto) persiste `Sidebar`, `Inspector`, `Bottom`, `Editor`, `BottomVisible`, `FontSize`, `TestProject`, `Configuration`, `DesignerZoom`, `ShowGrid`, `WorkspaceMode`, `SidePanel` y límites de tareas — `src/Fenix.IDE/LocalTools.fs:461-477`.
- `StudioLayout.defaults` fija `FontSize = 14f`, `WorkspaceMode = "CodeView"`, etc. — `src/Fenix.IDE/LocalTools.fs:480-496`.
- `StudioLayout.load` lee `.fenix/studio.json`, tolera ausencia de `ShowGrid` y valida ratios/límites — `src/Fenix.IDE/LocalTools.fs:498-546`; `save` escribe JSON atómico — `:548-562`.
- `persistWorkspace` guarda `WorkspaceState` + `StudioLayout`; no hay campo de tema — `src/Fenix.IDE/Update.fs:90-116`.
- `WorkspaceState` solo tiene `Version`, `OpenTabs`, `ActiveFile` — `src/Fenix.IDE/ProjectSystem.fs:38-42`; se guarda en `.fenix/workspace.json` — `:281-282`, `:355-379`.
- La configuración por usuario existe para proyectos recientes en `%LocalApplicationData%/fenix/recent.json` — `src/Fenix.IDE/ProjectSystem.fs:383-395` — y para tareas en `%LocalApplicationData%/fenix/studio/tasks/...` — `src/Fenix.IDE/TaskStore.fs:96-108`.
- El proyecto demo inicial vive en `%LocalApplicationData%/Fenix/Projects/FenixDemoApp` — `src/Fenix.IDE/Model.fs:590-599`.
- Variables de entorno existentes: `FENIX_RECENT_PATH` (`ProjectSystem.fs:383-392`), `FENIX_TASK_STORE` (`TaskStore.fs:96-104`). No hay `FENIX_THEME`.
- `StudioLayout` se serializa con `System.Text.Json` y se deserializa con `JsonSerializer.Deserialize<StudioLayout>` — `src/Fenix.IDE/LocalTools.fs:504-508`; agregar un campo de tema requiere actualizar `defaults`, `save`, `load` y la migración (el patrón de `ShowGrid` en `:510-513` es el precedente).

#### 5. Rutas de captura/verificación

- `StudioCapture.semanticTree` construye `IdeView.view state ignore |> ControlState.resolve ...` sin `injectTheme` — `src/Fenix.IDE/StudioCapture.fs:13-21`.
- `StudioCapture.write` pinta `IdeView.view state ignore` directamente con `Paint.paint`, sin `injectTheme` — `src/Fenix.IDE/StudioCapture.fs:26-35`.
- `StudioVerification` usa `Render.run` con `Theme.dark`, por lo que sí pasa por `injectTheme` — `src/Fenix.IDE/StudioVerification.fs:700-710`.
- Consecuencia: las capturas headless pueden divergir de la ventana real en elementos que dependen de `element.Theme` inyectado; es una inconsistencia de la ruta de captura, no del render nativo.

### Inferences

- Para un cambio de tema en vivo hay que tocar simultáneamente: (a) el origen del tema (`IdeState` o un `ThemeStore`), (b) `Render.run`/`injectTheme` para que el tema pueda cambiar, y (c) las claves de caché de layout para que un cambio de fuente/tamaño invalide la medida.
- `injectTheme` se ejecuta en cada frame y copia todo el árbol (`src/Fenix.Elmish/Render.fs:556`); es un coste que hoy se paga aunque el tema sea constante. Cualquier tema dinámico debería cachear por `(stateView, themeVersion)` y no reconstruir si nada cambió.
- `ControlState` es reutilizable para preservar el estado de los controles al cambiar de tema, siempre que las claves (`Key` o path) se mantengan estables. Un cambio de densidad que altere la estructura del árbol puede resetear estado si no se usan claves explícitas.
- Persistir el tema como ID/variante (`"dark"`, `"light"`, `"high-contrast"`, `"system"`) es más robusto que serializar el record resuelto; `StudioLayout` ya guarda strings como `WorkspaceMode` y `SidePanel` (`src/Fenix.IDE/LocalTools.fs:472-473`).

### Gaps

- No hay camino de cambio de tema en runtime: `theme` es un parámetro fijo de `Render.run` (`src/Fenix.Elmish/Render.fs:63`) y `injectTheme` lo reimpone cada frame (`:556`).
- No hay invalidación de layout por cambio de tema: `elementChanged` compara `stateView` sin tema (`src/Fenix.Elmish/Render.fs:561-575`).
- No hay persistencia de tema ni en `StudioLayout` (`src/Fenix.IDE/LocalTools.fs:461-477`) ni en `WorkspaceState` (`src/Fenix.IDE/ProjectSystem.fs:38-42`).
- No hay integración con el tema del sistema operativo (claro/oscuro, acento, alto contraste); `IWindow`/`IApplicationHost` no exponen nada — `src/Platform/Fenix.Platform/Contracts.fs:110-134`.
- No hay un `ThemeStore`/`ThemeService` que notifique cambios y dispare `RequestFrame`.
- `StudioCapture` no inyecta tema (`src/Fenix.IDE/StudioCapture.fs:13-35`), lo que complica la verificación visual por variantes.

---

## Restricciones arquitectónicas: qué puede ir en cada capa

### Takeaway

Fenix es 100% F#, sin CSS/JS, con WebGPU como único renderer y una regla estricta de capas: `Core` es la base, `Dsl` define la UI, `Controls` construye widgets, `Designer` compone controles y `IDE` es un application head. El tema pertenece a `Fenix.Dsl` (tipos y resolución), los controles consumen tokens, el Diseñador previsualiza y la IDE decide/persiste; `Core` solo debe aportar primitivas y contraste, y `Platform` los servicios del sistema.

### Cited Findings

- "It is **100% F#** — no C#, no JavaScript, no CSS" — `AGENTS.md:39`.
- "No comments in code unless the logic is genuinely non-obvious" y "No emojis in code" — `AGENTS.md:93-94`.
- "A lower layer must never reference a higher layer" — `AGENTS.md:103`; repetido en `roadmap/architecture.md:34`, `:172-175`.
- "WebGPU is the only renderer. Backend implementations (WebGPU, SDL) must only implement interfaces from their abstraction layer" — `AGENTS.md:104`.
- "Use interfaces (`ICanvas`, `IWindow`, `IApplicationHost`, `IFrameScheduler`, `IDispatcher`, `IPresenter`) for all backend abstractions" — `AGENTS.md:106`.
- "100% F#: No C#, JavaScript, or CSS anywhere in the codebase" — `roadmap/architecture.md:186`.
- Diagrama de capas: `Fenix.Core` → `Fenix.Layout`, `Fenix.Render`, `Fenix.Platform`; `Fenix.Dsl` sobre Core/Layout/Render/Platform; `Fenix.Controls` sobre las mismas; `Fenix.Designer` sobre Core/Layout/Render/Dsl/Controls; `Fenix.Elmish` sobre Core/Layout/Render/Platform/Presentation/Dsl/Controls — `roadmap/architecture.md:10-34`.
- Dependencias reales de proyecto: `Fenix.Dsl` referencia Core, Render, Layout y Platform (`src/Fenix.Dsl/Fenix.Dsl.fsproj:16-21`); `Fenix.Controls` añade Dsl (`src/Fenix.Controls/Fenix.Controls.fsproj:32-38`); `Fenix.Designer` añade Controls (`src/Fenix.Designer/Fenix.Designer.fsproj`); `Fenix.IDE` referencia todos, incluido Designer (`src/Fenix.IDE/Fenix.IDE.fsproj`).
- Elmish: `Model` inmutable, `update` puro, `view` puro, efectos solo en `Cmd` — `AGENTS.md:120-126`.
- "New projects are expensive — exhaust existing projects first" — `AGENTS.md:174`.
- `TreatWarningsAsErrors=true`; Fantomas obligatorio — `AGENTS.md:260`, `:320`.
- El tema actual ya vive en `Fenix.Dsl`, no en `Core`: `ExtendedTheme` está en `src/Fenix.Dsl/Types.fs:46-61`, mientras que los tipos de estilo de `Fenix.Core` son `Color`, `TextStyle` y `Shadow`, y `Contrast` vive en `src/Fenix.Core/Contrast.fs:1-43`.
- `Fenix.Render`/`ICanvas` no conoce semántica de tema; solo primitivas de dibujo (rect, rounded rect, línea, texto, imagen, gradiente, sombra, path, layer) — `src/Rendering/Fenix.Render/ICanvas.fs:5-30`.

### Inferences

| Capa | Debe contener | No debe contener | Evidencia actual |
|---|---|---|---|
| `Fenix.Core` | `Color`, `TextStyle`, `Shadow`, `Contrast`, utilidades de mezcla/tinte si las usan varias capas | Roles de UI, catálogo de temas, persistencia | `src/Fenix.Core/Types.fs:94-161`, `Contrast.fs:1-43`; el tema ya está en Dsl |
| `Fenix.Dsl` | `ExtendedTheme`, futuros `ThemePalette`/`ThemeTokens`/`ThemeVariant`, resolución de roles, `Element.Theme`, `Props.theme`, `Paint`/`ToLayout` | Conocimiento de `Controls`, `Designer` o `IDE`; persistencia | `src/Fenix.Dsl/Types.fs:7-61`, `Props.fs:269`, `Paint.fs:191`, `ToLayout.fs:46-52` |
| `Fenix.Controls` | Consumo de tokens por control, defaults de componente, métricas de control, estilos de partes (scrollbar, caret, syntax) | Catálogo global, persistencia, política de app | cada `create` recibe `ExtendedTheme`; `CodeEditor.fs:413-427`; `ScrollContainer.fs:167-168` |
| `Fenix.Designer` | Preview con tema seleccionable, chrome tematizado, inspector token-aware, generación de código con referencias al tema | Catálogo global, persistencia de usuario | `DesignerSurface.fs:167-178`; `DesignerCanvas.fs:101-203`; `ToolboxPalette.fs:31-79`; `PropertyInspector.fs:199` |
| `Fenix.IDE` | Estado de tema de la app, selección de variante/acento, persistencia por usuario/proyecto, integración con el sistema, UI de ajustes | Definición de tokens base | `Model.fs:392-423`; `View.fs:1493-1500`; `LocalTools.fs:461-477` |
| `Fenix.Elmish` | Entrega del tema al render, invalidación, provider/version | Paleta o roles concretos | `Render.fs:13-17`, `:59-67`, `:556` |
| `Fenix.Platform` | Detección de tema del sistema, acento, alto contraste, cursores del sistema | Colores de widgets | `Contracts.fs:87-98`, `:110-135` |
| `Fenix.Render` | Tinte de imágenes, fuentes, sombras, layers, gradientes | Semántica de tema | `ICanvas.fs:5-30`, `ImageOptions.fs:7-19` |

- El tema es una preocupación de **DSL**, no de `Core`: ya está así y no conviene moverlo, porque `ExtendedTheme` usa `ThemeTextStyle` y `TextStyle` y participa de `Element`/`Paint`.
- La persistencia y la integración con el sistema son preocupaciones de **IDE/Platform**, no del DSL. El DSL debe poder resolver un tema a partir de datos puros, sin IO.
- Un catálogo público (`Themes.dark`, `Themes.light`, `Themes.highContrast`) debería vivir en `Fenix.Dsl` para que samples, Designer e IDE lo compartan; hoy el único catálogo "real" está en `Fenix.IDE` y es `internal` (`src/Fenix.IDE/Model.fs:392`).

### Gaps

- No hay tipos para "conjunto de colores", "estado" (activo/inactivo/deshabilitado), "rol" (ventana/vista/botón/selección/tooltip) ni "métrica de componente"; el record plano actual no distingue esos ejes.
- No hay separación entre datos de tema y resolución: `ExtendedTheme.Default` es a la vez dato y política.
- No hay API pública de carga/registro de fuentes, iconos o cursores; `FontFiles` es `internal` (`src/Rendering/Fenix.Render.WebGPU/Font.fs:159`, `:439-462`) y `StudioIcon` embebe PNGs (`src/Fenix.Controls/Fenix.Controls.fsproj:41`).
- No hay contrato de plataforma para tema del sistema; `IWindow` no lo expone (`src/Platform/Fenix.Platform/Contracts.fs:110-127`).

---

## Mecanismos existentes que se pueden reutilizar

### Takeaway

Fenix ya tiene piezas muy aprovechables: composición de props, `Element.Theme` + `injectTheme`, un `Props.theme` (hoy pisado), estado de control por claves, tintado de imágenes, sombras, gradientes, layers en `ICanvas`, controles que ya reciben tema, auditoría de contraste y persistencia JSON por proyecto. Lo que falta es una capa de tokens/roles y un runtime que permita cambiar el tema.

### Cited Findings

- **Props composables**: `Prop = Element -> Element` — `src/Fenix.Dsl/Types.fs:293`; `Props.theme` ya existe — `src/Fenix.Dsl/Props.fs:269`; `gradient`/`shadow` — `:270-271`.
- **`Element.Extra: Map<string, obj>`**: permite flags/atributos ad-hoc como `"opacity"` (declarada en `Props.fs:195-198`, aunque `Paint` no la consume), `ElementKeys.Cursor` (`:219-222`), `ElementKeys.TextWrap` (`:209-212`), `ElementKeys.StateBinder` (`ControlState.fs:61-63`). Es type-unsafe; usarlo para variantes de tema solo como puente temporal.
- **`Element.Key` + `ControlState`**: identidad estable para preservar estado entre reconstrucciones de vista; `ControlState.resolve` y `Retain` — `src/Fenix.Dsl/ControlState.fs:68-95`. Reutilizable para que un cambio de tema no resetee text inputs, scroll, splits, etc.
- **`StudioIcon` + `ImageOptions.Tint`**: los iconos se tintan con `ImageOptions.Tint = color` — `src/Fenix.Controls/StudioIcon.fs:158-164`; `ImageOptions` soporta `Source`, `Fit`, `CornerRadius`, `Tint`, `Opacity` — `src/Rendering/Fenix.Render/ImageOptions.fs:7-19`. Es la base para un icon theme recoloreable.
- **`Shadow`**: `Shadow.Drop` y `DrawRectShadow`/`DrawRoundedRectShadow` — `src/Fenix.Core/Types.fs:128-140`, `src/Rendering/Fenix.Render/ICanvas.fs:20-24`, `src/Fenix.Dsl/Paint.fs:259-263`. Reutilizable para tokens de elevación.
- **`LinearGradient`**: `LinearGradient.Vertical` y `GradientDirection` — `src/Fenix.Core/Types.fs:142-161`; `DrawRectGradient`/`DrawRoundedRectGradient` — `src/Rendering/Fenix.Render/ICanvas.fs:20-24`. Solo lineal; no radial/cónico.
- **`LayerOptions`**: `Opacity`, `Clip`, `BlurRadius`, `BackdropBlur`, `BlendMode` — `src/Rendering/Fenix.Render/Layers.fs:14-26`; `ICanvas.PushLayer/PopLayer` — `src/Rendering/Fenix.Render/ICanvas.fs:27-28`. No hay prop de DSL que lo exponga; es una base para translucidez/blur tipo KDE, pero hoy no se usa desde `Paint`/`Props`.
- **`Splitter`**: recibe tema y pinta el divisor con `Border.Default` — `src/Fenix.Controls/Splitter.fs:20-46`, `:37-38`; es un ejemplo de control ya tematizado que se puede migrar a tokens de componente.
- **`Dialog`**: recibe tema, usa `SurfaceRaised`, `Border.Default`, `BorderWidth`, `CornerRadius`, `Danger` — `src/Fenix.Controls/Dialog.fs:93-108`; su scrim es hardcodeado (`:118`), candidato a token `Overlay`.
- **`CodeEditor`**: `getTokenColor` es el seam perfecto para un `ThemeSyntax` — `src/Fenix.Controls/CodeEditor.fs:413-427`; el resto del editor ya usa `theme.Text`/`theme.Background`/`theme.Input.Caret`.
- **`Semantics.Role`**: `Role` DU con `Window`, `Group`, `Label`, `Button`, `TextBox`, `CheckBox`, `RadioButton`, `Slider`, `ComboBox`, `Image`, `TabList`, `Tab`, `TabPanel`, `List`, `ListItem`, `Tree`, `TreeItem`, `Grid`, `Row`, `Cell`, `ColumnHeader`, `Menu`, `MenuBar`, `MenuItem`, `Toolbar`, `Separator`, `Dialog`, `ScrollArea`, `Log`, `Presentation`, `Custom` — `src/Fenix.Dsl/Types.fs:117-149`; `SemanticTree.inferredRole` mapea `ElementKind` a `Role` — `src/Fenix.Dsl/SemanticTree.fs:38-56`. Es accesibilidad, no styling; no confundir con roles de color.
- **`Contrast` / `ContrastAudit`**: `Contrast.ratio`, `Contrast.composite`, `requiredRatio` (4.5/3.0, large text 24/18.66) — `src/Fenix.Core/Contrast.fs:1-43`; `ContrastAudit.audit` recorre texto/botones/text blocks y calcula hallazgos — `src/Fenix.Dsl/ContrastAudit.fs:34-79`. Reutilizable para validar cada variante/token.
- **Persistencia JSON**: `StudioLayout` por proyecto — `src/Fenix.IDE/LocalTools.fs:461-477`, `:548-562`; `WorkspaceState` — `src/Fenix.IDE/ProjectSystem.fs:38-42`, `:355-379`; configuración de usuario en `%LocalApplicationData%/fenix` — `src/Fenix.IDE/ProjectSystem.fs:383-395`, `src/Fenix.IDE/TaskStore.fs:96-108`.
- **`Png.decodeFile`**: decodificación PNG a `ImageData` — `src/Rendering/Fenix.Render/Png.fs:244`; `StudioIcon` usa `Png.decode` (`src/Fenix.Controls/StudioIcon.fs:109`). Base para un asset store de iconos.
- **`FontFiles`/`BundledFonts`**: resolución por familia con FontConfig y fallback embebido — `src/Rendering/Fenix.Render.WebGPU/Font.fs:267-320`, `:439-462`; no hay API pública, pero el mecanismo existe.
- **`DebugOverlayConfig`**: ejemplo de configuración de colores independiente del tema — `src/Fenix.Elmish/DebugOverlay.fs:8-33`; su inclusión en el tema de producto es una decisión de diseño que hoy no existe.

### Inferences

- La vía de menor fricción es **extender** `ExtendedTheme` con grupos de tokens y un catálogo en `Fenix.Dsl`, no crear un proyecto nuevo. `AGENTS.md:174` desaconseja proyectos nuevos; `Fenix.Dsl` ya es la capa correcta.
- `Props.theme` + `Element.Theme` ya existen y el Diseñador los aplica nodo a nodo (`DesignerCanvas.fs:113`); falta que `injectTheme` respete el valor explícito y que `Paint`/`ToLayout` hereden el tema resuelto. Es un cambio acotado con gran apalancamiento.
- `ImageOptions.Tint` + `StudioIcon` permiten un icon theme sin tocar el renderer: basta un registro de `IconTheme` que devuelva `ImageHandle`/color por nombre.
- `Contrast`/`ContrastAudit` permiten que el catálogo de temas sea autovalidado; se puede testear cada variante sin GPU.
- `StudioLayout`/`WorkspaceState` son el lugar natural para persistir un `ThemeId`/`ThemeVariant`; no hace falta serializar el record completo.

### Gaps

- No hay un `ThemeCatalog` público ni un `ThemeProvider` de runtime.
- No hay `ThemeSyntax`, `ThemeScrollbar`, `ThemeButton`, `ThemeTab`, `ThemeMenu`, `ThemeTable`, `ThemeTooltip`, `ThemeDialog`, `ThemeIcon`, `ThemeMotion` ni `ThemeElevation`.
- `LayerOptions`/`PushLayer` no se expone en el DSL; no hay forma declarativa de hacer blur/translucidez.
- No hay 9-slice/frames ni SVG; `ImageOptions.Source` permite recortar, pero no hay helper de frame.
- No hay API pública de registro de fuentes/iconos/cursores.
- No hay tests de `injectTheme`, precedencia, cambio en vivo ni persistencia.

---

## ¿Qué debe cubrir un sistema completo para Fenix? Gaps y riesgos

### Takeaway

Un sistema completo debe cubrir, como mínimo: color sets/roles/estados, acento y contraste, tipografía, espaciado/densidad, radios/bordes/foco, elevación/translucidez, estilos por componente, sintaxis/diff/log, iconos, cursores, decoración de ventana, movimiento, accesibilidad/alto contraste, variantes claro/oscuro/sistema, cambio en vivo, persistencia, preview del Diseñador, samples y una matriz de tests. Hoy Fenix cubre solo una parte de color y interacción; el resto es hardcodeo o no existe.

### Cited Findings

| Área | Estado actual en Fenix | Gap principal | Propuesta |
|---|---|---|---|
| Color sets y roles | `ExtendedTheme` plano con `Background/Surface/SurfaceRaised`, `Text`, `Border`, `Accent`, `Danger/Success/Warning` — `src/Fenix.Dsl/Types.fs:46-61` | Sin sets `Window/View/Button/Selection/Tooltip/Header/Complementary` ni roles `Link/Visited/Inactive/Alternate` | **PROPUESTA**: `ThemeColorSet` con `BackgroundNormal/Alternate`, `ForegroundNormal/Inactive/Active/Link/Visited/Negative/Neutral/Positive`, `DecorationFocus/Hover`, y fallback declarado entre sets (modelo KDE; ver notas hermanas `02-colores-y-accentos.md:15-16`, `:21-24`, `:39-40`) |
| Estados | `Interactive.Hover/Pressed/Disabled` — `src/Fenix.Dsl/Types.fs:38-44`; `Paint` los aplica a botones — `src/Fenix.Dsl/Paint.fs:194-256` | No hay estado "ventana inactiva", "selección inactiva", "focus visible" separado, "checked/indeterminate" como tokens | **PROPUESTA**: `ThemeState = Active/Inactive/Disabled`; `ThemeColorSet.resolve state role`; efectos de estado (shade/tint/desaturate) portados de KDE o derivados con `Contrast`/`Color.mix` |
| Acento | `ThemeAccent.Primary/Hover/Subtle` — `src/Fenix.Dsl/Types.fs:21-24`; `Text.OnAccent` — `:17` | Sin `Pressed`, `Disabled`, `OnAccent` derivado por contraste, ni acento configurable | **PROPUESTA**: `ThemeAccent` con `Base/Hover/Pressed/Subtle/OnAccent`; derivar `OnAccent` con `Contrast.ratio` (KDE usa 4.5:1; ver `02-colores-y-accentos.md:76-79`) |
| Tipografía | `ThemeTextStyle` 5 campos, 3 roles — `src/Fenix.Dsl/Types.fs:7-17`; tamaños 6-64f hardcodeados | Sin escala (display/title/heading/body/label/caption/code), sin line-height/letter-spacing/weight numérico | **PROPUESTA**: `ThemeTypography` con familias UI/mono, escala de tamaños, pesos, line-height, letter-spacing; `TextStyle` extendido o `ThemeTextStyle` con esos campos |
| Espaciado/densidad | `Gap` global sin uso en `src` — `src/Fenix.Dsl/Types.fs:58`; gaps/paddings hardcodeados; `ToLayout` fija alturas 32/20/6 — `ToLayout.fs:87-145` | Sin escala de spacing ni modo compacto/cómodo; métricas de control fuera del tema | **PROPUESTA**: `ThemeSpacing` (xxs..xxl), `ThemeDensity` (Compact/Comfortable), `ThemeMetrics` (alturas/paddings de TextInput, Button, Checkbox, Slider, ComboBox, Tabs, Toolbar) consumido por `ToLayout` y controles |
| Radios/bordes/foco | `CornerRadius` único y `BorderWidth` — `src/Fenix.Dsl/Types.fs:53`, `:57`; focus ring 2f/1f — `Paint.fs:373-384` | Sin escala de radios, sin token de foco, sin offsets | **PROPUESTA**: `ThemeRadius` (None/Small/Medium/Large/Pill), `ThemeFocus` (width, offset, color) |
| Elevación/translucidez | `Shadow` crudo — `src/Fenix.Core/Types.fs:128-140`; `LayerOptions` existe pero no se usa en DSL — `src/Rendering/Fenix.Render/Layers.fs:14-26` | Sin niveles de sombra, sin scrim/overlay token, sin blur/backdrop en `Props`/`Paint` | **PROPUESTA**: `ThemeElevation` (0-4), `ThemeOverlay`, `Props.layer`/`Props.backdropBlur` que usen `PushLayer` |
| Estilos por componente | No hay; cada control mezcla tokens generales y constantes (ver tabla de controles) | Sin `Button`, `Input`, `Tab`, `Menu`, `Table`, `Tree`, `Scrollbar`, `Tooltip`, `Dialog` como grupos | **PROPUESTA**: `ThemeComponents` con records por control; defaults en `Fenix.Controls`; overrides por `Props`/`Element.Extra` |
| Sintaxis/diff/log | `CodeEditor` hardcodea 12 colores — `CodeEditor.fs:413-427`; `DiffViewer` usa `Success/Danger/Accent` — `DiffViewer.fs:9-19`; `OutputPanel` mapea `Info/Warning/Error/Build/Debug` — `OutputPanel.fs:59-65` | Sin `ThemeSyntax`, `ThemeDiff`, `ThemeLog` | **PROPUESTA**: `ThemeSyntax` (token F#), `ThemeDiff` (added/removed/header), `ThemeLog` (info/warn/error/build/debug) |
| Iconos | 7 PNGs embebidos + fallback de líneas; tint por `ImageOptions` — `StudioIcon.fs:12-19`, `:131-164` | Sin icon theme, sin lookup por nombre, sin tamaños/estados | **PROPUESTA**: `IconTheme` con `name -> ImageHandle`, tamaños 16/20/24, roles de color (`Text.Primary/Secondary/Disabled`), fallback; `StudioIcon` como adapter |
| Cursores | `Cursor` DU de 8 valores — `src/Platform/Fenix.Platform/Contracts.fs:87-95`; `SdlInput.mapCursor` a IDs SDL — `SdlInput.fs:264-273` | Sin cursor theme, tamaño, cursores custom | **PROPUESTA**: `CursorTheme`/`ICursorService` extendido con assets y tamaño; por ahora documentar que es del sistema |
| Decoración de ventana | SDL crea ventana nativa resizable — `src/Platform/Fenix.Platform.Sdl/SdlWindow.fs:162-163`; `IWindow` no expone decoración — `Contracts.fs:110-127` | Sin CSD, sin tokens de titlebar, sin hit-test/drag region | **PROPUESTA**: mantener decoración nativa; si se hace CSD, añadir `ThemeTitlebar` y contratos `StartSystemMove/Resize` |
| Movimiento | No hay framework de animación — `roadmap/architecture.md:163`; `Render.run` solo pide frames | Sin duraciones/easings/transiciones | **PROPUESTA**: `ThemeMotion` (fast/normal/slow, easing) + `Props.transition`/animaciones en Elmish; esfuerzo alto, dependiente de un runtime de animación |
| Accesibilidad/contraste | `Contrast`/`ContrastAudit` — `src/Fenix.Core/Contrast.fs:1-43`, `src/Fenix.Dsl/ContrastAudit.fs:34-79`; default test 4.5:1 — `tests/Fenix.Dsl.Tests/SemanticsTests.fs:143-163`; `Danger` falla 3.76/3.02 — `roadmap/plan/10-renderer-and-gui.md:302` | Sin alto contraste, sin auditar controles con `RenderCallback` ni pares de foco/disabled/inactive, sin reduced motion | **PROPUESTA**: variante `HighContrast`, auditoría de todos los pares rol/estado, foco visible, no depender solo del color, tests por variante |
| Variantes claro/oscuro/sistema | Solo `ExtendedTheme.Default` oscuro + `Theme.dark` IDE + `lightTheme` de sample — `Types.fs:63`, `Model.fs:393`, `Sample.Counter/Program.fs:25` | Sin catálogo, sin `System`, sin alto contraste | **PROPUESTA**: `ThemeVariant = Light/Dark/System/HighContrast`; `Themes.light/dark/highContrast`; `System` resuelto por Platform |
| Cambio en vivo | `Render.run` fijo — `Render.fs:63`; `injectTheme` por frame — `:556`; sin `Msg` — `Model.fs:231-390` | Sin provider/version/invalidación | **PROPUESTA**: tema en `IdeState` + `ThemeProvider`/`themeVersion`; `injectTheme` respeta explícitos; cache de layout incluye tema |
| Persistencia/config | `StudioLayout` sin tema — `LocalTools.fs:461-477`; `WorkspaceState` sin tema — `ProjectSystem.fs:38-42` | Sin per-user/per-project, sin migración, sin schema de tema | **PROPUESTA**: `ThemeId`/`ThemeVariant`/`Accent`/`Density` en `StudioLayout` (proyecto) y un `settings.json` por usuario; persistir IDs, no el record |
| Preview del Diseñador | `DesignerSurface.create theme` — `DesignerSurface.fs:167-178`; chrome con `Default`/hardcodeos — `ToolboxPalette.fs:31-79`, `PropertyInspector.fs:199`, `ComponentTree.fs:20-62` | Chrome no sigue el tema; canvas root siempre `Default.Background` — `DesignerCanvas.fs:190`; layout cache no se invalida por tema — `DesignerSurface.fs:246-265` | **PROPUESTA**: selector de tema de preview; pasar theme a chrome; corregir fondo root; invalidar layout por tema; inspector con roles, no solo hex |
| Samples | `Counter` toggle manual incompleto; `HelloWorld`/`TodoApp` paletas crudas; `Dashboard` sin tema | Sin sample de sistema de temas | **PROPUESTA**: `Sample.ThemeGallery` con variantes/acento/densidad; migrar samples a `Themes.*` |
| Tests | 388 tests de controles, muchos contra `ExtendedTheme.Default`; tests de contraste default — `SemanticsTests.fs:143-163`; preview/selection/hover — `DesignerDragTests.fs:334-396` | Sin tests de variantes, live switch, persistencia, precedencia, syntax, iconos | **PROPUESTA**: matriz de contraste por variante, goldens por variante, tests de cache/invalidación, round-trip de settings, preview del Diseñador |
| Assets/fuentes | Inter/JetBrains embebidas; FontConfig para sistema; 7 PNGs | Sin asset store, sin registro público, sin SVG/9-slice | **PROPUESTA**: `AssetStore`/`FontRegistry`/`IconTheme` en capas altas; empaquetar PNG/TTF, no CSS/SVG; evaluar 9-slice con `ImageOptions.Source` |
| Scoping | `Element.Theme` por elemento; `injectTheme` lo pisa — `Types.fs:249`, `Render.fs:13-17` | Sin herencia ni precedencia | **PROPUESTA**: `injectTheme` resuelve `explicit > heredado > Default`; documentar precedencia; permitir preview por subárbol |
| RTL/bidi | Diferido — `roadmap/decisions/architecture-decisions.md:360` (ADR-0015) | Tokens de espaciado/typography deben ser lógicos | **PROPUESTA**: no bloquear; usar `Start/End` en vez de left/right en tokens nuevos |

### Inferences

- El esfuerzo mayor no es "tener colores", sino **cambiar la forma de los controles**: hoy `RenderCallback` pinta geometría con constantes; un Plasma Style-like theme necesita un `ControlStyle`/`FrameStyle` declarativo. Sin eso, el tema solo puede cambiar colores y fuentes, no la forma.
- La elevación/translucidez tipo KDE (blur, sombras, scrim) requiere exponer `LayerOptions` en el DSL; el renderer ya lo soporta (`ICanvas.PushLayer`), pero `Paint` no lo usa.
- La accesibilidad debe ser parte del catálogo, no un test posterior: `Danger` ya falla contra blanco y texto primario (`roadmap/plan/10-renderer-and-gui.md:302`); un tema claro/alto contraste multiplica los pares a validar.
- La persistencia debe guardar **identidad de tema** (`ThemeId`, `Variant`, `Accent`, `Density`) y resolver al cargar; serializar el record completo acopla el archivo a la implementación.
- El cambio en vivo puede resolverse sin reescribir Elmish: si el tema vive en `IdeState`, `view` se reconstruye al cambiar el modelo y los controles reciben el nuevo `theme`; el trabajo extra es `Render.run`/`injectTheme`/cache.

### Gaps

- No hay `ThemeColorSet`/`ThemeState`/`ThemeRole`; el modelo KDE de sets/estados/roles no está representado.
- No hay tipografía como escala ni métricas de control en el tema; `ToLayout` hardcodea alturas/paddings.
- No hay `ThemeElevation`, `ThemeMotion`, `ThemeIcons`, `ThemeCursors`, `ThemeSyntax`, `ThemeComponents`.
- No hay alto contraste, `System` ni acento configurable.
- No hay cambio en vivo, persistencia ni integración con el sistema.
- No hay preview de tema en el Diseñador ni samples de tema.
- No hay tests por variante ni de invalidación.
- No hay asset store/font registry/icon theme.
- No hay soporte declarativo de frames/9-slice/SVG; `ICanvas` tiene paths y layers, pero el DSL no los expone.

---

## Mapeo por capas y archivos que cambiarían

### Takeaway

La arquitectura natural es: `Core` (primitivas/contraste) → `Dsl` (tokens, catálogo, resolución, `Element.Theme`, `Paint`/`ToLayout`) → `Controls` (consumo y defaults por componente) → `Designer` (preview, chrome, inspector, codegen) → `IDE` (estado, selección, persistencia, sistema, ajustes). `Elmish` entrega/invalida el tema; `Platform` expone el tema del sistema; `Renderer` solo aporta primitivas.

### Cited Findings

#### 1. Diagrama de capas propuesto

```
Fenix.Core
  Color, TextStyle, Shadow, Contrast, Color.mix/tint (propuesto)
        |
        v
Fenix.Dsl
  ThemePalette / ThemeColorSet / ThemeState / ThemeTokens
  ThemeVariant (Light|Dark|System|HighContrast)
  Themes.dark / Themes.light / Themes.highContrast
  ExtendedTheme (resuelto) + Theme.resolve
  Element.Theme + Props.theme + precedencia
  Paint / ToLayout consumen tokens resueltos
        |
        v
Fenix.Controls
  ThemeComponents (Button/Input/Tab/Menu/Table/Tree/Scrollbar/Tooltip/Dialog)
  ThemeSyntax (CodeEditor), ThemeDiff (DiffViewer), ThemeLog (OutputPanel)
  IconTheme + StudioIcon adapter
        |
        v
Fenix.Designer
  preview theme + chrome tematizado
  inspector token-aware + generador con referencias al tema
        |
        v
Fenix.IDE
  ThemeState + catálogo/selección + persistencia
  settings UI + system theme + live switch
```

`Fenix.Elmish` acompaña a `Dsl` en la entrega/invalidación (`Render.run`, `injectTheme`, cache). `Fenix.Platform` expone tema del sistema/acento/cursores. `Fenix.Render` no conoce semántica de tema.

#### 2. Correspondencia KDE → Fenix (propuesta)

La terminología KDE se toma de las notas hermanas; los roles exactos y su semántica están en `research_notes/Sistema de temas KDE Plasma/02-colores-y-accentos.md:15-16`, `:21-24`, `:39-40`.

| KDE (set.role/estado) | Fenix hoy | Gap |
|---|---|---|
| `Window.BackgroundNormal` | `Background` — `Types.fs:47`; `Theme.canvas` — `Model.fs:412` | Sin `BackgroundAlternate`, sin `[Inactive]` |
| `View.BackgroundNormal` | `Surface` — `Types.fs:48` | Sin `BackgroundAlternate`; `View.ForegroundNormal` mapea a `Text.Primary` |
| `Button.BackgroundNormal` / `ForegroundNormal` | No hay token; `Paint` solo pinta hover/pressed/disabled — `Paint.fs:216-256` | Sin fondo/borde/texto por defecto de botón |
| `Selection.BackgroundNormal` / `ForegroundNormal` | `Accent.Subtle` + `Text.OnAccent` — `Types.fs:70`, `:84-89`; selección de TextInput en `TextInput.fs:234` | Sin selección inactiva; sin `Selection` como set |
| `Tooltip.*` | No existe | Sin tooltip |
| `Header.*` | No existe; `menuBar` alias — `Model.fs:407` | Sin set `Header` |
| `Complementary.*` | No existe | Sin set invertido |
| `ForegroundLink` / `ForegroundVisited` | No existe | Sin links |
| `ForegroundNegative/Neutral/Positive` | `Danger/Warning/Success` — `Types.fs:54-56` | Mapeo directo, sin estados |
| `DecorationFocus` / `DecorationHover` | `Accent.Primary` (focus ring) — `Paint.fs:384`; `Interactive.HoverBorder` — `Paint.fs:253` | Sin tokens `DecorationFocus/Hover` |
| `[ColorEffects:Disabled]` / `[ColorEffects:Inactive]` | `Interactive.Disabled*` — `Types.fs:109-115` | Sin estado inactivo de ventana; sin efectos de shade/tint/desaturate públicos (`Paint.mix` es privado, `Paint.fs:19-28`) |
| `BackgroundAlternate` | No existe | Sin filas alternas de tablas/listas |
| Acento materializado en el esquema | `ThemeAccent` con 3 colores — `Types.fs:21-24` | Sin `Pressed/Disabled/OnAccent` derivado; sin acento configurable |

#### 3. Archivos que cambiarían (propuesta)

| Capa | Archivos actuales | Cambio propuesto |
|---|---|---|
| `Fenix.Core` | `src/Fenix.Core/Types.fs` (Color/TextStyle/Shadow), `src/Fenix.Core/Contrast.fs` | Añadir `Color.mix/tint/lighten/darken` reutilizable (hoy `Paint.mix` privado, `Paint.fs:19-28`); opcionalmente `FontWeight`/`LineHeight` en `TextStyle` |
| `Fenix.Dsl` | `Types.fs` (tema/Element), `ThemeUtils.fs`, `Props.fs`, `Paint.fs`, `ToLayout.fs`, `ContrastAudit.fs`, `Fenix.Dsl.fsproj` | Nuevos `ThemePalette.fs`, `ThemeCatalog.fs`, `ThemeResolver.fs`; `ThemeVariant`; `ThemeColorSet`/`ThemeState`; `ThemeTypography/Spacing/Radius/Elevation/Motion/Components/Syntax`; `Themes.dark/light/highContrast`; precedencia de `Element.Theme`; `Paint`/`ToLayout` con tema resuelto; auditoría por variante |
| `Fenix.Controls` | `TextInput.fs`, `Checkbox.fs`, `RadioButton.fs`, `Slider.fs`, `ComboBox.fs`, `TabControl.fs`, `Menu.fs`, `ToolBar.fs`, `TreeView.fs`, `ListView.fs`, `DataGrid.fs`, `Dialog.fs`, `DocumentTabs.fs`, `OutputPanel.fs`, `SearchPanel.fs`, `ScrollContainer.fs`, `Splitter.fs`, `CodeEditor.fs`, `PropertyInputs.fs`, `StudioIcon.fs`, `DiffViewer.fs` | Migrar colores/tamaños a tokens de componente; `ThemeSyntax` en CodeEditor; `ThemeScrollbar` unificado (hoy hay 5 implementaciones; 3 con colores hardcodeados: `CodeEditor.fs:895-897`, `DataGrid.fs:472-474`, `ListView.fs:191-193`, frente a `ScrollContainer.fs:167-168` y `OutputPanel.fs:249-250` que usan tokens); `ThemeDialog`/scrim; `IconTheme`; defaults de estilo |
| `Fenix.Elmish` | `Render.fs`, `DebugOverlay.fs` | `Render.run` con `themeProvider`/`themeVersion` o tema en modelo; `injectTheme` con precedencia; cache por `(stateView, themeVersion)`; invalidación de layout; overlay fuera del tema de producto |
| `Fenix.Designer` | `DesignerCanvas.fs`, `DesignerSurface.fs`, `DesignerGeometry.fs`, `DesignerHover.fs`, `ToolboxPalette.fs`, `PropertyInspector.fs`, `ComponentTree.fs`, `DesignerTypes.fs`, `DesignerDocument.fs`, `CodeGenerator.fs` | Pasar `theme` a todo el chrome; corregir fondo root `ExtendedTheme.Default.Background` (`DesignerCanvas.fs:190`); invalidar layout por tema (`DesignerSurface.fs:246-265`); selector de preview; inspector con `ColorRole`; codegen con `theme`/`Themes` en vez de `ExtendedTheme.Default` (`CodeGenerator.fs:313`, `:340`); defaults de documento con roles, no solo hex (`DesignerTypes.fs:79-90`, `DesignerDocument.fs:14-40`) |
| `Fenix.IDE` | `Model.fs`, `View.fs`, `TaskPanel.fs`, `Program.fs`, `Update.fs`, `LocalTools.fs`, `ProjectSystem.fs`, `StudioCapture.fs`, `StudioVerification.fs` | `ThemeState`/`ThemeVariant` en `IdeState`; `SetTheme`/`SetAccent`/`SetDensity` en `IdeMsg`; reemplazar `Theme.dark` (97 usos en `View.fs`, 43 en `TaskPanel.fs`) por `state.Theme`; settings UI; persistencia en `StudioLayout`/settings de usuario; sync con sistema; `StudioCapture` con `injectTheme` |
| `Fenix.Platform` | `Contracts.fs`, `SdlInput.fs`, `SdlServices.fs`, `SdlNative.fs`, `SdlWindow.fs` | **PROPUESTA**: `IThemeService`/`ApplicationEvent.ThemeChanged` (claro/oscuro, acento, alto contraste); cursor theme; si CSD, `StartSystemMove/Resize` y decoración |
| `Fenix.Render` | `Font.fs`, `UiRenderer.fs`, `ICanvas.fs`, `ImageOptions.fs`, `Layers.fs` | **PROPUESTA**: registro público de fuentes/asset store; helper 9-slice/frame sobre `ImageOptions.Source`; no meter semántica de tema |
| Samples | `samples/Sample.Counter/Program.fs`, `HelloWorld`, `TodoApp`, `TaskTracker`, `Http`, `Dashboard` | Migrar a `Themes.*`; `Counter` con toggle real; `ThemeGallery`; `Dashboard` con tema |
| Tests | `tests/Fenix.Dsl.Tests/PaintTests.fs`, `SemanticsTests.fs`, `ToLayoutTests.fs`; `tests/Fenix.Controls.Tests/*`; `tests/Fenix.Elmish.Tests/RuntimeTests.fs`; `tests/Fenix.Designer.Tests/*`; `tests/Fenix.IDE.Tests/*` | Tests de variantes, precedencia, live switch, cache, persistencia, syntax, iconos, preview, contraste por variante |

#### 4. Secuencia propuesta

1. **Contrato y catálogo**: `ThemeVariant`, `ThemeColorSet`, `ThemeState`, `ThemeTokens`, `Themes.dark/light/highContrast` en `Fenix.Dsl`; unificar `ExtendedTheme.Default` y `Theme.dark` en un solo catálogo público. **PROPUESTA**.
2. **Runtime**: tema en `IdeState` o `ThemeProvider`; `Render.run` recibe proveedor/version; `injectTheme` respeta `Element.Theme` explícito y hereda; cache de layout incluye tema. **PROPUESTA**.
3. **Controles**: tokens de componente, métricas en `ThemeMetrics` usadas por `ToLayout` y controles; `ThemeSyntax`/`ThemeScrollbar`/`ThemeDialog`; icon theme. **PROPUESTA**.
4. **Diseñador**: chrome tematizado, preview selector, inspector con roles, codegen con tema. **PROPUESTA**.
5. **Persistencia y sistema**: `ThemeId`/`Variant`/`Accent`/`Density` en `StudioLayout` y settings de usuario; `IThemeService`; alto contraste. **PROPUESTA**.
6. **Verificación y samples**: matriz de contraste/goldens por variante, tests de cambio en vivo, `Sample.ThemeGallery`. **PROPUESTA**.

### Inferences

- El orden anterior minimiza retrabajo: primero el contrato de datos y el runtime, luego los controles, luego la app. Si se empieza por los controles sin resolver precedencia/runtime, cada control habrá que tocarlo dos veces.
- `Fenix.Dsl` es el único lugar donde el catálogo puede ser compartido por samples, Designer e IDE sin violar capas; mover el catálogo a `Fenix.IDE` lo dejaría inaccesible para los samples (que no referencian IDE).
- `Fenix.Controls` no debe convertirse en dueño del catálogo: solo consume tokens y define defaults de componente.
- `Fenix.Designer` puede previsualizar cualquier tema si se le pasa; no debe decidir la política de la app.
- `Fenix.IDE` debe persistir IDs y preferencias, no el record resuelto; así los cambios de tokens no rompen archivos guardados.

### Gaps

- No hay `ThemePalette`/`ThemeCatalog`/`ThemeResolver`; todo está en `ExtendedTheme`.
- No hay `ThemeMetrics` ni `ThemeComponents`; `ToLayout` y los controles hardcodean métricas.
- No hay `ThemeSyntax`/`ThemeDiff`/`ThemeLog`; `CodeEditor`/`DiffViewer`/`OutputPanel` usan constantes o tokens generales.
- No hay `IconTheme`/`CursorTheme`/`AssetStore`/`FontRegistry`.
- No hay `IThemeService` ni eventos de tema del sistema.
- No hay persistencia de tema ni migración de settings.
- No hay tests de variantes/live switch; la suite actual solo cubre `ExtendedTheme.Default`.
- No hay sample de tema; `Sample.Counter` es un toggle parcial y el resto usa paletas crudas.

---

### Resumen operativo para el redactor

- **Tipo actual**: `ExtendedTheme` plano en `src/Fenix.Dsl/Types.fs:46-61`, default oscuro en `:63-115`; `Theme.dark` interno en `src/Fenix.IDE/Model.fs:392-423`; sin catálogo público ni variantes.
- **Consumo**: `Paint` usa `element.Theme` con fallback a `Default` (`src/Fenix.Dsl/Paint.fs:191`, `:371`); `ToLayout` solo usa el tema para `Text` (`src/Fenix.Dsl/ToLayout.fs:46-52`); los controles capturan `theme` en su `RenderCallback` (p. ej. `src/Fenix.Controls/TextInput.fs:145`); `injectTheme` pisa todo (`src/Fenix.Elmish/Render.fs:13-17`, `:556`).
- **Runtime**: `Render.run` recibe un `ExtendedTheme` fijo (`src/Fenix.Elmish/Render.fs:59-67`); no hay cambio en vivo; el roadmap lo confirma (`roadmap/plan/01-platform-runtime.md:46`).
- **Persistencia**: no hay tema en `StudioLayout` (`src/Fenix.IDE/LocalTools.fs:461-477`) ni en `WorkspaceState` (`src/Fenix.IDE/ProjectSystem.fs:38-42`); solo ratios, fuente y modo.
- **Diseñador**: preview recibe `Theme.dark` desde la IDE (`src/Fenix.IDE/View.fs:757-763`), pero `ToolboxPalette`/`PropertyInspector`/`ComponentTree` usan `Default`/hardcodeos (`src/Fenix.Designer/ToolboxPalette.fs:31-79`, `PropertyInspector.fs:199`, `ComponentTree.fs:20-62`) y el root del canvas siempre pinta `Default.Background` (`DesignerCanvas.fs:190`).
- **Tokens muertos**: `Gap` (0 usos en `src`), `Input.Border`, `Input.Text`, `Input.Placeholder` (solo tests); el placeholder real usa `Text.Secondary` (`TextInput.fs:160`).
- **Mayor riesgo**: el modelo de estilo de KDE Plasma (frames/9-slice/SVG, estados inactivos, sets/roles) no se puede expresar con `RenderCallback` imperativo + `ExtendedTheme` plano; hace falta una capa de `ThemeComponents`/`ControlStyle` y exponer `LayerOptions`/frames en el DSL.
- **Mayor oportunidad**: `Props.theme` + `Element.Theme` + `injectTheme` ya existen; corregir la precedencia (`explicit > heredado > Default`) y añadir un `themeVersion` al cache de layout resuelve gran parte del cambio en vivo sin reescribir Elmish.
- **Estado roadmap**: P10.G5 "Theme and assets" está planificado, no hecho (`roadmap/plan/10-renderer-and-gui.md:302`); P4.T10 "Settings" incluye tema pero está pendiente (`roadmap/plan/04-studio.md:41`); P3.T16 pide "selection colors from theme" en el canvas (`roadmap/plan/03-designer.md:46`).
