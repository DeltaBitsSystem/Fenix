namespace Fenix.Dsl

open Fenix.Core
open Fenix.Layout

module ToLayout =
    let private measureTextBlock (measureText: string -> TextStyle -> TextMetrics) (data: TextBlockData) : Size =
        let mutable totalWidth = 0f
        let mutable maxWidth = 0f
        let mutable lineCount = 1

        for run in data.Runs do
            if run.Text.Contains('\n') then
                let parts = run.Text.Split('\n')

                for i = 0 to parts.Length - 1 do
                    if i > 0 then
                        lineCount <- lineCount + 1
                        maxWidth <- max maxWidth totalWidth
                        totalWidth <- 0f

                    if parts.[i].Length > 0 then
                        let m = measureText parts.[i] run.Style
                        totalWidth <- totalWidth + m.Width
            else
                let m = measureText run.Text run.Style
                totalWidth <- totalWidth + m.Width

        maxWidth <- max maxWidth totalWidth

        let gutterWidth = if data.ShowLineNumbers then data.LineNumberWidth else 0f

        { Width = maxWidth + gutterWidth
          Height = data.LineHeight * float32 lineCount }

    let rec toLayoutNode (measureText: string -> TextStyle -> TextMetrics) (element: Element) : LayoutNode =
        let style =
            match element.Kind with
            | Text ->
                match element.Text, element.TextStyle with
                | Some txt, Some ts ->
                    let size = measureText txt ts

                    { element.Style with
                        Width = element.Style.Width |> Option.orElse (Some(Dim.Px size.Width))
                        Height = element.Style.Height |> Option.orElse (Some(Dim.Px size.Height)) }
                | _ -> element.Style
            | TextBlock ->
                let data = element.TextBlockData |> Option.defaultValue TextBlockData.Default
                let size = measureTextBlock measureText data

                { element.Style with
                    Width = element.Style.Width |> Option.orElse (Some(Dim.Px size.Width))
                    Height = element.Style.Height |> Option.orElse (Some(Dim.Px size.Height)) }
            | Button ->
                let hasCustomPad =
                    element.Style.Padding.Left <> 0f
                    || element.Style.Padding.Top <> 0f
                    || element.Style.Padding.Right <> 0f
                    || element.Style.Padding.Bottom <> 0f

                let pad =
                    if hasCustomPad then
                        element.Style.Padding
                    else
                        Edges.Uniform 12f

                let padStyle = { element.Style with Padding = pad }

                match element.Text, element.TextStyle with
                | Some txt, Some ts ->
                    let size = measureText txt ts

                    { padStyle with
                        Width =
                            element.Style.Width
                            |> Option.orElse (Some(Dim.Px(size.Width + pad.Left + pad.Right)))
                        Height =
                            element.Style.Height
                            |> Option.orElse (Some(Dim.Px(size.Height + pad.Top + pad.Bottom)))
                        Justify = Justify.Center
                        Align = Align.Center }
                | _ ->
                    { padStyle with
                        Justify = Justify.Center
                        Align = Align.Center }
            | TextInput ->
                { element.Style with
                    Height = element.Style.Height |> Option.orElse (Some(Dim.Px 32f))
                    Padding =
                        { Left = 8f
                          Top = 4f
                          Right = 8f
                          Bottom = 4f } }
            | Checkbox ->
                { element.Style with
                    Width = element.Style.Width |> Option.orElse (Some(Dim.Px 20f))
                    Height = element.Style.Height |> Option.orElse (Some(Dim.Px 20f)) }
            | RadioButton ->
                { element.Style with
                    Width = element.Style.Width |> Option.orElse (Some(Dim.Px 20f))
                    Height = element.Style.Height |> Option.orElse (Some(Dim.Px 20f)) }
            | Slider ->
                { element.Style with
                    Height = element.Style.Height |> Option.orElse (Some(Dim.Px 6f)) }
            | ComboBox ->
                { element.Style with
                    Height = element.Style.Height |> Option.orElse (Some(Dim.Px 32f))
                    Padding =
                        { Left = 8f
                          Top = 4f
                          Right = 8f
                          Bottom = 4f } }
            | ScrollContainer ->
                { element.Style with
                    Overflow = Overflow.Scroll }
            | _ -> element.Style

        let children =
            element.Children |> List.map (toLayoutNode measureText) |> List.toArray

        let textBlockData =
            match element.Kind with
            | TextBlock -> element.TextBlockData
            | _ -> None

        let node =
            { Layout = style
              Children = children
              MeasureContent = None
              TextBlockData = textBlockData
              Parent = None
              CachedConstraint = None
              CachedMeasure = None
              CachedArrange = None
              IsMeasureValid = true
              IsArrangeValid = true }

        for child in children do
            child.Parent <- Some node

        node
