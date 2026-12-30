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
                        Direction =
                            Direction.Grid
                                { Columns = columns
                                  RowGap = None
                                  MinColumn = None } } }

        let elem = List.fold (fun e p -> p e) elem props
        { elem with Children = children }

    /// Equal columns that always fill the width: as many as fit at `minColumn` wide, fewer when there
    /// are fewer children. Cards laid out this way leave no gap on the right and
    /// reflow when the window or the UI scale changes.
    let autoGrid (minColumn: float32) (props: Prop list) (children: Element list) : Element =
        let elem =
            { Element.Default with
                Kind = Box
                Style =
                    { LayoutProps.Default with
                        Direction =
                            Direction.Grid
                                { Columns = [ Dim.Fr 1f ]
                                  RowGap = None
                                  MinColumn = Some minColumn } } }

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

    /// Builds `view input` again only when `input` changes. Between changes the subtree also keeps
    /// its theme and its measured layout, so a view that updates one corner often, such as a game
    /// HUD, does not pay for the rest. `view` must depend on nothing but `input`: a handler inside
    /// it keeps what it captured when it was built. `key` names the subtree among all memoized ones.
    let memo (key: string) (input: 'T) (view: 'T -> Element) : Element = Memo.create key input view
