namespace Fenix.Dsl

open Fenix.Core
open Fenix.Layout

type TextAlign =
    | Left
    | Center
    | Right

module Props =
    let onPointerPressed handler : Prop =
        fun element ->
            { element with
                OnPointerPressed = Some handler }

    let requestFocus key revision : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add(ElementKeys.FocusRequest, box { Key = key; Revision = revision }) }

    let enabled value : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("controls.isEnabled", box value) }

    let private withSemantics change : Prop =
        fun element ->
            { element with
                Semantics = change element.Semantics }

    let role value : Prop =
        withSemantics (fun s -> { s with Role = Some value })

    let accessibleName value : Prop =
        withSemantics (fun s -> { s with Name = Some value })

    let accessibleDescription value : Prop =
        withSemantics (fun s -> { s with Description = Some value })

    let accessibleValue value : Prop =
        withSemantics (fun s -> { s with Value = Some value })

    let required value : Prop =
        withSemantics (fun s -> { s with Required = value })

    let invalid value : Prop =
        withSemantics (fun s -> { s with Invalid = value })

    let decorative: Prop =
        withSemantics (fun s -> { s with Role = Some Role.Presentation })

    let masked value : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("controls.masked", box value) }

    let onSubmit handler : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add(ElementKeys.OnSubmit, box handler) }

    let direction value : Prop =
        fun element ->
            { element with
                Style = { element.Style with Direction = value } }

    // Layout
    let gap (v: float32) : Prop =
        fun e ->
            { e with
                Style = { e.Style with Gap = v } }

    let padding (v: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Padding = Edges.Uniform v } }

    let paddingHorizontal (v: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Padding =
                            { e.Style.Padding with
                                Left = v
                                Right = v } } }

    let paddingVertical (v: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Padding =
                            { e.Style.Padding with
                                Top = v
                                Bottom = v } } }

    let paddingLeft (v: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Padding = { e.Style.Padding with Left = v } } }

    let paddingRight (v: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Padding = { e.Style.Padding with Right = v } } }

    let paddingTop (v: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Padding = { e.Style.Padding with Top = v } } }

    let paddingBottom (v: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Padding = { e.Style.Padding with Bottom = v } } }

    let width (v: float32) : Prop =
        fun e ->
            { e with
                Style = { e.Style with Width = Some(Dim.Px v) } }

    let height (v: float32) : Prop =
        fun e ->
            { e with
                Style = { e.Style with Height = Some(Dim.Px v) } }

    let widthFill: Prop =
        fun e ->
            { e with
                Style = { e.Style with Width = Some Dim.Fill } }

    let heightFill: Prop =
        fun e ->
            { e with
                Style = { e.Style with Height = Some Dim.Fill } }

    let minWidth (v: float32) : Prop =
        fun e ->
            { e with
                Style = { e.Style with MinWidth = Some v } }

    let maxWidth (v: float32) : Prop =
        fun e ->
            { e with
                Style = { e.Style with MaxWidth = Some v } }

    let minHeight (v: float32) : Prop =
        fun e ->
            { e with
                Style = { e.Style with MinHeight = Some v } }

    let maxHeight (v: float32) : Prop =
        fun e ->
            { e with
                Style = { e.Style with MaxHeight = Some v } }

    let margin (v: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Margin = Edges.Uniform v } }

    let justify (v: Justify) : Prop =
        fun e ->
            { e with
                Style = { e.Style with Justify = v } }

    let align (v: Align) : Prop =
        fun e ->
            { e with
                Style = { e.Style with Align = v } }

    let grow (v: float32) : Prop =
        fun e ->
            { e with
                Style = { e.Style with Grow = v } }

    let shrink (v: float32) : Prop =
        fun e ->
            { e with
                Style = { e.Style with Shrink = v } }

    /// `flex: 1` in CSS terms: share the remaining main-axis space instead of
    /// claiming the full available width. Equivalent to grow + shrink 1 +
    /// basis 0, which a bare `grow` does not do because the child is measured
    /// at the parent's maximum first.
    let flex (weight: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Grow = weight
                        Shrink = 1f
                        Basis = Some(Dim.Px 0f) } }

    let overflow (v: Overflow) : Prop =
        fun e ->
            { e with
                Style = { e.Style with Overflow = v } }

    let alignSelf (v: Align) : Prop =
        fun e ->
            { e with
                Style = { e.Style with AlignSelf = Some v } }

    let wrap (v: Wrap) : Prop =
        fun e ->
            { e with
                Style = { e.Style with Wrap = v } }

    let basis (v: Dim) : Prop =
        fun e ->
            { e with
                Style = { e.Style with Basis = Some v } }

    // Style
    let textStyle (v: TextStyle) : Prop = fun e -> { e with TextStyle = Some v }
    let background (v: FillStyle) : Prop = fun e -> { e with Background = Some v }
    let border (v: StrokeStyle) : Prop = fun e -> { e with Border = Some v }

    let private borderSide (key: string) (v: StrokeStyle) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(key, box v) }

    let borderTop (v: StrokeStyle) : Prop = borderSide ElementKeys.BorderTop v
    let borderRight (v: StrokeStyle) : Prop = borderSide ElementKeys.BorderRight v
    let borderBottom (v: StrokeStyle) : Prop = borderSide ElementKeys.BorderBottom v
    let borderLeft (v: StrokeStyle) : Prop = borderSide ElementKeys.BorderLeft v

    let cornerRadius (v: float32) : Prop =
        fun e -> { e with CornerRadius = Some v }

    let opacity (v: float32) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add("opacity", box v) }

    // Identity
    let key (v: string) : Prop = fun e -> { e with Key = Some v }

    // Text
    let textAlign (v: TextAlign) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add("textAlign", box v) }

    let textWrap (v: bool) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.TextWrap, box v) }

    let ghost: Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.Ghost, box true) }

    let private adjustText (adjust: Theme -> TextStyle -> TextStyle) : Prop =
        fun e ->
            let combined =
                match e.Extra.TryFind ElementKeys.TextAdjust with
                | Some(:? (Theme -> TextStyle -> TextStyle) as previous) ->
                    fun theme style -> adjust theme (previous theme style)
                | _ -> adjust

            { e with
                Extra = e.Extra.Add(ElementKeys.TextAdjust, box combined) }

    let private ofThemeText (t: ThemeTextStyle) : TextStyle =
        { FontFamily = t.FontFamily
          Size = t.Size
          Color = t.Color
          Bold = t.Bold
          Italic = t.Italic }

    /// Starts from a theme typography role, e.g. `typography _.Title`.
    let typography (role: ThemeTypography -> ThemeTextStyle) : Prop =
        adjustText (fun theme _ -> ofThemeText (role theme.Typography))

    /// Takes the color of a theme text role, e.g. `textColor _.Muted`.
    let textColor (role: ThemeText -> ThemeTextStyle) : Prop =
        adjustText (fun theme style ->
            { style with
                Color = (role theme.Text).Color })

    let foreground (color: Color) : Prop =
        adjustText (fun _ style -> { style with Color = color })

    let fontSize (size: float32) : Prop =
        adjustText (fun _ style -> { style with Size = size })

    let fontFamily (family: string) : Prop =
        adjustText (fun _ style -> { style with FontFamily = family })

    let bold: Prop = adjustText (fun _ style -> { style with Bold = true })

    let italic: Prop = adjustText (fun _ style -> { style with Italic = true })

    let mono: Prop =
        adjustText (fun theme style ->
            { style with
                FontFamily = theme.Typography.MonoFamily })

    /// Props that need the theme, resolved when the theme is injected:
    /// `themed (fun t -> [ background { Color = t.SurfaceRaised } ])`.
    /// The view stays theme-free and follows live theme switches.
    let themed (props: Theme -> Prop list) : Prop =
        fun e ->
            let apply theme element =
                List.fold (fun element prop -> prop element) element (props theme)

            let combined =
                match e.Extra.TryFind ElementKeys.Themed with
                | Some(:? (Theme -> Element -> Element) as previous) ->
                    fun theme element -> apply theme (previous theme element)
                | _ -> apply

            { e with
                Extra = e.Extra.Add(ElementKeys.Themed, box combined) }

    let tooltip (text: string) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.Tooltip, box text) }

    let textMaxLines (v: int) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.TextMaxLines, box v) }

    let cursor (v: Fenix.Platform.Cursor) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.Cursor, box v) }

    // Events
    let onClick (v: unit -> unit) : Prop = fun e -> { e with OnClick = Some v }

    let onTextChanged (v: string -> unit) : Prop =
        fun e -> { e with OnTextChanged = Some v }

    let onTextCommitted (v: string -> unit) : Prop =
        fun e -> { e with OnTextCommitted = Some v }

    let keyRouting (value: KeyRouting) : Prop = fun e -> { e with KeyRouting = value }

    let onValueChanged (v: float32 -> unit) : Prop =
        fun e -> { e with OnValueChanged = Some v }

    let onCheckedChanged (v: bool -> unit) : Prop =
        fun e -> { e with OnCheckedChanged = Some v }

    let onFocus (v: unit -> unit) : Prop = fun e -> { e with OnFocus = Some v }
    let onBlur (v: unit -> unit) : Prop = fun e -> { e with OnBlur = Some v }

    let onMouseEnter (v: unit -> unit) : Prop =
        fun e -> { e with OnMouseEnter = Some v }

    let onMouseLeave (v: unit -> unit) : Prop =
        fun e -> { e with OnMouseLeave = Some v }

    let onScroll (v: float32 -> unit) : Prop = fun e -> { e with OnScroll = Some v }

    let onPointerDown (v: Point -> unit) : Prop =
        fun e -> { e with OnPointerDown = Some v }

    let onPointerMove (v: Point -> unit) : Prop =
        fun e -> { e with OnPointerMove = Some v }

    let onPointerUp (v: Point -> unit) : Prop =
        fun e -> { e with OnPointerUp = Some v }

    let onKeyDown (v: Fenix.Platform.Key -> Fenix.Platform.KeyModifiers -> unit) : Prop =
        fun e -> { e with OnKeyDown = Some v }

    let onCopy (v: unit -> string) : Prop = fun e -> { e with OnCopy = Some v }
    let onCut (v: unit -> string) : Prop = fun e -> { e with OnCut = Some v }
    let onPaste (v: string -> unit) : Prop = fun e -> { e with OnPaste = Some v }

    let onCompositionChanged (v: Fenix.Platform.TextComposition -> unit) : Prop =
        fun e -> { e with OnCompositionChanged = Some v }

    let onCompositionEnded (v: unit -> unit) : Prop =
        fun e -> { e with OnCompositionEnded = Some v }

    let theme (t: ExtendedTheme) : Prop = fun e -> { e with Theme = Some t }
    let gradient (g: LinearGradient) : Prop = fun e -> { e with Gradient = Some g }
    let shadow (s: Shadow) : Prop = fun e -> { e with Shadow = Some s }

    // TextBlock configuration
    let withLineNumbers (color: Color) (width: float32) : Prop =
        fun e ->
            let data = e.TextBlockData |> Option.defaultValue TextBlockData.Default

            { e with
                TextBlockData =
                    Some
                        { data with
                            ShowLineNumbers = true
                            LineNumberColor = color
                            LineNumberWidth = width } }

    let currentLine (line: int) (highlight: Color) : Prop =
        fun e ->
            let data = e.TextBlockData |> Option.defaultValue TextBlockData.Default

            { e with
                TextBlockData =
                    Some
                        { data with
                            CurrentLine = line
                            CurrentLineHighlight = highlight } }

    let lineHeight (v: float32) : Prop =
        fun e ->
            let data = e.TextBlockData |> Option.defaultValue TextBlockData.Default

            { e with
                TextBlockData = Some { data with LineHeight = v } }
