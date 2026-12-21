module Sample.AudioRack.Program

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

type EqPreset =
    | MasterPunch
    | WarmVinyl
    | Broadcast
    | ClubSub

type ChannelStrip =
    { Id: int
      Name: string
      Tag: string
      Accent: Color
      Fader: float32
      LevelL: float32
      LevelR: float32
      PeakL: float32
      PeakR: float32
      Muted: bool
      Solo: bool }

type Model =
    { Playing: bool
      Recording: bool
      Bpm: float32
      Preset: EqPreset
      AnalogWarmth: bool
      TapeSat: bool
      Limiter: bool
      SubMono: bool
      Drive: float32
      AirShelf: float32
      Width: float32
      Ceiling: float32
      Channels: ChannelStrip list }

type Msg =
    | TogglePlay
    | StopTransport
    | ToggleRecord
    | NudgeBpm of float32
    | SelectPreset of EqPreset
    | ToggleWarmth of bool
    | ToggleTape of bool
    | ToggleLimiter of bool
    | ToggleSubMono of bool
    | SetDrive of float32
    | SetAir of float32
    | SetWidth of float32
    | SetCeiling of float32
    | ToggleMute of int
    | ToggleSolo of int

let private withAlpha (alpha: byte) (color: Color) =
    Color.rgba color.R color.G color.B alpha

let private defaultChannels =
    [ { Id = 1
        Name = "Drums"
        Tag = "CH 01"
        Accent = Color.rgb 249uy 115uy 22uy
        Fader = 0.82f
        LevelL = 0.78f
        LevelR = 0.75f
        PeakL = 0.88f
        PeakR = 0.85f
        Muted = false
        Solo = false }
      { Id = 2
        Name = "Sub Bass"
        Tag = "CH 02"
        Accent = Color.rgb 56uy 189uy 248uy
        Fader = 0.76f
        LevelL = 0.72f
        LevelR = 0.72f
        PeakL = 0.82f
        PeakR = 0.82f
        Muted = false
        Solo = false }
      { Id = 3
        Name = "Lead Synth"
        Tag = "CH 03"
        Accent = Color.rgb 168uy 85uy 247uy
        Fader = 0.71f
        LevelL = 0.64f
        LevelR = 0.69f
        PeakL = 0.78f
        PeakR = 0.81f
        Muted = false
        Solo = true }
      { Id = 4
        Name = "Warm Pads"
        Tag = "CH 04"
        Accent = Color.rgb 16uy 185uy 129uy
        Fader = 0.58f
        LevelL = 0.48f
        LevelR = 0.53f
        PeakL = 0.60f
        PeakR = 0.64f
        Muted = false
        Solo = false }
      { Id = 5
        Name = "Lead Vox"
        Tag = "CH 05"
        Accent = Color.rgb 244uy 63uy 94uy
        Fader = 0.79f
        LevelL = 0.70f
        LevelR = 0.68f
        PeakL = 0.84f
        PeakR = 0.80f
        Muted = false
        Solo = false }
      { Id = 6
        Name = "Tape Delay"
        Tag = "FX 01"
        Accent = Color.rgb 234uy 179uy 8uy
        Fader = 0.44f
        LevelL = 0.34f
        LevelR = 0.41f
        PeakL = 0.46f
        PeakR = 0.52f
        Muted = true
        Solo = false }
      { Id = 7
        Name = "Drum Bus"
        Tag = "BUS A"
        Accent = Color.rgb 99uy 102uy 241uy
        Fader = 0.84f
        LevelL = 0.80f
        LevelR = 0.78f
        PeakL = 0.90f
        PeakR = 0.88f
        Muted = false
        Solo = false }
      { Id = 8
        Name = "Master"
        Tag = "MAIN"
        Accent = Color.rgb 249uy 115uy 22uy
        Fader = 0.88f
        LevelL = 0.84f
        LevelR = 0.82f
        PeakL = 0.94f
        PeakR = 0.92f
        Muted = false
        Solo = false } ]

let init () =
    { Playing = true
      Recording = false
      Bpm = 128.0f
      Preset = MasterPunch
      AnalogWarmth = true
      TapeSat = true
      Limiter = true
      SubMono = true
      Drive = 0.42f
      AirShelf = 0.64f
      Width = 0.72f
      Ceiling = 0.92f
      Channels = defaultChannels },
    Cmd.none

