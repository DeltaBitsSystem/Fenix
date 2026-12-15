module Fenix.Controls.Tests.ScrollContainerTests

open System.Numerics
open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let theme = ExtendedTheme.Default

type private CanvasCall =
    | Clipped of Rect
    | TransformPushed of Matrix3x2
    | RoundedRect of Rect
    | DrawnText of string * Point

type private RecordingCanvas() =
    let calls = ResizeArray<CanvasCall>()

    member _.Calls = List.ofSeq calls

    interface ICanvas with
        member _.Clear _ = ()

        member _.DrawRect(rect, _, _) = calls.Add(RoundedRect rect)

        member _.DrawRoundedRect(rect, _, _, _) = calls.Add(RoundedRect rect)

        member _.DrawLine(_, _, _) = ()

        member _.DrawText(text, point, _) = calls.Add(DrawnText(text, point))

        member _.MeasureText(text, _) =
            { Width = 8f * float32 text.Length
              Height = 18f
              Baseline = 14f }

        member _.DrawImage(_, _) = ()
        member _.PushClip rect = calls.Add(Clipped rect)
        member _.PopClip() = ()
        member _.PushTransform matrix = calls.Add(TransformPushed matrix)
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

let private childResult (x, y, w, h) =
    { Node = emptyNode
      Rect = { X = x; Y = y; Width = w; Height = h }
      Children = [||] }

let private viewport =
    { X = 0f
      Y = 0f
      Width = 100f
      Height = 100f }

let private tallContent = [| childResult (0f, 0f, 100f, 300f) |]

let private render (element: Element) (area: Rect) (children: LayoutResult array) =
    let canvas = RecordingCanvas()

    match element.RenderCallback with
    | Some callback ->
        let result =
            { Node = emptyNode
              Rect = area
              Children = children }

        callback (canvas :> ICanvas) element result (fun text _ ->
            { Width = 8f * float32 text.Length
              Height = 18f
              Baseline = 14f })
    | None -> failtest "ScrollContainer must expose a render callback"

    canvas

let private transformed (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | TransformPushed matrix -> Some matrix
        | _ -> None)

let private rounded (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | RoundedRect rect -> Some rect
        | _ -> None)

let private drawnTexts (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnText(text, _) -> Some text
        | _ -> None)

let private scrollIn (store: ControlStateStore) keyName =
    ControlState.resolve store (ScrollContainer.create theme [ key keyName ] [])

