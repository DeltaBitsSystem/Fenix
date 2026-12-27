namespace Fenix.Controls

open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props

/// A scrolling list of any elements, of which only the ones in sight are made. Its cost is the same with
/// ten rows and with a hundred thousand, so it is the one to use when a list grows with the user's data.
module VirtualList =
    /// Rows made on each side of the ones in sight, so that a wheel step does not show a gap.
    let private around = 12
    /// For the first frame, when the height of the list is not known yet.
    let private atFirst = 60

    /// The rows from `first` up to `last`, without it.
    [<Struct>]
    type private Made = { First: int; Last: int }

    /// The rows to make for a place of the list.
    let rowsAround (count: int) (rowHeight: float32) (offset: float32) (viewport: float32) : struct (int * int) =
        let struct (first, last) =
            let first, last = ScrollContainer.visibleRange offset viewport rowHeight count
            struct (first, last)

        struct (max 0 (first - around), min count (last + around))

    /// `row` makes the element of each index; every row takes `rowHeight`. `props` are of the container that
    /// scrolls. Give the rows a `key` when they keep state or are clicked.
    let create (count: int) (rowHeight: float32) (props: Prop list) (row: int -> Element) : Element =
        if rowHeight <= 0f then
            invalidArg (nameof rowHeight) "The height of a row has to be more than zero."

        let configured = List.fold (fun element prop -> prop element) Element.Default props

        let build (store: ControlStateStore) (stateKey: string) =
            let slot =
                store.GetOrCreate(stateKey, fun () -> ViewState<Made> { First = 0; Last = atFirst })

            let first = max 0 (min count slot.Value.First)
            let last = max first (min count slot.Value.Last)

            let space (rows: int) =
                vstack [ height (rowHeight * float32 rows); widthFill; shrink 0f ] []

            let list =
                ScrollContainer.create
                    (props @ [ key (stateKey + ".rows"); gap 0f ])
                    [ yield space first
                      for index in first .. last - 1 do
                          yield vstack [ height rowHeight; widthFill; shrink 0f ] [ row index ]
                      yield space (count - last) ]

            let render canvas (element: Element) (result: LayoutResult) measure =
                list.RenderCallback
                |> Option.iter (fun render -> render canvas element result measure)

                match element.Extra.TryFind ElementKeys.ScrollOffset with
                | Some(:? (unit -> Point) as offset) ->
                    let viewport = result.Rect.Height

                    let from, until =
                        ScrollContainer.visibleRange (offset ()).Y viewport rowHeight count

                    // Made again only when a row in sight is missing, not at every step.
                    if from < first || until > last then
                        let struct (first, last) = rowsAround count rowHeight (offset ()).Y viewport
                        slot.Value <- { First = first; Last = last }
                        store.Changed()
                | _ -> ()

            { list with
                RenderCallback = Some render }

        { Element.Default with
            Key = configured.Key
            Extra = Element.Default.Extra.Add(ElementKeys.Deferred, box { Build = build }) }
