namespace Fenix.Designer

open System
open Fenix.Core
open Fenix.Dsl

type ControlKind = ElementKind

module ControlKind =
    let name (kind: ControlKind) =
        match kind with
        | ElementKind.Box -> "Box"
        | ElementKind.Text -> "Text"
        | ElementKind.Button -> "Button"
        | ElementKind.TextInput -> "TextInput"
        | ElementKind.Checkbox -> "Checkbox"
        | ElementKind.RadioButton -> "RadioButton"
        | ElementKind.Slider -> "Slider"
        | ElementKind.ComboBox -> "ComboBox"
        | ElementKind.TreeView -> "TreeView"
        | ElementKind.ListView -> "ListView"
        | ElementKind.DataGrid -> "DataGrid"
        | ElementKind.ScrollContainer -> "ScrollContainer"
        | ElementKind.Image -> "Image"
        | ElementKind.TabControl -> "TabControl"
        | ElementKind.MenuBar -> "MenuBar"
        | ElementKind.MenuItem -> "MenuItem"
        | ElementKind.Dialog -> "Dialog"
        | ElementKind.TextBlock -> "TextBlock"
        | ElementKind.Custom name -> sprintf "Custom(%s)" name

    let isContainer (kind: ControlKind) =
        match kind with
        | ElementKind.Box
        | ElementKind.ScrollContainer
        | ElementKind.TabControl -> true
        | _ -> false

    let parseName value =
        let known =
            [ ElementKind.Box
              ElementKind.Text
              ElementKind.Button
              ElementKind.TextInput
              ElementKind.Checkbox
              ElementKind.RadioButton
              ElementKind.Slider
              ElementKind.ComboBox
              ElementKind.TreeView
              ElementKind.ListView
              ElementKind.DataGrid
              ElementKind.ScrollContainer
              ElementKind.Image
              ElementKind.TabControl
              ElementKind.MenuBar
              ElementKind.MenuItem
              ElementKind.Dialog
              ElementKind.TextBlock ]

        match known |> List.tryFind (fun kind -> name kind = value) with
        | Some kind -> Ok kind
        | None when
            not (isNull value)
            && value.StartsWith("Custom(", StringComparison.Ordinal)
            && value.EndsWith(")", StringComparison.Ordinal)
            && value.Length > 8
            ->
            Ok(ElementKind.Custom(value.Substring(7, value.Length - 8)))
        | None -> Error(sprintf "Control desconocido: %s." value)

type DesignerNode =
    { Id: string
      Name: string
      Kind: ControlKind
      Properties: Map<string, string>
      Children: DesignerNode list }

module DesignerNode =
    let createDefault (id: string) (name: string) (kind: ControlKind) =
        { Id = id
          Name = name
          Kind = kind
          Properties =
            match kind with
            | ElementKind.Text -> Map.ofList [ ("Text", name); ("FontSize", "14"); ("Color", "#E0E0E0") ]
            | ElementKind.Button ->
                Map.ofList [ ("Text", name); ("Width", "100"); ("Height", "36"); ("BgColor", "#3B82F6") ]
            | ElementKind.TextInput ->
                Map.ofList
                    [ ("Text", "")
                      ("Placeholder", "Ingresar texto...")
                      ("Width", "180")
                      ("Height", "36") ]
            | ElementKind.Checkbox -> Map.ofList [ ("Text", name); ("Checked", "false") ]
            | ElementKind.RadioButton -> Map.ofList [ ("Text", name); ("Selected", "false") ]
            | ElementKind.Slider -> Map.ofList [ ("Value", "50"); ("Width", "150") ]
            | ElementKind.ComboBox -> Map.ofList [ ("Width", "140") ]
            | ElementKind.Box -> Map.ofList [ ("Gap", "8"); ("Padding", "12") ]
            | ElementKind.Custom name when name = "slot" || name.StartsWith("slot:", StringComparison.Ordinal) ->
                let slot =
                    if name.StartsWith("slot:", StringComparison.Ordinal) then
                        name.Substring 5
                    else
                        "content"

                Map.ofList [ ("Slot", slot); ("Width", "160"); ("Height", "40") ]
            | _ -> Map.ofList [ ("Width", "100"); ("Height", "40") ]
          Children = [] }

    let rec findById (id: string) (root: DesignerNode) : DesignerNode option =
        if root.Id = id then
            Some root
        else
            root.Children |> List.tryPick (findById id)

    let rec internal updateNode
        (targetId: string)
        (updater: DesignerNode -> DesignerNode)
        (root: DesignerNode)
        : DesignerNode =
        if root.Id = targetId then
            updater root
        else
            { root with
                Children = root.Children |> List.map (updateNode targetId updater) }

    let rec internal removeNode (targetId: string) (root: DesignerNode) : DesignerNode =
        { root with
            Children =
                root.Children
                |> List.filter (fun c -> c.Id <> targetId)
                |> List.map (removeNode targetId) }

    let rec internal addChildAt
        (parentId: string)
        (index: int)
        (child: DesignerNode)
        (root: DesignerNode)
        : DesignerNode =
        if root.Id = parentId then
            let before = root.Children |> List.truncate index
            let after = root.Children |> List.skip index

            { root with
                Children = before @ [ child ] @ after }
        else
            { root with
                Children = root.Children |> List.map (addChildAt parentId index child) }

    let rec copyNode (node: DesignerNode) (nextId: int) : DesignerNode * int =
        let newId = sprintf "copy_%d" nextId
        let mutable currentId = nextId + 1

        let newChildren =
            node.Children
            |> List.map (fun child ->
                let copied, newNext = copyNode child currentId
                currentId <- newNext
                copied)

        { node with
            Id = newId
            Children = newChildren },
        currentId

    let rec collectAllIds (node: DesignerNode) : string list =
        node.Id :: (node.Children |> List.collect collectAllIds)

