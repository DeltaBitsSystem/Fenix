module Fenix.Dsl.Tests.PaintTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

let private theme = Theme.Default

[<RequireQualifiedAccess>]
type RecordedCall =
    | DrawRect of Rect * FillStyle option * StrokeStyle option
    | DrawRoundedRect of Rect * float32 * FillStyle option * StrokeStyle option
    | DrawLine of Point * Point * StrokeStyle
    | DrawText of string * Point * TextStyle
    | PushLayer of LayerOptions
    | PopLayer

type RecordingCanvas(calls: RecordedCall list ref) =
    interface ICanvas with
        member _.Clear _ = ()

        member _.DrawRect(rect, fill, stroke) =
            calls := RecordedCall.DrawRect(rect, fill, stroke) :: !calls

        member _.DrawRoundedRect(rect, r, fill, stroke) =
            calls := RecordedCall.DrawRoundedRect(rect, r, fill, stroke) :: !calls

        member _.DrawLine(p1, p2, stroke) =
            calls := RecordedCall.DrawLine(p1, p2, stroke) :: !calls

        member _.DrawText(txt, pt, ts) =
            calls := RecordedCall.DrawText(txt, pt, ts) :: !calls

        member _.MeasureText(_txt: string, _ts: TextStyle) =
            { Width = 80f
              Height = 16f
              Baseline = 13f }

        member _.DrawImage(_h: ImageHandle, _r: Rect) = ()
        member _.PushClip _ = ()
        member _.PopClip() = ()
        member _.PushTransform _ = ()
        member _.PopTransform() = ()
        member _.Save() = 0
        member _.RestoreTo _ = ()
        member _.DrawRectGradient(_rect, _gradient, _stroke) = ()
        member _.DrawRoundedRectGradient(_rect, _radius, _gradient, _stroke) = ()
        member _.DrawRectShadow(_rect, _shadow, _fill, _stroke) = ()
        member _.DrawRoundedRectShadow(_rect, _radius, _shadow, _fill, _stroke) = ()
        member _.DrawPath(_, _, _) = ()

        member _.PushLayer options =
            calls := RecordedCall.PushLayer options :: !calls

        member _.PopLayer() =
            calls := RecordedCall.PopLayer :: !calls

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

let private makeResult (x, y, w, h) =
    { Node = emptyNode
      Rect = { X = x; Y = y; Width = w; Height = h }
      Children = [||] }

