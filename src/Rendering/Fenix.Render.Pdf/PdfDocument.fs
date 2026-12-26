namespace Fenix.Render.Pdf

open System
open System.IO
open System.Text
open Fenix.Core
open Fenix.Render

/// A page and how to draw it, in the units of the screen: 96 to the inch, from the top left.
type PdfPage = { Size: Size; Draw: ICanvas -> unit }

module PdfPage =
    let private millimetres (width: float32) (height: float32) : Size =
        { Width = width / 25.4f * 96f
          Height = height / 25.4f * 96f }

    let a4 = millimetres 210f 297f
    let a3 = millimetres 297f 420f
    let letter: Size = { Width = 816f; Height = 1056f }
    let legal: Size = { Width = 816f; Height = 1344f }

    let landscape (size: Size) : Size =
        { Width = size.Height
          Height = size.Width }

/// Writes what a program draws as a PDF, with the same code that draws it on screen.
/// Fonts are the bundled ones; other families use their substitute.
module PdfDocument =
    /// Points per unit: 72 to the inch against 96.
    let private scale = 0.75f

    /// Something to measure text with as pages will, for whoever lays them out.
    let measurer () : ICanvas =
        PdfCanvas(
            PdfResources(PdfFile Stream.Null),
            { X = 0f
              Y = 0f
              Width = 0f
              Height = 0f }
        )

    let write (output: Stream) (title: string) (pages: PdfPage seq) =
        let file = PdfFile output
        let resources = PdfResources file
        let tree, shared = file.Reserve(), file.Reserve()

        let ids =
            [ for page in pages do
                  let canvas =
                      PdfCanvas(
                          resources,
                          { X = 0f
                            Y = 0f
                            Width = page.Size.Width
                            Height = page.Size.Height }
                      )

                  page.Draw canvas
                  let width, height = page.Size.Width * scale, page.Size.Height * scale
                  let turned = Pdf.numbers [ scale; 0f; 0f; -scale; 0f; height ]

                  let content =
                      file.AddStream("", Encoding.ASCII.GetBytes $"{turned} cm\n{canvas.Content}")

                  file.Add(
                      $"<< /Type /Page /Parent {tree} 0 R /MediaBox [0 0 {Pdf.numbers [ width; height ]}] "
                      + $"/Resources {shared} 0 R /Contents {content} 0 R >>"
                  ) ]

        resources.WriteFonts()
        file.Write(shared, resources.Dictionary)
        let kids = String.Join(' ', ids |> List.map (fun id -> $"{id} 0 R"))
        file.Write(tree, $"<< /Type /Pages /Count {ids.Length} /Kids [{kids}] >>")
        let root = file.Add $"<< /Type /Catalog /Pages {tree} 0 R >>"
        file.Finish(root, file.Add $"<< /Title {Pdf.text title} /Producer (Fenix) >>")