let update msg model =
    match msg with
    | TogglePlay ->
        { model with
            Playing = not model.Playing },
        Cmd.none
    | StopTransport ->
        { model with
            Playing = false
            Recording = false },
        Cmd.none
    | ToggleRecord ->
        { model with
            Recording = not model.Recording },
        Cmd.none
    | NudgeBpm delta ->
        { model with
            Bpm = max 60f (min 200f (model.Bpm + delta)) },
        Cmd.none
    | SelectPreset preset ->
        let drive, air, width =
            match preset with
            | MasterPunch -> 0.42f, 0.64f, 0.72f
            | WarmVinyl -> 0.68f, 0.36f, 0.55f
            | Broadcast -> 0.30f, 0.74f, 0.48f
            | ClubSub -> 0.58f, 0.52f, 0.84f

        { model with
            Preset = preset
            Drive = drive
            AirShelf = air
            Width = width },
        Cmd.none
    | ToggleWarmth v -> { model with AnalogWarmth = v }, Cmd.none
    | ToggleTape v -> { model with TapeSat = v }, Cmd.none
    | ToggleLimiter v -> { model with Limiter = v }, Cmd.none
    | ToggleSubMono v -> { model with SubMono = v }, Cmd.none
    | SetDrive v -> { model with Drive = v }, Cmd.none
    | SetAir v -> { model with AirShelf = v }, Cmd.none
    | SetWidth v -> { model with Width = v }, Cmd.none
    | SetCeiling v -> { model with Ceiling = v }, Cmd.none
    | ToggleMute id ->
        let channels =
            model.Channels
            |> List.map (fun ch -> if ch.Id = id then { ch with Muted = not ch.Muted } else ch)

        { model with Channels = channels }, Cmd.none
    | ToggleSolo id ->
        let channels =
            model.Channels
            |> List.map (fun ch -> if ch.Id = id then { ch with Solo = not ch.Solo } else ch)

        { model with Channels = channels }, Cmd.none

let private eqCurve preset =
    match preset with
    | MasterPunch ->
        [| 0.34f
           0.58f
           0.66f
           0.54f
           0.44f
           0.46f
           0.52f
           0.60f
           0.69f
           0.74f
           0.68f
           0.62f |]
    | WarmVinyl ->
        [| 0.46f
           0.64f
           0.68f
           0.62f
           0.56f
           0.52f
           0.48f
           0.45f
           0.42f
           0.38f
           0.30f
           0.24f |]
    | Broadcast ->
        [| 0.22f
           0.42f
           0.50f
           0.48f
           0.52f
           0.62f
           0.70f
           0.72f
           0.66f
           0.58f
           0.50f
           0.42f |]
    | ClubSub ->
        [| 0.58f
           0.80f
           0.76f
           0.56f
           0.44f
           0.46f
           0.50f
           0.54f
           0.62f
           0.66f
           0.60f
           0.54f |]

let private spectrumBars preset =
    let baseBars =
        [| 0.48f
           0.62f
           0.78f
           0.84f
           0.74f
           0.66f
           0.58f
           0.52f
           0.48f
           0.55f
           0.60f
           0.54f
           0.46f
           0.42f
           0.49f
           0.56f
           0.63f
           0.59f
           0.52f
           0.47f
           0.51f
           0.58f
           0.64f
           0.60f
           0.53f
           0.48f
           0.44f
           0.49f
           0.54f
           0.46f
           0.40f
           0.36f
           0.32f
           0.29f
           0.25f
           0.22f
           0.19f
           0.16f
           0.14f
           0.11f |]

    match preset with
    | ClubSub -> baseBars |> Array.mapi (fun i v -> if i < 8 then min 0.94f (v * 1.15f) else v)
    | WarmVinyl -> baseBars |> Array.mapi (fun i v -> if i > 26 then v * 0.72f else v)
    | _ -> baseBars

