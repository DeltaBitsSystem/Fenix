namespace Fenix.Dsl

open Fenix.Core
open Fenix.Render
open Fenix.Layout

type ThemeVariant =
    | Light
    | Dark

type ThemeDensity =
    | Comfortable
    | Compact

type ThemeControlState =
    | Normal
    | Hover
    | Pressed
    | Selected
    | Focused
    | Disabled

type ThemeTextStyle =
    { FontFamily: string
      Size: float32
      Color: Color
      Bold: bool
      Italic: bool }

type ThemeText =
    { Primary: ThemeTextStyle
      Secondary: ThemeTextStyle
      Muted: ThemeTextStyle
      Dim: ThemeTextStyle
      OnAccent: ThemeTextStyle }

type ThemeBorder = { Default: Color; Width: float32 }

type ThemeAccent =
    { Primary: Color
      Hover: Color
      Subtle: Color }

type ThemeInput =
    { Background: Color
      Border: Color
      Text: Color
      Placeholder: Color
      Caret: Color
      Selection: Color
      SelectionText: Color
      HoverBorder: Color
      FocusBorder: Color
      DisabledBackground: Color
      DisabledText: Color
      Height: float32
      Radius: float32
      Padding: Edges }

type ThemeSlider =
    { Track: Color
      Fill: Color
      Thumb: Color
      ThumbHover: Color
      ThumbPressed: Color
      DisabledTrack: Color
      DisabledFill: Color
      DisabledThumb: Color
      Height: float32
      ThumbSize: float32 }

type ThemeInteractive =
    { HoverBackground: Color
      PressedBackground: Color
      HoverBorder: Color
      PressedBorder: Color
      DisabledBackground: Color
      DisabledForeground: Color }

type StateStyle =
    { Background: Color
      Foreground: Color
      Border: Color }

type ThemeControl =
    { Normal: StateStyle
      Hover: StateStyle
      Pressed: StateStyle
      Selected: StateStyle
      Disabled: StateStyle
      Focus: StateStyle
      Radius: float32
      Padding: Edges
      MinHeight: float32
      MinWidth: float32 }

    member this.For(state: ThemeControlState) =
        match state with
        | Normal -> this.Normal
        | Hover -> this.Hover
        | Pressed -> this.Pressed
        | Selected -> this.Selected
        | Focused -> this.Focus
        | Disabled -> this.Disabled

module ThemeControl =
    let private state background foreground border =
        { Background = background
          Foreground = foreground
          Border = border }

    let create normal hover pressed selected disabled focus radius padding minHeight minWidth =
        { Normal = normal
          Hover = hover
          Pressed = pressed
          Selected = selected
          Disabled = disabled
          Focus = focus
          Radius = radius
          Padding = padding
          MinHeight = minHeight
          MinWidth = minWidth }

    let simple
        background
        foreground
        border
        hoverBackground
        pressedBackground
        selectedBackground
        disabledBackground
        disabledForeground
        focusBorder
        radius
        padding
        minHeight
        minWidth
        =
        create
            (state background foreground border)
            (state hoverBackground foreground border)
            (state pressedBackground foreground border)
            (state selectedBackground foreground border)
            (state disabledBackground disabledForeground disabledForeground)
            (state background foreground focusBorder)
            radius
            padding
            minHeight
            minWidth

type ThemeChrome =
    { MenuBar: Color
      Toolbar: Color
      Sidebar: Color
      StatusBar: Color
      Canvas: Color
      Border: Color }

type ThemeTypography =
    { Display: ThemeTextStyle
      Title: ThemeTextStyle
      Heading: ThemeTextStyle
      Body: ThemeTextStyle
      Label: ThemeTextStyle
      Caption: ThemeTextStyle
      Code: ThemeTextStyle
      UiFamily: string
      MonoFamily: string }

