namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

type DataColumn =
    { Header: string
      Width: float32
      accessor: obj -> string }

module DataGrid =


    let create (theme: ExtendedTheme) (columns: DataColumn list) (rows: obj list) (props: Prop list) : Element =
        let elem =
            { Element.Default with
                Kind = DataGrid
                Key = Some "datagrid" }

        let elem = List.fold (fun e p -> p e) elem props

        let extra =
            elem.Extra
            |> fun m -> m.Add("columns", box columns)
            |> fun m -> m.Add("rows", box rows)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let ts =
                element.TextStyle
                |> Option.defaultValue
                    { (toTextStyle theme.Text.Primary) with
                        Size = 13f }

            let headerTs = { ts with Bold = true }
            let headerHeight = 32f
            let rowHeight = 28f

            canvas.DrawRect(
                { X = result.Rect.X
                  Y = result.Rect.Y
                  Width = result.Rect.Width
                  Height = headerHeight },
                Some { Color = theme.Surface },
                None
            )

            let mutable x = result.Rect.X

            for col in columns do
                let headerMetrics = mt col.Header headerTs

                canvas.DrawText(
                    col.Header,
                    { X = x + 8f
                      Y = TextLayout.lineBaseline result.Rect.Y headerHeight headerMetrics },
                    headerTs
                )

                x <- x + col.Width

            let mutable y = result.Rect.Y + headerHeight

            for row in rows do
                canvas.DrawRect(
                    { X = result.Rect.X
                      Y = y
                      Width = result.Rect.Width
                      Height = rowHeight },
                    Some { Color = theme.SurfaceRaised },
                    None
                )

                let mutable rx = result.Rect.X

                for col in columns do
                    let cellValue = col.accessor row
                    let cellMetrics = mt cellValue ts

                    canvas.DrawText(
                        cellValue,
                        { X = rx + 8f
                          Y = TextLayout.lineBaseline y rowHeight cellMetrics },
                        ts
                    )

                    rx <- rx + col.Width

                y <- y + rowHeight

            let mutable gx = result.Rect.X

            for col in columns do
                canvas.DrawLine(
                    { X = gx; Y = result.Rect.Y },
                    { X = gx; Y = y },
                    { Width = theme.BorderWidth
                      Color = theme.Border.Default }
                )

                gx <- gx + col.Width

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback }
