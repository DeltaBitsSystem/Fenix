module Fenix.Render.Pdf.Tests.PdfTests

open System
open System.IO
open System.IO.Compression
open System.Numerics
open System.Text
open System.Text.RegularExpressions
open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Render.Pdf

let private rect x y width height : Rect =
    { X = x
      Y = y
      Width = width
      Height = height }

let private style: TextStyle =
    { FontFamily = "Inter"
      Size = 14f
      Color = Color.Black
      Bold = false
      Italic = false }

/// A page with one of everything a canvas can do.
let private everything (canvas: ICanvas) =
    let red, blue = Color.rgb 200uy 40uy 40uy, Color.rgb 40uy 90uy 200uy
    canvas.Clear Color.White
    canvas.DrawText("Año nuevo: 1.234,50 €", { X = 40f; Y = 60f }, { style with Size = 24f; Bold = true })

    canvas.DrawText(
        "cursiva",
        { X = 40f; Y = 90f },
        { style with
            Italic = true
            Color = blue }
    )

    canvas.DrawRect(rect 40f 110f 100f 40f, Some { Color = red }, Some { Width = 2f; Color = blue })
    canvas.DrawRoundedRect(rect 160f 110f 100f 40f, 12f, Some { Color = { blue with A = 90uy } }, None)
    canvas.DrawLine({ X = 40f; Y = 170f }, { X = 260f; Y = 170f }, { Width = 1f; Color = red })

    let slice =
        Path.Create(
            NonZero,
            [ PathCommand.MoveTo { X = 340f; Y = 130f }
              PathCommand.ArcTo({ X = 340f; Y = 130f }, 40f, 40f, 0f, 4f)
              PathCommand.Close ]
        )

    canvas.DrawPath(slice, Some { Color = red }, Some { Width = 1f; Color = Color.Black })

    let fade =
        { Direction = GradientDirection.ToRight
          Stops =
            [| { Color = red; Offset = 0f }
               { Color = Color.White; Offset = 0.5f }
               { Color = blue; Offset = 1f } |] }

    canvas.DrawRoundedRectGradient(rect 40f 190f 220f 40f, 8f, fade, None)
    canvas.PushClip(rect 40f 250f 60f 20f)
    canvas.DrawText("recortado a la mitad", { X = 40f; Y = 266f }, style)
    canvas.PopClip()
    canvas.PushTransform(Matrix3x2.CreateRotation(-0.5f, Vector2(320f, 260f)))
    canvas.DrawText("girado", { X = 300f; Y = 260f }, style)
    canvas.PopTransform()

    let pixels =
        [| for y in 0..7 do
               for x in 0..7 do
                   yield! [| byte (32 * x); byte (32 * y); 120uy; (if x = y then 60uy else 255uy) |] |]

    let image =
        ImageHandle
            { Width = 8
              Height = 8
              Pixels = pixels }

    canvas.DrawImage(image, rect 40f 290f 60f 60f)

    canvas.PushLayer
        { LayerOptions.Default with
            Opacity = 0.4f }

    canvas.DrawRect(rect 120f 290f 60f 60f, Some { Color = Color.Black }, None)
    canvas.PopLayer()

    CanvasPaths.drawPathStroked
        canvas
        (Path.Rectangle(rect 200f 290f 60f 60f))
        None
        { Width = 2f; Color = blue }
        (PathStrokeOptions.Dashed [| 6f; 4f |])

let private write title pages =
    use output = new MemoryStream()
    PdfDocument.write output title pages
    output.ToArray()

/// The contents of the streams, unpacked.
let private streams (bytes: byte[]) =
    let text = Encoding.Latin1.GetString bytes

    [ for found in Regex.Matches(text, @"/Length (\d+) >>\nstream\n") do
          use packed =
              new MemoryStream(bytes, found.Index + found.Length, int found.Groups[1].Value)

          use zip = new ZLibStream(packed, CompressionMode.Decompress)
          use reader = new StreamReader(zip, Encoding.Latin1)
          reader.ReadToEnd() ]

let private page draw = { Size = PdfPage.a4; Draw = draw }

let tests =
    testList
        "pdf"
        [ test "the table of objects points at each one" {
              let bytes = write "Título" [ page everything; page everything ]
              let text = Encoding.Latin1.GetString bytes
              let start = int (Regex.Match(text, @"startxref\n(\d+)").Groups[1].Value)
              Expect.stringStarts (text.Substring start) "xref" "The end says where the table is."

              Regex.Matches(text.Substring start, @"(\d{10}) 00000 n ")
              |> Seq.iteri (fun index entry ->
                  let place = int entry.Groups[1].Value
                  Expect.stringStarts (text.Substring place) $"{index + 1} 0 obj" "Each object is where it says.")

              Expect.stringContains text "/Count 2" "It has its pages."
          }

          test "whatever is saved is restored" {
              let drawing =
                  streams (write "" [ page everything ]) |> List.find _.Contains(" cm\n")

              let count pattern =
                  Regex.Matches(drawing, pattern, RegexOptions.Multiline).Count

              Expect.isGreaterThan (count "^q$") 3 "It saves."
              Expect.equal (count "^Q$") (count "^q$") "As many times as it restores."
          }

          test "pages share fonts and pictures" {
              let one = (write "" [ page everything ]).Length
              let ten = (write "" (List.replicate 10 (page everything))).Length
              Expect.isLessThan ten (2 * one) "Ten pages are not ten times one."
          }

          test "text can be read back" {
              let map =
                  streams (write "" [ page (fun canvas -> canvas.DrawText("ñ", { X = 0f; Y = 20f }, style)) ])
                  |> List.find _.Contains("beginbfchar")

              Expect.stringContains map "<00F1>" "The glyph goes back to its character."
          }

          test "text is measured as it is written" {
              let canvas = PdfDocument.measurer ()
              let one, two = canvas.MeasureText("0", style), canvas.MeasureText("00", style)
              Expect.floatClose Accuracy.medium (float two.Width) (2.0 * float one.Width) "Twice."
              Expect.isGreaterThan one.Height one.Baseline "It has room below the baseline."
          }

          test "a number never has an exponent" {
              Expect.isFalse
                  (streams (
                      write
                          ""
                          [ page (fun canvas ->
                                canvas.DrawRect(rect 0.0000001f 1e9f 1f 1f, Some { Color = Color.Black }, None)) ]
                   )
                   |> List.exists (fun text -> Regex.IsMatch(text, @"\dE[-+]?\d")))
                  "PDF does not have them."
          } ]

/// For looking at it: `dotnet run --project tests/Fenix.Render.Pdf.Tests -- --write page.pdf`.
let sample path =
    File.WriteAllBytes(
        path,
        write
            "Fenix · PDF"
            [ page everything
              { Size = PdfPage.landscape PdfPage.a4
                Draw = everything } ]
    )
