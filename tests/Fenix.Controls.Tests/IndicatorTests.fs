module Fenix.Controls.Tests.IndicatorTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Render.Testing
open Fenix.Layout
open Fenix.Dsl
open Fenix.Controls

let private theme = ExtendedTheme.Default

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
    canvas

let private withFlag key : Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add(key, box true) }

let tests =
    testList
        "Indicators"
        [ testList
              "Toggle"
              [ test "clicking flips the value" {
                    let mutable received = None
                    let toggle = Toggle.create false "Auto" [] (fun value -> received <- Some value)
                    toggle.OnClick.Value()
                    Expect.equal received (Some true) "turned on"
                }
                test "sizes to track plus label" {
                    let result = layoutOf (Toggle.create true "Auto" [] ignore)
                    let labelWidth = 4f * theme.Text.Primary.Size * 0.6f
                    Expect.equal result.Rect.Width (Toggle.trackWidth + theme.Metrics.SpacingMd + labelWidth) "width"
                    Expect.isGreaterThanOrEqual result.Rect.Height Toggle.trackHeight "height"
                }
                test "on state paints an accent track and the label" {
                    let canvas = paint (Toggle.create true "Auto" [] ignore)
                    let _, _, fill, _ = canvas.RoundedRects.Head
                    Expect.equal fill (Some { Color = theme.Accent.Primary }) "accent track"
                    Expect.equal canvas.Texts [ "Auto" ] "label"
                }
                test "knob moves with the state" {
                    let knobX isOn =
                        let canvas = paint (Toggle.create isOn "" [] ignore)
                        let rect, _, _, _ = canvas.RoundedRects.[1]
                        rect.X

                    Expect.isGreaterThan (knobX true) (knobX false) "on is to the right"
                }
                test "disabled toggles do not click" {
                    let toggle =
                        Toggle.create
                            false
                            "Off"
                            [ withFlag "unused"
                              (fun e ->
                                  { e with
                                      Extra = e.Extra.Add("controls.isEnabled", box false) }) ]
                            ignore

                    Expect.isNone toggle.OnClick "no click"
                }
                test "exposes checkbox semantics" {
                    let toggle = Toggle.create true "Auto" [] ignore
                    Expect.equal toggle.Semantics.Checked (Some true) "checked"
                    Expect.equal toggle.Semantics.Role (Some Role.CheckBox) "role"
                    Expect.isSome toggle.OnFocus "focusable"
                } ]
          testList
              "Icon"
              [ test "every built-in icon has paths" {
                    for glyph in Icons.all do
                        Expect.isNonEmpty glyph.Paths glyph.IconName
                }
                test "icons are stroked inside their bounds with the text color" {
                    let red = Color.rgb 255uy 0uy 0uy

                    let canvas =
                        paint (Icon.view Icons.check [ Props.width 48f; Props.height 48f; Props.foreground red ])

                    match canvas.Paths with
                    | [ path, None, Some stroke ] ->
                        Expect.equal stroke.Color red "color"
                        Expect.equal stroke.Width (Icon.StrokeWidth * 2f) "stroke scales with size"

                        for command in path.Commands do
                            match command with
                            | PathCommand.MoveTo point
                            | PathCommand.LineTo point ->
                                Expect.isTrue
                                    (point.X >= 0f && point.X <= 48f && point.Y >= 0f && point.Y <= 48f)
                                    "inside bounds"
                            | _ -> ()
                    | other -> failtestf "unexpected %A" other
                }
                test "filled icons fill" {
                    let canvas = paint (Icon.view Icons.record [])

                    match canvas.Paths with
                    | [ _, Some _, None ] -> ()
                    | other -> failtestf "unexpected %A" other
                }
                test "invalid svg fails at definition" {
                    Expect.throws (fun () -> Icon.ofSvg "broken" [ "Q" ] |> ignore) "throws"
                } ]
          testList
              "IconButton"
              [ test "icon and label inherit the button's text props" {
                    let red = Color.rgb 255uy 0uy 0uy

                    let button =
                        IconButton.create (Some Icons.copy) "Copy" [ Props.foreground red; Props.fontSize 20f ]
                        |> Fenix.Elmish.ElementTree.injectTheme theme

                    match button.Children with
                    | [ icon; label ] ->
                        Expect.equal icon.TextStyle.Value.Color red "icon color"
                        Expect.equal label.TextStyle.Value.Color red "label color"
                        Expect.equal label.TextStyle.Value.Size 20f "label size"
                    | other -> failtestf "unexpected %A" other
                }
                test "children default to the theme button foreground" {
                    let button =
                        IconButton.create (Some Icons.copy) "Copy" []
                        |> Fenix.Elmish.ElementTree.injectTheme theme

                    for child in button.Children do
                        Expect.equal child.TextStyle.Value.Color theme.Button.Normal.Foreground "button foreground"

                    let ghostButton =
                        IconButton.create None "Copy" [ Props.ghost ]
                        |> Fenix.Elmish.ElementTree.injectTheme theme

                    Expect.equal
                        ghostButton.Children.Head.TextStyle.Value.Color
                        theme.GhostButton.Normal.Foreground
                        "ghost foreground"
                }
                test "clicks, semantics and layout" {
                    let mutable clicked = false

                    let button =
                        IconButton.create (Some Icons.plus) "" [ Props.onClick (fun () -> clicked <- true) ]

                    button.OnClick.Value()
                    Expect.isTrue clicked "clicked"
                    Expect.equal button.Semantics.Name (Some "plus") "icon name as accessible name"
                    let result = layoutOf button
                    Expect.isGreaterThan result.Rect.Width 16f "sized by content and padding"
                }
                test "an icon-only button smaller than its padding keeps the glyph centered" {
                    let button =
                        IconButton.createIconOnly
                            "Next"
                            Icons.chevronRight
                            [ Props.width 16f; Props.height 16f; Props.fontSize 13f ]

                    let result = layoutOf button
                    let icon = result.Children[0]
                    let center (r: Rect) = r.X + r.Width / 2f, r.Y + r.Height / 2f
                    let bx, by = center result.Rect
                    let ix, iy = center icon.Rect
                    Expect.floatClose Accuracy.medium (float ix) (float bx) "horizontally centered"
                    Expect.floatClose Accuracy.medium (float iy) (float by) "vertically centered"
                } ]
          testList
              "LevelMeter"
              [ test "lights segments in proportion to the level" {
                    let canvas = paint (LevelMeter.create 0.5f [ Props.width 240f ])
                    let segments = canvas.RoundedRects
                    Expect.equal segments.Length LevelMeterStyle.Default.Segments "all segments"

                    let lit =
                        segments
                        |> List.filter (fun (_, _, fill, _) -> fill <> Some { Color = theme.Border.Default })

                    Expect.equal lit.Length 12 "half lit"
                }
                test "zones use theme colors" {
                    let canvas = paint (LevelMeter.create 1f [ Props.width 240f ])

                    let colors =
                        canvas.RoundedRects
                        |> List.map (fun (_, _, fill, _) -> fill.Value.Color)
                        |> List.distinct

                    Expect.equal colors [ theme.Success; theme.Warning; theme.Danger ] "zones"
                }
                test "peak lights a single segment" {
                    let canvas =
                        paint (LevelMeter.createWith LevelMeterStyle.Default 0f (Some 0.5f) [ Props.width 240f ])

                    let lit =
                        canvas.RoundedRects
                        |> List.filter (fun (_, _, fill, _) -> fill <> Some { Color = theme.Border.Default })

                    Expect.equal lit.Length 1 "peak only"
                }
                test "values are clamped and reported" {
                    let meter = LevelMeter.create 3f []
                    Expect.equal meter.Semantics.Value (Some "100%") "clamped"
                    Expect.equal (LevelMeter.fromDecibels -60f -30f) 0.5f "decibels"
                    Expect.equal (LevelMeter.fromDecibels -60f nanf) 0f "nan is silence"
                } ] ]
