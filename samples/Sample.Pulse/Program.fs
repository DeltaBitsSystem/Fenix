module Sample.Pulse.Program

open System
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Elmish
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Desktop

type NavSection =
    | Overview
    | GpuNodes
    | Services
    | Telemetry
    | Alerts

type Timeframe =
    | OneHour
    | SixHours
    | Day
    | Week

type AccentChoice =
    | Ember
    | Cobalt
    | Emerald
    | Violet

type ServiceStatus =
    | Healthy
    | Canary
    | Elevated

type ServiceRow =
    { Name: string
      Target: string
      Version: string
      LatencyMs: float32
      Load: float32
      Status: ServiceStatus }

type NodeMetrics =
    { Name: string
      Backend: string
      Load: float32
      Peak: float32
      TempC: int }

type Model =
    { Dark: bool
      Accent: AccentChoice
      Section: NavSection
      Timeframe: Timeframe
      Search: string
      AlertThreshold: float32
      AutoScale: bool
      TickPhase: int }

type Msg =
    | SetDark of bool
    | SetAccent of AccentChoice
    | SetSection of NavSection
    | SetTimeframe of Timeframe
    | SetSearch of string
    | SetAlertThreshold of float32
    | SetAutoScale of bool
    | Tick

let private accentColor choice =
    match choice with
    | Ember -> ThemeRecipe.ember.Accent
    | Cobalt -> Color.rgb 37uy 99uy 235uy
    | Emerald -> Color.rgb 16uy 185uy 129uy
    | Violet -> Color.rgb 139uy 92uy 246uy

let private resolveTheme model =
    let baseTheme = if model.Dark then Themes.dark else Themes.light
    Themes.withAccent (accentColor model.Accent) baseTheme

let private withAlpha (alpha: byte) (color: Color) =
    Color.rgba color.R color.G color.B alpha

let private services =
    [ { Name = "wgpu-compositor"
        Target = "Linux x64 · Vulkan"
        Version = "v0.9.4"
        LatencyMs = 2.4f
        Load = 0.64f
        Status = Healthy }
      { Name = "android-surface-host"
        Target = "Android 16 · arm64"
        Version = "v0.9.4"
        LatencyMs = 3.8f
        Load = 0.52f
        Status = Healthy }
      { Name = "freetype-atlas-worker"
        Target = "Shared GPU Cache"
        Version = "v0.9.3"
        LatencyMs = 1.1f
        Load = 0.38f
        Status = Healthy }
      { Name = "design-runtime-sync"
        Target = "Studio · Live Preview"
        Version = "v0.9.5-rc1"
        LatencyMs = 5.6f
        Load = 0.79f
        Status = Canary }
      { Name = "engine-scene-bridge"
        Target = "3D Pipeline · WGSL"
        Version = "v0.9.4"
        LatencyMs = 4.2f
        Load = 0.71f
        Status = Elevated } ]

let private gpuNodes =
    [ { Name = "linux-radv-01"
        Backend = "Vulkan"
        Load = 0.74f
        Peak = 0.86f
        TempC = 58 }
      { Name = "android-adreno-16"
        Backend = "Vulkan"
        Load = 0.48f
        Peak = 0.62f
        TempC = 39 }
      { Name = "studio-metal-m3"
        Backend = "Metal"
        Load = 0.62f
        Peak = 0.75f
        TempC = 46 }
      { Name = "build-dx12-rtx"
        Backend = "DX12"
        Load = 0.83f
        Peak = 0.91f
        TempC = 64 } ]

let private throughputSeries timeframe =
    match timeframe with
    | OneHour ->
        [| 0.42f
           0.48f
           0.55f
           0.51f
           0.63f
           0.72f
           0.68f
           0.79f
           0.85f
           0.77f
           0.88f
           0.92f
           0.84f
           0.90f |]
    | SixHours ->
        [| 0.34f
           0.39f
           0.45f
           0.58f
           0.61f
           0.54f
           0.69f
           0.74f
           0.71f
           0.82f
           0.78f
           0.86f
           0.89f
           0.85f |]
    | Day ->
        [| 0.28f
           0.25f
           0.31f
           0.44f
           0.62f
           0.75f
           0.82f
           0.78f
           0.71f
           0.67f
           0.74f
           0.84f
           0.88f
           0.81f |]
    | Week ->
        [| 0.48f
           0.52f
           0.59f
           0.63f
           0.70f
           0.66f
           0.72f
           0.76f
           0.81f
           0.79f
           0.85f
           0.89f
           0.93f
           0.91f |]