let tests =
    testList
        "Paint"
        [ test "paint draws background" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let elem =
                  { Element.Default with
                      Background = Some { Color = Color.rgb 255uy 0uy 0uy } }

              let result = makeResult (10f, 10f, 100f, 50f)

              Fenix.Dsl.Paint.paint
                  (fun _ _ ->
                      { Width = 80f
                        Height = 16f
                        Baseline = 13f })
                  canvas
                  elem
                  result

              Expect.equal calls.Value.Length 1 "Should have 1 draw call"

              match calls.Value.Head with
              | RecordedCall.DrawRect _ -> ()
              | _ -> failtest "Should be DrawRect"
          }
          test "paint stops at the last laid-out child when the tree has more children" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let child =
                  { Element.Default with
                      Background = Some { Color = Color.rgb 0uy 0uy 255uy } }

              let elem =
                  { Element.Default with
                      Children = [ child; child ] }

              let result =
                  { makeResult (0f, 0f, 100f, 50f) with
                      Children = [| makeResult (0f, 0f, 50f, 50f) |] }

              let measure _ _ =
                  { Width = 80f
                    Height = 16f
                    Baseline = 13f }

              let painting =
                  System.Threading.Tasks.Task.Run(fun () -> Fenix.Dsl.Paint.paint measure canvas elem result)

              Expect.isTrue (painting.Wait(System.TimeSpan.FromSeconds 5.0)) "Paint finishes"
              Expect.equal calls.Value.Length 1 "Only the laid-out child is painted"
          }
          test "opacity paints the element and its children inside one layer" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let child =
                  { Element.Default with
                      Background = Some { Color = Color.rgb 0uy 0uy 255uy } }

              let element =
                  { Element.Default with
                      Background = Some { Color = Color.rgb 255uy 0uy 0uy }
                      Children = [ child ] }
                  |> Props.opacity 0.5f

              let result =
                  { makeResult (0f, 0f, 100f, 50f) with
                      Children = [| makeResult (10f, 10f, 20f, 20f) |] }

              Paint.paint
                  (fun _ _ ->
                      { Width = 0f
                        Height = 0f
                        Baseline = 0f })
                  canvas
                  element
                  result

              match List.rev calls.Value with
              | RecordedCall.PushLayer options :: RecordedCall.DrawRect _ :: RecordedCall.DrawRect _ :: [ RecordedCall.PopLayer ] ->
                  Expect.floatClose Accuracy.medium (float options.Opacity) 0.5 "layer opacity"
              | other -> failtest $"expected one layer around both rects, got %A{other}"
          }

          test "a fully transparent element paints nothing and an opaque one opens no layer" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let element =
                  { Element.Default with
                      Background = Some { Color = Color.rgb 255uy 0uy 0uy } }

              let measure _ _ =
                  { Width = 0f
                    Height = 0f
                    Baseline = 0f }

              Paint.paint measure canvas (element |> Props.opacity 0f) (makeResult (0f, 0f, 10f, 10f))
              Expect.isEmpty calls.Value "nothing painted at opacity 0"

              Paint.paint measure canvas element (makeResult (0f, 0f, 10f, 10f))

              Expect.isFalse
                  (calls.Value
                   |> List.exists (function
                       | RecordedCall.PushLayer _ -> true
                       | _ -> false))
                  "no layer at full opacity"
          }

          test "paint draws only the requested side border" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let bottom =
                  { Width = 1f
                    Color = Color.rgb 10uy 20uy 30uy }

              let elem = Element.Default |> Fenix.Dsl.Props.borderBottom bottom

              let result = makeResult (10f, 10f, 100f, 50f)

              Fenix.Dsl.Paint.paint
                  (fun _ _ ->
                      { Width = 80f
                        Height = 16f
                        Baseline = 13f })
                  canvas
                  elem
                  result

              let lines =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawLine(a, b, stroke) -> Some(a, b, stroke)
                      | _ -> None)

              Expect.equal lines.Length 1 "One side border line"
              let a, b, stroke = lines.Head
              Expect.equal stroke bottom "Uses the requested stroke"
              Expect.equal a.Y 59.5f "Sits on the bottom edge"
              Expect.equal b.Y 59.5f "Runs along the bottom edge"
          }

          test "borderWidth widens a rect border and keeps its colour in either prop order" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let measure _ _ =
                  { Width = 80f
                    Height = 16f
                    Baseline = 13f }

              let elem =
                  Element.Default
                  |> Props.borderColor (Color.rgb 10uy 20uy 30uy)
                  |> Props.borderWidth 3f

              Paint.paint measure canvas elem (makeResult (10f, 10f, 100f, 50f))

              let strokes =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawRect(_, _, stroke) -> stroke
                      | _ -> None)

              Expect.equal
                  strokes
                  [ { Width = 3f
                      Color = Color.rgb 10uy 20uy 30uy } ]
                  "the border takes the width and keeps the colour"

              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let elem =
                  Element.Default
                  |> Props.borderWidth 2f
                  |> Props.borderColor (Color.rgb 40uy 50uy 60uy)

              Paint.paint measure canvas elem (makeResult (10f, 10f, 100f, 50f))

              let strokes =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawRect(_, _, stroke) -> stroke
                      | _ -> None)

              Expect.equal
                  strokes
                  [ { Width = 2f
                      Color = Color.rgb 40uy 50uy 60uy } ]
                  "setting the colour last keeps the width"
          }

          test "borderWidth applies to a rounded rect" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let measure _ _ =
                  { Width = 80f
                    Height = 16f
                    Baseline = 13f }

              let elem = Element.Default |> Props.cornerRadius 8f |> Props.borderWidth 2f

              Paint.paint measure canvas elem (makeResult (10f, 10f, 100f, 50f))

              let rounded =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawRoundedRect(rect, radius, fill, stroke) -> Some(rect, radius, fill, stroke)
                      | _ -> None)

              Expect.equal rounded.Length 1 "one rounded border"

              match rounded.Head with
              | _, radius, None, Some stroke ->
                  Expect.equal radius 8f "keeps the corner radius"
                  Expect.equal stroke.Width 2f "the stroke is two pixels"
              | _ -> failtest "expected a rounded rect with only a stroke"
          }
          test "paint draws text centered" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let ts: TextStyle =
                  { FontFamily = "Arial"
                    Size = 16f
                    Color = Color.rgb 0uy 0uy 0uy
                    Bold = false
                    Italic = false }

              let elem =
                  { Element.Default with
                      Text = Some "Hi"
                      TextStyle = Some ts }

              let result = makeResult (0f, 0f, 100f, 40f)

              Fenix.Dsl.Paint.paint
                  (fun _ _ ->
                      { Width = 80f
                        Height = 16f
                        Baseline = 13f })
                  canvas
                  elem
                  result

              let textCalls =
                  calls.Value
                  |> List.filter (function
                      | RecordedCall.DrawText _ -> true
                      | _ -> false)

              Expect.equal textCalls.Length 1 "Should have 1 text draw call"
          }
          test "paint draws a focus ring for the marked element" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let elem =
                  { Element.Default with
                      Key = Some "target"
                      Background = Some { Color = Color.rgb 10uy 10uy 10uy }
                      Extra = Map.ofList [ ElementKeys.IsFocused, box true ] }

              let result = makeResult (10f, 10f, 100f, 50f)

              Fenix.Dsl.Paint.paint
                  (fun _ _ ->
                      { Width = 80f
                        Height = 16f
                        Baseline = 13f })
                  canvas
                  elem
                  result

              let rings =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawRect(rect, None, Some stroke) -> Some(rect, stroke)
                      | RecordedCall.DrawRoundedRect(rect, _, None, Some stroke) -> Some(rect, stroke)
                      | _ -> None)

              Expect.equal rings.Length 1 "Focused element gets exactly one stroked ring"

              let ring, stroke = rings.Head

              Expect.equal stroke.Color Theme.Default.Focus.Color "Ring uses the focus token"
              Expect.equal stroke.Width Theme.Default.Focus.Width "Ring uses the focus width"

              Expect.equal
                  ring
                  { X = 11f
                    Y = 11f
                    Width = 98f
                    Height = 48f }
                  "Ring is inset by one pixel"

              calls.Value <- []

              Fenix.Dsl.Paint.paint
                  (fun _ _ ->
                      { Width = 80f
                        Height = 16f
                        Baseline = 13f })
                  canvas
                  (Props.drawsOwnFocus elem)
                  result

              Expect.equal calls.Value.Length 1 "An element that shows its own focus gets its background and no ring"
          }
          test "paint renders wrapped lines in order" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let measure (text: string) (_: TextStyle) =
                  { Width = float32 text.Length * 10f
                    Height = 20f
                    Baseline = 15f }

              let elem =
                  { Element.Default with
                      Text = Some "hello world"
                      TextStyle = Some TextStyle.Default
                      Extra = Map.ofList [ ElementKeys.TextWrap, box true ] }

              let result = makeResult (0f, 0f, 60f, 40f)
              Fenix.Dsl.Paint.paint measure canvas elem result

              let texts =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawText(text, _, _) -> Some text
                      | _ -> None)
                  |> List.rev

              Expect.sequenceEqual texts [ "hello"; "world" ] "Every wrapped line paints once"
          }
          test "paint aligns wrapped lines to the left edge" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let measure (text: string) (_: TextStyle) =
                  { Width = float32 text.Length * 10f
                    Height = 20f
                    Baseline = 15f }

              let elem =
                  { Element.Default with
                      Text = Some "hello world"
                      TextStyle = Some TextStyle.Default
                      Extra = Map.ofList [ ElementKeys.TextWrap, box true; "textAlign", box TextAlign.Left ] }

              let result = makeResult (0f, 0f, 50f, 40f)
              Fenix.Dsl.Paint.paint measure canvas elem result

              let positions =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawText(text, point, _) -> Some(text, point.X)
                      | _ -> None)
                  |> List.rev

              Expect.sequenceEqual
                  positions
                  [ ("hello", 0f); ("world", 0f) ]
                  "Both wrapped lines start at the left edge"
          }
          test "paint ellipsizes the last visible line at maxLines" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let measure (text: string) (_: TextStyle) =
                  { Width = float32 text.Length * 10f
                    Height = 20f
                    Baseline = 15f }

              let elem =
                  { Element.Default with
                      Text = Some "hello world"
                      TextStyle = Some TextStyle.Default
                      Extra = Map.ofList [ ElementKeys.TextWrap, box true; ElementKeys.TextMaxLines, box 1 ] }

              let result = makeResult (0f, 0f, 58f, 20f)
              Fenix.Dsl.Paint.paint measure canvas elem result

              let texts =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawText(text, _, _) -> Some text
                      | _ -> None)

              Expect.equal texts.Length 1 "Only maxLines lines paint"
              Expect.isTrue (texts.Head.EndsWith("...")) "The last visible line ends with an ellipsis"
          }
          test "buttons use the theme radius unless cornerRadius is set" {
              let radiusOf (elem: Element) =
                  let calls = ref []
                  let canvas = RecordingCanvas(calls) :> ICanvas

                  Fenix.Dsl.Paint.paint
                      (fun _ _ ->
                          { Width = 20f
                            Height = 16f
                            Baseline = 13f })
                      canvas
                      elem
                      (makeResult (0f, 0f, 80f, 32f))

                  calls.Value
                  |> List.tryPick (function
                      | RecordedCall.DrawRoundedRect(_, radius, Some _, _) -> Some radius
                      | _ -> None)

              let button =
                  { Element.Default with
                      Kind = Button
                      Text = Some "Go"
                      Background = Some { Color = Color.White } }

              Expect.equal (radiusOf button) (Some Theme.Default.Buttons.Secondary.Radius) "theme radius"
              Expect.equal (radiusOf { button with CornerRadius = Some 3f }) (Some 3f) "explicit radius"
          }
          test "button hover paints the interactive hover background" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let elem =
                  { Element.Default with
                      Kind = Button
                      Text = Some "Go"
                      Extra = Map.ofList [ ElementKeys.IsHovered, box true ] }

              let result = makeResult (0f, 0f, 80f, 32f)

              Fenix.Dsl.Paint.paint
                  (fun _ _ ->
                      { Width = 20f
                        Height = 16f
                        Baseline = 13f })
                  canvas
                  elem
                  result

              let fills =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawRect(_, Some fill, _)
                      | RecordedCall.DrawRoundedRect(_, _, Some fill, _) -> Some fill.Color
                      | _ -> None)

              Expect.sequenceEqual fills [ theme.Interactive.HoverBackground ] "Hover paints the theme hover background"
          }
          test "button pressed paints the interactive pressed background" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let elem =
                  { Element.Default with
                      Kind = Button
                      Text = Some "Go"
                      Extra = Map.ofList [ ElementKeys.IsPressed, box true ] }

              let result = makeResult (0f, 0f, 80f, 32f)

              Fenix.Dsl.Paint.paint
                  (fun _ _ ->
                      { Width = 20f
                        Height = 16f
                        Baseline = 13f })
                  canvas
                  elem
                  result

              let fills =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawRect(_, Some fill, _)
                      | RecordedCall.DrawRoundedRect(_, _, Some fill, _) -> Some fill.Color
                      | _ -> None)

              Expect.sequenceEqual
                  fills
                  [ theme.Interactive.PressedBackground ]
                  "Pressed paints the theme pressed background"
          }
          test "button hover tints the border with the interactive hover border" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let elem =
                  { Element.Default with
                      Kind = Button
                      Text = Some "Go"
                      Border =
                          Some
                              { Width = 1f
                                Color = theme.Border.Default }
                      Extra = Map.ofList [ ElementKeys.IsHovered, box true ] }

              let result = makeResult (0f, 0f, 80f, 32f)

              Fenix.Dsl.Paint.paint
                  (fun _ _ ->
                      { Width = 20f
                        Height = 16f
                        Baseline = 13f })
                  canvas
                  elem
                  result

              let strokes =
                  calls.Value
                  |> List.choose (function
                      | RecordedCall.DrawRect(_, _, Some stroke)
                      | RecordedCall.DrawRoundedRect(_, _, _, Some stroke) -> Some stroke.Color
                      | _ -> None)

              Expect.sequenceEqual strokes [ theme.Interactive.HoverBorder ] "Hover paints the theme hover border"
          }
          test "disabled button paints muted background, border and text" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> ICanvas

              let elem =
                  { Element.Default with
                      Kind = Button
                      Text = Some "Go"
                      Background = Some { Color = Color.rgb 255uy 0uy 0uy }
                      Border =
                          Some
                              { Width = 1f
                                Color = theme.Border.Default }
                      Extra = Map.ofList [ "controls.isEnabled", box false ] }

              let result = makeResult (0f, 0f, 80f, 32f)

              Fenix.Dsl.Paint.paint
                  (fun _ _ ->
                      { Width = 20f
                        Height = 16f
                        Baseline = 13f })
                  canvas
                  elem
                  result

              let fill, stroke =
                  calls.Value
                  |> List.pick (function
                      | RecordedCall.DrawRect(_, Some fill, Some stroke)
                      | RecordedCall.DrawRoundedRect(_, _, Some fill, Some stroke) -> Some(fill.Color, stroke.Color)
                      | _ -> None)

              let text =
                  calls.Value
                  |> List.pick (function
                      | RecordedCall.DrawText(_, _, style) -> Some style
                      | _ -> None)

              Expect.equal fill theme.Interactive.DisabledBackground "Disabled background is muted"
              Expect.equal stroke theme.Interactive.DisabledForeground "Disabled border is muted"
              Expect.equal text.Color theme.Interactive.DisabledForeground "Disabled text is muted"
          }
          test "button builder declares the hand cursor" {
              let elem = button "Go" []

              let cursor =
                  elem.Extra.TryFind ElementKeys.Cursor
                  |> Option.map (fun value -> value :?> Cursor)

              Expect.equal cursor (Some Cursor.Hand) "Buttons advertise Cursor.Hand"
          } ]
