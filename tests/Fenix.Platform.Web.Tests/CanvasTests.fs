module Fenix.Platform.Web.Tests.CanvasTests

open System.Numerics
open Expecto
open Fenix.Core
open Fenix.Fonts
open Fenix.Platform.Web
open Fenix.Render

let private style: TextStyle =
    { FontFamily = "Inter"
      Size = 20f
      Color = Color.Black
      Bold = false
      Italic = false }

let private rect: Rect =
    { X = 1f
      Y = 2f
      Width = 30f
      Height = 40f }

let private create measure =
    let fonts = ResizeArray<int>()
    let images = ResizeArray<int>()

    let canvas =
        WebCanvas((fun index _ -> fonts.Add index), (fun _ _ -> ()), (fun id _ -> images.Add id), measure)

    canvas.Begin(2f, { Width = 100f; Height = 100f })
    canvas, (canvas :> ICanvas), fonts, images

let private unmeasured _ _ _ = failtest "The page measured."

/// How many numbers follow each command, as `draw` in fenix.js reads them.
let private walk (numbers: float[]) =
    let sizes =
        dict
            [ 1, 6
              2, 7
              3, 6
              4, 6
              5, 0
              6, 0
              7, 4
              8, 6
              10, 0
              11, 2
              12, 2
              13, 4
              14, 6
              15, 6
              16, 0
              17, 2
              19, 1
              21, 15
              22, 7
              23, 2 ]

    let rec read at commands =
        if at >= numbers.Length then
            List.rev commands
        else
            let command = int numbers[at]

            let size =
                match command with
                | 18 -> 7 + int numbers[at + 7]
                | 24 -> 3 + 3 * int numbers[at + 3]
                | 20 -> 6 + 2 * int numbers[at + 6]
                | _ -> sizes[command]

            read (at + 1 + size) (command :: commands)

    read 1 []

let tests =
    testList
        "canvas"
        [ test "every command has the length the page expects" {
              let canvas, drawing, _, _ = create (fun _ _ _ -> 5f)

              let fill, stroke =
                  Some { Color = Color.Black }, Some { Width = 1f; Color = Color.White }

              let shadow = Shadow.Drop(0f, 2f, 8f, Color.Black)
              let gradient = LinearGradient.Vertical(Color.Black, Color.White)

              let path =
                  Path.Create(
                      EvenOdd,
                      [ PathCommand.MoveTo { X = 0f; Y = 0f }
                        PathCommand.LineTo { X = 9f; Y = 0f }
                        PathCommand.QuadraticTo({ X = 9f; Y = 9f }, { X = 0f; Y = 9f })
                        PathCommand.CubicTo({ X = 1f; Y = 1f }, { X = 2f; Y = 2f }, { X = 3f; Y = 3f })
                        PathCommand.ArcTo({ X = 5f; Y = 5f }, 2f, 3f, 0f, 1f)
                        PathCommand.Close ]
                  )

              drawing.Clear Color.White
              drawing.DrawRect(rect, fill, stroke)
              drawing.DrawRoundedRectShadow(rect, 4f, shadow, fill, stroke)
              drawing.DrawRectGradient(rect, gradient, stroke)
              drawing.DrawRoundedRectGradient(rect, 4f, gradient, None)
              drawing.DrawLine({ X = 0f; Y = 0f }, { X = 1f; Y = 1f }, stroke.Value)
              drawing.DrawText("texto", { X = 0f; Y = 0f }, style)
              drawing.PushTransform(Matrix3x2.CreateScale 2f)
              CanvasPaths.drawPathStroked drawing path fill stroke.Value (PathStrokeOptions.Dashed [| 1f; 2f |])
              CanvasPaths.drawPathGradient drawing path gradient stroke
              drawing.PopTransform()
              CanvasPaths.pushClipPath drawing path
              drawing.PopClip()

              drawing.PushLayer
                  { LayerOptions.Default with
                      Opacity = 0.5f
                      Clip = Some rect }

              drawing.PopLayer()

              let image =
                  ImageHandle
                      { Width = 1
                        Height = 1
                        Pixels = [| 0uy; 0uy; 0uy; 255uy |] }

              drawing.DrawImage(image, rect)

              CanvasGlyphs.draw
                  drawing
                  { Face = (FontLibrary.find "Inter" false false).Key
                    Size = 20f
                    Glyphs = [| 40; 41 |]
                    Places = [| { X = 0f; Y = 0f }; { X = 9.5f; Y = 0f } |]
                    Texts = [| "a"; "b" |] }
                  { X = 1f; Y = 1f }
                  Color.Black

              let commands = walk canvas.Numbers
              Expect.equal (Set.ofList commands).Count 23 "All of them appear."

              Expect.equal
                  (commands |> List.filter ((=) 5) |> List.length)
                  (commands |> List.filter ((=) 6) |> List.length)
                  "What is saved is restored."
          }

          test "restoring goes back to where it was saved, and never further" {
              let canvas, drawing, _, _ = create unmeasured
              let before = drawing.Save()
              drawing.PushClip rect
              drawing.PushClip rect
              drawing.RestoreTo before
              drawing.PopClip()
              Expect.equal (walk canvas.Numbers) [ 5; 5; 7; 5; 7; 6; 6; 6 ] "Three and three."
          }

          test "a font and a picture go to the page once" {
              let canvas, drawing, fonts, images = create unmeasured

              let image =
                  ImageHandle
                      { Width = 1
                        Height = 1
                        Pixels = [| 0uy; 0uy; 0uy; 0uy |] }

              for _ in 1..3 do
                  canvas.Begin(1f, { Width = 1f; Height = 1f })
                  drawing.DrawText("a", { X = 0f; Y = 0f }, style)
                  drawing.DrawText("a", { X = 0f; Y = 9f }, { style with FontFamily = "Arial" })
                  drawing.DrawImage(image, rect)

              Expect.equal (List.ofSeq fonts) [ 0 ] "Arial is drawn with the same one."
              Expect.equal (List.ofSeq images) [ 1 ] "The picture is the same."
              Expect.equal canvas.Texts [| "a" |] "And the text goes once a frame."
          }

          test "text is measured without the page, except for what no font has" {
              let _, drawing, _, _ = create unmeasured
              let font = BundledFonts.load (BundledFonts.defaultResource false false)
              Expect.equal (drawing.MeasureText("Total", style).Width) (font.Width("Total", 20f)) "From the font."
              let _, drawing, _, _ = create (fun _ size _ -> 2f * size)
              Expect.equal (drawing.MeasureText("漢字", style).Width) 40f "From the page."
          } ]