let private latencySeries timeframe =
    match timeframe with
    | OneHour ->
        [| 0.22f
           0.24f
           0.21f
           0.26f
           0.29f
           0.27f
           0.31f
           0.28f
           0.25f
           0.29f
           0.26f
           0.24f
           0.23f
           0.22f |]
    | SixHours ->
        [| 0.25f
           0.27f
           0.24f
           0.30f
           0.33f
           0.28f
           0.29f
           0.26f
           0.28f
           0.25f
           0.24f
           0.26f
           0.23f
           0.24f |]
    | Day ->
        [| 0.19f
           0.18f
           0.21f
           0.27f
           0.34f
           0.36f
           0.31f
           0.29f
           0.26f
           0.24f
           0.27f
           0.25f
           0.23f
           0.21f |]
    | Week ->
        [| 0.32f
           0.30f
           0.29f
           0.28f
           0.27f
           0.29f
           0.26f
           0.25f
           0.24f
           0.25f
           0.23f
           0.22f
           0.21f
           0.20f |]

let private timeLabels timeframe =
    match timeframe with
    | OneHour -> [| "00:05"; "00:15"; "00:25"; "00:35"; "00:45"; "00:55"; "Now" |]
    | SixHours -> [| "19:00"; "20:00"; "21:00"; "22:00"; "23:00"; "00:00"; "Now" |]
    | Day -> [| "04:00"; "08:00"; "12:00"; "16:00"; "20:00"; "00:00"; "Now" |]
    | Week -> [| "Mon"; "Tue"; "Wed"; "Thu"; "Fri"; "Sat"; "Sun" |]

let init () =
    { Dark = true
      Accent = Ember
      Section = Overview
      Timeframe = OneHour
      Search = ""
      AlertThreshold = 0.82f
      AutoScale = true
      TickPhase = 0 },
    Cmd.none

let update msg model =
    match msg with
    | SetDark dark -> { model with Dark = dark }, Cmd.none
    | SetAccent accent -> { model with Accent = accent }, Cmd.none
    | SetSection section -> { model with Section = section }, Cmd.none
    | SetTimeframe tf -> { model with Timeframe = tf }, Cmd.none
    | SetSearch query -> { model with Search = query }, Cmd.none
    | SetAlertThreshold v -> { model with AlertThreshold = v }, Cmd.none
    | SetAutoScale enabled -> { model with AutoScale = enabled }, Cmd.none
    | Tick ->
        { model with
            TickPhase = (model.TickPhase + 1) % 64 },
        Cmd.none

let private pill (label: string) (tint: Color) (textCol: Color) =
    hstack
        [ paddingHorizontal 8f
          paddingVertical 3f
          cornerRadius 999f
          background { Color = tint }
          align Align.Center
          shrink 0f ]
        [ text label [ fontSize 11f; bold; foreground textCol ] ]

let private sparkline (values: float32[]) (lineColor: Color) =
    Drawing.create [ widthFill; height 34f ] (fun ctx ->
        let b = ctx.Bounds

        if values.Length >= 2 && b.Width > 4f && b.Height > 4f then
            let stepX = b.Width / float32 (values.Length - 1)

            let pointAt i =
                { X = b.X + float32 i * stepX
                  Y = b.Y + b.Height - 3f - values.[i] * (b.Height - 6f) }

            let fillBuilder = PathBuilder()
            let p0 = pointAt 0
            fillBuilder.MoveTo(b.X, b.Y + b.Height)
            fillBuilder.LineTo(p0)

            for i in 1 .. values.Length - 1 do
                let prev = pointAt (i - 1)
                let curr = pointAt i
                let midX = (prev.X + curr.X) * 0.5f
                fillBuilder.CubicTo(midX, prev.Y, midX, curr.Y, curr.X, curr.Y)

            fillBuilder.LineTo(b.X + b.Width, b.Y + b.Height)
            fillBuilder.Close()
            ctx.Canvas.DrawPath(fillBuilder.Build(), Some { Color = withAlpha 38uy lineColor }, None)

            let strokeBuilder = PathBuilder()
            strokeBuilder.MoveTo(p0)

            for i in 1 .. values.Length - 1 do
                let prev = pointAt (i - 1)
                let curr = pointAt i
                let midX = (prev.X + curr.X) * 0.5f
                strokeBuilder.CubicTo(midX, prev.Y, midX, curr.Y, curr.X, curr.Y)

            CanvasPaths.drawPathStroked
                ctx.Canvas
                (strokeBuilder.Build())
                None
                { Width = 2f; Color = lineColor }
                PathStrokeOptions.Default

            let last = pointAt (values.Length - 1)
            ctx.Canvas.DrawPath(Path.Circle(last, 3f), Some { Color = lineColor }, None))