type ThemeMetrics =
    { SpacingXs: float32
      SpacingSm: float32
      SpacingMd: float32
      SpacingLg: float32
      SpacingXl: float32
      ControlRadius: float32
      ButtonHeight: float32
      InputHeight: float32
      MenuItemHeight: float32
      TabHeight: float32
      CheckboxSize: float32
      RadioSize: float32
      SliderHeight: float32
      SliderThumb: float32
      ScrollbarWidth: float32
      FocusWidth: float32
      BorderWidth: float32
      MenuBarHeight: float32
      ToolbarHeight: float32
      PanelHeaderHeight: float32
      TabBarHeight: float32
      StatusBarHeight: float32
      RailWidth: float32 }

    static member Comfortable =
        { SpacingXs = 2f
          SpacingSm = 4f
          SpacingMd = 8f
          SpacingLg = 12f
          SpacingXl = 16f
          ControlRadius = 6f
          ButtonHeight = 28f
          InputHeight = 32f
          MenuItemHeight = 28f
          TabHeight = 36f
          CheckboxSize = 16f
          RadioSize = 16f
          SliderHeight = 6f
          SliderThumb = 14f
          ScrollbarWidth = 8f
          FocusWidth = 2f
          BorderWidth = 1f
          MenuBarHeight = 34f
          ToolbarHeight = 42f
          PanelHeaderHeight = 36f
          TabBarHeight = 36f
          StatusBarHeight = 26f
          RailWidth = 84f }

    static member Compact =
        { ThemeMetrics.Comfortable with
            SpacingSm = 2f
            SpacingMd = 6f
            SpacingLg = 9f
            SpacingXl = 12f
            ButtonHeight = 24f
            InputHeight = 28f
            MenuItemHeight = 24f
            TabHeight = 26f
            CheckboxSize = 14f
            RadioSize = 14f
            SliderHeight = 4f
            SliderThumb = 12f
            ScrollbarWidth = 8f }

type ThemeEditor =
    { Background: Color
      Gutter: Color
      GutterBorder: Color
      CurrentLine: Color
      Selection: Color
      LineNumber: Color
      ActiveLineNumber: Color
      Cursor: Color
      IndentGuide: Color }

type ThemeDialog =
    { Surface: Color
      TitleBackground: Color
      TitleText: Color
      BodyText: Color
      Scrim: Color
      Border: Color
      Radius: float32 }

type ThemeScrollbar =
    { Track: Color
      Thumb: Color
      ThumbHover: Color
      ThumbPressed: Color
      Width: float32
      Radius: float32 }

type ThemeTable =
    { HeaderBackground: Color
      HeaderText: Color
      RowBackground: Color
      AlternateRowBackground: Color
      RowText: Color
      Grid: Color
      SelectedBackground: Color
      SelectedText: Color }

type ThemeSyntax =
    { Keyword: Color
      StringLiteral: Color
      Comment: Color
      NumberLiteral: Color
      TypeName: Color
      FunctionName: Color
      Operator: Color
      Punctuation: Color
      Attribute: Color
      MultiLineComment: Color
      MultiLineString: Color
      QuotedIdentifier: Color
      LineNumber: Color
      CurrentLine: Color
      Selection: Color
      Gutter: Color }

type ThemeDiff =
    { Addition: Color
      Deletion: Color
      Hunk: Color
      Header: Color
      Context: Color }

type ThemeOutput =
    { Info: Color
      Success: Color
      Warning: Color
      Error: Color
      Text: Color
      Background: Color }

type ThemeTerminal =
    { Background: Color
      Foreground: Color
      Cursor: Color
      CursorText: Color
      Selection: Color
      SelectionText: Color
      Black: Color
      Red: Color
      Green: Color
      Yellow: Color
      Blue: Color
      Magenta: Color
      Cyan: Color
      White: Color
      BrightBlack: Color
      BrightRed: Color
      BrightGreen: Color
      BrightYellow: Color
      BrightBlue: Color
      BrightMagenta: Color
      BrightCyan: Color
      BrightWhite: Color
      FontFamily: string
      FontSize: float32
      LineHeight: float32
      Padding: float32 }

type ThemeIcons =
    { Tint: Color
      HoverTint: Color
      DisabledTint: Color
      Size: float32 }

type ThemeFocus =
    { Color: Color
      Width: float32
      Offset: float32
      Radius: float32 }

