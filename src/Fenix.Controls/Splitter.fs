namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Platform

type SplitDirection =
    | Horizontal
    | Vertical

module Splitter =
    [<Sealed>]
    type private DragState() =
        member val Active: (Point * float32) option = None with get, set

    let create
        (theme: ExtendedTheme)
        (direction: SplitDirection)
        (initialRatio: float32)
        (props: Prop list)
        (first: Element)
        (second: Element)
        : Element =
        let ratio = max 0.1f (min 0.9f initialRatio)
        let secondRatio = 1f - ratio

        let dir =
            match direction with
            | Horizontal -> Direction.Row
            | Vertical -> Direction.Column

        let dividerStyle =
            match direction with
            | Horizontal -> [ width 4f; heightFill; shrink 0f; background { Color = theme.Border.Default } ]
            | Vertical -> [ height 4f; widthFill; shrink 0f; background { Color = theme.Border.Default } ]

        let baseElem =
            { Element.Default with
                Kind = Box
                Style =
                    { LayoutProps.Default with
                        Direction = dir }
                Theme = Some theme }

        let configured = List.fold (fun e p -> p e) baseElem props
        let dividerCell = StateCell("splitter.divider")
        let dividerKey = configured.Key |> Option.map (fun key -> key + ".divider")
        let drag () = dividerCell.GetOrCreate DragState

        let mutable lastRect: Rect option = None

        let emit value =
            configured.OnValueChanged |> Option.iter (fun handler -> handler value)

        let axisExtent () =
            match lastRect with
            | Some rect -> if direction = Horizontal then rect.Width else rect.Height
            | None -> 0f

        let firstMin =
            match direction with
            | Horizontal -> first.Style.MinWidth |> Option.defaultValue 0f
            | Vertical -> first.Style.MinHeight |> Option.defaultValue 0f

        let secondMin =
            match direction with
            | Horizontal -> second.Style.MinWidth |> Option.defaultValue 0f
            | Vertical -> second.Style.MinHeight |> Option.defaultValue 0f

        let clampRatio value =
            let extent = axisExtent ()

            if extent <= 0f then
                value
            else
                let lower = max 0.05f (firstMin / extent)
                let upper = min 0.95f (1f - secondMin / extent)

                if lower >= upper then
                    value
                else
                    max lower (min upper value)

        let moveTo (point: Point) =
            match (drag ()).Active with
            | Some(start, startRatio) ->
                let extent = axisExtent ()

                if extent > 0f then
                    let delta =
                        if direction = Horizontal then
                            point.X - start.X
                        else
                            point.Y - start.Y

                    emit (clampRatio (startRatio + delta / extent))
            | None -> ()

        let handlePointerDown (point: Point) = (drag ()).Active <- Some(point, ratio)

        let handlePointerMove (point: Point) = moveTo point

        let handlePointerUp (point: Point) =
            moveTo point
            (drag ()).Active <- None

        let cursorShape =
            match direction with
            | Horizontal -> Cursor.ResizeHorizontal
            | Vertical -> Cursor.ResizeVertical

        let divider =
            { Element.Default with
                Kind = Box
                Key = dividerKey
                Theme = Some theme
                OnPointerDown = Some handlePointerDown
                OnPointerMove = Some handlePointerMove
                OnPointerUp = Some handlePointerUp }

        let divider =
            List.fold (fun e p -> p e) divider dividerStyle
            |> ControlState.attach dividerCell
            |> fun e ->
                { e with
                    Extra = e.Extra.Add(ElementKeys.Cursor, box cursorShape) }

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (measureText: string -> TextStyle -> TextMetrics)
            =
            lastRect <- Some result.Rect

            match element.Background with
            | Some fill -> canvas.DrawRect(result.Rect, Some fill, element.Border)
            | None -> ()

            element.Children
            |> List.iteri (fun index child ->
                if index < result.Children.Length then
                    Paint.paint measureText canvas child result.Children.[index])

        let firstStyled =
            { first with
                Style =
                    { first.Style with
                        Basis = Some(Px 0f)
                        MinWidth =
                            if direction = Horizontal then
                                Some 0f
                            else
                                first.Style.MinWidth
                        MinHeight =
                            if direction = Vertical then
                                Some 0f
                            else
                                first.Style.MinHeight
                        Grow = ratio
                        Shrink = 0f } }

        let secondStyled =
            { second with
                Style =
                    { second.Style with
                        Basis = Some(Px 0f)
                        MinWidth =
                            if direction = Horizontal then
                                Some 0f
                            else
                                second.Style.MinWidth
                        MinHeight =
                            if direction = Vertical then
                                Some 0f
                            else
                                second.Style.MinHeight
                        Grow = secondRatio
                        Shrink = 0f } }

        { configured with
            Children = [ firstStyled; divider; secondStyled ]
            RenderCallback = Some renderCallback }
