namespace Fenix.IDE

open Fenix.Dsl
open Fenix.Elmish
open Fenix.Layout
open Fenix.Render.WebGPU

module StudioCapture =
    let private approximateMeasure (text: string) (style: Fenix.Core.TextStyle) : Fenix.Core.TextMetrics =
        { Width = float32 text.Length * style.Size * 0.6f
          Height = style.Size
          Baseline = style.Size * 0.8f }

    let semanticTree state : SemanticNode =
        let element =
            IdeView.view state ignore
            |> Render.injectTheme state.Theme
            |> ControlState.resolve (ControlStateStore())

        let layout =
            ToLayout.toLayoutNode approximateMeasure element
            |> LayoutCompute.compute { Width = 1440f; Height = 900f }

        SemanticTree.build element layout

    let semanticsJson state =
        SemanticTree.toJson (semanticTree state)

    let write path (state: IdeState) =
        CanvasCapture.writePpm path 1440 900 state.Theme.Background (fun canvas ->
            let element = IdeView.view state ignore |> Render.injectTheme state.Theme
            let measure text style = canvas.MeasureText(text, style)

            let layout =
                ToLayout.toLayoutNode measure element
                |> LayoutCompute.compute { Width = 1440f; Height = 900f }

            Paint.paint measure canvas element layout)
