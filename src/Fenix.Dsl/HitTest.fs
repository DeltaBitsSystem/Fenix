namespace Fenix.Dsl

open Fenix.Core
open Fenix.Layout

module HitTest =
    let rec findChain (element: Element) (result: LayoutResult) (point: Point) : Element list =
        if not (result.Rect.Contains point) then
            []
        else
            let childChain =
                (List.toArray element.Children, result.Children)
                ||> Array.zip
                |> Array.rev
                |> Array.tryPick (fun (child, childResult) ->
                    let chain = findChain child childResult point

                    if List.isEmpty chain then None else Some chain)
                |> Option.defaultValue []

            childChain @ [ element ]

    /// The topmost clickable element under `point`. Later siblings paint
    /// over earlier ones (overlays), so they are tested first.
    let rec findTarget (element: Element) (result: LayoutResult) (point: Point) : Element option =
        let childHit =
            (List.toArray element.Children, result.Children)
            ||> Array.zip
            |> Array.rev
            |> Array.tryPick (fun (child, childResult) -> findTarget child childResult point)

        match childHit with
        | Some _ -> childHit
        | None ->
            if result.Rect.Contains point && element.OnClick.IsSome then
                Some element
            else
                None