let private mainChart (primary: float32[]) (secondary: float32[]) (labels: string[]) (theme: Theme) =
    Drawing.create [ widthFill; height 228f ] (fun ctx ->
        let b = ctx.Bounds
        let padL = 42f
        let padR = 14f
        let padT = 14f
        let padB = 26f
        let plotW = max 10f (b.Width - padL - padR)
        let plotH = max 10f (b.Height - padT - padB)
        let plotX = b.X + padL
        let plotY = b.Y + padT

        let gridColor =
            withAlpha (if theme.Variant = Dark then 44uy else 56uy) theme.Border.Default

        let axisStyle =
            { toTextStyle theme.Typography.Caption with
                FontFamily = theme.Typography.MonoFamily
                Size = 10.5f
                Color = theme.Text.Muted.Color }

        for row in 0..4 do
            let frac = float32 row / 4f
            let y = plotY + plotH * frac
            ctx.Canvas.DrawLine({ X = plotX; Y = y }, { X = plotX + plotW; Y = y }, { Width = 1f; Color = gridColor })
            let label = sprintf "%dk" (200 - row * 50)
            ctx.Canvas.DrawText(label, { X = b.X + 2f; Y = y - 6f }, axisStyle)

        let drawSeries (values: float32[]) (color: Color) (fillAlpha: byte) (highlightIdx: int option) =
            let stepX = plotW / float32 (values.Length - 1)

            let pt i =
                { X = plotX + float32 i * stepX
                  Y = plotY + plotH - values.[i] * plotH }

            let area = PathBuilder()
            let first = pt 0
            area.MoveTo(plotX, plotY + plotH)
            area.LineTo(first)

            for i in 1 .. values.Length - 1 do
                let prev = pt (i - 1)
                let curr = pt i
                let midX = (prev.X + curr.X) * 0.5f
                area.CubicTo(midX, prev.Y, midX, curr.Y, curr.X, curr.Y)

            area.LineTo(plotX + plotW, plotY + plotH)
            area.Close()
            ctx.Canvas.DrawPath(area.Build(), Some { Color = withAlpha fillAlpha color }, None)

            let line = PathBuilder()
            line.MoveTo(first)

            for i in 1 .. values.Length - 1 do
                let prev = pt (i - 1)
                let curr = pt i
                let midX = (prev.X + curr.X) * 0.5f
                line.CubicTo(midX, prev.Y, midX, curr.Y, curr.X, curr.Y)

            CanvasPaths.drawPathStroked
                ctx.Canvas
                (line.Build())
                None
                { Width = 2.5f; Color = color }
                PathStrokeOptions.Default

            match highlightIdx with
            | Some idx when idx >= 0 && idx < values.Length ->
                let hp = pt idx

                ctx.Canvas.DrawLine(
                    { X = hp.X; Y = plotY },
                    { X = hp.X; Y = plotY + plotH },
                    { Width = 1f
                      Color = withAlpha 96uy color }
                )

                ctx.Canvas.DrawPath(Path.Circle(hp, 7.5f), Some { Color = withAlpha 52uy color }, None)
                ctx.Canvas.DrawPath(Path.Circle(hp, 4f), Some { Color = color }, None)
                ctx.Canvas.DrawPath(Path.Circle(hp, 2f), Some { Color = theme.Surface }, None)

                let badgeRect =
                    { X = hp.X - 116f
                      Y = max plotY (hp.Y - 12f)
                      Width = 104f
                      Height = 24f }

                ctx.Canvas.DrawRoundedRect(
                    badgeRect,
                    6f,
                    Some { Color = theme.SurfaceRaised },
                    Some
                        { Width = 1f
                          Color = withAlpha 130uy color }
                )

                let badgeText = sprintf "%.1fk req/s" (values.[idx] * 200f)

                let badgeStyle =
                    { toTextStyle theme.Typography.Caption with
                        FontFamily = theme.Typography.MonoFamily
                        Size = 11f
                        Bold = true
                        Color = theme.Text.Primary.Color }

                ctx.Canvas.DrawText(
                    badgeText,
                    { X = badgeRect.X + 8f
                      Y = badgeRect.Y + 5f },
                    badgeStyle
                )
            | _ -> ()

        let secondaryColor =
            if theme.Variant = Dark then
                Color.rgb 56uy 189uy 248uy
            else
                Color.rgb 14uy 116uy 144uy

        drawSeries secondary secondaryColor 26uy None
        drawSeries primary theme.Accent.Primary 44uy (Some 11)

        if labels.Length >= 2 then
            let stepX = plotW / float32 (labels.Length - 1)

            for i in 0 .. labels.Length - 1 do
                let label = labels.[i]
                let metrics = ctx.Canvas.MeasureText(label, axisStyle)
                let x = plotX + float32 i * stepX - metrics.Width * 0.5f
                let clampedX = max plotX (min (plotX + plotW - metrics.Width) x)
                ctx.Canvas.DrawText(label, { X = clampedX; Y = plotY + plotH + 8f }, axisStyle))

