module Fenix.Controls.Tests.TreeViewTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Platform

let theme = ExtendedTheme.Default

type CanvasCall =
    | DrawnText of string * Point
    | DrawnLine of Point * Point
    | DrawnRect of Rect * FillStyle option

type RecordingCanvas() =
    let calls = ResizeArray<CanvasCall>()

    member _.Calls = List.ofSeq calls

    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(rect, fill, _) = calls.Add(DrawnRect(rect, fill))
        member _.DrawRoundedRect(_, _, _, _) = ()
        member _.DrawLine(start', finish, _) = calls.Add(DrawnLine(start', finish))
        member _.DrawText(text, point, _) = calls.Add(DrawnText(text, point))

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

let render (element: Element) (rect: Rect) =
    let canvas = RecordingCanvas()

    let measure text style =
        (canvas :> ICanvas).MeasureText(text, style)

    match element.RenderCallback with
    | Some callback -> callback (canvas :> ICanvas) element (layoutResult rect) measure
    | None -> failwith "TreeView must expose a render callback"

    canvas

let private area =
    { X = 0f
      Y = 0f
      Width = 240f
      Height = 120f }

let private noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let private pointerDown (element: Element) x y =
    element.OnPointerDown.Value { X = x; Y = y }

let private drawnTexts (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnText(text, _) -> Some text
        | _ -> None)

let private selectionRects (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnRect(rect, Some fill) when fill.Color = theme.Accent.Subtle -> Some rect
        | _ -> None)

let private guideLines (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnLine(start', finish) -> Some(start', finish)
        | _ -> None)

let private disabled: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add("controls.isEnabled", box false) }

