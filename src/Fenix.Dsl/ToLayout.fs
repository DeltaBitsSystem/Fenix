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

    let private tryBool (key: string) (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? bool as value) -> value
        | _ -> false

    let private tryInt (key: string) (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? int as value) -> value
        | _ -> 0

    let rec toLayoutNode (measureText: string -> TextStyle -> TextMetrics) (element: Element) : LayoutNode =
        match MemoizedTree.TryOf element with
        | ValueSome memoized -> memoized.Layout(element, buildNode measureText)
        | ValueNone -> buildNode measureText element

    and private buildNode (measureText: string -> TextStyle -> TextMetrics) (element: Element) : LayoutNode =
        let theme = element.Theme |> Option.defaultValue Theme.Default

        let textStyle =
            match element.Kind with
            | Text ->
                element.TextStyle
                |> Option.orElse (element.Theme |> Option.map (fun theme -> toTextStyle theme.Text.Primary))
            | _ -> element.TextStyle

        let textWrap = element.Kind = Text && tryBool ElementKeys.TextWrap element

        let textMaxLines =
            if element.Kind = Text then
                tryInt ElementKeys.TextMaxLines element
            else
                0

        let textMeasureContent =
            match element.Kind, element.Text, textStyle with
            | Text, Some txt, Some style when textWrap ->
                Some(fun (constraint': LayoutConstraint) ->
                    TextLayout.measure measureText style true textMaxLines constraint'.MaxWidth txt)
            | _ -> None

        let style =
            match element.Kind with
            | Text ->
                match element.Text, textStyle with
                | Some txt, Some style when textMeasureContent.IsNone ->
                    let size = TextLayout.measure measureText style false textMaxLines infinityf txt
                    let pad = element.Style.Padding

                    { element.Style with
                        Width =
                            element.Style.Width
                            |> Option.orElse (Some(Dim.Px(size.Width + pad.Left + pad.Right)))
                        Height =
                            element.Style.Height
                            |> Option.orElse (Some(Dim.Px(size.Height + pad.Top + pad.Bottom))) }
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
                        (theme.Buttons.For(ButtonVariant.ofElement element)).Padding

                let padStyle = { element.Style with Padding = pad }

                match element.Text with
                | Some txt when txt <> "" ->
                    let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
                    let size = measureText txt ts

                    { padStyle with
                        Width =
                            element.Style.Width
                            |> Option.orElse (Some(Dim.Px(size.Width + pad.Left + pad.Right)))
                        Height =
                            element.Style.Height
                            |> Option.orElse (
                                Some(
                                    Dim.Px(
                                        max
                                            (theme.Buttons.For(ButtonVariant.ofElement element)).MinHeight
                                            (size.Height + pad.Top + pad.Bottom)
                                    )
                                )
                            )
                        Justify = Justify.Center
                        Align = Align.Center }
                | _ ->
                    { padStyle with
                        Height =
                            element.Style.Height
                            |> Option.orElse (
                                Some(Dim.Px (theme.Buttons.For(ButtonVariant.ofElement element)).MinHeight)
                            )
                        Justify = Justify.Center
                        Align = Align.Center }
            | TextInput ->
                { element.Style with
                    Height = element.Style.Height |> Option.orElse (Some(Dim.Px theme.Input.Height))
                    Padding =
                        if
                            element.Style.Padding.Left <> 0f
                            || element.Style.Padding.Top <> 0f
                            || element.Style.Padding.Right <> 0f
                            || element.Style.Padding.Bottom <> 0f
                        then
                            element.Style.Padding
                        else
                            theme.Input.Padding }
            | Checkbox ->
                let labelStyle =
                    element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

                let labelWidth =
                    match element.Text with
                    | Some label -> (measureText label labelStyle).Width
                    | None -> 0f

                { element.Style with
                    Width =
                        element.Style.Width
                        |> Option.orElse (
                            Some(
                                Dim.Px(
                                    theme.Metrics.SpacingSm
                                    + theme.Metrics.CheckboxSize
                                    + theme.Metrics.SpacingMd
                                    + labelWidth
                                )
                            )
                        )
                    Height =
                        element.Style.Height
                        |> Option.orElse (Some(Dim.Px(max theme.Metrics.CheckboxSize labelStyle.Size))) }
            | RadioButton ->
                let labelStyle =
                    element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

                let labelWidth =
                    match element.Text with
                    | Some label -> (measureText label labelStyle).Width
                    | None -> 0f

                { element.Style with
                    Width =
                        element.Style.Width
                        |> Option.orElse (
                            Some(
                                Dim.Px(
                                    theme.Metrics.SpacingSm
                                    + theme.Metrics.RadioSize
                                    + theme.Metrics.SpacingMd
                                    + labelWidth
                                )
                            )
                        )
                    Height =
                        element.Style.Height
                        |> Option.orElse (Some(Dim.Px(max theme.Metrics.RadioSize labelStyle.Size))) }
            | Slider ->
                { element.Style with
                    Height = element.Style.Height |> Option.orElse (Some(Dim.Px theme.Slider.Height)) }
            | ComboBox ->
                { element.Style with
                    Height = element.Style.Height |> Option.orElse (Some(Dim.Px theme.Metrics.InputHeight))
                    Padding =
                        if
                            element.Style.Padding.Left <> 0f
                            || element.Style.Padding.Top <> 0f
                            || element.Style.Padding.Right <> 0f
                            || element.Style.Padding.Bottom <> 0f
                        then
                            element.Style.Padding
                        else
                            theme.Input.Padding }
            | ScrollContainer ->
                { element.Style with
                    Overflow = Overflow.Scroll }
            | _ -> element.Style

        let style =
            match element.Extra.TryFind ElementKeys.IntrinsicSize with
            | Some(:? (Theme -> (string -> TextStyle -> TextMetrics) -> Element -> Size) as intrinsic) when
                style.Width.IsNone || style.Height.IsNone
                ->
                let size = intrinsic theme measureText element

                { style with
                    Width = style.Width |> Option.orElse (Some(Dim.Px size.Width))
                    Height = style.Height |> Option.orElse (Some(Dim.Px size.Height)) }
            | _ -> style

        let children =
            element.Children |> List.map (toLayoutNode measureText) |> List.toArray

        let textBlockData =
            match element.Kind with
            | TextBlock -> element.TextBlockData
            | _ -> None

        let node =
            { Layout = style
              Children = children
              MeasureContent = textMeasureContent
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
