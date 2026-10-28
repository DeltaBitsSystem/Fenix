namespace Fenix.Designer

open Fenix.Core
open Fenix.Dsl

type DropResult =
    | Ignored of DesignerState
    | Cancelled of DesignerState
    | Rejected of message: string * state: DesignerState
    | Dropped of state: DesignerState * history: DocumentHistory

module DesignerDrag =
    let private distance (start: Point) (current: Point) =
        let dx = current.X - start.X
        let dy = current.Y - start.Y
        sqrt (dx * dx + dy * dy)

    let private validTarget (root: DesignerNode) (target: DropTarget) =
        match DesignerNode.findById target.ParentId root with
        | Some parent ->
            ControlKind.isContainer parent.Kind
            && target.Index >= 0
            && target.Index <= parent.Children.Length
        | None -> false

    let private resolveTarget
        (cache: GeometryCache)
        (theme: ExtendedTheme)
        (size: Size)
        (root: DesignerNode)
        (point: Point)
        =
        let geometry = cache.Get(root, theme, size)

        DragDrop.find root geometry point
        |> Option.filter (validTarget root)
        |> Option.map (fun target -> target, Map.tryFind target.ParentId geometry)

    let start = DesignerCanvas.startToolboxDrag

    let update (cache: GeometryCache) (theme: ExtendedTheme) (size: Size) (state: DesignerState) (point: Point) =
        match state.Drag with
        | Idle -> state
        | Suppressed -> state
        | Armed(kind, startPoint, _, limit) ->
            if distance startPoint point < limit then
                { state with
                    Drag = Armed(kind, startPoint, point, limit) }
            else
                match resolveTarget cache theme size state.RootNode point with
                | Some(target, preview) ->
                    { state with
                        Drag = Dragging(kind, startPoint, point, limit, Some target, preview) }
                | None ->
                    { state with
                        Drag = Dragging(kind, startPoint, point, limit, None, None) }
        | Dragging(kind, startPoint, _, limit, _, _) ->
            match resolveTarget cache theme size state.RootNode point with
            | Some(target, preview) ->
                { state with
                    Drag = Dragging(kind, startPoint, point, limit, Some target, preview) }
            | None ->
                { state with
                    Drag = Dragging(kind, startPoint, point, limit, None, None) }

    let cancel (state: DesignerState) =
        match state.Drag with
        | Idle -> state
        | _ -> { state with Drag = Suppressed }

    let private freshNode (state: DesignerState) kind =
        let rec nextId index =
            let id = sprintf "control_%d" index

            if DesignerNode.findById id state.RootNode |> Option.isSome then
                nextId (index + 1)
            else
                id, index

        let id, index = nextId state.NextId
        let name = sprintf "%s%d" (ControlKind.name kind) state.NextId

        DesignerNode.createDefault id name kind, id, index + 1

    let release (history: DocumentHistory) (state: DesignerState) =
        match state.Drag with
        | Idle -> Cancelled state
        | Armed _ -> Ignored { state with Drag = ToolboxDrag.empty }
        | Suppressed -> Cancelled { state with Drag = ToolboxDrag.empty }
        | Dragging(_, _, _, _, None, _) -> Cancelled { state with Drag = Suppressed }
        | Dragging(kind, _, _, _, Some target, _) ->
            let node, nodeId, nextId = freshNode state kind

            match DocumentHistory.transact [ InsertNode(target.ParentId, target.Index, node) ] history with
            | Error message -> Rejected(message, { state with Drag = Suppressed })
            | Ok updated ->
                let root = DocumentHistory.current updated

                Dropped(
                    { state with
                        RootNode = root
                        Drag = Suppressed
                        NextId = nextId
                        Selection =
                            { SelectionState.empty with
                                SelectedId = Some nodeId } },
                    updated
                )

    let shouldClick result =
        match result with
        | Ignored _ -> true
        | _ -> false