type Theme =
    { Name: string
      Variant: ThemeVariant
      Density: ThemeDensity
      Background: Color
      Surface: Color
      SurfaceRaised: Color
      Accent: ThemeAccent
      Text: ThemeText
      Border: ThemeBorder
      BorderWidth: float32
      Danger: Color
      Success: Color
      Warning: Color
      Info: Color
      CornerRadius: float32
      Gap: float32
      Input: ThemeInput
      Slider: ThemeSlider
      Interactive: ThemeInteractive
      Chrome: ThemeChrome
      Typography: ThemeTypography
      Metrics: ThemeMetrics
      Button: ThemeControl
      TextField: ThemeControl
      Checkbox: ThemeControl
      RadioButton: ThemeControl
      MenuItem: ThemeControl
      Tab: ThemeControl
      TableRow: ThemeControl
      TreeItem: ThemeControl
      Tooltip: ThemeControl
      Editor: ThemeEditor
      Dialog: ThemeDialog
      Scrollbar: ThemeScrollbar
      Table: ThemeTable
      Syntax: ThemeSyntax
      Diff: ThemeDiff
      Output: ThemeOutput
      Terminal: ThemeTerminal
      Icons: ThemeIcons
      Focus: ThemeFocus
      Overlay: Color
      Grid: Color }

    static member Default =
        let ts family size color bold italic =
            { FontFamily = family
              Size = size
              Color = color
              Bold = bold
              Italic = italic }

        let state background foreground border =
            { Background = background
              Foreground = foreground
              Border = border }

        let textPrimary = ts "Inter" 16f (Color.rgb 230uy 237uy 243uy) false false
        let textSecondary = ts "Inter" 14f (Color.rgb 166uy 180uy 197uy) false false
        let textMuted = ts "Inter" 12f (Color.rgb 113uy 128uy 150uy) false false
        let textDim = ts "Inter" 14f (Color.rgb 208uy 217uy 228uy) false false
        let textOnAccent = ts "Inter" 14f Color.White false false
        let accent = Color.rgb 37uy 99uy 235uy
        let accentHover = Color.rgb 29uy 78uy 216uy
        let accentSubtle = Color.rgb 30uy 58uy 138uy
        let surface = Color.rgb 17uy 22uy 29uy
        let surfaceRaised = Color.rgb 26uy 33uy 43uy
        let border = Color.rgb 42uy 52uy 65uy
        let background = Color.rgb 11uy 15uy 20uy
        let hoverBackground = Color.rgb 32uy 40uy 51uy
        let pressedBackground = Color.rgb 22uy 28uy 36uy
        let disabledBackground = Color.rgb 18uy 23uy 30uy
        let disabledForeground = Color.rgb 100uy 115uy 134uy
        let hoverBorder = Color.rgb 107uy 161uy 255uy
        let pressedBorder = accent
        let transparent = Color.Transparent
        let metrics = ThemeMetrics.Comfortable

        let typography =
            { Display = ts "Inter" 24f textPrimary.Color true false
              Title = ts "Inter" 20f textPrimary.Color true false
              Heading = ts "Inter" 16f textPrimary.Color true false
              Body = textPrimary
              Label = ts "Inter" 12f textSecondary.Color false false
              Caption = ts "Inter" 11f textMuted.Color false false
              Code = ts "JetBrains Mono" 13f textPrimary.Color false false
              UiFamily = "Inter"
              MonoFamily = "JetBrains Mono" }

        let terminal =
            { Background = background
              Foreground = textPrimary.Color
              Cursor = accent
              CursorText = Color.White
              Selection = Color.rgba 37uy 99uy 235uy 80uy
              SelectionText = textPrimary.Color
              Black = Color.rgb 30uy 34uy 42uy
              Red = Color.rgb 224uy 108uy 117uy
              Green = Color.rgb 152uy 195uy 121uy
              Yellow = Color.rgb 229uy 192uy 123uy
              Blue = Color.rgb 97uy 175uy 239uy
              Magenta = Color.rgb 198uy 120uy 221uy
              Cyan = Color.rgb 86uy 182uy 194uy
              White = Color.rgb 171uy 178uy 191uy
              BrightBlack = Color.rgb 92uy 99uy 112uy
              BrightRed = Color.rgb 255uy 121uy 128uy
              BrightGreen = Color.rgb 186uy 230uy 150uy
              BrightYellow = Color.rgb 255uy 224uy 138uy
              BrightBlue = Color.rgb 130uy 200uy 255uy
              BrightMagenta = Color.rgb 220uy 150uy 255uy
              BrightCyan = Color.rgb 120uy 220uy 232uy
              BrightWhite = Color.rgb 255uy 255uy 255uy
              FontFamily = "JetBrains Mono"
              FontSize = 13f
              LineHeight = 1.3f
              Padding = 8f }

        let button =
            ThemeControl.create
                (state transparent textPrimary.Color transparent)
                (state hoverBackground textPrimary.Color hoverBorder)
                (state pressedBackground textPrimary.Color pressedBorder)
                (state accent textOnAccent.Color accent)
                (state disabledBackground disabledForeground disabledForeground)
                (state transparent textPrimary.Color accent)
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.ButtonHeight
                0f

        let textField =
            ThemeControl.simple
                pressedBackground
                textPrimary.Color
                border
                pressedBackground
                pressedBackground
                accentSubtle
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.InputHeight
                0f

        let check =
            ThemeControl.simple
                transparent
                textPrimary.Color
                border
                hoverBackground
                pressedBackground
                accent
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                Edges.Zero
                metrics.CheckboxSize
                metrics.CheckboxSize

        let menuItem =
            ThemeControl.simple
                transparent
                textDim.Color
                transparent
                hoverBackground
                pressedBackground
                accent
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.MenuItemHeight
                0f

        let tab =
            ThemeControl.simple
                transparent
                textSecondary.Color
                transparent
                hoverBackground
                pressedBackground
                accent
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.TabHeight
                0f

        let tableRow =
            ThemeControl.simple
                background
                textPrimary.Color
                transparent
                hoverBackground
                pressedBackground
                accentSubtle
                disabledBackground
                disabledForeground
                accent
                0f
                Edges.Zero
                metrics.ButtonHeight
                0f

        let treeItem =
            ThemeControl.simple
                transparent
                textPrimary.Color
                transparent
                hoverBackground
                pressedBackground
                accentSubtle
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                (Edges.Uniform 4f)
                metrics.ButtonHeight
                0f

        let tooltip =
            ThemeControl.simple
                surfaceRaised
                textPrimary.Color
                border
                surfaceRaised
                surfaceRaised
                surfaceRaised
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                (Edges.Uniform 8f)
                24f
                0f

        { Name = "Fenix Dark"
          Variant = Dark
          Density = Comfortable
          Background = background
          Surface = surface
          SurfaceRaised = surfaceRaised
          Accent =
            { Primary = accent
              Hover = accentHover
              Subtle = accentSubtle }
          Text =
            { Primary = textPrimary
              Secondary = textSecondary
              Muted = textMuted
              Dim = textDim
              OnAccent = textOnAccent }
          Border = { Default = border; Width = 1f }
          BorderWidth = 1f
          Danger = Color.rgb 239uy 68uy 68uy
          Success = Color.rgb 34uy 197uy 94uy
          Warning = Color.rgb 234uy 179uy 8uy
          Info = Color.rgb 56uy 189uy 248uy
          CornerRadius = metrics.ControlRadius
          Gap = metrics.SpacingMd
          Input =
            { Background = pressedBackground
              Border = border
              Text = textPrimary.Color
              Placeholder = textSecondary.Color
              Caret = textPrimary.Color
              Selection = accentSubtle
              SelectionText = textPrimary.Color
              HoverBorder = hoverBorder
              FocusBorder = accent
              DisabledBackground = disabledBackground
              DisabledText = disabledForeground
              Height = metrics.InputHeight
              Radius = metrics.ControlRadius
              Padding = Edges.Uniform 8f }
          Slider =
            { Track = hoverBackground
              Fill = accent
              Thumb = Color.White
              ThumbHover = Color.rgb 219uy 234uy 254uy
              ThumbPressed = Color.rgb 191uy 219uy 254uy
              DisabledTrack = disabledBackground
              DisabledFill = disabledForeground
              DisabledThumb = disabledForeground
              Height = metrics.SliderHeight
              ThumbSize = metrics.SliderThumb }
          Interactive =
            { HoverBackground = hoverBackground
              PressedBackground = pressedBackground
              HoverBorder = hoverBorder
              PressedBorder = pressedBorder
              DisabledBackground = disabledBackground
              DisabledForeground = disabledForeground }
          Chrome =
            { MenuBar = background
              Toolbar = surface
              Sidebar = Color.rgb 13uy 17uy 23uy
              StatusBar = background
              Canvas = background
              Border = border }
          Typography = typography
          Metrics = metrics
          Button = button
          TextField = textField
          Checkbox = check
          RadioButton =
            { check with
                Radius = metrics.RadioSize / 2f }
          MenuItem = menuItem
          Tab = tab
          TableRow = tableRow
          TreeItem = treeItem
          Tooltip = tooltip
          Editor =
            { Background = background
              Gutter = Color.rgb 9uy 12uy 17uy
              GutterBorder = border
              CurrentLine = Color.rgba 255uy 255uy 255uy 8uy
              Selection = Color.rgba 76uy 141uy 255uy 60uy
              LineNumber = Color.rgb 74uy 90uy 109uy
              ActiveLineNumber = textSecondary.Color
              Cursor = accent
              IndentGuide = Color.rgba 255uy 255uy 255uy 10uy }
          Dialog =
            { Surface = surfaceRaised
              TitleBackground = pressedBackground
              TitleText = textPrimary.Color
              BodyText = textSecondary.Color
              Scrim = Color.rgba 0uy 0uy 0uy 160uy
              Border = border
              Radius = metrics.ControlRadius }
          Scrollbar =
            { Track = Color.rgba 255uy 255uy 255uy 10uy
              Thumb = Color.rgba 180uy 190uy 205uy 110uy
              ThumbHover = Color.rgba 180uy 190uy 205uy 160uy
              ThumbPressed = accent
              Width = metrics.ScrollbarWidth
              Radius = 4f }
          Table =
            { HeaderBackground = surface
              HeaderText = textSecondary.Color
              RowBackground = background
              AlternateRowBackground = surface
              RowText = textPrimary.Color
              Grid = border
              SelectedBackground = accentSubtle
              SelectedText = textPrimary.Color }
          Syntax =
            { Keyword = Color.rgb 86uy 156uy 214uy
              StringLiteral = Color.rgb 214uy 157uy 133uy
              Comment = Color.rgb 87uy 166uy 74uy
              NumberLiteral = Color.rgb 181uy 206uy 168uy
              TypeName = Color.rgb 78uy 201uy 176uy
              FunctionName = Color.rgb 220uy 220uy 170uy
              Operator = Color.rgb 212uy 212uy 212uy
              Punctuation = Color.rgb 160uy 160uy 160uy
              Attribute = Color.rgb 216uy 160uy 223uy
              MultiLineComment = Color.rgb 87uy 166uy 74uy
              MultiLineString = Color.rgb 214uy 157uy 133uy
              QuotedIdentifier = Color.rgb 220uy 220uy 170uy
              LineNumber = Color.rgb 110uy 110uy 110uy
              CurrentLine = Color.rgba 255uy 255uy 255uy 15uy
              Selection = Color.rgba 59uy 130uy 246uy 90uy
              Gutter = pressedBackground }
          Diff =
            { Addition = Color.rgb 34uy 197uy 94uy
              Deletion = Color.rgb 239uy 68uy 68uy
              Hunk = accent
              Header = textPrimary.Color
              Context = textSecondary.Color }
          Output =
            { Info = Color.rgb 56uy 189uy 248uy
              Success = Color.rgb 34uy 197uy 94uy
              Warning = Color.rgb 234uy 179uy 8uy
              Error = Color.rgb 239uy 68uy 68uy
              Text = textPrimary.Color
              Background = background }
          Terminal = terminal
          Icons =
            { Tint = textSecondary.Color
              HoverTint = textPrimary.Color
              DisabledTint = disabledForeground
              Size = 24f }
          Focus =
            { Color = accent
              Width = metrics.FocusWidth
              Offset = 1f
              Radius = metrics.ControlRadius }
          Overlay = Color.rgba 0uy 0uy 0uy 160uy
          Grid = Color.rgba 148uy 163uy 184uy 28uy }