let tests =
    testList
        "ScrollContainer"
        [ test "ScrollContainer.create returns Element with Kind = ScrollContainer" {
              let elem = ScrollContainer.create theme [] []
              Expect.equal elem.Kind ScrollContainer "Kind should be ScrollContainer"
          }

          test "ScrollContainer.create stores scrollX in Extra" {
              let elem = ScrollContainer.create theme [] []

              let stored =
                  elem.Extra.TryFind("controls.scrollX") |> Option.map (fun v -> v :?> float32)

              Expect.equal stored (Some 0f) "scrollX should be 0"
          }

          test "ScrollContainer.create stores scrollY in Extra" {
              let elem = ScrollContainer.create theme [] []

              let stored =
                  elem.Extra.TryFind("controls.scrollY") |> Option.map (fun v -> v :?> float32)

              Expect.equal stored (Some 0f) "scrollY should be 0"
          }

          test "ScrollContainer.create scrolls vertically by default" {
              let elem = ScrollContainer.create theme [] []
              Expect.equal elem.Style.Direction Direction.Column "Default direction should be Column"
          }

          test "ScrollContainer.create respects an explicit direction" {
              let elem = ScrollContainer.create theme [ direction Direction.Row ] []
              Expect.equal elem.Style.Direction Direction.Row "Direction prop should win"
          }

          test "ScrollContainer.create sets Overflow to Scroll" {
              let elem = ScrollContainer.create theme [] []
              Expect.equal elem.Style.Overflow Overflow.Scroll "Overflow should be Scroll"
          }

          test "ScrollContainer.create with children" {
              let child = Element.Default
              let elem = ScrollContainer.create theme [] [ child ]
              Expect.hasLength elem.Children 1 "Should have 1 child"
          }

          test "ScrollContainer.create applies props" {
              let elem = ScrollContainer.create theme [ width 400f ] []
              Expect.equal elem.Style.Width (Some(Dim.Px 400f)) "Width prop should be applied"
          }

          test "ScrollContainer.create sets Theme" {
              let elem = ScrollContainer.create theme [] []
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "ScrollContainer.create has OnScroll handler" {
              let elem = ScrollContainer.create theme [] []
              Expect.isSome elem.OnScroll "OnScroll should be set"
          }

          test "maxOffset is zero when content fits and positive when it overflows" {
              Expect.equal (ScrollContainer.maxOffset 80f 100f) 0f "Fitting content has no offset"
              Expect.equal (ScrollContainer.maxOffset 300f 100f) 200f "Overflow exposes the difference"
          }

          test "clampOffset keeps offsets inside the content range" {
              Expect.equal (ScrollContainer.clampOffset -20f 300f 100f) 0f "Negative offsets clamp to zero"
              Expect.equal (ScrollContainer.clampOffset 500f 300f 100f) 200f "Large offsets clamp to the maximum"
              Expect.equal (ScrollContainer.clampOffset 75f 300f 100f) 75f "Offsets inside the range are preserved"
              Expect.equal (ScrollContainer.clampOffset 20f 80f 100f) 0f "Fitting content clamps to zero"
          }

          test "visibleRange reports the visible half-open item range" {
              Expect.equal (ScrollContainer.visibleRange 0f 100f 20f 10) (0, 5) "The top starts at the first item"
              Expect.equal (ScrollContainer.visibleRange 60f 100f 20f 10) (3, 8) "A middle offset starts at index three"

              Expect.equal
                  (ScrollContainer.visibleRange 500f 100f 20f 10)
                  (5, 10)
                  "An oversized offset clamps to the last page"

              Expect.equal (ScrollContainer.visibleRange 25f 30f 20f 10) (1, 3) "Partial rows are included"
              Expect.equal (ScrollContainer.visibleRange 0f 100f 20f 0) (0, 0) "No items has no range"
          }

          test "scrollbarThumb is proportional and keeps a minimum size" {
              let track =
                  { X = 0f
                    Y = 0f
                    Width = 8f
                    Height = 100f }

              let top = ScrollContainer.scrollbarThumb track 0f 400f 100f
              Expect.isSome top "Overflowing content has a thumb"
              Expect.equal top.Value.Height 25f "The thumb is a quarter of the track"

              let bottom = ScrollContainer.scrollbarThumb track 300f 400f 100f
              Expect.equal bottom.Value.Y 75f "The thumb reaches the end of the track"

              let minimum = ScrollContainer.scrollbarThumb track 0f 10000f 100f
              Expect.equal minimum.Value.Height 24f "The thumb never shrinks below the minimum"

              Expect.isNone (ScrollContainer.scrollbarThumb track 0f 80f 100f) "Fitting content has no thumb"
          }

          test "wheel scrolling persists across element re-renders with the same key" {
              let keyName = "scroll-persistent"
              let store = ControlStateStore()

              let first = scrollIn store keyName
              render first viewport tallContent |> ignore
              first.OnScroll.Value -40f

              let second = scrollIn store keyName
              let canvas = render second viewport tallContent
              let transforms = transformed canvas

              Expect.hasLength transforms 1 "The scrolled container translates its content"

              Expect.equal transforms.Head.M32 -40f "The stored offset survives the second create"
          }

          test "wheel offsets clamp to the content height" {
              let keyName = "scroll-clamped"
              let store = ControlStateStore()

              let first = scrollIn store keyName
              render first viewport tallContent |> ignore
              first.OnScroll.Value -500f

              let second = scrollIn store keyName
              let canvas = render second viewport tallContent

              Expect.equal (transformed canvas).Head.M32 -200f "The offset stops at content height minus viewport"
          }

          test "wheel up subtracts from the stored offset" {
              let keyName = "scroll-direction"
              let store = ControlStateStore()

              let first = scrollIn store keyName
              render first viewport tallContent |> ignore
              first.OnScroll.Value -100f
              first.OnScroll.Value 30f

              let canvas =
                  scrollIn store keyName |> fun element -> render element viewport tallContent

              Expect.equal (transformed canvas).Head.M32 -70f "A positive wheel delta scrolls back up"
          }

          test "scroll offsets are independent per stable key" {
              let first = ScrollContainer.create theme [ key "scroll-a" ] []
              render first viewport tallContent |> ignore
              first.OnScroll.Value -40f

              let second = ScrollContainer.create theme [ key "scroll-b" ] []
              let canvas = render second viewport tallContent

              Expect.isEmpty (transformed canvas) "An untouched key has no offset"
          }

          test "wheel scrolling uses the viewport height from the latest render" {
              let keyName = "scroll-viewport"
              let store = ControlStateStore()

              let first = scrollIn store keyName
              render first viewport tallContent |> ignore
              first.OnScroll.Value -500f

              let second = scrollIn store keyName
              let smallViewport = { viewport with Height = 50f }
              render second smallViewport tallContent |> ignore
              second.OnScroll.Value -100f

              let third = scrollIn store keyName
              let canvas = render third smallViewport tallContent

              Expect.equal (transformed canvas).Head.M32 -250f "The latest viewport height drives the clamp"
          }

          test "overflowing content paints a track and a proportional thumb" {
              let element = ScrollContainer.create theme [ key "scrollbar-visible" ] []
              let canvas = render element viewport tallContent
              let bars = rounded canvas

              Expect.hasLength bars 2 "The track and the thumb are both painted"
              Expect.isTrue (bars.[1].Height >= 24f) "The thumb keeps its minimum size"
          }

          test "fitting content paints no scrollbar" {
              let element = ScrollContainer.create theme [ key "scrollbar-hidden" ] []
              let canvas = render element viewport [| childResult (0f, 0f, 100f, 50f) |]

              Expect.isEmpty (rounded canvas) "No scrollbar without overflow"
          }

          test "a wheel notch becomes a readable page step and precise deltas pass through" {
              Expect.equal (ScrollContainer.wheelPixels 1f) ScrollContainer.wheelStep "One notch is a page step"
              Expect.equal (ScrollContainer.wheelPixels -1f) -ScrollContainer.wheelStep "The direction is preserved"

              Expect.equal (ScrollContainer.wheelPixels 0.5f) (ScrollContainer.wheelStep * 0.5f) "Fractions scale"
              Expect.equal (ScrollContainer.wheelPixels 24f) 24f "Pixel deltas are left alone"
          }

          test "dragging the scrollbar thumb moves the content proportionally" {
              let keyName = "scrollbar-drag"
              let store = ControlStateStore()

              let first = scrollIn store keyName
              render first viewport tallContent |> ignore

              first.OnPointerDown.Value { X = 96f; Y = 10f }
              first.OnPointerMove.Value { X = 96f; Y = 60f }

              let second = scrollIn store keyName
              let canvas = render second viewport tallContent

              Expect.equal
                  (transformed canvas).Head.M32
                  -156.25f
                  "Fifty pixels of thumb travel is most of the content range"
          }

          test "clicking the scrollbar track pages toward the click" {
              let keyName = "scrollbar-track"
              let store = ControlStateStore()

              let first = scrollIn store keyName
              render first viewport tallContent |> ignore
              first.OnPointerDown.Value { X = 96f; Y = 90f }

              let second = scrollIn store keyName
              let canvas = render second viewport tallContent

              Expect.equal (transformed canvas).Head.M32 -90f "A track click moves most of a viewport"
          }

          test "the scrollbar strip reports hits for press routing" {
              let element = ScrollContainer.create theme [ key "scrollbar-hit" ] []
              render element viewport tallContent |> ignore

              let hit =
                  element.Extra.TryFind ElementKeys.ScrollbarHit
                  |> Option.map (fun value -> value :?> (Point -> bool))

              Expect.isSome hit "The container exposes its scrollbar strip"
              Expect.isTrue (hit.Value { X = 96f; Y = 50f }) "The strip covers the right edge"
              Expect.isFalse (hit.Value { X = 50f; Y = 50f }) "The content does not count as the strip"
          }

          test "children are painted manually and clipped to the viewport" {
              let child =
                  { Element.Default with
                      Text = Some "row" }

              let element = ScrollContainer.create theme [ key "scroll-children" ] [ child ]
              let canvas = render element viewport [| childResult (0f, 0f, 100f, 300f) |]

              Expect.isTrue
                  (drawnTexts canvas |> List.exists (fun text -> text.StartsWith "row"))
                  "The render callback paints its children"

              Expect.contains canvas.Calls (Clipped viewport) "The render callback clips to the container rect"
          } ]
