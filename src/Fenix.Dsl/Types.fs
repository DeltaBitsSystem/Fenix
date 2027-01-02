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

[<RequireQualifiedAccess>]
type Tone =
    | Neutral
    | Accent
    | Info
    | Success
    | Warning
    | Danger
    | Highlight

[<RequireQualifiedAccess>]
type ButtonVariant =
    | Primary
    | Secondary
    | Ghost
    | Danger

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
      Faint: ThemeTextStyle
      OnAccent: ThemeTextStyle }

type ThemeBorder =
    { Default: Color
      Strong: Color
      Width: float32 }

type ThemeAccent =
    { Primary: Color
      Hover: Color
      Pressed: Color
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

type ThemeButtons =
    { Primary: ThemeControl
      Secondary: ThemeControl
      Ghost: ThemeControl
      Danger: ThemeControl }

    member this.For(variant: ButtonVariant) =
        match variant with
        | ButtonVariant.Primary -> this.Primary
        | ButtonVariant.Secondary -> this.Secondary
        | ButtonVariant.Ghost -> this.Ghost
        | ButtonVariant.Danger -> this.Danger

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
      Overline: ThemeTextStyle
      Code: ThemeTextStyle
      UiFamily: string
      DisplayFamily: string
      MonoFamily: string
      UppercaseTitles: bool }

type ThemeMetrics =
    { SpacingXs: float32
      SpacingSm: float32
      SpacingMd: float32
      SpacingLg: float32
      SpacingXl: float32
      ControlRadius: float32
      CardRadius: float32
      CardPadding: float32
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
          CardRadius = 8f
          CardPadding = 16f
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
          MenuBarHeight = 32f
          ToolbarHeight = 36f
          PanelHeaderHeight = 32f
          TabBarHeight = 32f
          StatusBarHeight = 24f
          RailWidth = 44f }

    static member Compact =
        { ThemeMetrics.Comfortable with
            SpacingSm = 2f
            SpacingMd = 6f
            SpacingLg = 9f
            SpacingXl = 12f
            CardPadding = 12f
            ButtonHeight = 24f
            InputHeight = 28f
            MenuItemHeight = 24f
            TabHeight = 26f
            CheckboxSize = 14f
            RadioSize = 14f
            SliderHeight = 4f
            SliderThumb = 12f
            ScrollbarWidth = 8f
            MenuBarHeight = 28f
            ToolbarHeight = 32f
            PanelHeaderHeight = 28f
            TabBarHeight = 28f
            StatusBarHeight = 24f
            RailWidth = 40f }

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

/// The base colours and fonts a theme is derived from. `ThemeRecipe.palette` derives one from a
/// few OKLCH parameters; an app with its own brand fills one in and calls `Theme.fromPalette`.
type ThemePalette =
    { Variant: ThemeVariant
      Background: Color
      Chrome: Color
      Surface: Color
      SurfaceRaised: Color
      SurfaceSunken: Color
      Hover: Color
      Pressed: Color
      Border: Color
      BorderStrong: Color
      Text: Color
      TextSecondary: Color
      TextMuted: Color
      TextDim: Color
      TextFaint: Color
      Accent: Color
      AccentHover: Color
      AccentPressed: Color
      OnAccent: Color
      Info: Color
      Success: Color
      Warning: Color
      Danger: Color
      Highlight: Color
      DisabledSurface: Color
      DisabledText: Color
      Tooltip: Color
      TooltipText: Color
      UiFamily: string
      DisplayFamily: string
      MonoFamily: string }

type Theme =
    { Name: string
      Variant: ThemeVariant
      Density: ThemeDensity
      Background: Color
      Surface: Color
      SurfaceRaised: Color
      SurfaceSunken: Color
      Accent: ThemeAccent
      Text: ThemeText
      Border: ThemeBorder
      BorderWidth: float32
      Danger: Color
      Success: Color
      Warning: Color
      Info: Color
      Highlight: Color
      CornerRadius: float32
      Gap: float32
      Input: ThemeInput
      Slider: ThemeSlider
      Interactive: ThemeInteractive
      Chrome: ThemeChrome
      Typography: ThemeTypography
      Metrics: ThemeMetrics
      Buttons: ThemeButtons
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
      Icons: ThemeIcons
      Focus: ThemeFocus
      Overlay: Color
      Grid: Color }

module Tone =
    let color (theme: Theme) (tone: Tone) =
        match tone with
        | Tone.Neutral -> theme.Text.Secondary.Color
        | Tone.Accent -> theme.Accent.Primary
        | Tone.Info -> theme.Info
        | Tone.Success -> theme.Success
        | Tone.Warning -> theme.Warning
        | Tone.Danger -> theme.Danger
        | Tone.Highlight -> theme.Highlight