let private gpuDonut (theme: Theme) =
    Drawing.create [ width 108f; height 108f; shrink 0f ] (fun ctx ->
        let b = ctx.Bounds
        let cx = b.X + b.Width * 0.5f
        let cy = b.Y + b.Height * 0.5f
        let center = { X = cx; Y = cy }
        let radius = min b.Width b.Height * 0.5f - 8f

        let track = PathBuilder()
        track.MoveTo(cx + radius, cy)
        track.ArcTo(center, radius, radius, 0f, MathF.PI * 2f)

        CanvasPaths.drawPathStroked
            ctx.Canvas
            (track.Build())
            None
            { Width = 9f
              Color = withAlpha 90uy theme.Border.Default }
            PathStrokeOptions.Default

        let drawArc startDeg sweepDeg color =
            let startRad = (startDeg - 90f) * MathF.PI / 180f
            let sweepRad = sweepDeg * MathF.PI / 180f
            let arc = PathBuilder()
            arc.MoveTo(cx + radius * MathF.Cos startRad, cy + radius * MathF.Sin startRad)
            arc.ArcTo(center, radius, radius, startRad, sweepRad)

            CanvasPaths.drawPathStroked
                ctx.Canvas
                (arc.Build())
                None
                { Width = 9f; Color = color }
                PathStrokeOptions.Default

        let sceneColor =
            if theme.Variant = Dark then
                Color.rgb 56uy 189uy 248uy
            else
                Color.rgb 14uy 116uy 144uy

        drawArc 0f 148f theme.Accent.Primary
        drawArc 154f 82f sceneColor
        drawArc 242f 46f theme.Success

        let valueStyle =
            { toTextStyle theme.Typography.Title with
                FontFamily = theme.Typography.MonoFamily
                Size = 18f
                Bold = true
                Color = theme.Text.Primary.Color }

        let subStyle =
            { toTextStyle theme.Typography.Caption with
                Size = 10f
                Color = theme.Text.Muted.Color }

        let valMetrics = ctx.Canvas.MeasureText("78%", valueStyle)
        let subMetrics = ctx.Canvas.MeasureText("GPU POOL", subStyle)

        ctx.Canvas.DrawText(
            "78%",
            { X = cx - valMetrics.Width * 0.5f
              Y = cy - 13f },
            valueStyle
        )

        ctx.Canvas.DrawText(
            "GPU POOL",
            { X = cx - subMetrics.Width * 0.5f
              Y = cy + 8f },
            subStyle
        ))

let private card (props: Prop list) (children: Element list) =
    vstack
        ([ gap 12f
           padding 16f
           cornerRadius 12f
           themed (fun t ->
               [ background { Color = t.Surface }
                 border { Width = 1f; Color = t.Border.Default } ]) ]
         @ props)
        children

