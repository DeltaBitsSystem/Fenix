namespace Fenix.IDE

open Fenix.Dsl
open Fenix.Layout
open Fenix.Render.WebGPU

module StudioCapture =
    let write path state =
        CanvasCapture.writePpm path 1440 900 Theme.canvas (fun canvas ->
            let element = IdeView.view state ignore
            let measure text style = canvas.MeasureText(text, style)

            let layout =
                ToLayout.toLayoutNode measure element
                |> LayoutCompute.compute { Width = 1440f; Height = 900f }

            Paint.paint measure canvas element layout)
