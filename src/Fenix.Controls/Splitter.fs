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

type DockedPane =
    | DockFirst
    | DockSecond

module Splitter =
    let minDockedSize = 120f
    let dividerHitSize = 5f

    [<Sealed>]
    type private DragState() =
        member val Active: (Point * float32) option = None with get, set

    type private Sizing =
        | Ratio of float32
        | Docked of DockedPane * float32

    let private build
        (direction: SplitDirection)
        (sizing: Sizing)
        (props: Prop list)
        (first: Element)
        (second: Element)
        : Element =
        let dir =
            match direction with
            | Horizontal -> Direction.Row
            | Vertical -> Direction.Column

        let dividerStyle =
            match direction with
            | Horizontal -> [ width dividerHitSize; heightFill; shrink 0f; justify Justify.Center ]
            | Vertical -> [ height dividerHitSize; widthFill; shrink 0f; justify Justify.Center ]

        let dividerLine =
            match direction with
            | Horizontal ->
                hstack
                    [ widthFill; heightFill; justify Justify.Center ]
                    [ vstack
                          [ themed (fun theme ->
                                [ width theme.BorderWidth
                                  heightFill
                                  background { Color = theme.Border.Default } ]) ]
                          [] ]
            | Vertical ->
                vstack
                    [ widthFill; heightFill; justify Justify.Center ]
                    [ hstack
                          [ themed (fun theme ->
                                [ height theme.BorderWidth
                                  widthFill
                                  background { Color = theme.Border.Default } ]) ]
                          [] ]

        let baseElem =
            { Element.Default with
                Kind = Box
                Style =
                    { LayoutProps.Default with
                        Direction = dir } }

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

        let axisMin (element: Element) =
            match direction with
            | Horizontal -> element.Style.MinWidth |> Option.defaultValue 0f
            | Vertical -> element.Style.MinHeight |> Option.defaultValue 0f

        let firstMin = axisMin first
        let secondMin = axisMin second

        let clamp lower upper value =
            if lower >= upper then
                value
            else
                max lower (min upper value)

        let startValue, valueAt =
            match sizing with
            | Ratio ratio ->
                ratio,
                fun start delta extent ->
                    clamp (max 0.05f (firstMin / extent)) (min 0.95f (1f - secondMin / extent)) (start + delta / extent)
            | Docked(side, size) ->
                let fixedMin, flexibleMin, sign =
                    match side with
                    | DockFirst -> max minDockedSize firstMin, secondMin, 1f
                    | DockSecond -> max minDockedSize secondMin, firstMin, -1f

                size, (fun start delta extent -> clamp fixedMin (extent - flexibleMin) (start + sign * delta))

        let moveTo (point: Point) =
            match (drag ()).Active with
            | Some(start, startSize) ->
                let extent = axisExtent ()

                if extent > 0f then
                    let delta =
                        if direction = Horizontal then
                            point.X - start.X
                        else
                            point.Y - start.Y

                    emit (valueAt startSize delta extent)
            | None -> ()

        let handlePointerDown (point: Point) =
            (drag ()).Active <- Some(point, startValue)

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
                OnPointerDown = Some handlePointerDown
                OnPointerMove = Some handlePointerMove
                OnPointerUp = Some handlePointerUp
                Children = [ dividerLine ] }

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

        let sized (element: Element) basis grow shrinkFactor =
            { element with
                Style =
                    { element.Style with
                        Basis = Some(Px basis)
                        MinWidth =
                            if direction = Horizontal then
                                Some 0f
                            else
                                element.Style.MinWidth
                        MinHeight =
                            if direction = Vertical then
                                Some 0f
                            else
                                element.Style.MinHeight
                        Grow = grow
                        Shrink = shrinkFactor } }

        let firstStyled, secondStyled =
            match sizing with
            | Ratio ratio ->
                let ratio = max 0.1f (min 0.9f ratio)
                sized first 0f ratio 0f, sized second 0f (1f - ratio) 0f
            | Docked(DockFirst, size) -> sized first size 0f 1f, sized second 0f 1f 0f
            | Docked(DockSecond, size) -> sized first 0f 1f 0f, sized second size 0f 1f

        { configured with
            Children = [ firstStyled; divider; secondStyled ]
            RenderCallback = Some renderCallback }

    let create direction (initialRatio: float32) props first second =
        build direction (Ratio initialRatio) props first second

    let docked direction side (size: float32) props first second =
        build direction (Docked(side, max minDockedSize size)) props first second
