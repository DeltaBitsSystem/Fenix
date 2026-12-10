namespace Fenix.Dsl

open Fenix.Core
open Fenix.Layout

module HitTest =
    let scrollOffsetOf (element: Element) : Point =
        match element.Extra.TryFind ElementKeys.ScrollOffset with
        | Some(:? (unit -> Point) as getOffset) -> getOffset ()
        | Some(:? Point as offset) -> offset
        | _ -> { X = 0f; Y = 0f }

    let private childPointFor (element: Element) (point: Point) : Point =
        let offset = scrollOffsetOf element

        if offset.X = 0f && offset.Y = 0f then
            point
        else
            { X = point.X + offset.X
              Y = point.Y + offset.Y }

    let rec findChain (element: Element) (result: LayoutResult) (point: Point) : Element list =
        if not (result.Rect.Contains point) then
            []
        else
            let childPoint = childPointFor element point

            let childChain =
                (List.toArray element.Children, result.Children)
                ||> Array.zip
                |> Array.rev
                |> Array.tryPick (fun (child, childResult) ->
                    let chain = findChain child childResult childPoint

                    if List.isEmpty chain then None else Some chain)
                |> Option.defaultValue []

            childChain @ [ element ]

    let findPathChain (element: Element) (result: LayoutResult) (point: Point) : int list list =
        let rec walk (currentElement: Element) (currentResult: LayoutResult) (currentPoint: Point) (path: int list) =
            if not (currentResult.Rect.Contains currentPoint) then
                []
            else
                let nextPoint = childPointFor currentElement currentPoint
                let children = List.toArray currentElement.Children
                let count = min children.Length currentResult.Children.Length

                let childChain =
                    [| for index in count - 1 .. -1 .. 0 -> index |]
                    |> Array.tryPick (fun index ->
                        let chain =
                            walk children.[index] currentResult.Children.[index] nextPoint (path @ [ index ])

                        if List.isEmpty chain then None else Some chain)
                    |> Option.defaultValue []

                childChain @ [ path ]

        walk element result point []

    /// The topmost clickable element under `point`. Later siblings paint
    /// over earlier ones (overlays), so they are tested first.
    let rec findTarget (element: Element) (result: LayoutResult) (point: Point) : Element option =
        let clippedOut =
            element.Style.Overflow <> Overflow.Visible && not (result.Rect.Contains point)

        if clippedOut then
            None
        else
            let childPoint = childPointFor element point

            let childHit =
                (List.toArray element.Children, result.Children)
                ||> Array.zip
                |> Array.rev
                |> Array.tryPick (fun (child, childResult) -> findTarget child childResult childPoint)

            match childHit with
            | Some _ -> childHit
            | None ->
                if result.Rect.Contains point && element.OnClick.IsSome then
                    Some element
                else
                    None
