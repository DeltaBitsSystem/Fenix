namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props

type SplitDirection =
    | Horizontal
    | Vertical

module Splitter =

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

        let divider =
            let elem =
                { Element.Default with
                    Kind = Box
                    Theme = Some theme }

            List.fold (fun e p -> p e) elem dividerStyle

        let firstStyled =
            { first with
                Style =
                    { first.Style with
                        Basis = Some(Px 0f)
                        Grow = ratio
                        Shrink = 0f } }

        let secondStyled =
            { second with
                Style =
                    { second.Style with
                        Basis = Some(Px 0f)
                        Grow = secondRatio
                        Shrink = 0f } }

        let baseElem =
            { Element.Default with
                Kind = Box
                Style =
                    { LayoutProps.Default with
                        Direction = dir }
                Children = [ firstStyled; divider; secondStyled ]
                Key = Some "splitter"
                Theme = Some theme }

        List.fold (fun e p -> p e) baseElem props
