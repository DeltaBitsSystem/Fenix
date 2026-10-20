namespace Fenix.Elmish

open System
open System.Diagnostics
open Fenix.Core
open Fenix.Render

type DebugOverlayConfig =
    { Enabled: bool
      ShowFps: bool
      ShowFrameCount: bool
      ShowLayoutTiming: bool
      ShowElementCount: bool
      Position: DebugOverlayPosition
      BackgroundColor: Color
      TextColor: Color }

and DebugOverlayPosition =
    | TopLeft
    | TopRight
    | BottomLeft
    | BottomRight

module DebugOverlayConfig =
    let defaults =
        { Enabled = false
          ShowFps = true
          ShowFrameCount = true
          ShowLayoutTiming = true
          ShowElementCount = true
          Position = TopLeft
          BackgroundColor = Color.rgba 0uy 0uy 0uy 180uy
          TextColor = Color.rgb 0uy 255uy 0uy }

type DebugOverlayState =
    { mutable frameCount: int64
      mutable lastFpsTime: Stopwatch
      mutable fpsFrameCount: int
      mutable currentFps: float
      mutable lastLayoutMs: float
      mutable elementCount: int }

module DebugOverlayState =
    let create () =
        { frameCount = 0L
          lastFpsTime = Stopwatch.StartNew()
          fpsFrameCount = 0
          currentFps = 0.0
          lastLayoutMs = 0.0
          elementCount = 0 }

module DebugOverlay =

    let rec private countNodes (result: LayoutResult) : int =
        let mutable count = 1

        for child in result.Children do
            count <- count + countNodes child

        count

    let private textStyle =
        { FontFamily = "Consolas, Courier New, monospace"
          Size = 12f
          Color = Color.rgb 0uy 255uy 0uy
          Bold = false
          Italic = false }

    let update (state: DebugOverlayState) (layoutMs: float) (result: LayoutResult) =
        state.frameCount <- state.frameCount + 1L
        state.fpsFrameCount <- state.fpsFrameCount + 1
        state.lastLayoutMs <- layoutMs
        state.elementCount <- countNodes result
        let elapsed = state.lastFpsTime.Elapsed

        if elapsed.TotalSeconds >= 1.0 then
            state.currentFps <- float state.fpsFrameCount / elapsed.TotalSeconds
            state.fpsFrameCount <- 0
            state.lastFpsTime.Restart()

    let render (canvas: ICanvas) (config: DebugOverlayConfig) (state: DebugOverlayState) (windowSize: Size) =
        if not config.Enabled then
            ()
        else
            let lines = ResizeArray<string>()

            if config.ShowFps then
                lines.Add(sprintf "FPS: %.0f" state.currentFps)

            if config.ShowFrameCount then
                lines.Add(sprintf "Frame: %d" state.frameCount)

            if config.ShowLayoutTiming then
                lines.Add(sprintf "Layout: %.1fms" state.lastLayoutMs)

            if config.ShowElementCount then
                lines.Add(sprintf "Elements: %d" state.elementCount)

            if lines.Count = 0 then
                ()
            else

                let lineHeight = 16f
                let padding = 8f
                let panelWidth = 200f
                let panelHeight = float32 lines.Count * lineHeight + padding * 2f

                let panelX, panelY =
                    match config.Position with
                    | TopLeft -> 0f, 0f
                    | TopRight -> windowSize.Width - panelWidth, 0f
                    | BottomLeft -> 0f, windowSize.Height - panelHeight
                    | BottomRight -> windowSize.Width - panelWidth, windowSize.Height - panelHeight

                let panelRect =
                    { X = panelX
                      Y = panelY
                      Width = panelWidth
                      Height = panelHeight }

                canvas.DrawRoundedRect(panelRect, 4f, Some { Color = config.BackgroundColor }, None)

                let ts =
                    { textStyle with
                        Color = config.TextColor }

                for i = 0 to lines.Count - 1 do
                    let y = panelY + padding + float32 i * lineHeight
                    canvas.DrawText(lines.[i], { X = panelX + padding; Y = y }, ts)
