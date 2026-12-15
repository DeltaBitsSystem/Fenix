namespace Fenix.Designer

open Fenix.Core
open Fenix.Dsl

module DragDrop =
    let private isVisible (rect: Rect) = rect.Width > 0f && rect.Height > 0f

    let private directChildRects (container: DesignerNode) (geometry: Map<string, Rect>) =
        container.Children
        |> List.indexed
        |> List.choose (fun (index, child) ->
            geometry
            |> Map.tryFind child.Id
            |> Option.filter isVisible
            |> Option.map (fun rect -> index, rect))

    let private direction (children: (int * Rect) list) =
        match children with
        | (_, first) :: (_, second) :: _ when abs (first.X - second.X) > abs (first.Y - second.Y) -> Direction.Row
        | _ -> Direction.Column

    let private midpoint axis (rect: Rect) =
        match axis with
        | Direction.Row -> rect.X + rect.Width / 2f
        | Direction.Column
        | Direction.Overlay
        | Direction.Grid _ -> rect.Y + rect.Height / 2f

    let private insertionIndex (container: DesignerNode) (geometry: Map<string, Rect>) (position: Point) =
        let children = directChildRects container geometry
        let axis = direction children

        let coordinate =
            match axis with
            | Direction.Row -> position.X
            | Direction.Column
            | Direction.Overlay
            | Direction.Grid _ -> position.Y

        match children with
        | [] -> 0
        | _ ->
            children
            |> List.tryFind (fun (_, rect) -> coordinate <= midpoint axis rect)
            |> Option.map fst
            |> Option.defaultValue container.Children.Length

    let find (root: DesignerNode) (geometry: Map<string, Rect>) (position: Point) : DropTarget option =
        DesignerGeometry.containerAt root geometry position
        |> Option.bind (fun parentId ->
            DesignerNode.findById parentId root
            |> Option.map (fun parent ->
                { ParentId = parentId
                  Index = insertionIndex parent geometry position }))
