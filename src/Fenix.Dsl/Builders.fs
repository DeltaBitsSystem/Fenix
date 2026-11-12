namespace Fenix.Dsl

open Fenix.Core

[<AutoOpen>]
module Build =

    let vstack (props: Prop list) (children: Element list) : Element =
        let elem =
            { Element.Default with
                Kind = Box
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Column } }

        let elem = List.fold (fun e p -> p e) elem props
        { elem with Children = children }

    let hstack (props: Prop list) (children: Element list) : Element =
        let elem =
            { Element.Default with
                Kind = Box
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Row } }

        let elem = List.fold (fun e p -> p e) elem props
        { elem with Children = children }

    let overlay (props: Prop list) (children: Element list) : Element =
        let elem =
            { Element.Default with
                Kind = Box
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Overlay } }

        let elem = List.fold (fun e p -> p e) elem props
        { elem with Children = children }
