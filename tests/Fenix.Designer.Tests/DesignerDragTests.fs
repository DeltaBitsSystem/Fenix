module Fenix.Designer.DragTests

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

let private historyOf root =
    DocumentHistory.create root |> Result.defaultWith failtest

let private geometryOf root =
    DesignerGeometry.compute theme viewport root

let private rect (nodeId: string) (geometry: Map<string, Rect>) =
    match DesignerGeometry.tryFind nodeId geometry with
    | Some value -> value
    | None -> failtest (sprintf "Missing rect for %s." nodeId)

let private center (value: Rect) =
    { X = value.X + value.Width / 2f
      Y = value.Y + value.Height / 2f }

let private update cache point state =
    DesignerDrag.update cache theme viewport state point

let private dropBetweenHeaderAndFooter () =
    let root = nestedDocument ()
    let history = historyOf root
    let geometry = geometryOf root
    let rootRect = rect "root" geometry

    let point =
        { X = rootRect.X + 1f
          Y = (rect "header" geometry).Bottom + 1f }

    let state =
        DesignerCanvas.startToolboxDrag Button { X = 0f; Y = 0f } (stateWith root)
        |> update (DesignerHover.createCache ()) point

    match DesignerDrag.release history state with
    | Dropped(nextState, updated) -> root, history, state, nextState, updated
    | _ -> failtest "The gesture must drop between the header and the footer."

let private clickInsert kind (history: DocumentHistory) (state: DesignerState) =
    let nodeId = sprintf "control_%d" state.NextId
    let node = DesignerNode.createDefault nodeId (ControlKind.name kind) kind

    let parent =
        state.Selection.SelectedId
        |> Option.bind (fun id -> DesignerNode.findById id state.RootNode)
        |> Option.filter (fun value -> ControlKind.isContainer value.Kind)
        |> Option.defaultValue state.RootNode

    DocumentHistory.transact [ InsertNode(parent.Id, parent.Children.Length, node) ] history
    |> Result.defaultWith failtest

let rec private findByKey target (element: Element) =
    if element.Key = Some target then
        Some element
    else
        element.Children |> List.tryPick (findByKey target)

