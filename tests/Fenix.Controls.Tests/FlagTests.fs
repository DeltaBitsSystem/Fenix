module Fenix.Controls.Tests.FlagTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Render.Testing
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let private theme = Theme.Default

let private layoutOf (element: Element) =
    let element = Fenix.Elmish.ElementTree.injectTheme theme element

    ToLayout.toLayoutNode (fun text style -> RecordingCanvas.MeasureText(text, style)) element
    |> LayoutCompute.compute { Width = 400f; Height = 300f }

let private snapshot (element: Element) =
    let element = Fenix.Elmish.ElementTree.injectTheme theme element
    let canvas = RecordingCanvas()

    let measure text style =
        RecordingCanvas.MeasureText(text, style)

    let layout =
        ToLayout.toLayoutNode measure element
        |> LayoutCompute.compute { Width = 400f; Height = 300f }

    Paint.paint measure canvas element layout
    canvas, layout

let tests =
    testList
        "Flag"
        [ test "bundled ISO codes decode to images and unknown codes do not" {
              match Flag.tryImage "es" with
              | Some(ImageHandle image) ->
                  Expect.equal image.Width 80 "the PNG is bundled at 80 pixels wide"
                  Expect.isGreaterThan image.Height 0 "the PNG decoded"
              | None -> failtest "es.png is bundled"

              Expect.isTrue (Option.isSome (Flag.tryImage "ES")) "codes are case-insensitive"
              Expect.isTrue (Option.isSome (Flag.tryImage " gb ")) "surrounding spaces are ignored"
              Expect.isNone (Flag.tryImage "zz") "an unknown code has no image"
              Expect.isNone (Flag.tryImage "") "an empty code has no image"
          }

          test "threads that ask for flags at the same time share one image of each" {
              let codes = [| "ar"; "br"; "cl"; "uy"; "py"; "bo"; "pe"; "co" |]

              let seen =
                  Array.Parallel.init 400 (fun at -> at % codes.Length, Flag.tryImage codes[at % codes.Length])

              for at, image in seen do
                  match image, Flag.tryImage codes[at] with
                  | Some(ImageHandle asked), Some(ImageHandle kept) ->
                      Expect.isTrue (obj.ReferenceEquals(asked, kept)) $"{codes[at]} has one image"
                  | _ -> failtest $"{codes[at]} is bundled"
          }

          test "a flag keeps the 3:2 proportion at its default size" {
              let layout = (layoutOf (vstack [] [ Flag.create "es" [] ])).Children[0]
              Expect.equal layout.Rect.Width 24f "default width"
              Expect.equal layout.Rect.Height 16f "height follows the aspect ratio"
          }

          test "a flag paints the bundled image in its box" {
              let canvas, layout = snapshot (Flag.create "fr" [ width 48f ])

              let images =
                  canvas.Ops
                  |> List.choose (function
                      | OpImage(handle, rect) -> Some(handle, rect)
                      | _ -> None)

              Expect.equal images.Length 1 "one image"
              let _, rect = images.Head
              Expect.equal rect layout.Rect "the image fills the flag box"
          }

          test "an unknown code paints a labelled placeholder instead of nothing" {
              let canvas, layout = snapshot (Flag.create "zz" [])

              let images =
                  canvas.Ops
                  |> List.choose (function
                      | OpImage _ -> Some()
                      | _ -> None)

              Expect.isEmpty images "no image is drawn"

              let texts =
                  canvas.Ops
                  |> List.choose (function
                      | OpText(text, _, _) -> Some text
                      | _ -> None)

              Expect.equal texts [ "ZZ" ] "the code is shown"
              Expect.isGreaterThan layout.Rect.Width 0f "the placeholder takes space"
          } ]
