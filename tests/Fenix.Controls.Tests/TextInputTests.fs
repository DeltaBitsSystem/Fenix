module Fenix.Controls.Tests.TextInputTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Platform
open Fenix.Controls

let theme = ExtendedTheme.Default

type private CanvasCall =
    | DrawnText of string * Point * TextStyle
    | DrawnLine of Point * Point * StrokeStyle
    | DrawnRect of Rect * FillStyle option * StrokeStyle option
    | DrawnRoundedRect of Rect * FillStyle option * StrokeStyle option
    | Clipped of Rect

type private RecordingCanvas() =
    let calls = ResizeArray<CanvasCall>()

    member _.Calls = List.ofSeq calls

    interface ICanvas with
        member _.Clear _ = ()

        member _.DrawRect(rect, fill, stroke) =
            calls.Add(DrawnRect(rect, fill, stroke))

        member _.DrawRoundedRect(rect, _, fill, stroke) =
            calls.Add(DrawnRoundedRect(rect, fill, stroke))

        member _.DrawLine(start', finish, stroke) =
            calls.Add(DrawnLine(start', finish, stroke))

        member _.DrawText(text, point, style) =
            calls.Add(DrawnText(text, point, style))

        member _.MeasureText(text, _) =
            { Width = 8f * float32 text.Length
              Height = 18f
              Baseline = 14f }

        member _.DrawImage(_, _) = ()
        member _.PushClip rect = calls.Add(Clipped rect)
        member _.PopClip() = ()
        member _.PushTransform _ = ()
        member _.PopTransform() = ()
        member _.Save() = 0
        member _.RestoreTo _ = ()
        member _.DrawRectGradient(_, _, _) = ()
        member _.DrawRoundedRectGradient(_, _, _, _) = ()
        member _.DrawRectShadow(_, _, _, _) = ()
        member _.DrawRoundedRectShadow(_, _, _, _, _) = ()
        member _.DrawPath(_, _, _) = ()
        member _.PushLayer _ = ()
        member _.PopLayer() = ()
        member _.DrawImage(_, _, _) = ()

let private emptyNode =
    { Layout = LayoutProps.Default
      Children = [||]
      MeasureContent = None
      TextBlockData = None
      Parent = None
      CachedConstraint = None
      CachedMeasure = None
      CachedArrange = None
      IsMeasureValid = true
      IsArrangeValid = true }

let private rect =
    { X = 100f
      Y = 50f
      Width = 200f
      Height = 32f }

let private renderWith (area: Rect) (element: Element) (focused: bool) =
    let canvas = RecordingCanvas()

    let element =
        if focused then
            { element with
                Extra = element.Extra.Add(ElementKeys.IsFocused, box true) }
        else
            element

    let result =
        { Node = emptyNode
          Rect = area
          Children = [||] }

    match element.RenderCallback with
    | Some callback ->
        callback (canvas :> ICanvas) element result (fun text _ ->
            { Width = 8f * float32 text.Length
              Height = 18f
              Baseline = 14f })
    | None -> failwith "TextInput must expose a render callback"

    canvas

let private render element focused = renderWith rect element focused

let private caretLines (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnLine(start', _, _) -> Some start'
        | _ -> None)

let private selectionRects (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnRect(area, Some fill, None) when fill.Color = theme.Input.Selection -> Some area
        | _ -> None)

let private drawnTexts (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnText(text, point, style) -> Some(text, point, style)
        | _ -> None)

let private roundedRects (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnRoundedRect(rect, fill, stroke) -> Some(rect, fill, stroke)
        | _ -> None)

let private hovered: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add(ElementKeys.IsHovered, box true) }

let private pressed: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add(ElementKeys.IsPressed, box true) }

let private disabled: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add("controls.isEnabled", box false) }

let private noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let private press key modifiers (element: Element) =
    element.OnKeyDown |> Option.iter (fun handler -> handler key modifiers)

let private pointerDown point (element: Element) =
    element.OnPointerDown |> Option.iter (fun handler -> handler point)

let private pointerMove point (element: Element) =
    element.OnPointerMove |> Option.iter (fun handler -> handler point)

let private pointerUp point (element: Element) =
    element.OnPointerUp |> Option.iter (fun handler -> handler point)

let private copyText (element: Element) =
    element.OnCopy
    |> Option.map (fun handler -> handler ())
    |> Option.defaultValue ""

let private cutText (element: Element) =
    element.OnCut
    |> Option.map (fun handler -> handler ())
    |> Option.defaultValue ""

let tests =
    testList
        "TextInput"
        [ test "TextInput.create returns Element with Kind = TextInput" {
              let elem = TextInput.create theme "hello" "placeholder" [] ignore
              Expect.equal elem.Kind TextInput "Kind should be TextInput"
              Expect.equal elem.Text (Some "hello") "Text should be hello"
          }

          test "Enter submits a chat-style TextInput" {
              let mutable submitted = false

              let elem =
                  TextInput.create theme "hola" "Escribí…" [ onSubmit (fun () -> submitted <- true) ] ignore

              match elem.OnKeyDown with
              | Some handler ->
                  handler
                      Key.Enter
                      { Ctrl = false
                        Shift = false
                        Alt = false
                        Meta = false }
              | None -> failtest "TextInput must handle keys"

              Expect.isTrue submitted "Enter calls the submit handler"
          }
          test "masked TextInput renders bullets instead of the secret" {
              let secret = "sk-abcdef1234567890"
              let elem = TextInput.create theme secret "" [ masked true ] ignore
              let canvas = render elem false
              let texts = drawnTexts canvas |> List.map (fun (value, _, _) -> value)
              Expect.contains texts (String.replicate secret.Length "•") "The rendered text must be masked"

              Expect.isFalse
                  (texts |> List.exists (fun value -> value.Contains secret))
                  "Plaintext must not reach the canvas"

              Expect.isNone elem.OnCopy "Masked values are not copied to the clipboard"
              Expect.isNone elem.OnCut "Masked values are not cut to the clipboard"
          }

          test "TextInput.create stores caretPos in Extra" {
              let elem = TextInput.create theme "" "" [] ignore

              let caret =
                  elem.Extra.TryFind("controls.caretPos") |> Option.map (fun v -> v :?> int)

              Expect.equal caret (Some 0) "caretPos should be 0"
          }

          test "TextInput.create stores selectionStart in Extra" {
              let elem = TextInput.create theme "" "" [] ignore

              let sel =
                  elem.Extra.TryFind("controls.selectionStart") |> Option.map (fun v -> v :?> int)

              Expect.equal sel (Some 0) "selectionStart should be 0"
          }

          test "TextInput.create stores selectionEnd in Extra" {
              let elem = TextInput.create theme "" "" [] ignore

              let sel =
                  elem.Extra.TryFind("controls.selectionEnd") |> Option.map (fun v -> v :?> int)

              Expect.equal sel (Some 0) "selectionEnd should be 0"
          }

          test "TextInput.create applies props" {
              let elem = TextInput.create theme "x" "" [ width 200f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 200f)) "Width prop should be applied"
          }

          test "TextInput.create sets Theme" {
              let elem = TextInput.create theme "" "" [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "TextInput.create leaves the key to tree identity" {
              let elem = TextInput.create theme "abc" "Search" [] ignore
              Expect.isNone elem.Key "Key should be assigned from the tree path"
          }

          test "Resolved key is stable when the text changes" {
              let resolve text =
                  Fenix.Dsl.ControlState.resolve (ControlStateStore()) (TextInput.create theme text "Email" [] ignore)

              let first = resolve "a"

              Expect.isSome first.Key "A resolved key should exist"
              Expect.equal (resolve "ab").Key first.Key "Typing must not change the focus key"
              Expect.equal (resolve "").Key first.Key "Clearing the text must not change the focus key"
          }

          test "Key prop overrides the derived default" {
              let elem = TextInput.create theme "a" "Email" [ key "composer" ] ignore
              Expect.equal elem.Key (Some "composer") "User keys always win"
          }

          test "Different placeholders produce different keys" {
              let form =
                  { Element.Default with
                      Children =
                          [ TextInput.create theme "" "Email" [] ignore
                            TextInput.create theme "" "Password" [] ignore ] }
                  |> ControlState.resolve (ControlStateStore())

              Expect.notEqual form.Children.[0].Key form.Children.[1].Key "Siblings must not share a focus key"
          }

          test "TextInput.create has OnTextChanged handler" {
              let elem = TextInput.create theme "" "" [] ignore
              Expect.isSome elem.OnTextChanged "OnTextChanged should be set"
          }

          test "TextInput.create has OnFocus handler" {
              let elem = TextInput.create theme "" "" [] ignore
              Expect.isSome elem.OnFocus "OnFocus should be set"
          }

          test "TextInput.create has OnBlur handler" {
              let elem = TextInput.create theme "" "" [] ignore
              Expect.isSome elem.OnBlur "OnBlur should be set"
          }

          test "placeholder paints with the secondary text color" {
              let elem = TextInput.create theme "" "Search" [] ignore
              let canvas = render elem false

              match drawnTexts canvas |> List.tryLast with
              | Some(text, _, style) ->
                  Expect.equal text "Search" "Placeholder should be painted"
                  Expect.equal style.Color theme.Text.Secondary.Color "Placeholder should use the secondary color"
              | None -> failwith "Expected placeholder text to be painted"
          }

          test "caret is painted only while focused" {
              let elem = TextInput.create theme "hello" "" [] ignore

              Expect.isEmpty (caretLines (render elem false)) "Unfocused input must not paint a caret"
              Expect.hasLength (caretLines (render elem true)) 1 "Focused input must paint one steady caret"
          }

          test "click positions the caret using measured offsets" {
              let elem = TextInput.create theme "hello" "" [] ignore
              render elem true |> ignore

              pointerDown { X = 108f + 16f; Y = 60f } elem
              let caret = caretLines (render elem true) |> List.last

              Expect.equal caret.X 124f "Clicking after two characters should place the caret at 124"
              Expect.equal caret.Y 57f "Caret should start at the text top"

              pointerDown { X = 900f; Y = 60f } elem
              let clamped = caretLines (render elem true) |> List.last

              Expect.equal clamped.X 148f "Clicks past the end should clamp to the last character"
          }

          test "shift+arrow paints the selection range" {
              let elem = TextInput.create theme "hello" "" [] ignore
              press Key.Home noModifiers elem
              press Key.ArrowRight { noModifiers with Shift = true } elem
              press Key.ArrowRight { noModifiers with Shift = true } elem

              let canvas = render elem true
              let selections = selectionRects canvas

              Expect.hasLength selections 1 "A non-empty selection should paint one rectangle"
              Expect.equal selections.Head.X 108f "Selection should start at the text origin"
              Expect.equal selections.Head.Width 16f "Selection should cover two characters"

              let caret = caretLines canvas |> List.last
              Expect.equal caret.X 124f "Caret should follow the active selection end"
          }

          test "pointer drag extends the selection" {
              let elem = TextInput.create theme "hello" "" [] ignore
              render elem true |> ignore

              pointerDown { X = 120f; Y = 60f } elem
              pointerMove { X = 140f; Y = 60f } elem
              pointerUp { X = 140f; Y = 60f } elem

              let selections = selectionRects (render elem true)

              Expect.hasLength selections 1 "Dragging should paint a selection"
              Expect.equal selections.Head.X 116f "Drag selection should start at the grabbed character"

              Expect.equal selections.Head.Width 24f "Drag selection should cover the dragged range"
          }

          test "copy returns the selected text" {
              let elem = TextInput.create theme "hello" "" [] ignore
              press Key.Home noModifiers elem
              press Key.ArrowRight { noModifiers with Shift = true } elem
              press Key.ArrowRight { noModifiers with Shift = true } elem

              Expect.equal (copyText elem) "he" "Copy should expose the selected text"
          }

          test "copy without a selection returns an empty string" {
              let elem = TextInput.create theme "hello" "" [] ignore
              Expect.equal (copyText elem) "" "Copy without a selection should be empty"
          }

          test "cut removes the selection and reports the new text" {
              let mutable changed = []

              let elem =
                  TextInput.create theme "hello" "" [] (fun value -> changed <- changed @ [ value ])

              press Key.Home noModifiers elem
              press Key.ArrowRight { noModifiers with Shift = true } elem
              press Key.ArrowRight { noModifiers with Shift = true } elem

              Expect.equal (cutText elem) "he" "Cut should expose the removed text"
              Expect.equal changed [ "llo" ] "Cut should report the new text"

              let canvas = render elem true

              Expect.isTrue
                  (drawnTexts canvas |> List.exists (fun (text, _, _) -> text = "llo"))
                  "Cut text should be painted"
          }

          test "paste inserts at the caret and reports the new text" {
              let mutable changed = []

              let elem =
                  TextInput.create theme "ac" "" [] (fun value -> changed <- changed @ [ value ])

              elem.OnPaste |> Option.iter (fun handler -> handler "b")

              Expect.equal changed [ "acb" ] "Paste should report the inserted text"
          }

          test "backspace deletes and reports the new text" {
              let mutable changed = []

              let elem =
                  TextInput.create theme "abc" "" [] (fun value -> changed <- changed @ [ value ])

              press Key.Backspace noModifiers elem

              Expect.equal changed [ "ab" ] "Backspace should delete the last character"
          }

          test "long text scrolls horizontally while focused" {
              let value = String.replicate 40 "a"
              let elem = TextInput.create theme value "" [] ignore
              let narrow = { rect with Width = 100f }

              let unfocused = renderWith narrow elem false
              let initial = drawnTexts unfocused |> List.last |> (fun (_, point, _) -> point)

              Expect.equal initial.X 108f "Unfocused text should render from the content origin"

              let focused = renderWith narrow elem true
              let scrolled = drawnTexts focused |> List.last |> (fun (_, point, _) -> point)
              let caret = caretLines focused |> List.last

              Expect.isLessThan scrolled.X 100f "Focused long text should scroll inside the box"
              Expect.equal caret.X 192f "Caret should stay at the visible right edge"
          }

          test "TextInput advertises the text cursor" {
              let elem = TextInput.create theme "hello" "" [] ignore

              let cursor =
                  elem.Extra.TryFind ElementKeys.Cursor
                  |> Option.map (fun value -> value :?> Cursor)

              Expect.equal cursor (Some Cursor.Text) "Enabled text inputs use Cursor.Text"
          }

          test "TextInput hover accents the border" {
              let elem = TextInput.create theme "hello" "" [ hovered ] ignore
              let _, _, stroke = render elem false |> roundedRects |> List.head

              Expect.equal
                  stroke
                  (Some
                      { Width = theme.BorderWidth
                        Color = theme.Interactive.HoverBorder })
                  "Hover uses the interactive hover border"
          }

          test "TextInput pressed uses the pressed border" {
              let elem = TextInput.create theme "hello" "" [ pressed ] ignore
              let _, _, stroke = render elem false |> roundedRects |> List.head

              Expect.equal
                  stroke
                  (Some
                      { Width = theme.BorderWidth
                        Color = theme.Interactive.PressedBorder })
                  "Press uses the interactive pressed border"
          }

          test "disabled TextInput paints muted colors without a caret" {
              let elem = TextInput.create theme "hello" "" [ disabled ] ignore
              let canvas = render elem true
              let _, fill, stroke = roundedRects canvas |> List.head

              Expect.equal fill (Some { Color = theme.Interactive.DisabledBackground }) "Disabled background is muted"

              Expect.equal
                  stroke
                  (Some
                      { Width = theme.BorderWidth
                        Color = theme.Interactive.DisabledForeground })
                  "Disabled border is muted"

              Expect.equal
                  (drawnTexts canvas |> List.last |> (fun (_, _, style) -> style.Color))
                  theme.Interactive.DisabledForeground
                  "Disabled text is muted"

              Expect.isEmpty (caretLines canvas) "Disabled inputs do not paint a caret"
              Expect.isNone elem.OnClick "Disabled inputs are not clickable"
              Expect.isNone elem.OnFocus "Disabled inputs do not take focus"
          }

          test "disabled TextInput ignores keyboard and text input" {
              let mutable changes = []

              let elem =
                  TextInput.create theme "hello" "" [ disabled ] (fun value -> changes <- changes @ [ value ])

              press Key.Backspace noModifiers elem
              elem.OnTextChanged.Value "x"
              elem.OnPaste.Value "y"

              Expect.isEmpty changes "Disabled inputs do not change their text"
          } ]
