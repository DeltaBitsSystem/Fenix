module Fenix.Controls.Tests.ListViewTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Platform

let theme = ExtendedTheme.Default

type private CanvasCall =
    | DrawnText of string
    | DrawnRect of Rect * FillStyle option

type private RecordingCanvas() =
    let calls = ResizeArray<CanvasCall>()

    member _.Calls = List.ofSeq calls

    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(rect, fill, _) = calls.Add(DrawnRect(rect, fill))
        member _.DrawRoundedRect(_, _, _, _) = ()
        member _.DrawLine(_, _, _) = ()
        member _.DrawText(text, _, _) = calls.Add(DrawnText text)

        member _.MeasureText(text, style) =
            { Width = float32 text.Length * style.Size * 0.6f
              Height = style.Size
              Baseline = style.Size * 0.8f }

        member _.DrawImage(_, _) = ()
        member _.PushClip _ = ()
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

let layoutResult rect : LayoutResult =
    { Node = Unchecked.defaultof<LayoutNode>
      Rect = rect
      Children = [||] }

let private render (element: Element) (rect: Rect) =
    let canvas = RecordingCanvas()

    let measure text style =
        (canvas :> ICanvas).MeasureText(text, style)

    match element.RenderCallback with
    | Some callback -> callback (canvas :> ICanvas) element (layoutResult rect) measure
    | None -> failwith "ListView must expose a render callback"

    canvas

let private area =
    { X = 0f
      Y = 0f
      Width = 240f
      Height = 96f }

let private noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let private pointerDown (element: Element) x y =
    element.OnPointerDown.Value { X = x; Y = y }

let private scroll (element: Element) delta = element.OnScroll.Value delta

let private drawnTexts (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnText text -> Some text
        | _ -> None)

let private selectionRects (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnRect(rect, Some fill) when fill.Color = theme.Accent.Subtle -> Some rect
        | _ -> None)

let private disabled: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add("controls.isEnabled", box false) }