let private eqDisplay (model: Model) (theme: Theme) =
    let curve = eqCurve model.Preset
    let bars = spectrumBars model.Preset
    let cyan = Color.rgb 56uy 189uy 248uy
    let amber = theme.Accent.Primary

    Drawing.create [ widthFill; height 196f ] (fun ctx ->
        let b = ctx.Bounds
        let padL = 36f
        let padR = 14f
        let padT = 14f
        let padB = 26f
        let w = max 10f (b.Width - padL - padR)
        let h = max 10f (b.Height - padT - padB)
        let x0 = b.X + padL
        let y0 = b.Y + padT

        ctx.Canvas.DrawRoundedRect(
            { X = x0
              Y = y0
              Width = w
              Height = h },
            8f,
            Some { Color = Color.rgb 13uy 15uy 20uy },
            Some
                { Width = 1f
                  Color = withAlpha 90uy theme.Border.Default }
        )

        let gridCol = withAlpha 45uy theme.Border.Default

        let labelStyle =
            { toTextStyle theme.Typography.Caption with
                FontFamily = theme.Typography.MonoFamily
                Size = 10f
                Color = theme.Text.Muted.Color }

        let dbLabels = [| "+12"; "+6"; "0 dB"; "-6"; "-12" |]

        for i in 0..4 do
            let y = y0 + h * (float32 i / 4f)

            let col =
                if i = 2 then
                    withAlpha 95uy theme.Border.Default
                else
                    gridCol

            ctx.Canvas.DrawLine({ X = x0 + 1f; Y = y }, { X = x0 + w - 1f; Y = y }, { Width = 1f; Color = col })
            ctx.Canvas.DrawText(dbLabels.[i], { X = b.X + 2f; Y = y - 6f }, labelStyle)

        let freqLabels = [| "30Hz"; "80Hz"; "250Hz"; "1kHz"; "3.2kHz"; "10kHz"; "20kHz" |]

        for i in 0 .. freqLabels.Length - 1 do
            let x = x0 + w * (float32 i / float32 (freqLabels.Length - 1))

            if i > 0 && i < freqLabels.Length - 1 then
                ctx.Canvas.DrawLine(
                    { X = x; Y = y0 + 1f },
                    { X = x; Y = y0 + h - 1f },
                    { Width = 1f; Color = gridCol }
                )

            let m = ctx.Canvas.MeasureText(freqLabels.[i], labelStyle)
            let tx = max x0 (min (x0 + w - m.Width) (x - m.Width * 0.5f))
            ctx.Canvas.DrawText(freqLabels.[i], { X = tx; Y = y0 + h + 7f }, labelStyle)

        let barGap = 3f

        let barW =
            max 2f ((w - 16f - barGap * float32 (bars.Length - 1)) / float32 bars.Length)

        for i in 0 .. bars.Length - 1 do
            let bh = bars.[i] * (h - 14f)
            let bx = x0 + 8f + float32 i * (barW + barGap)
            let by = y0 + h - 2f - bh
            let barCol = if i < 10 then withAlpha 72uy amber else withAlpha 68uy cyan

            ctx.Canvas.DrawRoundedRect(
                { X = bx
                  Y = by
                  Width = barW
                  Height = bh },
                2f,
                Some { Color = barCol },
                None
            )

        let stepX = w / float32 (curve.Length - 1)

        let pt i =
            { X = x0 + float32 i * stepX
              Y = y0 + h - curve.[i] * h }

        let fill = PathBuilder()
        let p0 = pt 0
        fill.MoveTo(x0, y0 + h * 0.5f)
        fill.LineTo(p0)

        for i in 1 .. curve.Length - 1 do
            let prev = pt (i - 1)
            let curr = pt i
            let midX = (prev.X + curr.X) * 0.5f
            fill.CubicTo(midX, prev.Y, midX, curr.Y, curr.X, curr.Y)

        fill.LineTo(x0 + w, y0 + h * 0.5f)
        fill.Close()
        ctx.Canvas.DrawPath(fill.Build(), Some { Color = withAlpha 42uy amber }, None)

        let stroke = PathBuilder()
        stroke.MoveTo(p0)

        for i in 1 .. curve.Length - 1 do
            let prev = pt (i - 1)
            let curr = pt i
            let midX = (prev.X + curr.X) * 0.5f
            stroke.CubicTo(midX, prev.Y, midX, curr.Y, curr.X, curr.Y)

        CanvasPaths.drawPathStroked
            ctx.Canvas
            (stroke.Build())
            None
            { Width = 2.5f; Color = amber }
            PathStrokeOptions.Default

        let nodeIndices = [| 1; 3; 5; 8; 10 |]

        let nodeColors =
            [| amber
               cyan
               Color.rgb 168uy 85uy 247uy
               theme.Success
               Color.rgb 244uy 63uy 94uy |]

        for n in 0 .. nodeIndices.Length - 1 do
            let np = pt nodeIndices.[n]
            let col = nodeColors.[n]
            ctx.Canvas.DrawPath(Path.Circle(np, 9f), Some { Color = withAlpha 48uy col }, None)
            ctx.Canvas.DrawPath(Path.Circle(np, 5.5f), Some { Color = col }, None)
            ctx.Canvas.DrawPath(Path.Circle(np, 2.2f), Some { Color = Color.rgb 13uy 15uy 20uy }, None))

