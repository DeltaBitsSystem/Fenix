module Fenix.Designer.HoverTests

open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Designer

let private viewport = { Width = 400f; Height = 300f }
let private theme = ExtendedTheme.Default

let private nestedDocument () =
    let title = DesignerNode.createDefault "title" "Title" ElementKind.Text
    let action = DesignerNode.createDefault "action" "Action" ElementKind.Button

    let header =
        { DesignerNode.createDefault "header" "Header" ElementKind.Box with
            Properties = Map.ofList [ "Gap", "6"; "Padding", "8" ]
            Children = [ title; action ] }

    let footer = DesignerNode.createDefault "footer" "Footer" ElementKind.Text

    { DesignerNode.createDefault "root" "Root" ElementKind.Box with
        Properties = Map.ofList [ "Gap", "10"; "Padding", "12" ]
        Children = [ header; footer ] }

let private stateWith root =
    { DesignerState.initial with
        RootNode = root
        Selection = SelectionState.empty }

let private geometryOf root =
    DesignerGeometry.compute theme viewport root

let private rect (nodeId: string) (geometry: Map<string, Rect>) =
    match DesignerGeometry.tryFind nodeId geometry with
    | Some value -> value
    | None -> failtest (sprintf "Missing rect for %s." nodeId)

let private center (value: Rect) =
    { X = value.X + value.Width / 2f
      Y = value.Y + value.Height / 2f }

let private hoverAt cache state point =
    DesignerHover.hoverAt cache theme viewport state point

let private borderOf state node =
    match (DesignerCanvas.renderDesignerNode state ignore node).Border with
    | Some style -> style
    | None -> failtest "Expected a designer outline."

