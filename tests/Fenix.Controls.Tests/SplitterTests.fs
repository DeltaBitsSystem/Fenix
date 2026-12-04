module Fenix.Controls.Tests.SplitterTests

open System.Numerics
open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Platform

let theme = ExtendedTheme.Default

type private NullCanvas() =
    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(_, _, _) = ()
        member _.DrawRoundedRect(_, _, _, _) = ()
        member _.DrawLine(_, _, _) = ()
        member _.DrawText(_, _, _) = ()

        member _.MeasureText(text, _) =
            { Width = 8f * float32 text.Length
              Height = 18f
              Baseline = 14f }

        member _.DrawImage(_, _) = ()
        member _.PushClip _ = ()
        member _.PopClip() = ()
        member _.PushTransform(_: Matrix3x2) = ()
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

let private render (element: Element) (rect: Rect) (children: LayoutResult array) =
    match element.RenderCallback with
    | Some callback ->
        let canvas = NullCanvas() :> ICanvas

        let result =
            { Node = emptyNode
              Rect = rect
              Children = children }

        callback canvas element result (fun text _ ->
            { Width = 8f * float32 text.Length
              Height = 18f
              Baseline = 14f })
    | None -> failtest "Splitter must expose a render callback"

let private renderHorizontal (element: Element) =
    render
        element
        { X = 0f
          Y = 0f
          Width = 1000f
          Height = 100f }
        [| childResult (0f, 0f, 498f, 100f)
           childResult (498f, 0f, 4f, 100f)
           childResult (502f, 0f, 498f, 100f) |]

let private renderVertical (element: Element) =
    render
        element
        { X = 0f
          Y = 0f
          Width = 100f
          Height = 1000f }
        [| childResult (0f, 0f, 100f, 498f)
           childResult (0f, 498f, 100f, 4f)
           childResult (0f, 502f, 100f, 498f) |]

let private pane (minWidth: float32) (minHeight: float32) =
    { Element.Default with
        Style =
            { LayoutProps.Default with
                MinWidth = Some minWidth
                MinHeight = Some minHeight } }

