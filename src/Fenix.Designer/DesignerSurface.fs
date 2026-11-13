namespace Fenix.Designer

open System
open System.Globalization
open System.Numerics
open System.Collections.Concurrent
open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Render
open Fenix.Platform

type DesignerSurfaceHandlers =
    { Select: string -> bool -> unit
      Apply: DesignerNode -> DocumentOperation list -> unit
      Delete: unit -> unit
      Copy: unit -> string
      Cut: unit -> string
      Paste: string -> unit
      Duplicate: unit -> unit }

type private SurfaceGesture =
    | NoGesture
    | ArmedMove of DesignerNode * DesignerNode list * Point
    | MovingNodes of DesignerNode * DesignerNode list * DropTarget option
    | ResizingNode of DesignerNode * string * ResizeHandle * Point * Rect * Rect
    | ToolboxGesture of DesignerNode * ControlKind * Point * Point * bool

type private SurfaceContext =
    { mutable Bounds: Rect
      mutable Zoom: float32
      mutable Model: DesignerState option
      mutable Geometry: Map<string, Rect>
      mutable Layout: LayoutResult option
      mutable Gesture: SurfaceGesture
      mutable Handlers: DesignerSurfaceHandlers option }

module DesignerSurface =
    let defaultKey = "studio.designer"
    let private contexts = ConcurrentDictionary<string, SurfaceContext>()

    let private empty () =
        { Bounds =
            { X = 0f
              Y = 0f
              Width = 0f
              Height = 0f }
          Zoom = 1f
          Model = None
          Geometry = Map.empty
          Layout = None
          Gesture = NoGesture
          Handlers = None }

    let private context key =
        contexts.GetOrAdd(key, (fun _ -> empty ()))

    let reset (key: string) = contexts.TryRemove key |> ignore
    let cancel key = (context key).Gesture <- NoGesture

    let private distance (first: Point) (second: Point) =
        let x, y = first.X - second.X, first.Y - second.Y
        sqrt (x * x + y * y)

    let private local (context: SurfaceContext) (point: Point) =
        { X = (point.X - context.Bounds.X) / context.Zoom
          Y = (point.Y - context.Bounds.Y) / context.Zoom }

    let private globalRect (context: SurfaceContext) (rect: Rect) =
        { X = context.Bounds.X + rect.X * context.Zoom
          Y = context.Bounds.Y + rect.Y * context.Zoom
          Width = rect.Width * context.Zoom
          Height = rect.Height * context.Zoom }

    let tryNodeRect key id =
        (context key).Geometry
        |> Map.tryFind id
        |> Option.map (globalRect (context key))

    let resizeRect showGrid gridSize handle delta rect =
        let changed = ResizeHandles.applyResize handle delta rect

        let dimension value =
            let value =
                if showGrid && gridSize > 0f then
                    MathF.Round(value / gridSize) * gridSize
                else
                    value

            max 16f value

        { rect with
            Width = dimension changed.Width
            Height = dimension changed.Height }

    let private dropTarget (context: SurfaceContext) point =
        context.Model
        |> Option.bind (fun state -> DragDrop.find state.RootNode context.Geometry (local context point))

    let private move (context: SurfaceContext) (point: Point) =
        match context.Gesture with
        | ArmedMove(root, nodes, start) when distance start point >= 4f ->
            context.Gesture <- MovingNodes(root, nodes, dropTarget context point)
        | MovingNodes(root, nodes, _) -> context.Gesture <- MovingNodes(root, nodes, dropTarget context point)
        | ResizingNode(root, id, handle, start, original, _) ->
            let point = local context point

            let delta =
                { X = point.X - start.X
                  Y = point.Y - start.Y }

            let state = context.Model.Value

            context.Gesture <-
                ResizingNode(
                    root,
                    id,
                    handle,
                    start,
                    original,
                    resizeRect state.ShowGrid state.GridSize handle delta original
                )
        | ToolboxGesture(root, kind, start, _, dragging) ->
            context.Gesture <- ToolboxGesture(root, kind, start, point, dragging || distance start point >= 4f)
        | _ -> ()

    let startToolbox key kind point =
        let context = context key

        context.Model
        |> Option.iter (fun state -> context.Gesture <- ToolboxGesture(state.RootNode, kind, point, point, false))

    let moveToolbox key point = move (context key) point

    let finishToolbox key point onClick =
        let context = context key
        move context point
        let gesture = context.Gesture
        context.Gesture <- NoGesture

        match gesture, context.Handlers with
        | ToolboxGesture(_, kind, _, _, false), _ -> onClick kind
        | ToolboxGesture(root, kind, _, _, true), Some handlers ->
            dropTarget context point
            |> Option.iter (fun target ->
                let id = "control_" + Guid.NewGuid().ToString("N")
                let node = DesignerNode.createDefault id (ControlKind.name kind) kind
                handlers.Apply root [ InsertNode(target.ParentId, target.Index, node) ]
                handlers.Select id false)
        | _ -> ()

    let private geometry (element: Element) (layout: LayoutResult) =
        let rec collect (element: Element) (layout: LayoutResult) =
            let own =
                element.Key
                |> Option.bind DesignerCanvas.tryNodeId
                |> Option.map (fun id -> id, layout.Rect)
                |> Option.toList

            own
            @ (List.zip element.Children (Array.toList layout.Children)
               |> List.collect (fun (child, childLayout) -> collect child childLayout))

        collect element layout |> Map.ofList

    let createWithSlots
        theme
        (state: DesignerState)
        zoom
        (slots: Map<string, Element>)
        (handlers: DesignerSurfaceHandlers)
        props
        =
        let configured =
            List.fold
                (fun element prop -> prop element)
                { Element.Default with
                    Key = Some defaultKey
                    Theme = Some theme }
                props

        let context = context (configured.Key |> Option.defaultValue defaultKey)
        let zoom = max 0.25f (min 2f zoom)
        let preview = DesignerCanvas.createWithSlots theme state slots ignore []

        let selectedRect () =
            state.Selection.SelectedId
            |> Option.bind (fun id -> Map.tryFind id context.Geometry)

        let press (pointer: PointerEvent) =
            if pointer.ChangedButton = Some Primary then
                let point = local context pointer.Position

                match selectedRect () |> Option.bind (ResizeHandles.hitTest point) with
                | Some handle ->
                    let id = state.Selection.SelectedId.Value
                    let rect = (selectedRect ()).Value
                    context.Gesture <- ResizingNode(state.RootNode, id, handle, point, rect, rect)
                | None ->
                    match
                        DesignerGeometry.nodeAt context.Geometry point
                        |> Option.bind (fun id -> DesignerNode.findById id state.RootNode)
                    with
                    | None ->
                        handlers.Select state.RootNode.Id false
                        context.Gesture <- NoGesture
                    | Some node ->
                        let extend = pointer.Modifiers.Ctrl || pointer.Modifiers.Meta

                        if extend then
                            handlers.Select node.Id true
                            context.Gesture <- NoGesture
                        else
                            let nodes =
                                if List.contains node.Id state.Selection.MultiSelectedIds then
                                    DesignerEditing.selected state
                                else
                                    handlers.Select node.Id false
                                    [ node ]

                            context.Gesture <- ArmedMove(state.RootNode, nodes, pointer.Position)

        let release point =
            move context point
            let gesture = context.Gesture
            context.Gesture <- NoGesture

            match gesture with
            | ArmedMove(_, node :: _, _) -> handlers.Select node.Id false
            | MovingNodes(root, nodes, Some target) ->
                DesignerEditing.move nodes target root |> Result.iter (handlers.Apply root)
            | ResizingNode(root, id, _, _, original, changed) when original <> changed ->
                handlers.Apply
                    root
                    [ SetProperty(id, "Width", changed.Width.ToString(CultureInfo.InvariantCulture))
                      SetProperty(id, "Height", changed.Height.ToString(CultureInfo.InvariantCulture)) ]
            | _ -> ()

        let cursorAt point =
            let handle =
                match context.Gesture with
                | ResizingNode(_, _, handle, _, _, _) -> Some handle
                | _ -> selectedRect () |> Option.bind (ResizeHandles.hitTest (local context point))

            match handle with
            | Some(TopLeft | BottomRight) -> ResizeNorthWestSouthEast
            | Some(TopRight | BottomLeft) -> ResizeNorthEastSouthWest
            | Some(Top | Bottom) -> ResizeVertical
            | Some(ResizeHandle.Left | ResizeHandle.Right) -> ResizeHorizontal
            | None -> Cursor.Default

        let paint (canvas: ICanvas) _ (result: LayoutResult) measure =
            let rootChanged =
                context.Model
                |> Option.forall (fun previous -> not (obj.ReferenceEquals(previous.RootNode, state.RootNode)))

            if rootChanged then
                context.Gesture <- NoGesture
                context.Layout <- None

            context.Bounds <- result.Rect
            context.Zoom <- zoom
            context.Model <- Some state
            context.Handlers <- Some handlers

            if context.Layout.IsNone then
                context.Layout <-
                    Some(
                        ToLayout.toLayoutNode measure preview
                        |> LayoutCompute.compute { Width = 800f; Height = 600f }
                    )

            let layout = context.Layout.Value
            context.Geometry <- geometry preview layout
            canvas.DrawRect(result.Rect, Some { Color = theme.Background }, None)
            canvas.PushClip result.Rect

            canvas.PushTransform(
                Matrix3x2.CreateScale(zoom)
                * Matrix3x2.CreateTranslation(result.Rect.X, result.Rect.Y)
            )

            try
                Paint.paint measure canvas preview layout

                if state.ShowGrid && state.GridSize >= 4f then
                    let stroke = { Width = 0.5f; Color = theme.Grid }

                    for index = 0 to int (800f / state.GridSize) do
                        let x = float32 index * state.GridSize
                        canvas.DrawLine({ X = x; Y = 0f }, { X = x; Y = 600f }, stroke)

                    for index = 0 to int (600f / state.GridSize) do
                        let y = float32 index * state.GridSize
                        canvas.DrawLine({ X = 0f; Y = y }, { X = 800f; Y = y }, stroke)

                for id in state.Selection.MultiSelectedIds do
                    context.Geometry
                    |> Map.tryFind id
                    |> Option.iter (fun rect ->
                        canvas.DrawRect(
                            rect,
                            None,
                            Some
                                { Width = 2f
                                  Color = theme.Accent.Primary }
                        ))

                selectedRect ()
                |> Option.iter (fun rect ->
                    for _, handle in ResizeHandles.getHandleRects rect do
                        canvas.DrawRect(
                            handle,
                            Some { Color = theme.Accent.Primary },
                            Some
                                { Width = 1f
                                  Color = theme.Text.Primary.Color }
                        ))

                match context.Gesture with
                | ResizingNode(_, _, _, _, _, rect) ->
                    canvas.DrawRect(
                        rect,
                        None,
                        Some
                            { Width = 2f
                              Color = theme.Accent.Hover }
                    )
                | MovingNodes(_, _, Some target) ->
                    context.Geometry
                    |> Map.tryFind target.ParentId
                    |> Option.iter (fun rect ->
                        canvas.DrawRect(
                            rect,
                            None,
                            Some
                                { Width = 2f
                                  Color = theme.Accent.Hover }
                        ))
                | ToolboxGesture(_, _, _, point, true) ->
                    dropTarget context point
                    |> Option.bind (fun target -> Map.tryFind target.ParentId context.Geometry)
                    |> Option.iter (fun rect ->
                        canvas.DrawRect(
                            rect,
                            Some { Color = { theme.Accent.Primary with A = 32uy } },
                            Some
                                { Width = 2f
                                  Color = theme.Accent.Hover }
                        ))
                | _ -> ()
            finally
                canvas.PopTransform()
                canvas.PopClip()

        { configured with
            Extra = configured.Extra.Add(ElementKeys.CursorAt, box cursorAt)
            OnPointerPressed = Some press
            OnPointerMove = Some(move context)
            OnPointerUp = Some release
            OnFocus = Some ignore
            OnCopy = Some handlers.Copy
            OnCut = Some handlers.Cut
            OnPaste = Some handlers.Paste
            OnKeyDown =
                Some(fun key modifiers ->
                    match key with
                    | Escape -> context.Gesture <- NoGesture
                    | Delete -> handlers.Delete()
                    | KeyD when modifiers.Ctrl || modifiers.Meta -> handlers.Duplicate()
                    | _ -> ())
            RenderCallback = Some paint }

    let create theme (state: DesignerState) zoom (handlers: DesignerSurfaceHandlers) props =
        createWithSlots theme state zoom Map.empty handlers props
