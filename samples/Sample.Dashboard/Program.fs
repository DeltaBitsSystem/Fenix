module Sample.Dashboard.Program

open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

// ════════════════════════════════════════════════════════════
// COMPONENTS
// ════════════════════════════════════════════════════════════

let card: LayoutNode =
    col
        8f
        [| elem "card-title" [||] |> width (Dim.Px 140f) |> height (Dim.Px 18f)
           elem "card-body" [||] |> width (Dim.Px 300f) |> height (Dim.Px 160f) |]
    |> padding 16f

let statCard: LayoutNode =
    col
        8f
        [| elem "stat-label" [||] |> width (Dim.Px 80f) |> height (Dim.Px 14f)
           elem "stat-value" [||] |> width (Dim.Px 100f) |> height (Dim.Px 28f) |]
    |> padding 16f

let sidebarItem: LayoutNode =
    elem "item" [||] |> width (Dim.Px 200f) |> height (Dim.Px 40f) |> padding 12f

// ════════════════════════════════════════════════════════════
// LAYOUT
// ════════════════════════════════════════════════════════════

let sidebar: LayoutNode =
    col
        4f
        [| elem "logo" [||] |> width (Dim.Px 180f) |> height (Dim.Px 28f) |> padding 16f
           sidebarItem
           sidebarItem
           sidebarItem |]
    |> width (Dim.Px 240f)
    |> paddingY 8f

let header: LayoutNode =
    row
        16f
        [| elem "title" [||] |> width (Dim.Px 140f) |> height (Dim.Px 24f) |> grow 1f
           elem "export-btn" [||]
           |> width (Dim.Px 80f)
           |> height (Dim.Px 32f)
           |> paddingX 16f
           |> paddingY 8f |]

let statsRow: LayoutNode =
    row 16f [| statCard; statCard; statCard; statCard |] |> grow 0f

let content: LayoutNode =
    col
        24f
        [| header
           statsRow
           row 16f [| card |> grow 1f; card |> width (Dim.Px 280f) |] |> grow 1f |]
    |> grow 1f
    |> padding 24f

let dashboard: LayoutNode =
    row 0f [| sidebar; content |] |> width (Dim.Px 960f) |> height (Dim.Px 640f)

// ════════════════════════════════════════════════════════════
// MAIN
// ════════════════════════════════════════════════════════════

let rec private printTree (indent: string) (index: int) (result: LayoutResult) =
    printfn "%s[%d] %.0f,%.0f %.0fx%.0f" indent index result.Rect.X result.Rect.Y result.Rect.Width result.Rect.Height

    for i in 0 .. result.Children.Length - 1 do
        printTree (indent + "  ") i result.Children.[i]

[<EntryPoint>]
let main _ =
    printfn "Fenix Dashboard Demo"
    printfn "===================="
    printfn ""
    printfn "Layout computed successfully!"
    printfn "Dashboard structure:"
    printfn "  - Sidebar (240px)"
    printfn "  - Content area (flex)"
    printfn "    - Header"
    printfn "    - Stats row (4 cards)"
    printfn "    - Chart + Activity"
    printfn ""

    let result = LayoutCompute.compute { Width = 960f; Height = 640f } dashboard

    printfn "Layout results:"
    printfn "  Root: %.0fx%.0f" result.Rect.Width result.Rect.Height
    printfn "  Children: %d" result.Children.Length
    printTree "  " 0 result

    0