let private verticalFaderAndMeter (ch: ChannelStrip) (theme: Theme) =
    Drawing.create [ widthFill; height 196f ] (fun ctx ->
        let b = ctx.Bounds
        let trackX = b.X + b.Width * 0.30f
        let trackY = b.Y + 10f
        let trackH = b.Height - 20f

        for tick in 0..5 do
            let ty = trackY + trackH * (float32 tick / 5f)

            ctx.Canvas.DrawLine(
                { X = trackX - 18f; Y = ty },
                { X = trackX - 10f; Y = ty },
                { Width = 1f
                  Color = withAlpha 90uy theme.Border.Default }
            )

        ctx.Canvas.DrawRoundedRect(
            { X = trackX - 3f
              Y = trackY
              Width = 6f
              Height = trackH },
            3f,
            Some { Color = Color.rgb 12uy 14uy 18uy },
            Some
                { Width = 1f
                  Color = withAlpha 90uy theme.Border.Default }
        )

        let knobY = trackY + (1f - ch.Fader) * (trackH - 22f)
        let activeH = max 0f (trackY + trackH - (knobY + 11f))

        ctx.Canvas.DrawRoundedRect(
            { X = trackX - 2f
              Y = knobY + 11f
              Width = 4f
              Height = activeH },
            2f,
            Some { Color = if ch.Muted then theme.Border.Default else ch.Accent },
            None
        )

        let knobRect =
            { X = trackX - 14f
              Y = knobY
              Width = 28f
              Height = 22f }

        ctx.Canvas.DrawRoundedRect(
            knobRect,
            5f,
            Some { Color = Color.rgb 42uy 46uy 54uy },
            Some
                { Width = 1f
                  Color = withAlpha 170uy ch.Accent }
        )

        ctx.Canvas.DrawLine(
            { X = knobRect.X + 5f
              Y = knobRect.Y + 11f },
            { X = knobRect.X + knobRect.Width - 5f
              Y = knobRect.Y + 11f },
            { Width = 2f
              Color = if ch.Muted then theme.Text.Muted.Color else ch.Accent }
        )

        let meterX = b.X + b.Width * 0.62f
        let segCount = 22
        let segGap = 2f
        let segH = (trackH - segGap * float32 (segCount - 1)) / float32 segCount
        let barW = 9f

        let drawMeterColumn colX level peak =
            let lit =
                if ch.Muted then
                    0
                else
                    int (MathF.Round(level * float32 segCount))

            let peakIdx =
                if ch.Muted then
                    -1
                else
                    min (segCount - 1) (int (peak * float32 segCount))

            for idx in 0 .. segCount - 1 do
                let frac = float32 (idx + 1) / float32 segCount
                let sy = trackY + trackH - float32 (idx + 1) * segH - float32 idx * segGap

                let segColor =
                    if idx < lit || idx = peakIdx then
                        if frac >= 0.88f then theme.Danger
                        elif frac >= 0.72f then theme.Warning
                        else theme.Success
                    else
                        withAlpha 45uy theme.Border.Default

                ctx.Canvas.DrawRoundedRect(
                    { X = colX
                      Y = sy
                      Width = barW
                      Height = segH },
                    1.5f,
                    Some { Color = segColor },
                    None
                )

        drawMeterColumn meterX ch.LevelL ch.PeakL
        drawMeterColumn (meterX + barW + 4f) ch.LevelR ch.PeakR)

let private faderDbText (fader: float32) (muted: bool) =
    if muted then
        "MUTE"
    else
        let db = (fader - 0.84f) * 36f
        sprintf "%+.1f dB" db