type ThemeSettings =
    { Variant: ThemeVariant
      Accent: Color
      Density: ThemeDensity }

type ExtendedTheme = Theme

[<RequireQualifiedAccess>]
type Role =
    | Window
    | Group
    | Label
    | Button
    | TextBox
    | CheckBox
    | RadioButton
    | Slider
    | ComboBox
    | Image
    | TabList
    | Tab
    | TabPanel
    | List
    | ListItem
    | Tree
    | TreeItem
    | Grid
    | Row
    | Cell
    | ColumnHeader
    | Menu
    | MenuBar
    | MenuItem
    | Toolbar
    | Separator
    | Dialog
    | ScrollArea
    | Log
    | Presentation
    | Custom of string

type SemanticRange =
    { Minimum: float32
      Maximum: float32
      Current: float32 }

type SemanticItem =
    { Label: string
      Selected: bool
      Expanded: bool option
      Level: int
      Cells: string list }

type Semantics =
    { Role: Role option
      Name: string option
      Description: string option
      Value: string option
      Checked: bool option
      Selected: bool option
      Expanded: bool option
      Disabled: bool
      Required: bool
      Invalid: bool
      Hidden: bool
      Range: SemanticRange option
      Headers: string list
      Items: SemanticItem list }

    static member Default =
        { Role = None
          Name = None
          Description = None
          Value = None
          Checked = None
          Selected = None
          Expanded = None
          Disabled = false
          Required = false
          Invalid = false
          Hidden = false
          Range = None
          Headers = []
          Items = [] }

