namespace Fenix.Designer

open Fenix.Core
open Fenix.Dsl
open Fenix.Layout

module DesignerGeometry =
    let private approximateMeasure (text: string) (style: TextStyle) : TextMetrics =
        { Width = float32 text.Length * style.Size * 0.6f
          Height = style.Size
          Baseline = style.Size * 0.8f }

    let private previewState (root: DesignerNode) =
        { DesignerState.initial with
            RootNode = root
            Selection = SelectionState.empty
            ActiveTool = None
            Clipboard = None }

    let computeWithMeasure
        (measureText: string -> TextStyle -> TextMetrics)
        (theme: ExtendedTheme)
        (size: Size)
        (root: DesignerNode)
        : Map<string, Rect> =
        let element = DesignerCanvas.createWith theme (previewState root) ignore []

        let layoutNode = ToLayout.toLayoutNode measureText element
        let result = LayoutCompute.compute size layoutNode

        let rec collect (element: Element) (result: LayoutResult) (geometry: Map<string, Rect>) =
            let geometry =
                match element.Key |> Option.bind DesignerCanvas.tryNodeId with
                | Some nodeId -> Map.add nodeId result.Rect geometry
                | None -> geometry

            element.Children
            |> List.mapi (fun index child -> index, child)
            |> List.fold
                (fun current (index, child) ->
                    if index < result.Children.Length then
                        collect child result.Children.[index] current
                    else
                        current)
                geometry

        collect element result Map.empty

    let compute theme size root =
        computeWithMeasure approximateMeasure theme size root

    let tryFind (nodeId: string) (geometry: Map<string, Rect>) = Map.tryFind nodeId geometry

    let private containsRect (outer: Rect) (inner: Rect) =
        inner.X >= outer.X
        && inner.Y >= outer.Y
        && inner.Right <= outer.Right
        && inner.Bottom <= outer.Bottom

    let nodeAt (geometry: Map<string, Rect>) (point: Point) : string option =
        let containing =
            geometry |> Map.toList |> List.filter (fun (_, rect) -> rect.Contains point)

        let depth nodeId rect =
            containing
            |> List.sumBy (fun (otherId, other) ->
                if otherId <> nodeId && containsRect other rect then
                    1
                else
                    0)

        containing
        |> List.sortBy (fun (nodeId, rect) -> -(depth nodeId rect), rect.Width * rect.Height, nodeId)
        |> List.tryHead
        |> Option.map fst

    let containerAt (root: DesignerNode) (geometry: Map<string, Rect>) (point: Point) : string option =
        let rec walk (node: DesignerNode) =
            if not (ControlKind.isContainer node.Kind) then
                None
            else
                match Map.tryFind node.Id geometry with
                | Some rect when rect.Contains point ->
                    node.Children |> List.rev |> List.tryPick walk |> Option.orElse (Some node.Id)
                | _ -> None

        walk root
