module Fenix.Controls.Tests.OutputPanelTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let theme = ExtendedTheme.Default

type private CanvasCall =
    | DrawnText of string * Point
    | DrawnRect of Rect
    | RoundedRect of Rect
    | Clipped of Rect

type private RecordingCanvas() =
    let calls = ResizeArray<CanvasCall>()

    member _.Calls = List.ofSeq calls

    interface ICanvas with
        member _.Clear _ = ()

        member _.DrawRect(rect, _, _) = calls.Add(DrawnRect rect)

        member _.DrawRoundedRect(rect, _, _, _) = calls.Add(RoundedRect rect)

        member _.DrawLine(_, _, _) = ()

        member _.DrawText(text, point, _) = calls.Add(DrawnText(text, point))

        member _.MeasureText(text, _) =
            { Width = 6f * float32 text.Length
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

let private render (element: Element) (rect: Rect) =
    let canvas = RecordingCanvas()

    match element.RenderCallback with
    | Some callback ->
        let result =
            { Node = emptyNode
              Rect = rect
              Children = [||] }

        callback (canvas :> ICanvas) element result (fun text _ ->
            { Width = 6f * float32 text.Length
              Height = 18f
              Baseline = 14f })
    | None -> failtest "OutputPanel must expose a render callback"

    canvas

let private messages count =
    [ for index in 0 .. count - 1 do
          { Timestamp = string index
            Kind = OutputKind.Info
            Text = sprintf "message-%d" index } ]

let private drawnY (canvas: RecordingCanvas) text =
    canvas.Calls
    |> List.pick (function
        | DrawnText(value, point) when value = text -> Some point.Y
        | _ -> None)

let private offsetAt (rect: Rect) (index: int) (canvas: RecordingCanvas) =
    let lineHeight = OutputPanel.contentHeight 1
    let baselineOffset = (lineHeight - 18f) / 2f + 14f

    rect.Y + 32f + float32 index * lineHeight + baselineOffset
    - drawnY canvas (string index)

let private rounded (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | RoundedRect rect -> Some rect
        | _ -> None)

let private panelIn (store: ControlStateStore) messages keyName =
    ControlState.resolve store (OutputPanel.create theme messages [ key keyName ] ignore)

let tests =
    testList
        "OutputPanel"
        [ test "OutputPanel.create returns Element with Custom kind" {
              let messages =
                  [ { Timestamp = "10:00"
                      Kind = OutputKind.Info
                      Text = "hello" } ]

              let elem = OutputPanel.create theme messages [] (fun () -> ())

              match elem.Kind with
              | Custom name -> Expect.equal name "OutputPanel" "Custom name should be OutputPanel"
              | _ -> failtest "Kind should be Custom OutputPanel"
          }

          test "OutputPanel.create stores outputScrollY in Extra" {
              let elem = OutputPanel.create theme [] [] (fun () -> ())

              let stored =
                  elem.Extra.TryFind("controls.outputScrollY")
                  |> Option.map (fun v -> v :?> float32)

              Expect.equal stored (Some 0f) "outputScrollY should be 0"
          }

          test "OutputPanel.create sets Key" {
              let elem = OutputPanel.create theme [] [] (fun () -> ())
              Expect.isNone elem.Key "Key should be assigned by tree identity"
          }

          test "OutputPanel.create sets Theme" {
              let elem = OutputPanel.create theme [] [] (fun () -> ())
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "OutputPanel.create has OnScroll handler" {
              let elem = OutputPanel.create theme [] [] (fun () -> ())
              Expect.isSome elem.OnScroll "OnScroll should be set"
          }

          test "OutputPanel.create with multiple messages" {
              let msgs =
                  [ { Timestamp = "1"
                      Kind = OutputKind.Info
                      Text = "a" }
                    { Timestamp = "2"
                      Kind = OutputKind.Error
                      Text = "b" }
                    { Timestamp = "3"
                      Kind = OutputKind.Warning
                      Text = "c" } ]

              let elem = OutputPanel.create theme msgs [] (fun () -> ())
              Expect.equal elem.Kind (Custom "OutputPanel") "Kind should be Custom OutputPanel"
          }

          test "OutputPanel.create applies props" {
              let elem = OutputPanel.create theme [] [ width 400f ] (fun () -> ())
              Expect.equal elem.Style.Width (Some(Dim.Px 400f)) "Width prop should be applied"
          }

          test "contentHeight grows with the message count" {
              Expect.equal (OutputPanel.contentHeight 0) 0f "No messages have no height"
              Expect.equal (OutputPanel.contentHeight 3) 66f "Each message is one line"
          }

          test "isAtBottom is true only at the maximum offset" {
              Expect.isTrue (OutputPanel.isAtBottom 120f 220f 100f) "The maximum offset is the bottom"
              Expect.isFalse (OutputPanel.isAtBottom 119f 220f 100f) "Any offset above stops following"
              Expect.isFalse (OutputPanel.isAtBottom 0f 220f 100f) "The top is not the bottom"
              Expect.isTrue (OutputPanel.isAtBottom 0f 50f 100f) "Fitting content is always at the bottom"
          }

          test "visibleRange reports the visible message range" {
              Expect.equal (OutputPanel.visibleRange 0f 100f 10) (0, 5) "The first page starts at zero"
              Expect.equal (OutputPanel.visibleRange 50f 100f 10) (2, 7) "A middle offset starts at index two"

              Expect.equal
                  (OutputPanel.visibleRange 500f 100f 10)
                  (5, 10)
                  "An oversized offset clamps to the final page"

              Expect.equal (OutputPanel.visibleRange 0f 100f 0) (0, 0) "No messages has no range"
          }

          test "clearButtonRect covers the painted Clear label" {
              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 400f
                    Height = 200f }

              let button = OutputPanel.clearButtonRect rect 30f

              Expect.equal button.X 354f "The button starts left of the label"
              Expect.equal button.Width 46f "The button adds padding around the label"
              Expect.equal button.Height 32f "The button fills the header"
              Expect.isTrue (button.Contains { X = 370f; Y = 16f }) "The label is inside the button"
              Expect.isFalse (button.Contains { X = 200f; Y = 16f }) "The header title is outside the button"
              Expect.isFalse (button.Contains { X = 370f; Y = 50f }) "The content area is outside the button"
          }

          test "clear only fires inside the clear button rect" {
              let mutable clears = 0

              let element =
                  OutputPanel.create theme (messages 4) [ key "output-clear-hit" ] (fun () -> clears <- clears + 1)

              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 400f
                    Height = 200f }

              render element rect |> ignore
              Expect.equal clears 0 "Rendering does not clear"

              element.OnPointerDown.Value { X = 100f; Y = 16f }
              Expect.equal clears 0 "A press in the header title does not clear"

              element.OnPointerDown.Value { X = 370f; Y = 16f }
              Expect.equal clears 1 "A press on the Clear label clears"

              Expect.isNone element.OnClick "The panel does not subscribe a whole-panel click"
          }

          test "new output follows the tail while the panel is at the bottom" {
              let keyName = "output-tail"
              let store = ControlStateStore()

              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 400f
                    Height = 132f }

              panelIn store (messages 6) keyName
              |> fun element -> render element rect
              |> ignore

              let canvas =
                  panelIn store (messages 7) keyName |> fun element -> render element rect

              let expected = OutputPanel.contentHeight 7 - 100f
              Expect.equal (offsetAt rect 6 canvas) expected "The newest line sits at the bottom"
          }

          test "scrolling up preserves the position when new output arrives" {
              let keyName = "output-preserve"
              let store = ControlStateStore()

              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 400f
                    Height = 132f }

              let first = panelIn store (messages 8) keyName
              render first rect |> ignore
              first.OnScroll.Value 30f

              let second = panelIn store (messages 9) keyName
              let canvas = render second rect

              Expect.equal (offsetAt rect 3 canvas) 46f "The offset from before the new message is preserved"

              let third = panelIn store (messages 10) keyName
              let canvas = render third rect

              Expect.equal (offsetAt rect 3 canvas) 46f "Further output keeps the detached position"
          }

          test "scrolling back to the bottom re-enables tail follow" {
              let keyName = "output-refollow"
              let store = ControlStateStore()

              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 400f
                    Height = 132f }

              let first = panelIn store (messages 8) keyName
              render first rect |> ignore
              first.OnScroll.Value 30f
              first.OnScroll.Value -1000f

              let canvas =
                  panelIn store (messages 9) keyName |> fun element -> render element rect

              Expect.equal (offsetAt rect 8 canvas) 98f "Following resumes at the new bottom"
          }

          test "overflowing output paints a track and a thumb" {
              let element =
                  OutputPanel.create theme (messages 20) [ key "output-scrollbar" ] ignore

              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 400f
                    Height = 132f }

              let canvas = render element rect
              Expect.hasLength (rounded canvas) 2 "The track and thumb are painted"
          }

          test "fitting output paints no scrollbar" {
              let element =
                  OutputPanel.create theme (messages 2) [ key "output-no-scrollbar" ] ignore

              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 400f
                    Height = 132f }

              Expect.isEmpty (rounded (render element rect)) "No scrollbar without overflow"
          } ]
