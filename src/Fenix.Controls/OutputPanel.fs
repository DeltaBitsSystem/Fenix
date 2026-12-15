namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

/// Qualified access keeps `Error` from shadowing `Result.Error` in callers that open Fenix.Controls.
[<RequireQualifiedAccess>]
type OutputKind =
    | Info
    | Warning
    | Error
    | Build
    | Debug

type OutputMessage =
    { Timestamp: string
      Kind: OutputKind
      Text: string }

type OutputPanelLabels = { Title: string; Clear: string }

module OutputPanelLabels =
    let defaultLabels = { Title = "Output"; Clear = "Clear" }

module OutputPanel =
    type private PanelState =
        { Offset: float32
          ContentHeight: float32
          ViewportHeight: float32
          Following: bool }

    let private headerHeight = 32f
    let private lineHeight = 22f
    let private iconWidth = 16f
    let private scrollbarWidth = 6f
    let private scrollbarMargin = 2f
    let private thumbRadius = 3f

    [<Sealed>]
    type private PanelSlot() =
        member val State =
            { Offset = 0f
              ContentHeight = 0f
              ViewportHeight = 0f
              Following = true } with get, set

    let contentHeight (messageCount: int) = lineHeight * float32 messageCount

    let isAtBottom (offset: float32) (contentHeight: float32) (viewportHeight: float32) =
        offset >= ScrollContainer.maxOffset contentHeight viewportHeight - 0.5f

    let visibleRange (offset: float32) (viewportHeight: float32) (messageCount: int) =
        ScrollContainer.visibleRange offset viewportHeight lineHeight messageCount

    let clearButtonRect (rect: Rect) (textWidth: float32) =
        let padding = 8f
        let width = min rect.Width (textWidth + padding * 2f)

        { X = max rect.X (rect.Right - textWidth - padding * 2f)
          Y = rect.Y
          Width = width
          Height = min rect.Height headerHeight }

    let private kindColor (theme: ExtendedTheme) (kind: OutputKind) =
        match kind with
        | OutputKind.Info -> theme.Output.Info
        | OutputKind.Warning -> theme.Output.Warning
        | OutputKind.Error -> theme.Output.Error
        | OutputKind.Build -> theme.Output.Success
        | OutputKind.Debug -> theme.Accent.Primary

    let private kindIcon (kind: OutputKind) =
        match kind with
        | OutputKind.Info -> "i"
        | OutputKind.Warning -> "!"
        | OutputKind.Error -> "x"
        | OutputKind.Build -> ">"
        | OutputKind.Debug -> "?"

    let createWithLabels
        (theme: ExtendedTheme)
        (labels: OutputPanelLabels)
        (messages: OutputMessage list)
        (props: Prop list)
        (onClear: unit -> unit)
        : Element =
        let baseElem =
            { Element.Default with
                Kind = Custom "OutputPanel" }

        let elem = List.fold (fun e p -> p e) baseElem props
        let cell = StateCell("outputPanel")
        let slot () = cell.GetOrCreate PanelSlot

        let extra =
            elem.Extra
                .Add(Keys.outputScrollY, box (slot ()).State.Offset)
                .Add(ElementKeys.StateBinder, ControlState.bindOf cell)

        let mutable lastRect: Rect option = None
        let mutable lastClearWidth = 0f

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let rect = result.Rect

            let headerTs =
                { toTextStyle theme.Text.Primary with
                    Bold = true
                    Size = 13f }

            let monoTs =
                { FontFamily = theme.Typography.MonoFamily
                  Size = 12f
                  Color = theme.Text.Secondary.Color
                  Bold = false
                  Italic = false }
                : TextStyle

            let clearTs = { monoTs with Size = 11f }
            let clearText = labels.Clear
            let clearMetrics = mt clearText clearTs

            lastRect <- Some rect
            lastClearWidth <- clearMetrics.Width

            canvas.DrawRect(
                { X = rect.X
                  Y = rect.Y
                  Width = rect.Width
                  Height = headerHeight },
                Some { Color = theme.Output.Background },
                None
            )

            let headerMetrics = mt labels.Title headerTs

            canvas.DrawText(
                labels.Title,
                { X = rect.X + 8f
                  Y = TextLayout.lineBaseline rect.Y headerHeight headerMetrics },
                headerTs
            )

            canvas.DrawText(
                clearText,
                { X = rect.X + rect.Width - clearMetrics.Width - 8f
                  Y = TextLayout.lineBaseline rect.Y headerHeight clearMetrics },
                clearTs
            )

            canvas.DrawLine(
                { X = rect.X
                  Y = rect.Y + headerHeight - 1f },
                { X = rect.X + rect.Width
                  Y = rect.Y + headerHeight - 1f },
                { Width = 1f
                  Color = theme.Border.Default }
            )

            let contentTop = rect.Y + headerHeight
            let viewportHeight = max 0f (rect.Height - headerHeight)
            let contentHeight = contentHeight messages.Length

            let state = (slot ()).State
            let maximum = ScrollContainer.maxOffset contentHeight viewportHeight

            let offset =
                if state.Following then
                    maximum
                else
                    ScrollContainer.clampOffset state.Offset contentHeight viewportHeight

            let following = state.Following || isAtBottom offset contentHeight viewportHeight

            (slot ()).State <-
                { Offset = offset
                  ContentHeight = contentHeight
                  ViewportHeight = viewportHeight
                  Following = following }

            canvas.PushClip(
                { X = rect.X
                  Y = contentTop
                  Width = rect.Width
                  Height = viewportHeight }
            )

            let first, last = visibleRange offset viewportHeight messages.Length
            let mutable index = 0

            for msg in messages do
                if index >= first && index < last then
                    let y = contentTop - offset + float32 index * lineHeight
                    let color = kindColor theme msg.Kind

                    let iconTs =
                        { monoTs with
                            Color = color
                            Bold = true }

                    let iconMetrics = mt (kindIcon msg.Kind) iconTs

                    canvas.DrawText(
                        kindIcon msg.Kind,
                        { X = rect.X + 8f
                          Y = TextLayout.lineBaseline y lineHeight iconMetrics },
                        iconTs
                    )

                    let tsMetrics = mt msg.Timestamp monoTs

                    let timestampTs =
                        { monoTs with
                            Color = theme.Text.Secondary.Color }

                    let timestampMetrics = mt msg.Timestamp timestampTs

                    canvas.DrawText(
                        msg.Timestamp,
                        { X = rect.X + iconWidth + 8f
                          Y = TextLayout.lineBaseline y lineHeight timestampMetrics },
                        timestampTs
                    )

                    let msgTs =
                        { monoTs with
                            Color = kindColor theme msg.Kind }

                    let messageMetrics = mt msg.Text msgTs

                    canvas.DrawText(
                        msg.Text,
                        { X = rect.X + iconWidth + tsMetrics.Width + 16f
                          Y = TextLayout.lineBaseline y lineHeight messageMetrics },
                        msgTs
                    )

                index <- index + 1

            canvas.PopClip()

            let track =
                { X = rect.X + rect.Width - scrollbarWidth - scrollbarMargin
                  Y = contentTop + scrollbarMargin
                  Width = scrollbarWidth
                  Height = max 0f (viewportHeight - scrollbarMargin * 2f) }

            match ScrollContainer.scrollbarThumb track offset contentHeight viewportHeight with
            | Some thumb ->
                canvas.DrawRoundedRect(track, theme.Scrollbar.Radius, Some { Color = theme.Scrollbar.Track }, None)
                canvas.DrawRoundedRect(thumb, theme.Scrollbar.Radius, Some { Color = theme.Scrollbar.Thumb }, None)
            | None -> ()

        let handlePointerDown (point: Point) =
            match lastRect with
            | Some rect ->
                let button = clearButtonRect rect lastClearWidth

                if button.Contains point then
                    onClear ()
            | None -> ()

        let handleScroll (delta: float32) =
            let stored = (slot ()).State

            let delta = ScrollContainer.wheelPixels delta

            let next =
                if stored.ViewportHeight <= 0f then
                    max 0f (stored.Offset - delta)
                else
                    ScrollContainer.clampOffset (stored.Offset - delta) stored.ContentHeight stored.ViewportHeight

            let following =
                if stored.ViewportHeight <= 0f then
                    stored.Following && delta <= 0f
                else
                    isAtBottom next stored.ContentHeight stored.ViewportHeight

            (slot ()).State <-
                { stored with
                    Offset = next
                    Following = following }

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnPointerDown = Some handlePointerDown
            OnScroll = Some handleScroll }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Log
                Items = messages |> List.map (fun message -> Semantics.item message.Text) }

    let create (theme: ExtendedTheme) (messages: OutputMessage list) (props: Prop list) (onClear: unit -> unit) =
        createWithLabels theme OutputPanelLabels.defaultLabels messages props onClear