let tests =
    testList
        "ListView"
        [ test "ListView.create returns Element with Kind = ListView" {
              let elem = ListView.create theme [ "A"; "B"; "C" ] 0 [] ignore
              Expect.equal elem.Kind ListView "Kind should be ListView"
          }

          test "ListView.create stores selectedIndex in Extra" {
              let elem = ListView.create theme [ "X"; "Y" ] 1 [] ignore

              let stored =
                  elem.Extra.TryFind("controls.selectedIndex") |> Option.map (fun v -> v :?> int)

              Expect.equal stored (Some 1) "selectedIndex should be 1"
          }

          test "ListView.create with empty items" {
              let elem = ListView.create theme [] 0 [] ignore
              Expect.equal elem.Kind ListView "Kind should be ListView"
          }

          test "ListView.create applies props" {
              let elem = ListView.create theme [ "A" ] 0 [ width 200f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 200f)) "Width prop should be applied"
          }

          test "ListView.create sets Theme" {
              let elem = ListView.create theme [ "A" ] 0 [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "ListView.create sets Key" {
              let elem = ListView.create theme [] 0 [] ignore
              Expect.equal elem.Key (Some "listview") "Key should be listview"
          }

          test "ListView.create uses a stable key independent of the selection" {
              let first = ListView.create theme [ "A" ] 0 [] ignore
              let second = ListView.create theme [ "A" ] 2 [] ignore

              Expect.equal first.Key second.Key "The key must not include the selection"
          }

          test "ListView.create wires pointer, scroll and keyboard handlers" {
              let elem = ListView.create theme [ "A" ] 0 [] ignore
              Expect.isSome elem.OnPointerDown "OnPointerDown should be set"
              Expect.isSome elem.OnScroll "OnScroll should be set"
              Expect.isSome elem.OnKeyDown "OnKeyDown should be set"
              Expect.isSome elem.OnClick "A list should be focusable"
          }

          test "ListView.visibleRange culls rows from the scroll offset" {
              Expect.equal (ListView.visibleRange 100 0f 96f) (0, 3) "The first screen should start at row 0"

              Expect.equal (ListView.visibleRange 100 64f 96f) (2, 5) "A 64 pixel offset should start at row 2"

              Expect.equal (ListView.visibleRange 100 1824f 96f) (57, 60) "The last screen should clamp"
              Expect.equal (ListView.visibleRange 2 0f 96f) (0, 2) "Short lists should not overrun"
              Expect.equal (ListView.visibleRange 0 0f 96f) (0, 0) "Empty lists have no range"
          }

          test "ListView.clampScrollOffset keeps the offset inside the content" {
              Expect.equal (ListView.maxScrollOffset 100 96f) 3104f "The maximum offset should cover the overflow"
              Expect.equal (ListView.clampScrollOffset 100 96f -5f) 0f "Negative offsets should clamp to zero"
              Expect.equal (ListView.clampScrollOffset 100 96f 99999f) 3104f "Large offsets should clamp to the end"

              Expect.equal
                  (ListView.clampScrollOffset 2 96f 500f)
                  0f
                  "Content shorter than the viewport should not scroll"
          }

          test "ListView.scrollOffsetForDelta scrolls down for a negative wheel delta" {
              Expect.equal (ListView.scrollOffsetForDelta 100 96f 0f -64f) 64f "A wheel down should increase the offset"
              Expect.equal (ListView.scrollOffsetForDelta 100 96f 64f 32f) 32f "A wheel up should decrease the offset"
              Expect.equal (ListView.scrollOffsetForDelta 100 96f 0f 32f) 0f "Scrolling above the top should clamp"
          }

          test "ListView.indexAt maps points through the scroll offset" {
              let bounds =
                  { X = 0f
                    Y = 0f
                    Width = 200f
                    Height = 96f }

              Expect.equal (ListView.indexAt bounds 0f 10 { X = 10f; Y = 40f }) (Some 1) "The second row should be hit"

              Expect.equal
                  (ListView.indexAt bounds 32f 10 { X = 10f; Y = 5f })
                  (Some 1)
                  "The scroll offset should shift hit testing"

              Expect.isNone
                  (ListView.indexAt bounds 0f 10 { X = 300f; Y = 10f })
                  "A point outside the width should miss"

              Expect.isNone (ListView.indexAt bounds 0f 2 { X = 10f; Y = 150f }) "A point past the items should miss"
          }

          test "ListView.scrollbarThumb appears only when the content overflows" {
              let track =
                  { X = 0f
                    Y = 0f
                    Width = 8f
                    Height = 96f }

              Expect.isSome (ListView.scrollbarThumb track 60 0f 96f) "Overflowing content should show a thumb"
              Expect.isNone (ListView.scrollbarThumb track 2 0f 96f) "Short content should not show a thumb"
              Expect.isNone (ListView.scrollbarThumb track 0 0f 96f) "An empty list should not show a thumb"
          }

          test "ListView.clicking a row selects it and invokes onSelected" {
              let selected = ResizeArray<int>()
              let items = [ "A"; "B"; "C" ]

              let elem =
                  ListView.create theme items 0 [ key "list-click" ] (fun index -> selected.Add index)

              render elem area |> ignore
              pointerDown elem 10f 48f

              Expect.equal (List.ofSeq selected) [ 1 ] "Clicking the second row should select index 1"
              let rects = render elem area |> selectionRects
              Expect.hasLength rects 1 "The selected row should paint a highlight"
          }

          test "ListView.clicking the selected row does not notify again" {
              let selected = ResizeArray<int>()

              let elem =
                  ListView.create theme [ "A"; "B" ] 1 [ key "list-repeat" ] (fun index -> selected.Add index)

              render elem area |> ignore
              pointerDown elem 10f 48f

              Expect.isEmpty selected "An unchanged selection should not notify"
          }

          test "ListView.clicking outside the rows does not select" {
              let selected = ResizeArray<int>()

              let elem =
                  ListView.create theme [ "A"; "B" ] 0 [ key "list-miss" ] (fun index -> selected.Add index)

              render elem area |> ignore
              pointerDown elem 10f 150f
              pointerDown elem 300f 20f

              Expect.isEmpty selected "Points outside the list should be ignored"
          }

          test "ListView renders only the visible rows above the virtualization threshold" {
              let items = [ for index in 0..59 -> sprintf "Item %d" index ]

              let elem = ListView.create theme items 0 [ key "list-virtual" ] ignore

              let texts = render elem area |> drawnTexts
              Expect.hasLength texts 3 "Only the rows in the 96 pixel viewport should paint"
              Expect.equal texts [ "Item 0"; "Item 1"; "Item 2" ] "The first screen should paint from row 0"
          }

          test "ListView renders every row below the virtualization threshold" {
              let items = [ for index in 0..4 -> sprintf "Item %d" index ]
              let elem = ListView.create theme items 0 [ key "list-short" ] ignore

              let texts = render elem area |> drawnTexts
              Expect.equal texts items "Short lists should paint every row"
          }

          test "ListView wheel scrolling moves the visible window" {
              let items = [ for index in 0..59 -> sprintf "Item %d" index ]
              let elem = ListView.create theme items 0 [ key "list-scroll" ] ignore

              render elem area |> ignore
              scroll elem -64f
              let texts = render elem area |> drawnTexts

              Expect.equal texts [ "Item 2"; "Item 3"; "Item 4" ] "Wheel down should advance two rows"
          }

          test "ListView scrolling clamps at the end" {
              let items = [ for index in 0..59 -> sprintf "Item %d" index ]
              let elem = ListView.create theme items 0 [ key "list-scroll-end" ] ignore

              render elem area |> ignore
              scroll elem -100000f
              let texts = render elem area |> drawnTexts

              Expect.equal texts [ "Item 57"; "Item 58"; "Item 59" ] "The final window should stay inside the list"
          }

          test "ListView scrolling clamps at the top" {
              let items = [ for index in 0..59 -> sprintf "Item %d" index ]
              let elem = ListView.create theme items 0 [ key "list-scroll-top" ] ignore

              render elem area |> ignore
              scroll elem 500f
              let texts = render elem area |> drawnTexts

              Expect.equal texts [ "Item 0"; "Item 1"; "Item 2" ] "The list should not scroll above the first row"
          }

          test "ListView keyboard navigation moves the selection" {
              let selected = ResizeArray<int>()

              let elem =
                  ListView.create theme [ "A"; "B"; "C" ] -1 [ key "list-keys" ] (fun index -> selected.Add index)

              render elem area |> ignore
              elem.OnKeyDown.Value ArrowDown noModifiers
              elem.OnKeyDown.Value ArrowDown noModifiers
              elem.OnKeyDown.Value End noModifiers
              elem.OnKeyDown.Value Home noModifiers
              elem.OnKeyDown.Value ArrowUp noModifiers

              Expect.equal (List.ofSeq selected) [ 0; 1; 2; 0 ] "Arrow, Home and End should move the selection"
          }

          test "ListView ignores input when disabled" {
              let selected = ResizeArray<int>()
              let items = [ for index in 0..59 -> sprintf "Item %d" index ]

              let elem =
                  ListView.create theme items 0 [ key "list-disabled"; disabled ] (fun index -> selected.Add index)

              render elem area |> ignore
              pointerDown elem 10f 48f
              scroll elem -64f
              elem.OnKeyDown.Value ArrowDown noModifiers

              Expect.isEmpty selected "A disabled list should not select"
              Expect.isNone elem.OnClick "A disabled list should not be clickable"

              let texts = render elem area |> drawnTexts
              Expect.equal texts [ "Item 0"; "Item 1"; "Item 2" ] "A disabled list should not scroll"
          }

          test "ListView key prop overrides the stable default" {
              let elem = ListView.create theme [] 0 [ key "files" ] ignore
              Expect.equal elem.Key (Some "files") "The key prop should win"
          } ]