type DropTarget = { ParentId: string; Index: int }

type ToolboxDrag =
    | Idle
    | Armed of kind: ControlKind * start: Point * current: Point * threshold: float32
    | Dragging of
        kind: ControlKind *
        start: Point *
        current: Point *
        threshold: float32 *
        target: DropTarget option *
        preview: Rect option
    | Suppressed

module ToolboxDrag =
    [<Literal>]
    let threshold = 4f

    let empty = Idle
    let start kind point = Armed(kind, point, point, threshold)

    let isIdle drag =
        match drag with
        | Idle
        | Suppressed -> true
        | _ -> false

    let isDragging drag =
        match drag with
        | Dragging _ -> true
        | _ -> false

    let target drag =
        match drag with
        | Dragging(_, _, _, _, target, _) -> target
        | _ -> None

    let targetId drag =
        target drag |> Option.map (fun value -> value.ParentId)

    let previewRect drag =
        match drag with
        | Dragging(_, _, _, _, _, preview) -> preview
        | _ -> None

type DragState =
    { IsDragging: bool
      SourceNodeId: string
      Offset: Point
      CurrentPosition: Point }

type ResizeHandle =
    | TopLeft
    | Top
    | TopRight
    | Left
    | Right
    | BottomLeft
    | Bottom
    | BottomRight

type ResizeState =
    { IsResizing: bool
      Handle: ResizeHandle
      NodeId: string
      StartRect: Rect
      StartMouse: Point }

module DragState =
    let empty =
        { IsDragging = false
          SourceNodeId = ""
          Offset = { X = 0f; Y = 0f }
          CurrentPosition = { X = 0f; Y = 0f } }

module ResizeState =
    let empty =
        { IsResizing = false
          Handle = Left
          NodeId = ""
          StartRect =
            { X = 0f
              Y = 0f
              Width = 0f
              Height = 0f }
          StartMouse = { X = 0f; Y = 0f } }

type SelectionState =
    { SelectedId: string option
      MultiSelectedIds: string list
      HoveredId: string option
      IsDragging: bool
      DragState: DragState option
      ResizeState: ResizeState option }

module SelectionState =
    let empty =
        { SelectedId = None
          MultiSelectedIds = []
          HoveredId = None
          IsDragging = false
          DragState = None
          ResizeState = None }

    let isInteracting (selection: SelectionState) =
        selection.IsDragging
        || selection.DragState.IsSome
        || selection.ResizeState.IsSome

type DesignerClipboard =
    { Nodes: DesignerNode list
      IsCut: bool }

type DesignerState =
    { RootNode: DesignerNode
      Selection: SelectionState
      Drag: ToolboxDrag
      ActiveTool: ControlKind option
      ShowGrid: bool
      GridSize: float32
      NextId: int
      Clipboard: DesignerClipboard option }

module DesignerState =
    let initial =
        { RootNode =
            { Id = "root"
              Name = "MainForm"
              Kind = ElementKind.Box
              Properties = Map.ofList [ ("Gap", "12"); ("Padding", "16"); ("BgColor", "#1E1E1E") ]
              Children =
                [ DesignerNode.createDefault "label_1" "TituloApp" ElementKind.Text
                  DesignerNode.createDefault "btn_1" "BotonAceptar" ElementKind.Button ] }
          Selection =
            { SelectedId = Some "btn_1"
              MultiSelectedIds = []
              HoveredId = None
              IsDragging = false
              DragState = None
              ResizeState = None }
          Drag = ToolboxDrag.empty
          ActiveTool = None
          ShowGrid = true
          GridSize = 8f
          NextId = 2
          Clipboard = None }

type DesignerMsg =
    | StartDrag of nodeId: string * mousePos: Point
    | UpdateDrag of mousePos: Point
    | EndDrag of mousePos: Point
    | StartResize of handle: ResizeHandle * nodeId: string * mousePos: Point
    | UpdateResize of mousePos: Point
    | EndResize of mousePos: Point
    | CopyNode of nodeId: string
    | CutNode of nodeId: string
    | PasteNode
    | DeleteSelected
