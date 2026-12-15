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

    /// Lays children out in columns from `columns` (`Px`, `Fr`, `Percent`, `Auto`) and auto-sized
    /// rows. `gap` separates columns and, unless `rowGap` says otherwise, rows. A header and its
    /// rows built from the same template line up without repeating widths.
    let grid (columns: Dim list) (props: Prop list) (children: Element list) : Element =
        let elem =
            { Element.Default with
                Kind = Box
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Grid { Columns = columns; RowGap = None } } }

        let elem = List.fold (fun e p -> p e) elem props
        { elem with Children = children }

/// Whole-view helpers, applied to a finished tree instead of taking props.
module View =

    /// Keys the element (usually a view root) so the runtime treats a key change as a
    /// different element: its view-local state (`Stateful`, text sessions, scroll
    /// positions) starts fresh, while the same key keeps it across rebuilds. Use it when
    /// a page is reused for different data — key the detail view on the selected id, so
    /// the previous item's field state cannot leak into the next one. This is the same
    /// identity as the `key` prop; `withKey` is for roots built before their props exist.
    let withKey (key: string) (element: Element) : Element = { element with Key = Some key }