type KeyRouting =
    | Standard
    | Raw

type ElementKind =
    | Box
    | Text
    | Button
    | TextInput
    | Image
    | Checkbox
    | RadioButton
    | Slider
    | ComboBox
    | ScrollContainer
    | TabControl
    | MenuItem
    | MenuBar
    | TreeView
    | ListView
    | DataGrid
    | Dialog
    | TextBlock
    | Custom of name: string

[<NoEquality; NoComparison>]
type Element =
    { Kind: ElementKind
      Style: LayoutProps
      Text: string option
      TextStyle: TextStyle option
      TextBlockData: TextBlockData option
      Background: FillStyle option
      Border: StrokeStyle option
      CornerRadius: float32 option
      OnClick: (unit -> unit) option
      OnTextChanged: (string -> unit) option
      OnTextCommitted: (string -> unit) option
      OnValueChanged: (float32 -> unit) option
      OnCheckedChanged: (bool -> unit) option
      OnFocus: (unit -> unit) option
      OnBlur: (unit -> unit) option
      OnMouseEnter: (unit -> unit) option
      OnMouseLeave: (unit -> unit) option
      OnScroll: (float32 -> unit) option
      OnPointerDown: (Point -> unit) option
      OnPointerPressed: (Fenix.Platform.PointerEvent -> unit) option
      OnPointerMove: (Point -> unit) option
      OnPointerUp: (Point -> unit) option
      OnKeyDown: (Fenix.Platform.Key -> Fenix.Platform.KeyModifiers -> unit) option
      KeyRouting: KeyRouting
      OnCopy: (unit -> string) option
      OnCut: (unit -> string) option
      OnPaste: (string -> unit) option
      OnCompositionChanged: (Fenix.Platform.TextComposition -> unit) option
      OnCompositionEnded: (unit -> unit) option
      Children: Element list
      Key: string option
      Extra: Map<string, obj>
      RenderCallback: (ICanvas -> Element -> LayoutResult -> (string -> TextStyle -> TextMetrics) -> unit) option
      Theme: ExtendedTheme option
      Gradient: LinearGradient option
      Shadow: Shadow option
      Image: ImageHandle option
      Semantics: Semantics }

    static member Default =
        { Kind = Box
          Style = LayoutProps.Default
          Text = None
          TextStyle = None
          TextBlockData = None
          Background = None
          Border = None
          CornerRadius = None
          OnClick = None
          OnTextChanged = None
          OnTextCommitted = None
          OnValueChanged = None
          OnCheckedChanged = None
          OnFocus = None
          OnBlur = None
          OnMouseEnter = None
          OnMouseLeave = None
          OnScroll = None
          OnPointerDown = None
          OnPointerPressed = None
          OnPointerMove = None
          OnPointerUp = None
          OnKeyDown = None
          KeyRouting = Standard
          OnCopy = None
          OnCut = None
          OnPaste = None
          OnCompositionChanged = None
          OnCompositionEnded = None
          Children = []
          Key = None
          Extra = Map.empty
          RenderCallback = None
          Theme = None
          Gradient = None
          Shadow = None
          Image = None
          Semantics = Semantics.Default }

type Prop = Element -> Element

type FocusRequest = { Key: string; Revision: int64 }

module ElementKeys =
    [<Literal>]
    let CursorAt = "element.cursorAt"

    [<Literal>]
    let FocusRequest = "element.focusRequest"

    [<Literal>]
    let IsFocused = "element.isFocused"

    [<Literal>]
    let StateBinder = "element.stateBinder"

    [<Literal>]
    let IsHovered = "element.isHovered"

    [<Literal>]
    let IsPressed = "element.isPressed"

    [<Literal>]
    let TextWrap = "text.wrap"

    [<Literal>]
    let TextMaxLines = "text.maxLines"

    [<Literal>]
    let Cursor = "element.cursor"

    [<Literal>]
    let Placeholder = "element.placeholder"

    [<Literal>]
    let OnSubmit = "element.onSubmit"

[<RequireQualifiedAccess>]
type Node =
    | Node of Element

    member this.Unwrap =
        match this with
        | Node e -> e
