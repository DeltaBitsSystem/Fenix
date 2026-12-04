namespace Fenix.Desktop

open System
open System.IO
open Fenix.Core
open Fenix.Dsl
open Fenix.Elmish
open Fenix.Layout
open Fenix.Render
open Fenix.Render.WebGPU

type SnapshotImage =
    { PixelWidth: int
      PixelHeight: int
      Rgba: byte[]
      Semantics: SemanticNode }

type SnapshotDiff =
    { ChangedPixels: int
      TotalPixels: int
      MaxChannelDelta: int
      SizeMatches: bool }

    member this.ChangedRatio =
        if this.TotalPixels = 0 then
            0.0
        else
            float this.ChangedPixels / float this.TotalPixels

/// Renders an element tree offscreen on the GPU, without a window. The
/// result is the same pipeline the window uses (measure, layout, paint), at
/// `scale` device pixels per logical pixel.
module Snapshot =
    let prepare (theme: Theme) (element: Element) =
        element
        |> ElementTree.injectTheme theme
        |> ControlState.resolve (ControlStateStore())

    let render (size: Size) (scale: float32) (theme: Theme) (element: Element) : SnapshotImage =
        let element = prepare theme element
        let mutable layout = None

        let width, height, pixels =
            CanvasCapture.renderPixels (int size.Width) (int size.Height) scale theme.Background (fun canvas ->
                let measure text style = canvas.MeasureText(text, style)
                let result = ToLayout.toLayoutNode measure element |> LayoutCompute.compute size
                layout <- Some result
                Paint.paint measure canvas element result)

        { PixelWidth = width
          PixelHeight = height
          Rgba = pixels
          Semantics = SemanticTree.build element layout.Value }

    let writePng (path: string) (image: SnapshotImage) =
        CanvasCapture.writePixels path image.PixelWidth image.PixelHeight image.Rgba

    let writeSemantics (path: string) (image: SnapshotImage) =
        File.WriteAllText(path, SemanticTree.toJson image.Semantics)

    /// Compares two RGBA8 images. A pixel counts as changed when any channel
    /// differs by more than `tolerance` (0-255), which absorbs GPU rounding.
    let compare (tolerance: int) (expected: ImageData) (actual: ImageData) =
        if expected.Width <> actual.Width || expected.Height <> actual.Height then
            { ChangedPixels = max (expected.Width * expected.Height) (actual.Width * actual.Height)
              TotalPixels = max (expected.Width * expected.Height) (actual.Width * actual.Height)
              MaxChannelDelta = 255
              SizeMatches = false },
            None
        else
            let diff = Array.zeroCreate<byte> actual.Pixels.Length
            let mutable changed = 0
            let mutable maxDelta = 0

            for pixel in 0 .. actual.Width * actual.Height - 1 do
                let offset = pixel * 4
                let mutable delta = 0

                for channel in 0..3 do
                    delta <-
                        max delta (abs (int expected.Pixels.[offset + channel] - int actual.Pixels.[offset + channel]))

                maxDelta <- max maxDelta delta

                if delta > tolerance then
                    changed <- changed + 1
                    diff.[offset] <- 255uy
                    diff.[offset + 3] <- 255uy
                else
                    let gray = byte ((int actual.Pixels.[offset] + int actual.Pixels.[offset + 1]) / 6)
                    diff.[offset] <- gray
                    diff.[offset + 1] <- gray
                    diff.[offset + 2] <- gray
                    diff.[offset + 3] <- 255uy

            { ChangedPixels = changed
              TotalPixels = actual.Width * actual.Height
              MaxChannelDelta = maxDelta
              SizeMatches = true },
            Some(
                { Width = actual.Width
                  Height = actual.Height
                  Pixels = diff }
                : ImageData
            )
