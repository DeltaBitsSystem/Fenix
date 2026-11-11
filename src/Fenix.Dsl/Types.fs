namespace Fenix.Dsl

open Fenix.Core
open Fenix.Render
open Fenix.Layout

type ThemeTextStyle =
    { FontFamily: string
      Size: float32
      Color: Color
      Bold: bool
      Italic: bool }

type ThemeText =
    { Primary: ThemeTextStyle
      Secondary: ThemeTextStyle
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
      Caret: Color }

type ThemeSlider =
    { Track: Color
      Fill: Color
      Thumb: Color }

type ThemeInteractive =
    { HoverBackground: Color
      PressedBackground: Color
      HoverBorder: Color
      PressedBorder: Color
      DisabledBackground: Color
      DisabledForeground: Color }

type ExtendedTheme =
    { Background: Color
      Surface: Color
      SurfaceRaised: Color
      Accent: ThemeAccent
      Text: ThemeText
      Border: ThemeBorder
      BorderWidth: float32
      Danger: Color
      Success: Color
      Warning: Color
      CornerRadius: float32
      Gap: float32
      Input: ThemeInput
      Slider: ThemeSlider
      Interactive: ThemeInteractive }

    static member Default =
        { Background = Color.rgb 15uy 23uy 42uy
          Surface = Color.rgb 30uy 41uy 59uy
          SurfaceRaised = Color.rgb 51uy 65uy 85uy
          Accent =
            { Primary = Color.rgb 37uy 99uy 235uy
              Hover = Color.rgb 29uy 78uy 216uy
              Subtle = Color.rgb 30uy 58uy 138uy }
          Text =
            { Primary =
                { FontFamily = "Arial"
                  Size = 16f
                  Color = Color.rgb 230uy 230uy 230uy
                  Bold = false
                  Italic = false }
              Secondary =
                { FontFamily = "Arial"
                  Size = 14f
                  Color = Color.rgb 160uy 174uy 194uy
                  Bold = false
                  Italic = false }
              OnAccent =
                { FontFamily = "Arial"
                  Size = 14f
                  Color = Color.White
                  Bold = false
                  Italic = false } }
          Border =
            { Default = Color.rgb 71uy 85uy 105uy
              Width = 1f }
          BorderWidth = 1f
          Danger = Color.rgb 239uy 68uy 68uy
          Success = Color.rgb 34uy 197uy 94uy
          Warning = Color.rgb 234uy 179uy 8uy
          CornerRadius = 6f
          Gap = 8f
          Input =
            { Background = Color.rgb 30uy 41uy 59uy
              Border = Color.rgb 71uy 85uy 105uy
              Text = Color.rgb 230uy 230uy 230uy
              Placeholder = Color.rgb 160uy 174uy 194uy
              Caret = Color.rgb 230uy 230uy 230uy }
          Slider =
            { Track = Color.rgb 51uy 65uy 85uy
              Fill = Color.rgb 37uy 99uy 235uy
              Thumb = Color.rgb 255uy 255uy 255uy }
          Interactive =
            { HoverBackground = Color.rgb 51uy 65uy 85uy
              PressedBackground = Color.rgb 30uy 41uy 59uy
              HoverBorder = Color.rgb 96uy 165uy 250uy
              PressedBorder = Color.rgb 37uy 99uy 235uy
              DisabledBackground = Color.rgb 24uy 33uy 48uy
              DisabledForeground = Color.rgb 100uy 116uy 139uy } }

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

[<RequireQualifiedAccess>]
type Node =
    | Node of Element

    member this.Unwrap =
        match this with
        | Node e -> e
