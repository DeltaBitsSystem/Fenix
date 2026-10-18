namespace Fenix.Dsl

open Fenix.Core
open Fenix.Layout

module HitTest =
    let rec findTarget (element: Element) (result: LayoutResult) (point: Point) : Element option =
        let childHit =
            (List.toArray element.Children, result.Children)
            ||> Array.zip
            |> Array.tryPick (fun (child, childResult) ->
                findTarget child childResult point)
        match childHit with
        | Some _ -> childHit
        | None ->
            if result.Rect.Contains point && element.OnClick.IsSome then
                Some element
            else
                None