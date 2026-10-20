namespace FontBenchmarks

open BenchmarkDotNet.Attributes
open SkiaSharp
open Fenix.Core
open Fenix.Render

[<MemoryDiagnoser>]
type FontBench() =

    let textStyle1 =
        { FontFamily = "Arial"
          Size = 24f
          Color = Color.rgb 255uy 255uy 255uy
          Bold = true
          Italic = false }

    let textStyle2 =
        { FontFamily = "Arial"
          Size = 48f
          Color = Color.rgb 255uy 255uy 255uy
          Bold = true
          Italic = false }

    let textStyle3 =
        { FontFamily = "Arial"
          Size = 28f
          Color = Color.rgb 255uy 255uy 255uy
          Bold = true
          Italic = false }

    let textStyle4 =
        { FontFamily = "Courier New"
          Size = 16f
          Color = Color.rgb 0uy 0uy 0uy
          Bold = false
          Italic = true }

    [<Benchmark(Baseline = true)>]
    member _.CreateFont_Single() =
        let weight = SKFontStyleWeight.Bold
        let slant = SKFontStyleSlant.Upright

        let typeface =
            SKTypeface.FromFamilyName("Arial", weight, SKFontStyleWidth.Normal, slant)

        let font = new SKFont(typeface, 24f)
        font.Dispose()

    [<Benchmark>]
    member _.CreateFont_4Unique() =
        let create ts =
            let weight =
                if ts.Bold then
                    SKFontStyleWeight.Bold
                else
                    SKFontStyleWeight.Normal

            let slant =
                if ts.Italic then
                    SKFontStyleSlant.Italic
                else
                    SKFontStyleSlant.Upright

            let typeface =
                SKTypeface.FromFamilyName(ts.FontFamily, weight, SKFontStyleWidth.Normal, slant)

            let font = new SKFont(typeface, ts.Size)
            font.Dispose()

        create textStyle1
        create textStyle2
        create textStyle3
        create textStyle4

    [<Benchmark>]
    member _.MeasureText_Single() =
        let weight = SKFontStyleWeight.Bold
        let slant = SKFontStyleSlant.Upright

        let typeface =
            SKTypeface.FromFamilyName("Arial", weight, SKFontStyleWidth.Normal, slant)

        use font = new SKFont(typeface, 24f)
        font.MeasureText("Fenix Counter") |> ignore

    [<Benchmark>]
    member _.MeasureText_4Unique() =
        let measure (ts: TextStyle) =
            let weight =
                if ts.Bold then
                    SKFontStyleWeight.Bold
                else
                    SKFontStyleWeight.Normal

            let slant =
                if ts.Italic then
                    SKFontStyleSlant.Italic
                else
                    SKFontStyleSlant.Upright

            let typeface =
                SKTypeface.FromFamilyName(ts.FontFamily, weight, SKFontStyleWidth.Normal, slant)

            use font = new SKFont(typeface, ts.Size)
            font.MeasureText("Test text") |> ignore

        measure textStyle1
        measure textStyle2
        measure textStyle3
        measure textStyle4
