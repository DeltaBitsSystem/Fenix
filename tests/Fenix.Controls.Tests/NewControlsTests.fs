module Fenix.Controls.Tests.NewControlsTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Render.Testing
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Platform

let private theme = ExtendedTheme.Default

let private noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let private layoutOf (element: Element) =
    let element = Fenix.Elmish.ElementTree.injectTheme theme element

    ToLayout.toLayoutNode (fun text style -> RecordingCanvas.MeasureText(text, style)) element
    |> LayoutCompute.compute { Width = 400f; Height = 300f }

let private paint (element: Element) =
    let element = Fenix.Elmish.ElementTree.injectTheme theme element
    let canvas = RecordingCanvas()

    let measure text style =
        RecordingCanvas.MeasureText(text, style)

    let layout =
        ToLayout.toLayoutNode measure element
        |> LayoutCompute.compute { Width = 400f; Height = 300f }

    Paint.paint measure canvas element layout
    canvas, layout

let tests =
    testList
        "NewControls"
        [ testList
              "ProgressBar"
              [ test "fraction clamps to the range and survives a zero maximum" {
                    Expect.equal (ProgressBar.fraction 5f 10f) 0.5f "half"
                    Expect.equal (ProgressBar.fraction 50f 10f) 1f "overfull clamps"
                    Expect.equal (ProgressBar.fraction -1f 10f) 0f "negative clamps"
                    Expect.equal (ProgressBar.fraction 5f 0f) 0f "zero maximum is empty"
                }
                test "fill width follows the value and semantics report it" {
                    let bar = ProgressBar.create 1f 4f [ width 200f ]

                    let canvas, layout = paint bar
                    Expect.equal layout.Rect.Width 200f "width"

                    match canvas.RoundedRects with
                    | [ (trackRect, _, _, _); (fillRect, _, fillColor, _) ] ->
                        Expect.equal trackRect.Width 200f "track spans the bar"
                        Expect.equal fillRect.Width 50f "quarter filled"
                        Expect.equal fillColor (Some { Color = theme.Accent.Primary }) "accent fill"
                    | other -> failtestf "unexpected %A" other

                    Expect.equal bar.Semantics.Value (Some "25%") "percent value"
                    Expect.equal bar.Semantics.Range.Value.Current 1f "current value"
                }
                test "segments light in proportion" {
                    let style =
                        { ProgressBarStyle.Default with
                            Segments = 10 }

                    let canvas, _ = paint (ProgressBar.createWith style 1f 2f [ width 200f ])
                    Expect.equal canvas.RoundedRects.Length 6 "track plus five lit segments"
                }
                test "a meter draws its target marker" {
                    let canvas, _ = paint (Meter.create 3f 4f (Some 0.5f) [ width 200f ])

                    let lines =
                        canvas.Ops
                        |> List.choose (function
                            | OpLine(a, b, _) -> Some(a, b)
                            | _ -> None)

                    Expect.equal lines.Length 1 "one marker line"
                    Expect.equal (fst lines.Head).X 100f "marker at half the track"
                } ]
          testList
              "Chip and Badge"
              [ test "chip sizes to its label and centres the text" {
                    let canvas, layout = paint (Chip.create "sports" [])
                    Expect.isGreaterThan layout.Rect.Width 0f "takes space"

                    let textWidth =
                        (RecordingCanvas.MeasureText("sports", toTextStyle theme.Text.Primary)).Width

                    Expect.isGreaterThan layout.Rect.Width textWidth "wider than the text"

                    match
                        canvas.Ops
                        |> List.choose (function
                            | OpText(t, p, _) -> Some(t, p)
                            | _ -> None)
                    with
                    | [ text, point ] ->
                        Expect.equal text "sports" "label as passed, casing kept"
                        let center = point.X + textWidth / 2f
                        Expect.isTrue (abs (center - (layout.Rect.X + layout.Rect.Width / 2f)) < 0.01f) "centred"
                    | other -> failtestf "unexpected %A" other
                }
                test "badge fills with the accent" {
                    let canvas, _ = paint (Badge.create "New" [])

                    match canvas.RoundedRects with
                    | [ _, _, fill, _ ] -> Expect.equal fill (Some { Color = theme.Accent.Primary }) "accent"
                    | other -> failtestf "unexpected %A" other
                } ]
          testList
              "TextArea"
              [ test "paints every logical line" {
                    let canvas, _ = paint (TextArea.create "one\ntwo" "" [ width 200f ] ignore)
                    Expect.equal canvas.Texts [ "one"; "two" ] "both lines"
                }
                test "enter inserts a newline" {
                    let mutable received = None
                    let area = TextArea.create "one" "" [] (fun value -> received <- Some value)
                    area.OnKeyDown.Value Enter noModifiers
                    Expect.equal received (Some "one\n") "newline inserted"
                }
                test "typing reaches the caller and arrow up moves between lines" {
                    let mutable received = None
                    let area = TextArea.create "one\ntwo" "" [] (fun value -> received <- Some value)
                    area.OnTextChanged.Value "!"
                    Expect.equal received (Some "one\ntwo!") "appended at the caret"
                    area.OnKeyDown.Value ArrowUp noModifiers
                    area.OnTextChanged.Value "?"
                    Expect.equal received (Some "one?\ntwo!") "caret moved up a line"
                }
                test "a long line wraps to the width" {
                    let canvas, _ = paint (TextArea.create "abcdefghij" "" [ width 64f ] ignore)
                    Expect.isGreaterThan canvas.Texts.Length 1 "wrapped"
                    Expect.equal (String.concat "" canvas.Texts) "abcdefghij" "no characters lost"
                }
                test "scrolling is wired" {
                    let area = TextArea.create "one" "" [] ignore
                    Expect.isSome area.OnScroll "wheel handler"
                    area.OnScroll.Value -1f
                } ]
          testList
              "NumberInput"
              [ test "stepping clamps to the bounds" {
                    Expect.equal (NumberInput.steppedValue 0f 10f 2f 9f 1) 10f "clamps at the maximum"
                    Expect.equal (NumberInput.steppedValue 0f 10f 2f 1f -1) 0f "clamps at the minimum"
                    Expect.equal (NumberInput.steppedValue 0f 10f 2f 5f 1) 7f "one step"
                }
                test "plus and minus buttons step an integer field" {
                    let mutable received = None

                    let input = NumberInput.createInt 5 0 10 2 [] (fun value -> received <- Some value)

                    let plus = input.Children[2]
                    plus.OnClick.Value()
                    Expect.equal received (Some 7) "stepped up"

                    let rebuilt =
                        NumberInput.createInt 7 0 10 2 [] (fun value -> received <- Some value)

                    let minus = rebuilt.Children[1]
                    minus.OnClick.Value()
                    Expect.equal received (Some 5) "stepped down after the rebuild"
                }
                test "arrow keys and wheel step the field" {
                    let mutable received = None

                    let input =
                        NumberInput.create 1.5f 0f 10f 0.5f [] (fun value -> received <- Some value)

                    let field = input.Children[0]
                    field.OnKeyDown.Value ArrowUp noModifiers
                    Expect.equal received (Some 2f) "arrow up steps"
                    field.OnScroll.Value -1f
                    Expect.equal received (Some 1f) "wheel down steps back"
                }
                test "invalid text is flagged and never emitted, valid text is" {
                    let invalid = NumberInput.createFromText "abc" "" 0f 100f 1f [] ignore
                    Expect.isTrue invalid.Semantics.Invalid "invalid model text"

                    let mutable received = None

                    let input =
                        NumberInput.createFromText "" "" 0f 100f 1f [] (fun value -> received <- Some value)

                    let field = input.Children[0]
                    field.OnTextChanged.Value "x9"
                    Expect.isNone received "invalid typing is held back"
                    field.OnTextChanged.Value "\b"
                    field.OnTextChanged.Value "\b"
                    field.OnTextChanged.Value "42"
                    Expect.equal received (Some 42f) "corrected text is emitted"
                } ]
          testList
              "Choice"
              [ test "fitText ellipsises to the available width" {
                    let style =
                        { toTextStyle theme.Text.Primary with
                            Size = 10f }

                    let measure text style =
                        RecordingCanvas.MeasureText(text, style)

                    Expect.equal (Choice.fitText measure style 31f "hello world") "he..." "ellipsised"
                    Expect.equal (Choice.fitText measure style 300f "hello") "hello" "fits whole"
                }
                test "shows the selected label, or the placeholder" {
                    let items = [ "Alpha", 1; "Beta", 2 ]

                    let canvas, _ =
                        paint (Choice.create items (Some 2) "Pick one" [ width 160f ] ignore)

                    Expect.isTrue (canvas.Texts |> List.contains "Beta") "selected label"

                    let canvas, _ = paint (Choice.create items None "Pick one" [ width 160f ] ignore)
                    Expect.isTrue (canvas.Texts |> List.contains "Pick one") "placeholder"
                }
                test "keyboard selection emits the value" {
                    let mutable received = None

                    let choice =
                        Choice.create [ "Alpha", 1; "Beta", 2 ] None "Pick" [ width 160f ] (fun value ->
                            received <- Some value)

                    choice.OnKeyDown.Value ArrowDown noModifiers
                    choice.OnKeyDown.Value ArrowDown noModifiers
                    choice.OnKeyDown.Value Enter noModifiers
                    Expect.equal received (Some 2) "second item chosen"
                    Expect.equal choice.Semantics.Value None "no initial selection"
                } ]
          testList
              "Expander"
              [ test "controlled form shows the body only when open" {
                    let body = text "Body" []

                    let closed = Expander.controlled false ignore "More" body []
                    Expect.equal closed.Children.Length 1 "header only"

                    let open_ = Expander.controlled true ignore "More" body []
                    Expect.equal open_.Children.Length 2 "header and body"
                    Expect.equal open_.Semantics.Expanded (Some true) "expanded semantics"
                }
                test "view-state form keeps its state in the store across rebuilds" {
                    let store = ControlStateStore()
                    let body = text "Body" []

                    let first = ControlState.resolve store (Expander.create "More" body [])
                    Expect.equal first.Children.Length 1 "starts closed"

                    first.Children.Head.OnClick.Value()

                    let second = ControlState.resolve store (Expander.create "More" body [])
                    Expect.equal second.Children.Length 2 "still open after a rebuild"

                    let otherStore = ControlStateStore()
                    let fresh = ControlState.resolve otherStore (Expander.create "More" body [])
                    Expect.equal fresh.Children.Length 1 "a new store starts closed"
                }
                test "keyed form isolates state by key" {
                    let store = ControlStateStore()
                    let body = text "Body" []

                    let first = ControlState.resolve store (Expander.keyed "a" false "More" body [])
                    first.Children.Head.OnClick.Value()

                    let sameKey = ControlState.resolve store (Expander.keyed "a" false "More" body [])
                    Expect.equal sameKey.Children.Length 2 "same key stays open"

                    let otherKey = ControlState.resolve store (Expander.keyed "b" false "More" body [])
                    Expect.equal otherKey.Children.Length 1 "other key starts closed"
                } ]
          testList
              "IconButton and icons"
              [ test "icon-only buttons require a tooltip" {
                    Expect.throws
                        (fun () -> IconButton.createIconOnly " " Fenix.Controls.Icons.plus [] |> ignore)
                        "blank tooltip rejected"

                    let button = IconButton.createIconOnly "Add item" Fenix.Controls.Icons.plus []

                    Expect.equal (button.Extra.TryFind ElementKeys.Tooltip) (Some(box "Add item")) "tooltip stored"
                    Expect.equal button.Semantics.Name (Some "Add item") "accessible name is the tooltip"
                    Expect.equal button.Key None "no forced key: identity follows position"
                }
                test "Fenix.Icons resolves Tabler names and draws a glyph" {
                    match Fenix.Icons.Icons.tryGlyph "Home" with
                    | Some glyph -> Expect.equal glyph.IconName "home" "by Tabler name, any case"
                    | None -> failtest "home resolves"

                    Expect.isSome (Fenix.Icons.Icons.tryGlyph "star-filled") "filled glyph"
                    Expect.isNone (Fenix.Icons.Icons.tryGlyph "not-an-icon") "unknown name"

                    Expect.isTrue (not Fenix.Icons.Icons.allKinds.IsEmpty) "curated kinds exist"

                    let canvas, _ =
                        paint (Fenix.Icons.Icons.view Fenix.Icons.IconKind.Home [ width 24f; height 24f ])

                    Expect.isNonEmpty canvas.Paths "a line icon paints its strokes"

                    let filled, _ =
                        paint (Fenix.Icons.Icons.view Fenix.Icons.IconKind.StarFilled [ width 24f; height 24f ])

                    match filled.Paths with
                    | [ _, Some _, None ] -> ()
                    | other -> failtestf "filled icon path expected, got %A" other
                } ]
          test "View.withKey sets the element key" {
              let element = View.withKey "detail.42" (text "x" [])
              Expect.equal element.Key (Some "detail.42") "key applied"
          } ]
