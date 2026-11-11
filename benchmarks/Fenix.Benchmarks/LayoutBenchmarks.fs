namespace LayoutBenchmarks

open BenchmarkDotNet.Attributes
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

[<MemoryDiagnoser>]
type LayoutBench() =

    let titleText: TextStyle =
        { FontFamily = "Arial"
          Size = 28f
          Color = Color.rgb 255uy 255uy 255uy
          Bold = true
          Italic = false }

    let countText: TextStyle =
        { FontFamily = "Arial"
          Size = 48f
          Color = Color.rgb 255uy 255uy 255uy
          Bold = true
          Italic = false }

    let btnText: TextStyle =
        { FontFamily = "Arial"
          Size = 24f
          Color = Color.rgb 255uy 255uy 255uy
          Bold = true
          Italic = false }

    let btnFill = { Color = Color.rgb 59uy 130uy 246uy }
    let btnFillNeg = { Color = Color.rgb 220uy 50uy 50uy }

    let fakeMeasureText (_txt: string) (ts: TextStyle) : TextMetrics =
        { Width = ts.Size * float32 _txt.Length * 0.6f
          Height = ts.Size * 1.2f
          Baseline = ts.Size * 0.8f }

    let buildCounterTree () =
        vstack
            [ gap 16f; padding 32f; width 400f; height 300f ]
            [ text "Fenix Counter" [ textStyle titleText; justify Justify.Center ]
              text "0" [ textStyle countText; justify Justify.Center ]
              hstack
                  [ gap 16f; justify Justify.Center ]
                  [ button
                        "-"
                        [ textStyle btnText
                          background btnFillNeg
                          cornerRadius 8f
                          width 80f
                          height 48f
                          onClick (fun () -> ()) ]
                    button
                        "+"
                        [ textStyle btnText
                          background btnFill
                          cornerRadius 8f
                          width 80f
                          height 48f
                          onClick (fun () -> ()) ] ] ]

    let prebuiltElement = buildCounterTree ()
    let prebuiltLayoutNode = ToLayout.toLayoutNode fakeMeasureText prebuiltElement
    let availableSize = { Width = 800f; Height = 600f }

    [<Benchmark>]
    [<BenchmarkCategory("DSL")>]
    member _.BuildTree() = buildCounterTree () |> ignore

    [<Benchmark>]
    [<BenchmarkCategory("DSL")>]
    member _.BuildTree10x() =
        for _ in 1..10 do
            buildCounterTree () |> ignore

    [<Benchmark>]
    [<BenchmarkCategory("ToLayout")>]
    member _.ToLayout_Simple() =
        ToLayout.toLayoutNode fakeMeasureText prebuiltElement |> ignore

    [<Benchmark>]
    [<BenchmarkCategory("LayoutCompute")>]
    member _.LayoutCompute_Simple() =
        LayoutCompute.compute availableSize prebuiltLayoutNode |> ignore

    [<Benchmark>]
    [<BenchmarkCategory("LayoutCompute")>]
    member _.LayoutCompute_Complete() =
        let node = ToLayout.toLayoutNode fakeMeasureText prebuiltElement
        LayoutCompute.compute availableSize node |> ignore

    [<Benchmark>]
    [<BenchmarkCategory("HitTest")>]
    member _.HitTest_Miss() =
        let result = LayoutCompute.compute availableSize prebuiltLayoutNode
        HitTest.findTarget prebuiltElement result { X = 999f; Y = 999f } |> ignore

    [<Benchmark>]
    [<BenchmarkCategory("HitTest")>]
    member _.HitTest_Hit() =
        let result = LayoutCompute.compute availableSize prebuiltLayoutNode
        HitTest.findTarget prebuiltElement result { X = 200f; Y = 250f } |> ignore

    [<Benchmark>]
    [<BenchmarkCategory("Paint")>]
    member _.Paint_Full() =
        let result = LayoutCompute.compute availableSize prebuiltLayoutNode
        let canvas = FakeCanvas() :> ICanvas
        Paint.paint fakeMeasureText canvas prebuiltElement result

and FakeCanvas() =
    interface ICanvas with
        member _.Clear(_) = ()
        member _.DrawRect(_, _, _) = ()
        member _.DrawRoundedRect(_, _, _, _) = ()
        member _.DrawLine(_, _, _) = ()
        member _.DrawText(_, _, _) = ()

        member _.MeasureText(_, _) =
            { Width = 100f
              Height = 24f
              Baseline = 19f }

        member _.DrawImage(_, _) = ()
        member _.PushClip(_) = ()
        member _.PopClip() = ()
        member _.PushTransform(_) = ()
        member _.PopTransform() = ()
        member _.Save() = 0
        member _.RestoreTo(_) = ()
        member _.DrawRectGradient(_, _, _) = ()
        member _.DrawRoundedRectGradient(_, _, _, _) = ()
        member _.DrawRectShadow(_, _, _, _) = ()
        member _.DrawRoundedRectShadow(_, _, _, _, _) = ()
        member _.DrawPath(_, _, _) = ()
        member _.PushLayer _ = ()
        member _.PopLayer() = ()
        member _.DrawImage(_, _, _) = ()