[<Tests>]
let tests =
    testList
        "Hover"
        [ testCase "pointer over a nested child sets that child id"
          <| fun () ->
              let root = nestedDocument ()
              let actionRect = rect "action" (geometryOf root)

              let hovered =
                  hoverAt (DesignerHover.createCache ()) (stateWith root) (center actionRect)

              Expect.equal
                  hovered.Selection.HoveredId
                  (Some "action")
                  "The deepest node under the pointer must win over its container and the root"

          testCase "pointer outside every node clears hover"
          <| fun () ->
              let root = nestedDocument ()
              let actionRect = rect "action" (geometryOf root)
              let cache = DesignerHover.createCache ()
              let initial = stateWith root

              let hovering = hoverAt cache initial (center actionRect)

              Expect.equal hovering.Selection.HoveredId (Some "action") "The fixture starts hovered"

              let outside = hoverAt cache hovering { X = 1000f; Y = 1000f }
              Expect.equal outside.Selection.HoveredId None "Leaving every rect must clear the hover"

              Expect.equal
                  (DesignerHover.clear hovering).Selection.HoveredId
                  None
                  "An explicit pointer leave must clear the hover"

          testCase "moving from one node to another updates hover"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = geometryOf root
              let cache = DesignerHover.createCache ()

              let state =
                  { stateWith root with
                      Selection =
                          { SelectionState.empty with
                              SelectedId = Some "title" } }

              let overAction = hoverAt cache state (center (rect "action" geometry))
              Expect.equal overAction.Selection.HoveredId (Some "action") "The action button is hovered first"

              let overFooter = hoverAt cache overAction (center (rect "footer" geometry))
              Expect.equal overFooter.Selection.HoveredId (Some "footer") "The next node replaces the previous hover"

              Expect.equal overFooter.Selection.SelectedId (Some "title") "Hover must not change the selection"

          testCase "hover does not mutate the document or undo history"
          <| fun () ->
              let root = nestedDocument ()
              let history = DocumentHistory.create root |> Result.defaultWith failtest
              let actionRect = rect "action" (geometryOf root)
              let state = stateWith root

              let hovered = hoverAt (DesignerHover.createCache ()) state (center actionRect)

              Expect.isTrue (obj.ReferenceEquals(hovered.RootNode, root)) "Hover must keep the same document instance"

              Expect.equal (DocumentHistory.current history) root "Hover must not replace the document"
              Expect.isFalse (DocumentHistory.canUndo history) "Hover must not create undo entries"
              Expect.isFalse (DocumentHistory.canRedo history) "Hover must not create redo entries"

          testCase "hover and selection outlines are distinguishable"
          <| fun () ->
              let root = nestedDocument ()
              let node = DesignerNode.findById "title" root |> Option.get

              let hoverState =
                  { stateWith root with
                      Selection =
                          { SelectionState.empty with
                              HoveredId = Some "title" } }

              let selectedState =
                  { stateWith root with
                      Selection =
                          { SelectionState.empty with
                              SelectedId = Some "title" } }

              let hoverStyle = borderOf hoverState node
              let selectedStyle = borderOf selectedState node

              Expect.equal hoverStyle.Width 1f "The hover outline is one pixel"
              Expect.equal selectedStyle.Width 2f "The selection outline is two pixels"
              Expect.equal hoverStyle.Color theme.Interactive.HoverBorder "Hover uses the interaction token"
              Expect.equal selectedStyle.Color theme.Accent.Primary "Selection uses the accent token"
              Expect.isTrue (hoverStyle.Color <> selectedStyle.Color) "The outlines must not share a color"

              let bothState =
                  { stateWith root with
                      Selection =
                          { SelectionState.empty with
                              SelectedId = Some "title"
                              HoveredId = Some "title" } }

              Expect.equal (borderOf bothState node) selectedStyle "Selection must win over hover on the same node"

          testCase "hover is ignored while dragging or resizing"
          <| fun () ->
              let root = nestedDocument ()
              let actionRect = rect "action" (geometryOf root)
              let cache = DesignerHover.createCache ()

              let dragging =
                  { stateWith root with
                      Selection =
                          { SelectionState.empty with
                              HoveredId = Some "title"
                              IsDragging = true } }

              Expect.equal
                  (hoverAt cache dragging (center actionRect)).Selection.HoveredId
                  (Some "title")
                  "A drag keeps the current hover"

              let draggingElement =
                  DesignerCanvas.renderDesignerNodeWithHover theme dragging ignore (fun (_: string option) -> ()) root

              Expect.isNone draggingElement.OnMouseEnter "The canvas must not report hover entry while dragging"

              let resizing =
                  { stateWith root with
                      Selection =
                          { SelectionState.empty with
                              HoveredId = None
                              ResizeState = Some ResizeState.empty } }

              Expect.equal
                  (hoverAt cache resizing (center actionRect)).Selection.HoveredId
                  None
                  "A resize keeps the current hover"

          testCase "geometry cache reuses unchanged documents"
          <| fun () ->
              let root = nestedDocument ()
              let cache = DesignerHover.createCache ()

              let first = cache.Get(root, theme, viewport)
              let second = cache.Get(root, theme, viewport)

              Expect.equal first second "Cached geometry must be stable"
              Expect.equal cache.Revision 1 "An unchanged document must not recompute geometry"

              let changedRoot = { root with Name = "Renamed" }
              cache.Get(changedRoot, theme, viewport) |> ignore
              Expect.equal cache.Revision 2 "A new document reference must invalidate the cache"

              cache.Get(changedRoot, theme, { viewport with Width = 500f }) |> ignore
              Expect.equal cache.Revision 3 "A new viewport must invalidate the cache"

          testCase "canvas wires enter and leave handlers for hover"
          <| fun () ->
              let root = nestedDocument ()
              let mutable received = None

              let element =
                  DesignerCanvas.renderDesignerNodeWithHover
                      theme
                      (stateWith root)
                      ignore
                      (fun nodeId -> received <- nodeId)
                      root

              Expect.isSome element.OnMouseEnter "Nodes must report pointer entry"
              Expect.isSome element.OnMouseLeave "Nodes must report pointer leave"

              element.OnMouseEnter |> Option.get <| ()
              Expect.equal received (Some "root") "Enter reports the keyed designer node"

              element.OnMouseLeave |> Option.get <| ()
              Expect.equal received None "Leave clears the hover" ]
