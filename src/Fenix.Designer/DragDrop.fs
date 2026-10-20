namespace Fenix.Designer

open Fenix.Core
open Fenix.Dsl

type DropTarget = { ParentId: string; Index: int }

module DragDrop =
    let findDropTarget (position: Point) (root: DesignerNode) : DropTarget option =
        let rec walk (node: DesignerNode) =
            node.Children
            |> List.tryFindIndex (fun child ->
                match child.Kind with
                | ElementKind.Box
                | ElementKind.ScrollContainer
                | ElementKind.TabControl ->
                    let childRect =
                        { X = position.X
                          Y = position.Y
                          Width = 0f
                          Height = 0f }

                    childRect.Contains position
                | _ -> false)
            |> Option.bind (fun idx ->
                let child = node.Children.[idx]

                match child.Kind with
                | ElementKind.Box
                | ElementKind.ScrollContainer
                | ElementKind.TabControl ->
                    match walk child with
                    | Some target -> Some target
                    | None -> Some { ParentId = child.Id; Index = 0 }
                | _ -> Some { ParentId = child.Id; Index = 0 })
            |> Option.orElse (
                Some
                    { ParentId = root.Id
                      Index = root.Children.Length }
            )

        match root.Children |> List.tryFindIndex (fun c -> c.Id = root.Id) with
        | _ -> walk root