let private presetPill label active onSelect =
    hstack
        [ paddingHorizontal 11f
          paddingVertical 5f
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
              [ fontSize 11.5f
                bold
                themed (fun t ->
                    [ foreground (
                          if active then
                              t.Text.OnAccent.Color
                          else
                              t.Text.Secondary.Color
                      ) ]) ] ]

let private tactileBtn label active activeColor onClickMsg =
    hstack
        [ grow 1f
          height 26f
          cornerRadius 6f
          justify Justify.Center
          align Align.Center
          cursor Fenix.Platform.Cursor.Hand
          onClick onClickMsg
          themed (fun t ->
              if active then
                  [ background { Color = activeColor } ]
              else
                  [ background { Color = t.SurfaceRaised }
                    border { Width = 1f; Color = t.Border.Default } ]) ]
        [ text
              label
              [ fontSize 11f
                mono
                bold
                themed (fun t -> [ foreground (if active then Color.White else t.Text.Muted.Color) ]) ] ]

let private rackCard (props: Prop list) (children: Element list) =
    vstack
        ([ gap 12f
           padding 16f
           cornerRadius 12f
           themed (fun t ->
               [ background { Color = t.Surface }
                 border { Width = 1f; Color = t.Border.Default } ]) ]
         @ props)
        children