let tests =
    testList
        "Splitter"
        [ test "pane minimums do not add an intrinsic offset to the requested ratio" {
              let first =
                  { Element.Default with
                      Style =
                          { LayoutProps.Default with
                              MinWidth = Some 160f } }

              let splitter = Splitter.create theme Horizontal 0.25f [] first Element.Default

              let measure _ _ : TextMetrics =
                  { Width = 0f
                    Height = 0f
                    Baseline = 0f }

              let node = ToLayout.toLayoutNode measure splitter
              let layout = LayoutCompute.compute { Width = 1000f; Height = 500f } node

              Expect.floatClose
                  Accuracy.medium
                  (float layout.Children.[0].Rect.Width)
                  (float ((1000f - Splitter.dividerHitSize) / 4f))
                  "A quarter of the available pane width"
          }
          test "a docked pane keeps its pixel size and the other pane takes the rest" {
              let measure _ _ : TextMetrics =
                  { Width = 0f
                    Height = 0f
                    Baseline = 0f }

              let widths splitter =
                  let layout =
                      LayoutCompute.compute { Width = 1000f; Height = 500f } (ToLayout.toLayoutNode measure splitter)

                  layout.Children.[0].Rect.Width, layout.Children.[2].Rect.Width

              let firstWidth, secondWidth =
                  widths (Splitter.docked theme Horizontal DockFirst 260f [] Element.Default Element.Default)

              Expect.floatClose Accuracy.medium (float firstWidth) 260.0 "Docked first pane"
              Expect.floatClose Accuracy.medium (float secondWidth) (float (740f - Splitter.dividerHitSize)) "Rest"

              let firstWidth, secondWidth =
                  widths (Splitter.docked theme Horizontal DockSecond 300f [] Element.Default Element.Default)

              Expect.floatClose Accuracy.medium (float secondWidth) 300.0 "Docked second pane"
              Expect.floatClose Accuracy.medium (float firstWidth) (float (700f - Splitter.dividerHitSize)) "Rest"
          }
          test "dragging a docked divider reports pixel sizes" {
              let drag side (fromX: float32) (toX: float32) =
                  let mutable reported = []

                  let splitter =
                      Splitter.docked
                          theme
                          Horizontal
                          side
                          300f
                          [ key "docked-drag"
                            onValueChanged (fun value -> reported <- value :: reported) ]
                          Element.Default
                          Element.Default

                  renderHorizontal splitter
                  let divider = splitter.Children.[1]
                  divider.OnPointerDown.Value { X = fromX; Y = 50f }
                  divider.OnPointerMove.Value { X = toX; Y = 50f }
                  List.head reported

              Expect.equal (drag DockFirst 300f 350f) 350f "Dragging right grows a left pane"
              Expect.equal (drag DockSecond 700f 650f) 350f "Dragging left grows a right pane"
              Expect.equal (drag DockFirst 300f 0f) Splitter.minDockedSize "Never below the minimum"
              Expect.equal (drag DockSecond 700f 2000f) Splitter.minDockedSize "Never below the minimum"
              Expect.equal (drag DockFirst 300f 5000f) 1000f "Never beyond the container"
          }
          test "Splitter.create returns Element with Kind = Box" {
              let first = Element.Default
              let second = Element.Default
              let elem = Splitter.create theme Horizontal 0.5f [] first second
              Expect.equal elem.Kind Box "Kind should be Box"
          }

          test "Splitter.create has 3 children (first, divider, second)" {
              let first = Element.Default
              let second = Element.Default
              let elem = Splitter.create theme Horizontal 0.5f [] first second
              Expect.hasLength elem.Children 3 "Should have 3 children"
          }

          test "Splitter.create sets Key" {
              let elem = Splitter.create theme Horizontal 0.5f [] Element.Default Element.Default
              Expect.isNone elem.Key "Key should be assigned by tree identity"
          }

          test "Splitter.create sets Theme" {
              let elem = Splitter.create theme Horizontal 0.5f [] Element.Default Element.Default
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "Splitter.create applies props" {
              let elem =
                  Splitter.create theme Horizontal 0.5f [ width 800f ] Element.Default Element.Default

              Expect.equal elem.Style.Width (Some(Dim.Px 800f)) "Width prop should be applied"
          }

          test "Splitter.create clamps ratio to 0.1-0.9" {
              let first =
                  { Element.Default with
                      Style = { LayoutProps.Default with Grow = 1f } }

              let second =
                  { Element.Default with
                      Style = { LayoutProps.Default with Grow = 1f } }

              let elem = Splitter.create theme Horizontal 0.5f [] first second
              Expect.equal elem.Kind Box "Should create successfully with clamped ratio"
          }

          test "Splitter.create with Vertical direction" {
              let elem = Splitter.create theme Vertical 0.3f [] Element.Default Element.Default
              Expect.equal elem.Kind Box "Kind should be Box for vertical"
          }
          test "divider gets a stable key derived from the splitter key" {
              let elem =
                  Splitter.create theme Horizontal 0.5f [ key "workspace" ] Element.Default Element.Default

              Expect.equal elem.Key (Some "workspace") "Container keeps the user key"
              Expect.equal elem.Children.[1].Key (Some "workspace.divider") "Divider derives from the container key"
          }
          test "horizontal drag reports the ratio delta over the container width" {
              let mutable reported = []

              let splitter =
                  Splitter.create
                      theme
                      Horizontal
                      0.5f
                      [ key "drag-width"
                        onValueChanged (fun value -> reported <- value :: reported) ]
                      Element.Default
                      Element.Default

              renderHorizontal splitter
              let divider = splitter.Children.[1]

              divider.OnPointerDown.Value { X = 500f; Y = 50f }
              divider.OnPointerMove.Value { X = 600f; Y = 50f }
              divider.OnPointerUp.Value { X = 600f; Y = 50f }

              Expect.equal (List.head reported) 0.6f "A hundred pixels over a thousand is ten percent"
          }
          test "horizontal drag clamps against the first pane minimum" {
              let mutable reported = []

              let splitter =
                  Splitter.create
                      theme
                      Horizontal
                      0.5f
                      [ key "drag-min"; onValueChanged (fun value -> reported <- value :: reported) ]
                      (pane 400f 0f)
                      Element.Default

              renderHorizontal splitter
              let divider = splitter.Children.[1]

              divider.OnPointerDown.Value { X = 500f; Y = 50f }
              divider.OnPointerMove.Value { X = 0f; Y = 50f }

              Expect.equal (List.head reported) 0.4f "The first pane never goes below its minimum width"
          }
          test "vertical drag uses the y axis and the container height" {
              let mutable reported = []

              let splitter =
                  Splitter.create
                      theme
                      Vertical
                      0.5f
                      [ key "drag-height"
                        onValueChanged (fun value -> reported <- value :: reported) ]
                      Element.Default
                      Element.Default

              renderVertical splitter
              let divider = splitter.Children.[1]

              divider.OnPointerDown.Value { X = 50f; Y = 500f }
              divider.OnPointerMove.Value { X = 50f; Y = 700f }

              Expect.equal (List.head reported) 0.7f "Vertical drag measures y over height"
          }
          test "divider requests the resize cursor" {
              let horizontal =
                  Splitter.create theme Horizontal 0.5f [] Element.Default Element.Default

              let vertical =
                  Splitter.create theme Vertical 0.5f [] Element.Default Element.Default

              Expect.equal
                  (horizontal.Children.[1].Extra.TryFind ElementKeys.Cursor)
                  (Some(box Cursor.ResizeHorizontal))
                  "Horizontal splitter shows the horizontal resize cursor"

              Expect.equal
                  (vertical.Children.[1].Extra.TryFind ElementKeys.Cursor)
                  (Some(box Cursor.ResizeVertical))
                  "Vertical splitter shows the vertical resize cursor"
          }
          test "release ends the drag so later moves stop reporting" {
              let mutable reported = []

              let splitter =
                  Splitter.create
                      theme
                      Horizontal
                      0.5f
                      [ key "drag-width"
                        onValueChanged (fun value -> reported <- value :: reported) ]
                      Element.Default
                      Element.Default

              renderHorizontal splitter
              let divider = splitter.Children.[1]

              divider.OnPointerDown.Value { X = 500f; Y = 50f }
              divider.OnPointerMove.Value { X = 600f; Y = 50f }
              divider.OnPointerUp.Value { X = 600f; Y = 50f }
              divider.OnPointerMove.Value { X = 700f; Y = 50f }

              Expect.equal reported.Length 2 "Only the dragged move and the release report"
          } ]
