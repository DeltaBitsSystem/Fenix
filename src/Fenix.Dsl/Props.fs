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

    /// Leaves out the focus ring, for an element that shows where the keyboard is by itself, such as a caret or the
    /// selected cell of a grid. It has to show it: without either, a keyboard user is lost.
    let drawsOwnFocus: Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.DrawsOwnFocus, box true) }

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

    /// Width as a share (0 to 100) of the parent's content width.
    let widthPercent (percent: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Width = Some(Dim.Percent percent) } }

    /// Height as a share (0 to 100) of the parent's content height. Inside a vertical scroll it is
    /// a share of the viewport.
    let heightPercent (percent: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        Height = Some(Dim.Percent percent) } }

    /// Width divided by height; the open axis follows the declared one, or the element fits the
    /// largest box of this shape when neither is declared.
    let aspectRatio (ratio: float32) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        AspectRatio = Some ratio } }

    let private placement (change: Placement -> Placement) : Prop =
        fun e ->
            let current =
                match e.Style.Position with
                | Absolute placement -> placement
                | Flow -> Placement.Default

            { e with
                Style =
                    { e.Style with
                        Position = Absolute(change current) } }

    /// Takes the element out of its parent's flow and places it against the parent's content box.
    /// Combine with `left`/`top`/`right`/`bottom`, `placeAt` and `anchor`.
    let absolute: Prop = placement id

    let left (offset: Dim) : Prop =
        placement (fun p -> { p with Left = Some offset })

    let top (offset: Dim) : Prop =
        placement (fun p -> { p with Top = Some offset })

    let right (offset: Dim) : Prop =
        placement (fun p -> { p with Right = Some offset })

    let bottom (offset: Dim) : Prop =
        placement (fun p -> { p with Bottom = Some offset })

    /// Places the element's anchor (top-left unless `anchor` says otherwise) at a point of the
    /// parent's content box, for markers on a pitch, a chart or a map.
    let placeAt (x: Dim) (y: Dim) : Prop =
        placement (fun p -> { p with Left = Some x; Top = Some y })

    /// The point of the element (0 to 1 of its own size) that lands on its offsets.
    let anchor (x: float32) (y: float32) : Prop =
        placement (fun p ->
            { p with
                Anchor = Some { X = x; Y = y } })

    /// Keeps an absolutely placed element inside its parent even when its offsets push it out.
    let clampInside: Prop = placement (fun p -> { p with ClampInside = true })

    /// Number of columns the element covers inside a `grid`.
    let gridSpan (columns: int) : Prop =
        fun e ->
            { e with
                Style =
                    { e.Style with
                        GridSpan = max 1 columns } }

    /// Space between grid rows when it should differ from the column gap.
    let rowGap (v: float32) : Prop =
        fun e ->
            match e.Style.Direction with
            | Direction.Grid template ->
                { e with
                    Style =
                        { e.Style with
                            Direction = Direction.Grid { template with RowGap = Some v } } }
            | _ -> e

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

    let private borderOf (element: Element) =
        element.Border
        |> Option.defaultValue
            { Width = 1f
              Color = Color.rgb 0uy 0uy 0uy }

    /// Width of the element border. Starts a one-colour border when `border` was not set, so
    /// `borderWidth` and `borderColor` can be written in either order.
    let borderWidth (v: float32) : Prop =
        fun e ->
            { e with
                Border = Some { borderOf e with Width = max 0f v } }

    /// Colour of the element border, with the same start-a-border behaviour as `borderWidth`.
    let borderColor (color: Color) : Prop =
        fun e ->
            { e with
                Border = Some { borderOf e with Color = color } }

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

    /// Paints the element and everything inside it at `v` (0 to 1) as one layer, so overlapping
    /// children do not show through each other. Hit testing is unchanged.
    let opacity (v: float32) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.Opacity, box (max 0f (min 1f v))) }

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

    /// Which theme button style a button paints with; `Secondary` when unset.
    let variant (value: ButtonVariant) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.ButtonVariant, box value) }

    /// Disables the element and explains why in its tooltip and accessible description.
    let disabledBecause (reason: string) : Prop =
        fun e ->
            let disabled =
                { e with
                    Extra = e.Extra.Add("controls.isEnabled", box false) }

            if System.String.IsNullOrWhiteSpace reason then
                disabled
            else
                { disabled with
                    Extra = disabled.Extra.Add(ElementKeys.Tooltip, box reason)
                    Semantics =
                        { disabled.Semantics with
                            Description = Some reason } }

    /// Upper-cases the element's text.
    let uppercase: Prop =
        fun e ->
            { e with
                Text = e.Text |> Option.map _.ToUpperInvariant() }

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

    /// Text in a semantic tone of the theme (success, danger, ...).
    let textTone (tone: Tone) : Prop =
        adjustText (fun theme style ->
            { style with
                Color = Tone.color theme tone })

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

    /// Pressing the chord anywhere in the window clicks this element, or focuses it when it is a text field. A disabled
    /// element ignores it, one behind a modal is out of reach, and the tooltip shows the chord. A chord without Ctrl or
    /// Alt gives way to a focused text field.
    let shortcut (chord: KeyChord) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.Shortcut, box chord) }

    let textMaxLines (v: int) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.TextMaxLines, box v) }

    let cursor (v: Fenix.Platform.Cursor) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.Cursor, box v) }

    /// Lets the mouse drag this element: a primary press followed by a move of a few
    /// pixels starts a drag that carries `payload` until the button is released over an
    /// element with a matching `onDrop`. A click still fires on press.
    let draggable (payload: obj) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.DragPayload, payload) }

    /// What follows the pointer while this element is dragged. Without it, a drag shows
    /// no preview, only the drop target's hover state.
    let dragPreview (preview: Element) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.DragPreview, box preview) }

    /// Accepts drops whose payload is a `'payload`; other payloads pass to the next
    /// target up the tree. The innermost accepting element under the pointer wins.
    let onDrop<'payload> (handler: 'payload -> unit) : Prop =
        let accepts (payload: obj) =
            match payload with
            | :? 'payload -> true
            | _ -> false

        let accept (payload: obj) =
            match payload with
            | :? 'payload as value ->
                handler value
                true
            | _ -> false

        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.DropTarget, box accept).Add(ElementKeys.DropAccepts, box accepts) }

    /// Called once when a drag starting on this element crosses the drag threshold.
    let onDragStart (handler: unit -> unit) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.OnDragStart, box handler) }

    /// Called when a drag starting on this element finishes (`true` if dropped on an accepting target).
    let onDragEnd (handler: bool -> unit) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.OnDragEnd, box handler) }

    /// Background used while an accepted payload is dragged over this element.
    let dragOverBackground (value: FillStyle) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.DragOverBackground, box value) }

    /// Border used while an accepted payload is dragged over this element.
    let dragOverBorder (value: StrokeStyle) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.DragOverBorder, box value) }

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

    /// The wheel in notches, with both axes and the modifiers, for content that scrolls both ways or zooms.
    let onWheel (v: Fenix.Platform.PointerEvent -> unit) : Prop = fun e -> { e with OnWheel = Some v }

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

    /// Where the caret of an element that draws itself is, in the window. It is asked after painting while the element
    /// has the focus, so that input methods for Chinese or Japanese open their lists beside it.
    let caretPlace (v: unit -> Rect option) : Prop =
        fun e ->
            { e with
                Extra = e.Extra.Add(ElementKeys.CaretPlace, box v) }

    let theme (t: Theme) : Prop = fun e -> { e with Theme = Some t }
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