let private sliderRow theme label valueText value onChange =
    vstack
        [ widthFill; gap 5f ]
        [ hstack
              [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
              [ text label [ fontSize 12f; textColor _.Secondary ]
                text valueText [ fontSize 11.5f; mono; bold; textColor _.Primary ] ]
          Slider.create value 0f 1f [ widthFill; height 18f ] onChange ]

let view model dispatch =
    let theme = Themes.dark

    let transportBar =
        hstack
            [ widthFill
              height 64f
              paddingHorizontal 20f
              gap 16f
              justify Justify.SpaceBetween
              align Align.Center
              shrink 0f
              themed (fun t ->
                  [ background { Color = t.Surface }
                    borderBottom { Width = 1f; Color = t.Border.Default } ]) ]
            [ hstack
                  [ gap 12f; align Align.Center ]
                  [ hstack
                        [ width 36f
                          height 36f
                          cornerRadius 9f
                          justify Justify.Center
                          align Align.Center
                          background { Color = theme.Accent.Primary } ]
                        [ Icon.view Icons.speaker [ width 19f; height 19f; foreground theme.Text.OnAccent.Color ] ]
                    vstack
                        [ gap 1f ]
                        [ text "Fenix StudioRack" [ fontSize 16f; bold; textColor _.Primary ]
                          text "64-bit WebGPU DSP Console" [ fontSize 11f; textColor _.Muted ] ] ]
              hstack
                  [ gap 8f; align Align.Center ]
                  [ Button.create
                        ButtonVariant.Secondary
                        (Some Icons.play)
                        (if model.Playing then "Playing" else "Play")
                        [ height 34f
                          onClick (fun () -> dispatch TogglePlay)
                          if model.Playing then
                              background { Color = Color.rgb 22uy 163uy 74uy }
                              foreground Color.White ]
                    Button.create
                        ButtonVariant.Secondary
                        (Some Icons.stop)
                        "Stop"
                        [ height 34f; onClick (fun () -> dispatch StopTransport) ]
                    Button.create
                        ButtonVariant.Secondary
                        (Some Icons.record)
                        "Rec"
                        [ height 34f
                          onClick (fun () -> dispatch ToggleRecord)
                          background
                              { Color =
                                  if model.Recording then
                                      theme.Danger
                                  else
                                      withAlpha 45uy theme.Danger }
                          foreground Color.White ] ]
              hstack
                  [ gap 18f
                    paddingHorizontal 16f
                    paddingVertical 8f
                    cornerRadius 8f
                    align Align.Center
                    background { Color = Color.rgb 12uy 14uy 18uy }
                    border
                        { Width = 1f
                          Color = theme.Border.Default } ]
                  [ vstack
                        [ gap 1f ]
                        [ text "TIMECODE" [ fontSize 9.5f; mono; textColor _.Muted ]
                          text "00:02:14.08" [ fontSize 16f; mono; bold; foreground theme.Accent.Primary ] ]
                    vstack
                        [ gap 1f ]
                        [ text "TEMPO" [ fontSize 9.5f; mono; textColor _.Muted ]
                          text (sprintf "%.1f BPM" model.Bpm) [ fontSize 16f; mono; bold; textColor _.Primary ] ]
                    vstack
                        [ gap 1f ]
                        [ text "ENGINE" [ fontSize 9.5f; mono; textColor _.Muted ]
                          text "48 kHz · 64 smp · 1.3 ms" [ fontSize 12.5f; mono; foreground theme.Success ] ] ]
              vstack
                  [ width 196f; gap 5f ]
                  [ hstack
                        [ widthFill; justify Justify.SpaceBetween ]
                        [ text "MASTER OUT" [ fontSize 10f; mono; bold; textColor _.Muted ]
                          text "-0.3 dBTP" [ fontSize 10f; mono; foreground theme.Success ] ]
                    LevelMeter.createWith
                        { LevelMeterStyle.Default with
                            Segments = 26
                            SegmentGap = 2f }
                        0.84f
                        (Some 0.94f)
                        [ widthFill; height 7f ]
                    LevelMeter.createWith
                        { LevelMeterStyle.Default with
                            Segments = 26
                            SegmentGap = 2f }
                        0.81f
                        (Some 0.91f)
                        [ widthFill; height 7f ] ] ]

    let eqCard =
        rackCard
            [ grow 1.85f; shrink 1f ]
            [ hstack
                  [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
                  [ vstack
                        [ gap 2f ]
                        [ text "Parametric 5-Band EQ & FFT Analyzer" [ typography _.Heading ]
                          text
                              "Zero-latency linear phase · 40-band real-time spectrum"
                              [ typography _.Caption; textColor _.Muted ] ]
                    hstack
                        [ gap 6f ]
                        [ presetPill "Master Punch" (model.Preset = MasterPunch) (fun () ->
                              dispatch (SelectPreset MasterPunch))
                          presetPill "Warm Vinyl" (model.Preset = WarmVinyl) (fun () ->
                              dispatch (SelectPreset WarmVinyl))
                          presetPill "Broadcast" (model.Preset = Broadcast) (fun () ->
                              dispatch (SelectPreset Broadcast))
                          presetPill "Club Sub" (model.Preset = ClubSub) (fun () -> dispatch (SelectPreset ClubSub)) ] ]
              eqDisplay model theme
              hstack
                  [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
                  [ hstack
                        [ gap 14f ]
                        [ text "B1  65 Hz +2.4 dB" [ fontSize 11f; mono; foreground theme.Accent.Primary ]
                          text "B2  240 Hz -1.2 dB" [ fontSize 11f; mono; foreground (Color.rgb 56uy 189uy 248uy) ]
                          text "B3  1.4 kHz +0.8 dB" [ fontSize 11f; mono; foreground (Color.rgb 168uy 85uy 247uy) ]
                          text "B4  6.8 kHz +3.1 dB" [ fontSize 11f; mono; foreground theme.Success ] ]
                    text "Slope 24 dB/oct" [ fontSize 11f; mono; textColor _.Muted ] ] ]

    let masteringCard =
        rackCard
            [ width 412f; shrink 0f; justify Justify.SpaceBetween ]
            [ hstack
                  [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
                  [ text "Mastering Bus Chain" [ typography _.Heading ]
                    text "ACTIVE" [ fontSize 10.5f; mono; bold; foreground theme.Success ] ]
              hstack
                  [ widthFill; gap 14f ]
                  [ vstack
                        [ grow 1f; gap 8f ]
                        [ Toggle.create model.AnalogWarmth "Analog warmth" [] (ToggleWarmth >> dispatch)
                          Toggle.create model.TapeSat "Tape saturation" [] (ToggleTape >> dispatch) ]
                    vstack
                        [ grow 1f; gap 8f ]
                        [ Toggle.create model.Limiter "True-peak limiter" [] (ToggleLimiter >> dispatch)
                          Toggle.create model.SubMono "Mono < 90 Hz" [] (ToggleSubMono >> dispatch) ] ]
              vstack
                  [ widthFill; gap 10f ]
                  [ sliderRow
                        theme
                        "Harmonic Drive"
                        (sprintf "%.0f%%" (model.Drive * 100f))
                        model.Drive
                        (SetDrive >> dispatch)
                    sliderRow
                        theme
                        "Air Shelf (12 kHz)"
                        (sprintf "+%.1f dB" (model.AirShelf * 6f))
                        model.AirShelf
                        (SetAir >> dispatch)
                    sliderRow
                        theme
                        "Stereo Width"
                        (sprintf "%.0f%%" (model.Width * 160f))
                        model.Width
                        (SetWidth >> dispatch)
                    sliderRow
                        theme
                        "Limiter Ceiling"
                        (sprintf "%.1f dB" ((model.Ceiling - 1f) * 3f - 0.1f))
                        model.Ceiling
                        (SetCeiling >> dispatch) ]
              hstack
                  [ widthFill
                    paddingHorizontal 12f
                    paddingVertical 8f
                    cornerRadius 8f
                    justify Justify.SpaceBetween
                    background { Color = Color.rgb 12uy 14uy 18uy }
                    border
                        { Width = 1f
                          Color = theme.Border.Default } ]
                  [ vstack
                        [ gap 1f ]
                        [ text "INTEGRATED" [ fontSize 9.5f; mono; textColor _.Muted ]
                          text "-9.4 LUFS" [ fontSize 13f; mono; bold; textColor _.Primary ] ]
                    vstack
                        [ gap 1f ]
                        [ text "TRUE PEAK" [ fontSize 9.5f; mono; textColor _.Muted ]
                          text "-0.3 dBTP" [ fontSize 13f; mono; bold; foreground theme.Success ] ]
                    vstack
                        [ gap 1f ]
                        [ text "DYNAMICS" [ fontSize 9.5f; mono; textColor _.Muted ]
                          text "DR 8.2" [ fontSize 13f; mono; bold; foreground theme.Accent.Primary ] ] ] ]

    let channelCard (ch: ChannelStrip) =
        vstack
            [ grow 1f
              shrink 1f
              padding 12f
              gap 10f
              cornerRadius 12f
              background
                  { Color =
                      if ch.Id = 8 then
                          Color.rgb 28uy 24uy 22uy
                      else
                          theme.Surface }
              border
                  { Width = 1f
                    Color =
                      if ch.Id = 8 then
                          withAlpha 140uy ch.Accent
                      else
                          theme.Border.Default } ]
            [ hstack [ widthFill; height 4f; cornerRadius 999f; background { Color = ch.Accent } ] []
              vstack
                  [ widthFill; gap 1f ]
                  [ hstack
                        [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
                        [ text ch.Name [ fontSize 13f; bold; textColor _.Primary ]
                          text ch.Tag [ fontSize 10f; mono; textColor _.Muted ] ]
                    text
                        (faderDbText ch.Fader ch.Muted)
                        [ fontSize 11.5f
                          mono
                          foreground (if ch.Muted then theme.Danger else ch.Accent) ] ]
              verticalFaderAndMeter ch theme
              hstack
                  [ widthFill; gap 6f ]
                  [ tactileBtn "M" ch.Muted theme.Danger (fun () -> dispatch (ToggleMute ch.Id))
                    tactileBtn "S" ch.Solo theme.Warning (fun () -> dispatch (ToggleSolo ch.Id)) ] ]

    let mixerSection =
        vstack
            [ widthFill; grow 1f; gap 10f ]
            [ hstack
                  [ widthFill
                    height 24f
                    shrink 0f
                    justify Justify.SpaceBetween
                    align Align.Center ]
                  [ text "8-Channel Console" [ typography _.Heading ]
                    text
                        "32-bit float internal summing · Interactive M/S & presets"
                        [ fontSize 11f; mono; textColor _.Muted ] ]
              hstack [ widthFill; grow 1f; gap 12f ] [ for ch in model.Channels -> channelCard ch ] ]

    vstack
        [ widthFill; heightFill; background { Color = theme.Background } ]
        [ transportBar
          vstack
              [ widthFill; grow 1f; padding 18f; gap 14f ]
              [ hstack [ widthFill; gap 16f; shrink 0f ] [ eqCard; masteringCard ]
                mixerSection ] ]

[<EntryPoint>]
let main _ =
    Program.mkProgram init update view
    |> App.create "Fenix StudioRack — Pro Audio Console"
    |> App.withSize 1440f 900f
    |> App.withTheme (fun _ -> Themes.dark)
    |> App.withScenes [ Scene.ofModel "audiorack-dark" (fst (init ())) ]
    |> App.run