let tests =
    testList
        "TreeView"
        [ test "TreeView.create returns Element with Kind = TreeView" {
              let nodes = [ { Label = "Root"; Children = [] } ]
              let elem = TreeView.create theme nodes Set.empty [] ignore
              Expect.equal elem.Kind TreeView "Kind should be TreeView"
          }

          test "TreeView.create stores expandedNodes in Extra" {
              let expanded = set [ "Root" ]

              let elem =
                  TreeView.create theme [ { Label = "Root"; Children = [] } ] expanded [] ignore

              let stored =
                  elem.Extra.TryFind("controls.expandedNodes")
                  |> Option.map (fun v -> v :?> Set<string>)

              Expect.equal stored (Some expanded) "expandedNodes should match"
          }

          test "TreeView.create with empty nodes" {
              let elem = TreeView.create theme [] Set.empty [] ignore
              Expect.equal elem.Kind TreeView "Kind should be TreeView with empty nodes"
          }

          test "TreeView.create applies props" {
              let elem = TreeView.create theme [] Set.empty [ width 250f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 250f)) "Width prop should be applied"
          }

          test "TreeView.create sets Theme" {
              let elem = TreeView.create theme [] Set.empty [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "TreeView.create sets Key" {
              let elem = TreeView.create theme [] Set.empty [] ignore
              Expect.equal elem.Key (Some "treeview") "Key should be treeview"
          }

          test "TreeView.create with nested nodes" {
              let nodes =
                  [ { Label = "Parent"
                      Children = [ { Label = "Child1"; Children = [] }; { Label = "Child2"; Children = [] } ] } ]

              let elem = TreeView.create theme nodes (set [ "Parent" ]) [] ignore
              Expect.equal elem.Kind TreeView "Kind should be TreeView"
          }

          test "TreeView.flattenVisible keeps collapsed children hidden" {
              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let rows = TreeView.flattenVisible nodes Set.empty
              Expect.hasLength rows 1 "A collapsed root should be the only row"
              Expect.equal rows.Head.Label "Root" "The root should be first"
              Expect.isTrue rows.Head.HasChildren "The root should expose its children"
              Expect.isFalse rows.Head.IsExpanded "The root starts collapsed"
          }

          test "TreeView.flattenVisible emits children with their depth" {
              let nodes =
                  [ { Label = "Root"
                      Children =
                        [ { Label = "Child"
                            Children = [ { Label = "Grandchild"; Children = [] } ] } ] } ]

              let rows = TreeView.flattenVisible nodes (set [ "Root"; "Child" ])
              Expect.hasLength rows 3 "All expanded levels should be visible"
              Expect.equal (rows |> List.map (fun row -> row.Depth)) [ 0; 1; 2 ] "Depths should increase"
              Expect.equal (List.last rows).Label "Grandchild" "The deepest row should be last"
          }

          test "TreeView.flattenVisible does not descend into a collapsed child" {
              let nodes =
                  [ { Label = "Root"
                      Children =
                        [ { Label = "Child"
                            Children = [ { Label = "Grandchild"; Children = [] } ] } ] } ]

              let rows = TreeView.flattenVisible nodes (set [ "Root" ])
              Expect.hasLength rows 2 "Only the expanded root and its direct child should show"
              Expect.equal (List.last rows).Label "Child" "The grandchild stays hidden"
          }

          test "TreeView.rowIndexAt maps a point to the visible row" {
              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let rows = TreeView.flattenVisible nodes (set [ "Root" ])

              let index =
                  TreeView.rowIndexAt
                      rows
                      area
                      { X = 10f
                        Y = 8f + TreeView.rowHeight + 4f }

              Expect.equal index (Some 1) "The second row should be hit"

              let outside = TreeView.rowIndexAt rows area { X = 10f; Y = 200f }
              Expect.isNone outside "A point below the rows should miss"
          }

          test "TreeView.toggleAt finds a toggle only on parent rows" {
              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Leaf"; Children = [] } ] } ]

              let rows = TreeView.flattenVisible nodes (set [ "Root" ])

              let rootToggle = TreeView.toggleAt rows area { X = 5f; Y = 15f }

              let leafToggle =
                  TreeView.toggleAt
                      rows
                      area
                      { X = 5f
                        Y = 8f + TreeView.rowHeight + 4f }

              Expect.equal (rootToggle |> Option.map (fun row -> row.Label)) (Some "Root") "The root toggle should hit"
              Expect.isNone leafToggle "A leaf has no toggle"
          }

          test "TreeView click on the toggle expands and calls onToggle" {
              let calls = ResizeArray<string>()

              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let elem = TreeView.create theme nodes Set.empty [] (fun label -> calls.Add label)
              render elem area |> ignore
              pointerDown elem 5f 15f

              Expect.equal (List.ofSeq calls) [ "Root" ] "The toggle should report the node"
              let texts = render elem area |> drawnTexts
              Expect.contains texts "Child" "The child should paint after expanding"
          }

          test "TreeView click on an expanded toggle collapses it" {
              let calls = ResizeArray<string>()

              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let elem =
                  TreeView.create theme nodes (set [ "Root" ]) [] (fun label -> calls.Add label)

              render elem area |> ignore
              pointerDown elem 5f 15f

              Expect.equal (List.ofSeq calls) [ "Root" ] "The toggle should report the node"
              let texts = render elem area |> drawnTexts
              Expect.isFalse (List.contains "Child" texts) "The child should hide after collapsing"
          }

          test "TreeView click on a label selects and reports through onSelect" {
              let selected = ResizeArray<string>()

              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let elem =
                  TreeView.create
                      theme
                      nodes
                      (set [ "Root" ])
                      [ TreeView.onSelect (fun label -> selected.Add label) ]
                      ignore

              render elem area |> ignore
              pointerDown elem 100f 15f

              Expect.equal (List.ofSeq selected) [ "Root" ] "Clicking the label should select the row"
              let rects = render elem area |> selectionRects
              Expect.hasLength rects 1 "The selected row should paint a highlight"
          }

          test "TreeView selecting a child reports the child label" {
              let selected = ResizeArray<string>()

              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let elem =
                  TreeView.create
                      theme
                      nodes
                      (set [ "Root" ])
                      [ TreeView.onSelect (fun label -> selected.Add label) ]
                      ignore

              render elem area |> ignore
              pointerDown elem 100f (8f + TreeView.rowHeight + 4f)

              Expect.equal (List.ofSeq selected) [ "Child" ] "The child row should be selectable"
          }

          test "TreeView re-clicking the selected row does not notify again" {
              let selected = ResizeArray<string>()
              let nodes = [ { Label = "Root"; Children = [] } ]

              let elem =
                  TreeView.create theme nodes Set.empty [ TreeView.onSelect (fun label -> selected.Add label) ] ignore

              render elem area |> ignore
              pointerDown elem 100f 15f
              pointerDown elem 100f 15f

              Expect.equal (List.ofSeq selected) [ "Root" ] "Selection should only report changes"
          }

          test "TreeView selected prop seeds the initial highlight" {
              let nodes = [ { Label = "Root"; Children = [] } ]

              let elem =
                  TreeView.create theme nodes Set.empty [ TreeView.selected (Some "Root") ] ignore

              let rects = render elem area |> selectionRects
              Expect.hasLength rects 1 "The seeded selection should paint"
          }

          test "TreeView paints indentation guides for nested rows" {
              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let collapsed = TreeView.create theme nodes Set.empty [] ignore
              let expanded = TreeView.create theme nodes (set [ "Root" ]) [] ignore

              Expect.hasLength (render collapsed area |> guideLines) 0 "A collapsed root needs no guide"
              Expect.hasLength (render expanded area |> guideLines) 1 "A child row should paint one guide"
          }

          test "TreeView keyboard navigation selects rows and toggles parents" {
              let selected = ResizeArray<string>()
              let toggled = ResizeArray<string>()

              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let elem =
                  TreeView.create
                      theme
                      nodes
                      Set.empty
                      [ TreeView.onSelect (fun label -> selected.Add label) ]
                      (fun label -> toggled.Add label)

              render elem area |> ignore
              elem.OnKeyDown.Value ArrowDown noModifiers
              elem.OnKeyDown.Value ArrowRight noModifiers
              elem.OnKeyDown.Value ArrowDown noModifiers

              Expect.equal (List.ofSeq selected) [ "Root"; "Child" ] "Arrow keys should move the selection"
              Expect.equal (List.ofSeq toggled) [ "Root" ] "ArrowRight should expand the selected parent"
          }

          test "TreeView ignores input when disabled" {
              let selected = ResizeArray<string>()
              let toggled = ResizeArray<string>()

              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let elem =
                  TreeView.create
                      theme
                      nodes
                      Set.empty
                      [ TreeView.onSelect (fun label -> selected.Add label); disabled ]
                      (fun label -> toggled.Add label)

              render elem area |> ignore
              pointerDown elem 5f 15f
              pointerDown elem 100f 15f
              elem.OnKeyDown.Value ArrowDown noModifiers

              Expect.isEmpty selected "A disabled tree should not select"
              Expect.isEmpty toggled "A disabled tree should not toggle"
              Expect.isNone elem.OnClick "A disabled tree should not be clickable"
          }

          test "TreeView key prop overrides the stable default" {
              let elem = TreeView.create theme [] Set.empty [ key "explorer" ] ignore

              Expect.equal elem.Key (Some "explorer") "The key prop should win"
          } ]