[<Tests>]
let tests =
    testList
        "Toolbox drag"
        [ testCase "pointer travel below the threshold is a click"
          <| fun () ->
              let root = nestedDocument ()
              let history = historyOf root
              let state = stateWith root

              let pressed = DesignerCanvas.startToolboxDrag Button { X = 40f; Y = 40f } state

              Expect.isFalse (ToolboxDrag.isDragging pressed.Drag) "A press without travel must stay armed"

              let movedState = update (DesignerHover.createCache ()) { X = 42f; Y = 41f } pressed
              Expect.isFalse (ToolboxDrag.isDragging movedState.Drag) "Travel under four pixels is still a click"

              match movedState.Drag with
              | Armed(kind, _, _, limit) ->
                  Expect.equal kind Button "The armed gesture keeps the toolbox kind"
                  Expect.equal limit ToolboxDrag.threshold "The threshold is four pixels"
              | _ -> failtest "The gesture must remain armed below the threshold"

              let result = DesignerDrag.release history movedState
              Expect.isTrue (DesignerDrag.shouldClick result) "A below-threshold release remains a click"
              Expect.equal (DocumentHistory.current history) root "A click candidate must not insert on release"
              Expect.isFalse (DocumentHistory.canUndo history) "A click candidate must not create history"

              match result with
              | Ignored released ->
                  Expect.isTrue (ToolboxDrag.isIdle released.Drag) "The released gesture returns to idle"
              | _ -> failtest "A below-threshold release must be ignored by the drag gesture"

          testCase "moving beyond the threshold updates the drop target and preview rect"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = geometryOf root
              let actionPoint = center (rect "action" geometry)
              let cache = DesignerHover.createCache ()

              let dragged =
                  DesignerCanvas.startToolboxDrag Text { X = 0f; Y = 0f } (stateWith root)
                  |> update cache actionPoint

              Expect.isTrue (ToolboxDrag.isDragging dragged.Drag) "Four pixels of travel start the drag"

              Expect.equal
                  (ToolboxDrag.target dragged.Drag)
                  (Some { ParentId = "header"; Index = 1 })
                  "The deepest container owns the drop"

              Expect.equal
                  (ToolboxDrag.previewRect dragged.Drag)
                  (Some(rect "header" geometry))
                  "The preview covers the target container rect"

              match dragged.Drag with
              | Dragging(_, _, current, _, _, _) ->
                  Expect.equal current actionPoint "The session tracks the latest pointer"
              | _ -> failtest "Expected a dragging session"

              let rootRect = rect "root" geometry

              let rootPoint =
                  { X = rootRect.X + 1f
                    Y = (rect "header" geometry).Bottom + 1f }

              let overRoot = update cache rootPoint dragged

              Expect.equal
                  (ToolboxDrag.target overRoot.Drag)
                  (Some { ParentId = "root"; Index = 1 })
                  "A point between two root children resolves to the root slot"

              Expect.equal (ToolboxDrag.previewRect overRoot.Drag) (Some rootRect) "The preview follows the new target"

              let outside = update cache { X = 1000f; Y = 1000f } overRoot

              Expect.equal (ToolboxDrag.target outside.Drag) None "Leaving the document clears the target"
              Expect.equal (ToolboxDrag.previewRect outside.Drag) None "Leaving the document clears the preview"
              Expect.isTrue (ToolboxDrag.isDragging outside.Drag) "The gesture remains active outside the document"

          testCase "drop inserts once at the target parent and index"
          <| fun () ->
              let root, history, dragged, nextState, updated = dropBetweenHeaderAndFooter ()

              Expect.equal
                  (ToolboxDrag.target dragged.Drag)
                  (Some { ParentId = "root"; Index = 1 })
                  "The fixture drops into the root between its children"

              Expect.hasLength nextState.RootNode.Children 3 "The drop adds exactly one child"

              let inserted = nextState.RootNode.Children.[1]
              Expect.equal inserted.Kind Button "The inserted node keeps the toolbox kind"
              Expect.equal nextState.RootNode.Children.[2].Id "footer" "The existing child moves after the insertion"

              Expect.equal nextState.Selection.SelectedId (Some inserted.Id) "The inserted node becomes the selection"

              Expect.isTrue (ToolboxDrag.isIdle nextState.Drag) "A completed drop returns to idle"
              Expect.equal nextState.NextId 3 "The next identifier advances once"
              Expect.equal (DocumentHistory.current updated) nextState.RootNode "State and history stay in sync"
              Expect.isTrue (DocumentHistory.canUndo updated) "The drop is one undoable transaction"
              Expect.isFalse (DocumentHistory.canRedo updated) "A new transaction clears the redo branch"

              Expect.equal
                  (DesignerNode.collectAllIds nextState.RootNode |> List.length)
                  ((DesignerNode.collectAllIds root |> List.length) + 1)
                  "Exactly one node is inserted"

              let duplicate = DesignerDrag.release updated nextState
              Expect.isFalse (DesignerDrag.shouldClick duplicate) "A repeated release must not become a click"

              match duplicate with
              | Cancelled settled ->
                  Expect.isTrue (ToolboxDrag.isIdle settled.Drag) "A repeated release returns to idle"
              | _ -> failtest "A repeated release must not insert again"

              Expect.equal
                  (DocumentHistory.current updated)
                  nextState.RootNode
                  "A repeated release leaves the dropped document untouched"

          testCase "undo reverses the drop in one step and redo reproduces it"
          <| fun () ->
              let root, _, _, nextState, updated = dropBetweenHeaderAndFooter ()

              let undone = DocumentHistory.undo updated
              Expect.equal (DocumentHistory.current undone) root "One undo restores the document before the drop"
              Expect.isTrue (DocumentHistory.canRedo undone) "The dropped node remains redoable"

              let redone = DocumentHistory.redo undone
              Expect.equal (DocumentHistory.current redone) nextState.RootNode "Redo reproduces the drop"

              Expect.equal
                  (DocumentHistory.current redone).Children.[1].Id
                  nextState.RootNode.Children.[1].Id
                  "The same node and index return"

          testCase "escape and leave cancel an active drag without inserting"
          <| fun () ->
              let root = nestedDocument ()
              let history = historyOf root
              let geometry = geometryOf root

              let dragged =
                  DesignerCanvas.startToolboxDrag Button { X = 0f; Y = 0f } (stateWith root)
                  |> update (DesignerHover.createCache ()) (center (rect "action" geometry))

              Expect.isTrue (ToolboxDrag.isDragging dragged.Drag) "The fixture is dragging"

              let cancelled = DesignerDrag.cancel dragged
              Expect.isTrue (ToolboxDrag.isIdle cancelled.Drag) "Escape returns the gesture to idle"
              Expect.equal cancelled.Selection.SelectedId None "Cancel must not change the selection"
              Expect.equal (DocumentHistory.current history) root "Cancel must not touch the document"
              Expect.isFalse (DocumentHistory.canUndo history) "Cancel must not create history"

              let left = DesignerDrag.cancel dragged
              Expect.isTrue (ToolboxDrag.isIdle left.Drag) "Leaving the canvas uses the same cancel transition"

              let releasedAfterEscape = DesignerDrag.release history cancelled
              Expect.isFalse (DesignerDrag.shouldClick releasedAfterEscape) "The release after Escape must not click"

              match releasedAfterEscape with
              | Cancelled settled ->
                  Expect.isTrue (ToolboxDrag.isIdle settled.Drag) "The cancelled gesture settles without a click"
              | _ -> failtest "The release after Escape must not insert"

              Expect.isFalse (DocumentHistory.canUndo history) "The release after Escape creates no history"

          testCase "releasing outside every container cancels"
          <| fun () ->
              let root = nestedDocument ()
              let history = historyOf root

              let dragged =
                  DesignerCanvas.startToolboxDrag Button { X = 0f; Y = 0f } (stateWith root)
                  |> update (DesignerHover.createCache ()) { X = 1000f; Y = 1000f }

              Expect.equal (ToolboxDrag.target dragged.Drag) None "The outside pointer has no container"

              match DesignerDrag.release history dragged with
              | Cancelled cancelled ->
                  Expect.isTrue (ToolboxDrag.isIdle cancelled.Drag) "An outside release returns to idle"
                  Expect.equal cancelled.Selection.SelectedId None "An outside release keeps the selection"
              | _ -> failtest "A release outside every container must cancel"

              Expect.equal (DocumentHistory.current history) root "An outside release inserts nothing"
              Expect.isFalse (DocumentHistory.canUndo history) "An outside release creates no undo entry"

          testCase "click-to-insert still runs once and a drag suppresses it"
          <| fun () ->
              let root = nestedDocument ()
              let history = historyOf root
              let state = stateWith root

              let clickedRelease =
                  DesignerCanvas.startToolboxDrag Button { X = 0f; Y = 0f } state
                  |> update (DesignerHover.createCache ()) { X = 1f; Y = 1f }
                  |> DesignerDrag.release history

              Expect.isTrue (DesignerDrag.shouldClick clickedRelease) "A click candidate defers to the host click path"

              let clicked = clickInsert Button history state
              Expect.hasLength (DocumentHistory.current clicked).Children 3 "Click-to-insert adds exactly one child"

              Expect.equal
                  (DocumentHistory.undo clicked |> DocumentHistory.current)
                  root
                  "Click-to-insert is one transaction"

              let _, _, _, droppedState, _ = dropBetweenHeaderAndFooter ()

              let dragRelease =
                  DesignerCanvas.startToolboxDrag Button { X = 0f; Y = 0f } (stateWith root)
                  |> update (DesignerHover.createCache ()) { X = 1000f; Y = 1000f }
                  |> DesignerDrag.release history

              Expect.isFalse (DesignerDrag.shouldClick dragRelease) "A completed drag must not trigger click-to-insert"
              Expect.hasLength droppedState.RootNode.Children 3 "The drag inserts once"

          testCase "hover is suppressed while a toolbox drag is active"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = geometryOf root
              let actionPoint = center (rect "action" geometry)
              let cache = DesignerHover.createCache ()

              let hovering =
                  DesignerHover.hoverAt cache theme viewport (stateWith root) actionPoint

              Expect.equal hovering.Selection.HoveredId (Some "action") "The fixture starts hovered"

              let dragged =
                  DesignerCanvas.startToolboxDrag Button { X = 0f; Y = 0f } hovering
                  |> update cache actionPoint

              Expect.equal dragged.Selection.HoveredId None "Starting a drag clears the hover"

              let afterHover = DesignerHover.hoverAt cache theme viewport dragged actionPoint
              Expect.equal afterHover.Selection.HoveredId None "Pending pointer moves cannot set hover during a drag"

              let element =
                  DesignerCanvas.renderDesignerNodeWithHover theme dragged ignore (fun _ -> ()) root

              Expect.isNone element.OnMouseEnter "The canvas does not report hover entry during a drag"
              Expect.isNone element.OnMouseLeave "The canvas does not report hover leave during a drag"

          testCase "preview fill and outline use theme tokens distinct from hover and selection"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = geometryOf root
              let cache = DesignerHover.createCache ()

              let dragged =
                  DesignerCanvas.startToolboxDrag Button { X = 0f; Y = 0f } (stateWith root)
                  |> update cache (center (rect "action" geometry))

              let header = DesignerNode.findById "header" root |> Option.get

              let previewElement =
                  DesignerCanvas.renderDesignerNodeWithHover theme dragged ignore (fun _ -> ()) header

              let fill =
                  match previewElement.Background with
                  | Some value -> value
                  | None -> failtest "The preview needs a translucent fill"

              Expect.equal fill.Color.R theme.Accent.Subtle.R "The preview fill comes from the accent token"
              Expect.equal fill.Color.G theme.Accent.Subtle.G "The preview fill comes from the accent token"
              Expect.equal fill.Color.B theme.Accent.Subtle.B "The preview fill comes from the accent token"
              Expect.isTrue (fill.Color.A > 0uy && fill.Color.A < 255uy) "The preview fill must be translucent"

              let previewOutline =
                  match previewElement.Border with
                  | Some value -> value
                  | None -> failtest "The preview needs an outline"

              Expect.equal previewOutline.Width 2f "The preview outline is two pixels"
              Expect.equal previewOutline.Color theme.Accent.Hover "The preview outline uses the accent hover token"

              let selectedState =
                  { stateWith root with
                      Selection =
                          { SelectionState.empty with
                              SelectedId = Some "header" } }

              let selectedOutline =
                  match
                      (DesignerCanvas.renderDesignerNodeWithHover theme selectedState ignore (fun _ -> ()) header)
                          .Border
                  with
                  | Some value -> value
                  | None -> failtest "The selection needs an outline"

              let hoverState =
                  { stateWith root with
                      Selection =
                          { SelectionState.empty with
                              HoveredId = Some "header" } }

              let hoverOutline =
                  match
                      (DesignerCanvas.renderDesignerNodeWithHover theme hoverState ignore (fun _ -> ()) header)
                          .Border
                  with
                  | Some value -> value
                  | None -> failtest "The hover needs an outline"

              Expect.equal selectedOutline.Color theme.Accent.Primary "Selection keeps the primary accent outline"
              Expect.equal hoverOutline.Color theme.Interactive.HoverBorder "Hover keeps the interaction token"
              Expect.isTrue (previewOutline.Color <> selectedOutline.Color) "The preview is distinct from selection"
              Expect.isTrue (previewOutline.Color <> hoverOutline.Color) "The preview is distinct from hover"

          testCase "invalid drop targets are rejected by document validation"
          <| fun () ->
              let root = nestedDocument ()
              let history = historyOf root

              for target in
                  [ { ParentId = "action"; Index = 0 }
                    { ParentId = "missing"; Index = 0 }
                    { ParentId = "root"; Index = 99 } ] do
                  let state =
                      { stateWith root with
                          Drag =
                              Dragging(
                                  Text,
                                  { X = 0f; Y = 0f },
                                  { X = 20f; Y = 20f },
                                  ToolboxDrag.threshold,
                                  Some target,
                                  None
                              ) }

                  match DesignerDrag.release history state with
                  | Rejected(message, rejected) ->
                      Expect.isNotEmpty message "Invalid containers must report a validation error"
                      Expect.isTrue (ToolboxDrag.isIdle rejected.Drag) "A rejected drop returns to idle"
                  | _ -> failtest "Dropping into an invalid container must be rejected"

                  Expect.equal (DocumentHistory.current history) root "An invalid drop must not mutate the document"
                  Expect.isFalse (DocumentHistory.canUndo history) "An invalid drop creates no history"

          testCase "draggable toolbox items expose press move and release handlers"
          <| fun () ->
              let mutable started = None
              let mutable moved = None
              let mutable finished = None

              let handlers =
                  { OnStart = fun kind point -> started <- Some(kind, point)
                    OnMove = fun point -> moved <- Some point
                    OnFinish = fun point -> finished <- Some point }

              let element = ToolboxPalette.createWithDrag handlers []

              let item =
                  findByKey "toolbox.Button" element
                  |> Option.defaultWith (fun () -> failtest "Missing toolbox item")

              Expect.isNone item.OnClick "Draggable items do not insert on press"
              Expect.isSome item.OnPointerDown "Draggable items report the press"
              Expect.isSome item.OnPointerMove "Draggable items report pointer moves"
              Expect.isSome item.OnPointerUp "Draggable items report the release"

              item.OnPointerDown |> Option.get <| { X = 5f; Y = 6f }
              Expect.equal started (Some(Button, { X = 5f; Y = 6f })) "The press carries the kind and start point"

              item.OnPointerMove |> Option.get <| { X = 15f; Y = 16f }
              Expect.equal moved (Some { X = 15f; Y = 16f }) "The move reaches the host"

              item.OnPointerUp |> Option.get <| { X = 20f; Y = 21f }
              Expect.equal finished (Some { X = 20f; Y = 21f }) "The release reaches the host" ]