let private navItem icon label active onClickMsg =
    hstack
        [ widthFill
          height 36f
          paddingHorizontal 10f
          gap 10f
          align Align.Center
          cornerRadius 8f
          cursor Fenix.Platform.Cursor.Hand
          onClick onClickMsg
          themed (fun t ->
              if active then
                  [ background { Color = withAlpha 32uy t.Accent.Primary }
                    border
                        { Width = 1f
                          Color = withAlpha 90uy t.Accent.Primary } ]
              else
                  [ background { Color = Color.Transparent } ]) ]
        [ Icon.view
              icon
              [ width 16f
                height 16f
                themed (fun t -> [ foreground (if active then t.Accent.Primary else t.Text.Muted.Color) ]) ]
          text
              label
              [ fontSize 13f
                themed (fun t ->
                    [ foreground (
                          if active then
                              t.Text.Primary.Color
                          else
                              t.Text.Secondary.Color
                      )
                      if active then
                          bold ]) ] ]

let private kpiCard title value delta positive footer (theme: Theme) =
    let deltaColor = if positive then theme.Success else theme.Warning
    let deltaBg = withAlpha (if theme.Variant = Dark then 36uy else 28uy) deltaColor

    card
        [ grow 1f; shrink 1f; gap 10f; padding 14f ]
        [ hstack
              [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
              [ text title [ typography _.Caption; textColor _.Muted ]
                pill delta deltaBg deltaColor ]
          text value [ fontSize 24f; bold; mono; textColor _.Primary ]
          footer ]

let private timeframeButton label active onSelect =
    hstack
        [ paddingHorizontal 10f
          paddingVertical 4f
          cornerRadius 6f
          cursor Fenix.Platform.Cursor.Hand
          onClick onSelect
          themed (fun t ->
              if active then
                  [ background { Color = t.Accent.Primary } ]
              else
                  [ background { Color = t.SurfaceRaised }
                    border { Width = 1f; Color = t.Border.Default } ]) ]
        [ text
              label
              [ fontSize 11f
                mono
                bold
                themed (fun t ->
                    [ foreground (
                          if active then
                              t.Text.OnAccent.Color
                          else
                              t.Text.Secondary.Color
                      ) ]) ] ]

let private accentSwatch choice active dispatch =
    let col = accentColor choice

    hstack
        [ width 20f
          height 20f
          cornerRadius 999f
          background { Color = col }
          cursor Fenix.Platform.Cursor.Hand
          onClick (fun () -> dispatch (SetAccent choice))
          themed (fun t ->
              if active then
                  [ border
                        { Width = 2f
                          Color = t.Text.Primary.Color } ]
              else
                  []) ]
        []

let private statusPill status (theme: Theme) =
    let label, color =
        match status with
        | Healthy -> "Healthy", theme.Success
        | Canary -> "Canary", theme.Accent.Primary
        | Elevated -> "Elevated", theme.Warning

    pill label (withAlpha (if theme.Variant = Dark then 38uy else 28uy) color) color

let private legendDot color label =
    hstack
        [ gap 6f; align Align.Center ]
        [ hstack [ width 8f; height 8f; cornerRadius 999f; background { Color = color } ] []
          text label [ typography _.Caption; textColor _.Secondary ] ]

let view model dispatch =
    let theme = resolveTheme model
    let primaryData = throughputSeries model.Timeframe
    let latencyData = latencySeries model.Timeframe
    let labels = timeLabels model.Timeframe

    let filteredServices =
        if String.IsNullOrWhiteSpace model.Search then
            services
        else
            let q = model.Search.Trim()

            services
            |> List.filter (fun s ->
                s.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || s.Target.Contains(q, StringComparison.OrdinalIgnoreCase))

    let secondaryColor =
        if theme.Variant = Dark then
            Color.rgb 56uy 189uy 248uy
        else
            Color.rgb 14uy 116uy 144uy

    let sidebar =
        vstack
            [ width 232f
              heightFill
              shrink 0f
              padding 16f
              gap 16f
              justify Justify.SpaceBetween
              themed (fun t ->
                  [ background { Color = t.Surface }
                    borderRight { Width = 1f; Color = t.Border.Default } ]) ]
            [ vstack
                  [ widthFill; gap 18f ]
                  [ hstack
                        [ widthFill; gap 10f; align Align.Center ]
                        [ hstack
                              [ width 34f
                                height 34f
                                cornerRadius 9f
                                justify Justify.Center
                                align Align.Center
                                background { Color = theme.Accent.Primary } ]
                              [ Icon.view Icons.activity [ width 18f; height 18f; foreground theme.Text.OnAccent.Color ] ]
                          vstack
                              [ gap 1f ]
                              [ text "Fenix Pulse" [ fontSize 15f; bold; textColor _.Primary ]
                                text "WebGPU Telemetry" [ fontSize 11f; textColor _.Muted ] ] ]
                    vstack
                        [ widthFill; gap 4f ]
                        [ text "WORKSPACE" [ fontSize 10f; bold; textColor _.Muted; paddingLeft 8f; paddingBottom 4f ]
                          navItem Icons.activity "Overview" (model.Section = Overview) (fun () ->
                              dispatch (SetSection Overview))
                          navItem Icons.monitor "GPU Cluster" (model.Section = GpuNodes) (fun () ->
                              dispatch (SetSection GpuNodes))
                          navItem Icons.folder "Services" (model.Section = Services) (fun () ->
                              dispatch (SetSection Services))
                          navItem Icons.clock "Frame Traces" (model.Section = Telemetry) (fun () ->
                              dispatch (SetSection Telemetry))
                          navItem Icons.warning "Alerts" (model.Section = Alerts) (fun () ->
                              dispatch (SetSection Alerts)) ] ]
              vstack
                  [ widthFill; gap 12f ]
                  [ vstack
                        [ widthFill
                          padding 12f
                          gap 10f
                          cornerRadius 10f
                          themed (fun t ->
                              [ background { Color = t.SurfaceRaised }
                                border { Width = 1f; Color = t.Border.Default } ]) ]
                        [ hstack
                              [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
                              [ text "Theme" [ fontSize 12f; bold; textColor _.Primary ]
                                pill "Live" (withAlpha 34uy theme.Success) theme.Success ]
                          Toggle.create model.Dark "Dark mode" [] (SetDark >> dispatch)
                          hstack
                              [ gap 8f; align Align.Center; paddingTop 2f ]
                              [ accentSwatch Ember (model.Accent = Ember) dispatch
                                accentSwatch Cobalt (model.Accent = Cobalt) dispatch
                                accentSwatch Emerald (model.Accent = Emerald) dispatch
                                accentSwatch Violet (model.Accent = Violet) dispatch ] ]
                    vstack
                        [ widthFill
                          padding 12f
                          gap 4f
                          cornerRadius 10f
                          themed (fun t ->
                              [ background { Color = t.SurfaceRaised }
                                border { Width = 1f; Color = t.Border.Default } ]) ]
                        [ hstack
                              [ gap 6f; align Align.Center ]
                              [ hstack
                                    [ width 7f; height 7f; cornerRadius 999f; background { Color = theme.Success } ]
                                    []
                                text "24 / 24 nodes online" [ fontSize 12f; bold; textColor _.Primary ] ]
                          text "Vulkan · Metal · DX12" [ fontSize 11f; mono; textColor _.Muted ] ] ] ]

    let topBar =
        hstack
            [ widthFill
              justify Justify.SpaceBetween
              align Align.Center
              gap 12f
              shrink 0f ]
            [ hstack
                  [ gap 12f; align Align.Center ]
                  [ text "Production Fleet" [ typography _.Title ]
                    pill "LIVE · 60 Hz" (withAlpha 36uy theme.Success) theme.Success
                    pill "net11.0 · F#" (withAlpha 30uy theme.Accent.Primary) theme.Accent.Primary ]
              hstack
                  [ gap 10f; align Align.Center ]
                  [ TextInput.create
                        theme
                        model.Search
                        "Filter services or targets..."
                        [ key "pulse.search"; width 240f; height 34f ]
                        (SetSearch >> dispatch)
                    IconButton.create (Some Icons.refresh) "Sync" [ ghost; height 34f ]
                    IconButton.create
                        (Some Icons.upload)
                        "Deploy"
                        [ height 34f
                          background { Color = theme.Accent.Primary }
                          foreground theme.Text.OnAccent.Color ] ] ]

    let kpiRow =
        hstack
            [ widthFill; gap 14f; shrink 0f ]
            [ kpiCard
                  "Frame Time P99"
                  "4.18 ms"
                  "-18.4%"
                  true
                  (sparkline [| 0.72f; 0.68f; 0.65f; 0.59f; 0.54f; 0.48f; 0.43f; 0.39f; 0.36f |] theme.Success)
                  theme
              kpiCard
                  "Throughput"
                  "148.4k /s"
                  "+12.8%"
                  true
                  (sparkline [| 0.35f; 0.42f; 0.49f; 0.55f; 0.61f; 0.70f; 0.78f; 0.84f; 0.91f |] theme.Accent.Primary)
                  theme
              kpiCard
                  "Active Renderers"
                  "24 / 24"
                  "99.98%"
                  true
                  (sparkline [| 0.88f; 0.92f; 0.90f; 0.94f; 0.93f; 0.96f; 0.95f; 0.97f; 0.98f |] secondaryColor)
                  theme
              kpiCard
                  "VRAM Pool"
                  "6.4 / 8 GB"
                  "80%"
                  false
                  (vstack
                      [ widthFill; gap 6f; paddingTop 8f ]
                      [ LevelMeter.createWith
                            { LevelMeterStyle.Default with
                                Segments = 20
                                SegmentGap = 2f }
                            0.80f
                            (Some 0.88f)
                            [ widthFill; height 10f ]
                        text "Peak 7.1 GB · Zero frame drops" [ fontSize 11f; textColor _.Muted ] ])
                  theme ]

    let chartCard =
        card
            [ grow 1.65f; shrink 1f ]
            [ hstack
                  [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
                  [ vstack
                        [ gap 2f ]
                        [ text "Frame Pipeline Throughput & Latency" [ typography _.Heading ]
                          text
                              "Real-time WebGPU submissions across desktop & Android hosts"
                              [ typography _.Caption; textColor _.Muted ] ]
                    hstack
                        [ gap 6f ]
                        [ timeframeButton "1H" (model.Timeframe = OneHour) (fun () -> dispatch (SetTimeframe OneHour))
                          timeframeButton "6H" (model.Timeframe = SixHours) (fun () -> dispatch (SetTimeframe SixHours))
                          timeframeButton "24H" (model.Timeframe = Day) (fun () -> dispatch (SetTimeframe Day))
                          timeframeButton "7D" (model.Timeframe = Week) (fun () -> dispatch (SetTimeframe Week)) ] ]
              mainChart primaryData latencyData labels theme
              hstack
                  [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
                  [ hstack
                        [ gap 16f ]
                        [ legendDot theme.Accent.Primary "Throughput (req/s)"
                          legendDot secondaryColor "P99 Latency (ms)" ]
                    text "Peak 184.0k req/s · 0 dropped frames" [ fontSize 11f; mono; textColor _.Muted ] ] ]

    let gpuCard =
        card
            [ width 378f; shrink 0f; gap 14f ]
            [ hstack
                  [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
                  [ text "GPU Fleet Telemetry" [ typography _.Heading ]
                    text "4 backends" [ fontSize 11f; mono; textColor _.Muted ] ]
              hstack
                  [ widthFill; gap 14f; align Align.Center ]
                  [ gpuDonut theme
                    vstack
                        [ grow 1f; gap 6f ]
                        [ legendDot theme.Accent.Primary "3D Scene Pass · 41%"
                          legendDot secondaryColor "SDF UI Layer · 23%"
                          legendDot theme.Success "Glyph Atlas · 14%"
                          legendDot theme.Border.Default "Headroom · 22%" ] ]
              vstack
                  [ widthFill; gap 9f ]
                  [ for node in gpuNodes ->
                        vstack
                            [ widthFill; gap 4f ]
                            [ hstack
                                  [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
                                  [ hstack
                                        [ gap 6f; align Align.Center ]
                                        [ text node.Name [ fontSize 12f; mono; bold; textColor _.Primary ]
                                          text node.Backend [ fontSize 10.5f; textColor _.Muted ] ]
                                    text
                                        (sprintf "%.0f%% · %dC" (node.Load * 100f) node.TempC)
                                        [ fontSize 11f; mono; textColor _.Secondary ] ]
                              LevelMeter.createWith
                                  { LevelMeterStyle.Default with
                                      Segments = 28
                                      SegmentGap = 2f }
                                  node.Load
                                  (Some node.Peak)
                                  [ widthFill; height 7f ] ] ]
              hstack
                  [ widthFill; justify Justify.SpaceBetween; align Align.Center; paddingTop 2f ]
                  [ Toggle.create model.AutoScale "Auto-balance" [] (SetAutoScale >> dispatch)
                    hstack
                        [ gap 8f; align Align.Center ]
                        [ text
                              (sprintf "Cap %.0f%%" (model.AlertThreshold * 100f))
                              [ fontSize 11f; mono; textColor _.Muted ]
                          Slider.create
                              theme
                              model.AlertThreshold
                              0.5f
                              0.95f
                              [ width 96f; height 18f ]
                              (SetAlertThreshold >> dispatch) ] ] ]

    let servicesTable =
        card
            [ widthFill; grow 1f; gap 10f ]
            [ hstack
                  [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
                  [ hstack
                        [ gap 10f; align Align.Center ]
                        [ text "Active Services" [ typography _.Heading ]
                          pill
                              (sprintf "%d running" filteredServices.Length)
                              (withAlpha 30uy theme.Accent.Primary)
                              theme.Accent.Primary ]
                    text "Shared GpuDevice · Zero-copy frames" [ fontSize 11f; mono; textColor _.Muted ] ]
              hstack
                  [ widthFill
                    paddingHorizontal 14f
                    paddingVertical 7f
                    gap 16f
                    cornerRadius 6f
                    align Align.Center
                    themed (fun t -> [ background { Color = t.SurfaceRaised } ]) ]
                  [ hstack [ width 220f; shrink 0f ] [ text "SERVICE" [ fontSize 10.5f; bold; textColor _.Muted ] ]
                    hstack
                        [ width 200f; shrink 0f ]
                        [ text "RUNTIME TARGET" [ fontSize 10.5f; bold; textColor _.Muted ] ]
                    hstack [ width 116f; shrink 0f ] [ text "VERSION" [ fontSize 10.5f; bold; textColor _.Muted ] ]
                    hstack [ width 76f; shrink 0f ] [ text "P99" [ fontSize 10.5f; bold; textColor _.Muted ] ]
                    hstack [ grow 1f ] [ text "GPU LOAD" [ fontSize 10.5f; bold; textColor _.Muted ] ]
                    hstack
                        [ width 96f; shrink 0f; justify Justify.End ]
                        [ text "STATUS" [ fontSize 10.5f; bold; textColor _.Muted ] ] ]
              vstack
                  [ widthFill; gap 5f ]
                  [ for row in filteredServices ->
                        hstack
                            [ widthFill
                              paddingHorizontal 14f
                              paddingVertical 7f
                              gap 16f
                              cornerRadius 8f
                              align Align.Center
                              themed (fun t ->
                                  [ border
                                        { Width = 1f
                                          Color = withAlpha 55uy t.Border.Default } ]) ]
                            [ hstack
                                  [ width 220f; shrink 0f ]
                                  [ text row.Name [ fontSize 12.5f; mono; bold; textColor _.Primary ] ]
                              hstack
                                  [ width 200f; shrink 0f ]
                                  [ text row.Target [ fontSize 12.5f; textColor _.Secondary ] ]
                              hstack
                                  [ width 116f; shrink 0f ]
                                  [ text row.Version [ fontSize 12f; mono; textColor _.Muted ] ]
                              hstack
                                  [ width 76f; shrink 0f ]
                                  [ text (sprintf "%.1f ms" row.LatencyMs) [ fontSize 12f; mono; textColor _.Primary ] ]
                              hstack
                                  [ grow 1f; align Align.Center; gap 10f ]
                                  [ LevelMeter.createWith
                                        { LevelMeterStyle.Default with
                                            Segments = 20
                                            SegmentGap = 2f }
                                        row.Load
                                        None
                                        [ width 156f; height 7f ]
                                    text (sprintf "%.0f%%" (row.Load * 100f)) [ fontSize 11f; mono; textColor _.Muted ] ]
                              hstack [ width 96f; shrink 0f; justify Justify.End ] [ statusPill row.Status theme ] ] ] ]

    let mainContent =
        vstack
            [ grow 1f; heightFill; padding 22f; gap 16f ]
            [ topBar
              kpiRow
              hstack [ widthFill; gap 14f; shrink 0f ] [ chartCard; gpuCard ]
              servicesTable ]

    hstack
        [ widthFill
          heightFill
          themed (fun t -> [ background { Color = t.Background } ]) ]
        [ sidebar; mainContent ]

[<EntryPoint>]
let main _ =
    let baseModel = fst (init ())

    Program.mkProgram init update view
    |> App.create "Fenix Pulse — GPU & Fleet Telemetry"
    |> App.withSize 1440f 900f
    |> App.withTheme resolveTheme
    |> App.withScenes
        [ Scene.ofModel "pulse-dark" baseModel
          Scene.ofModel
              "pulse-light"
              { baseModel with
                  Dark = false
                  Accent = Cobalt } ]
    |> App.run