type ThemeSettings =
    { Recipe: string
      Accent: Color
      Density: ThemeDensity }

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
    {
        Kind: ElementKind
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
        /// The whole wheel event, with both axes and the modifiers. Takes the place of `OnScroll` for the wheel.
        OnWheel: (Fenix.Platform.PointerEvent -> unit) option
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
        Theme: Theme option
        Gradient: LinearGradient option
        Shadow: Shadow option
        Image: ImageHandle option
        Semantics: Semantics
    }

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
          OnWheel = None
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
    let CaretPlace = "element.caretPlace"

    /// A `Popup` the control opens over the page.
    [<Literal>]
    let Popup = "element.popup"

    [<Literal>]
    let FocusRequest = "element.focusRequest"

    [<Literal>]
    let IsFocused = "element.isFocused"

    [<Literal>]
    let DrawsOwnFocus = "element.drawsOwnFocus"

    [<Literal>]
    let StateBinder = "element.stateBinder"

    [<Literal>]
    let IsHovered = "element.isHovered"

    [<Literal>]
    let IsPressed = "element.isPressed"

    [<Literal>]
    let ScrollOffset = "element.scrollOffset"

    [<Literal>]
    let ScrollbarHit = "element.scrollbarHit"

    [<Literal>]
    let DragPayload = "element.dragPayload"

    [<Literal>]
    let DragPreview = "element.dragPreview"

    [<Literal>]
    let DropTarget = "element.dropTarget"

    [<Literal>]
    let DropAccepts = "element.dropAccepts"

    [<Literal>]
    let OnDragStart = "element.onDragStart"

    [<Literal>]
    let OnDragEnd = "element.onDragEnd"

    [<Literal>]
    let IsDragOver = "element.isDragOver"

    [<Literal>]
    let IsDragging = "element.isDragging"

    [<Literal>]
    let DragOverBackground = "element.dragOverBackground"

    [<Literal>]
    let DragOverBorder = "element.dragOverBorder"

    [<Literal>]
    let SceneViewport = "element.sceneViewport"

    [<Literal>]
    let TextWrap = "text.wrap"

    [<Literal>]
    let TextMaxLines = "text.maxLines"

    [<Literal>]
    let Opacity = "opacity"

    /// A `Deferred` builder: the element is replaced by what it builds from its stored state.
    let Deferred = "state.deferred"

    /// What the runtime keeps of a subtree built by `View.memo`: a `MemoizedTree`.
    [<Literal>]
    let Memoized = "view.memoized"

    let BorderTop = "border.top"

    [<Literal>]
    let BorderRight = "border.right"

    [<Literal>]
    let BorderBottom = "border.bottom"

    [<Literal>]
    let BorderLeft = "border.left"

    [<Literal>]
    let Cursor = "element.cursor"

    [<Literal>]
    let IsEnabled = "controls.isEnabled"

    [<Literal>]
    let TextAlign = "textAlign"

    [<Literal>]
    let Placeholder = "element.placeholder"

    [<Literal>]
    let OnSubmit = "element.onSubmit"

    [<Literal>]
    let Tooltip = "element.tooltip"

    [<Literal>]
    let Shortcut = "element.shortcut"

    [<Literal>]
    let ButtonVariant = "button.variant"

    [<Literal>]
    let TextAdjust = "text.adjust"

    [<Literal>]
    let IntrinsicSize = "element.intrinsicSize"

    [<Literal>]
    let Themed = "element.themed"

/// A key with the modifiers held down with it.
type KeyChord =
    { Key: Fenix.Platform.Key
      Ctrl: bool
      Shift: bool
      Alt: bool }

module KeyChord =
    let plain key =
        { Key = key
          Ctrl = false
          Shift = false
          Alt = false }

    let ctrl key = { plain key with Ctrl = true }
    let alt key = { plain key with Alt = true }

    /// The command key of a Mac counts as Ctrl, as it does for copy and paste.
    let ofEvent key (modifiers: Fenix.Platform.KeyModifiers) =
        { Key = key
          Ctrl = modifiers.Ctrl || modifiers.Meta
          Shift = modifiers.Shift
          Alt = modifiers.Alt }

    /// The name of a union's case comes from reflection, too slow for a toolbar that asks for the keys
    /// of all its commands in every view.
    let private names =
        System.Collections.Concurrent.ConcurrentDictionary<Fenix.Platform.Key, string>()

    /// The chord as a person reads it: "Ctrl+S", "Alt+1".
    let text (chord: KeyChord) =
        let name =
            match chord.Key with
            | Fenix.Platform.ArrowLeft -> "\u2190"
            | Fenix.Platform.ArrowRight -> "\u2192"
            | Fenix.Platform.ArrowUp -> "\u2191"
            | Fenix.Platform.ArrowDown -> "\u2193"
            | Fenix.Platform.Escape -> "Esc"
            | Fenix.Platform.Equals -> "+"
            | Fenix.Platform.Minus -> "-"
            | Fenix.Platform.Comma -> ","
            | Fenix.Platform.Period -> "."
            | Fenix.Platform.Semicolon -> ";"
            | Fenix.Platform.Slash -> "/"
            | Fenix.Platform.LeftBracket -> "["
            | Fenix.Platform.RightBracket -> "]"
            | Fenix.Platform.Backquote -> "`"
            | key -> names.GetOrAdd(key, fun key -> (string key).Replace("Key", "").Replace("Digit", ""))

        [ if chord.Ctrl then
              "Ctrl"
          if chord.Alt then
              "Alt"
          if chord.Shift then
              "Shift"
          name ]
        |> String.concat "+"

/// Typed reads of the element's extension bag, so controls do not each repeat the type tests.
module ElementExtra =
    let tryGet<'T> (key: string) (element: Element) : 'T option =
        match element.Extra.TryFind key with
        | Some(:? 'T as value) -> Some value
        | _ -> None

    let flag (key: string) (element: Element) =
        tryGet<bool> key element |> Option.defaultValue false

    let isEnabled (element: Element) =
        tryGet<bool> ElementKeys.IsEnabled element |> Option.defaultValue true

module ButtonVariant =
    let ofElement (element: Element) =
        match element.Extra.TryFind ElementKeys.ButtonVariant with
        | Some(:? ButtonVariant as variant) -> variant
        | _ -> ButtonVariant.Secondary

[<RequireQualifiedAccess>]
type Node =
    | Node of Element

    member this.Unwrap =
        match this with
        | Node e -> e
