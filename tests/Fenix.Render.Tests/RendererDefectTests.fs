module Fenix.Render.Tests.RendererDefectTests

open System
open Expecto
open Fenix.Core
open Fenix.Gpu
open Fenix.Render
open Fenix.Render.WebGPU
open Fenix.Render.Tests.Golden
open Fenix.Render.Testing

let private rect x y w h : Rect = { X = x; Y = y; Width = w; Height = h }
let private fill color : FillStyle option = Some { Color = color }

let private withFrame width height paint check =
    let gpu =
        try
            Some(GpuDevice.Create())
        with ex ->
            if
                Environment.GetEnvironmentVariable("FENIX_GPU_REQUIRED") = "1"
                || Environment.GetEnvironmentVariable("FENIX_GPU_SMOKE") = "1"
            then
                reraise ()
            else
                None

    match gpu with
    | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
    | Some gpu ->
        use gpu = gpu
        use renderer = new WebGpuUiRenderer(gpu, TextureFormat.RGBA8Unorm)
        let frame = Golden.render gpu renderer 1f width height paint
        Expect.isEmpty (gpu.TakeValidationErrors()) "no validation errors"
        check frame

let private pixel (frame: Frame) x y =
    let o = (y * frame.Width + x) * 4
    int frame.Pixels[o], int frame.Pixels[o + 1], int frame.Pixels[o + 2], int frame.Pixels[o + 3]

let private expectPixel (frame: Frame) x y (er, eg, eb, ea) tolerance =
    let r, g, b, a = pixel frame x y

    let ok =
        abs (r - er) <= tolerance
        && abs (g - eg) <= tolerance
        && abs (b - eb) <= tolerance
        && abs (a - ea) <= tolerance

    Expect.isTrue ok $"pixel ({x},{y}) was ({r},{g},{b},{a}), expected ({er},{eg},{eb},{ea}) +-{tolerance}"

let private solid size r g b : ImageData =
    { Width = size
      Height = size
      Pixels = Array.init (size * size * 4) (fun i -> [| r; g; b; 255uy |][i % 4]) }

let private pt x y : Point = { X = x; Y = y }

/// Text placed as documents do, from the measures of the font.
let private glyphRun family size (text: string) : GlyphRun =
    let face = Fenix.Fonts.FontLibrary.find family false false
    let glyphs = Fenix.Fonts.Shaper.shape face.Font.Value Fenix.Fonts.Shaper.usual text
    let unit = size / float32 face.Font.Value.UnitsPerEm
    let pens = glyphs |> Array.scan (fun pen glyph -> pen + glyph.Advance) 0

    { Face = face.Key
      Size = size
      Glyphs = glyphs |> Array.map _.Glyph
      Places = glyphs |> Array.mapi (fun index _ -> pt (float32 pens[index] * unit) 0f)
      Texts = glyphs |> Array.map (fun _ -> "") }

let private polygon fillRule (contours: (float32 * float32) list list) =
    let builder = PathBuilder(fillRule)

    for contour in contours do
        match contour with
        | (x, y) :: rest ->
            builder.MoveTo(x, y)

            for (px, py) in rest do
                builder.LineTo(px, py)

            builder.Close()
        | [] -> ()

    builder.Build()

let private square x0 y0 x1 y1 = [ x0, y0; x1, y0; x1, y1; x0, y1 ]

let private star = [ 50f, 4f; 82f, 96f; 4f, 38f; 96f, 38f; 18f, 96f ]

let private coverage (mesh: PathMesh) (x: float32) (y: float32) =
    let mutable count = 0

    for index in 0..3 .. mesh.Indices.Length - 3 do
        let a = mesh.Vertices[mesh.Indices[index]]
        let b = mesh.Vertices[mesh.Indices[index + 1]]
        let c = mesh.Vertices[mesh.Indices[index + 2]]
        let d1 = (x - b.Px) * (a.Py - b.Py) - (a.Px - b.Px) * (y - b.Py)
        let d2 = (x - c.Px) * (b.Py - c.Py) - (b.Px - c.Px) * (y - c.Py)
        let d3 = (x - a.Px) * (c.Py - a.Py) - (c.Px - a.Px) * (y - a.Py)
        let negative = d1 < 0f || d2 < 0f || d3 < 0f
        let positive = d1 > 0f || d2 > 0f || d3 > 0f

        if not (negative && positive) then
            count <- count + 1

    count

let private windingAt (path: Path) (x: float) (y: float) =
    let mutable winding = 0

    for contour in PathTessellator.flatten path 0.05f do
        let points = Array.ofList contour

        for i in 0 .. points.Length - 1 do
            let a = points[i]
            let b = points[(i + 1) % points.Length]
            let ay, by = float a.Y, float b.Y

            if (ay <= y && by > y) || (by <= y && ay > y) then
                let cross = (float b.X - float a.X) * (y - ay) - (x - float a.X) * (by - ay)

                if ay <= y && by > y && cross > 0.0 then
                    winding <- winding + 1
                elif by <= y && ay > y && cross < 0.0 then
                    winding <- winding - 1

    winding

let private expectFilled mesh (x: float32) (y: float32) filled =
    let x = x + 0.0137f
    let y = y + 0.0093f
    let covered = coverage mesh x y
    Expect.equal (covered > 0) filled $"({x},{y}) filled={filled} but covered by {covered} triangles"
    Expect.isLessThanOrEqual covered 1 $"({x},{y}) must not be covered twice"

let pathFillTests =
    testList
        "PathFill"
        [ testCase "placed letters look the same under a zoom as at that size" (fun _ ->
              let text = "Ágil AV To 0,5"

              let zoomed (canvas: ICanvas) =
                  canvas.Clear Color.White
                  canvas.PushTransform(System.Numerics.Matrix3x2.CreateScale 2f)
                  CanvasGlyphs.draw canvas (glyphRun "Inter" 14f text) (pt 5f 20f) Color.Black
                  canvas.PopTransform()

              let direct (canvas: ICanvas) =
                  canvas.Clear Color.White
                  CanvasGlyphs.draw canvas (glyphRun "Inter" 28f text) (pt 10f 40f) Color.Black

              withFrame 260 60 zoomed (fun zoomed ->
                  withFrame 260 60 direct (fun direct ->
                      Expect.equal zoomed.Pixels direct.Pixels "The same picture."

                      let ink =
                          Seq.init (260 * 60) (fun at -> int zoomed.Pixels[4 * at])
                          |> Seq.filter (fun red -> red < 100)

                      Expect.isGreaterThan (Seq.length ink) 500 "And there are letters in it.")))

          testCase "letters too big for the atlas are drawn as shapes" (fun _ ->
              let paint (canvas: ICanvas) =
                  canvas.Clear Color.White
                  CanvasGlyphs.draw canvas (glyphRun "Inter" 300f "I") (pt 0f 250f) Color.Black

              withFrame 120 300 paint (fun frame ->
                  let dark =
                      Seq.init 120 (fun x -> pixel frame x 150)
                      |> Seq.filter (fun (red, _, _, _) -> red < 30)

                  Expect.isGreaterThan (Seq.length dark) 20 "The stem of the letter."))

          testCase "A pentagram centre is filled for NonZero and empty for EvenOdd" (fun _ ->
              let nonZero = PathTessellator.fill (polygon NonZero [ star ]) 0.25f
              let evenOdd = PathTessellator.fill (polygon EvenOdd [ star ]) 0.25f
              expectFilled nonZero 50f 50f true
              expectFilled evenOdd 50f 50f false
              expectFilled nonZero 50f 20f true
              expectFilled evenOdd 50f 20f true
              expectFilled nonZero 50f 90f false
              expectFilled nonZero 5f 90f false
              expectFilled evenOdd 5f 90f false
              expectFilled nonZero 95f 5f false)

          testCase "Nested squares: same winding leaves a hole only for EvenOdd" (fun _ ->
              let outer = square 10f 10f 90f 90f
              let inner = square 30f 30f 70f 70f
              let nonZero = PathTessellator.fill (polygon NonZero [ outer; inner ]) 0.25f
              let evenOdd = PathTessellator.fill (polygon EvenOdd [ outer; inner ]) 0.25f
              expectFilled nonZero 50f 50f true
              expectFilled evenOdd 50f 50f false
              expectFilled nonZero 20f 50f true
              expectFilled evenOdd 20f 50f true
              expectFilled nonZero 5f 50f false)

          testCase "Nested squares with opposite winding leave a hole for both rules" (fun _ ->
              let outer = square 10f 10f 90f 90f
              let inner = List.rev (square 30f 30f 70f 70f)
              let nonZero = PathTessellator.fill (polygon NonZero [ outer; inner ]) 0.25f
              let evenOdd = PathTessellator.fill (polygon EvenOdd [ outer; inner ]) 0.25f
              expectFilled nonZero 50f 50f false
              expectFilled evenOdd 50f 50f false
              expectFilled nonZero 20f 50f true
              expectFilled evenOdd 80f 50f true)

          testCase "Holes carved by several contours and disjoint shapes fill correctly" (fun _ ->
              let contours =
                  [ square 0f 0f 100f 100f
                    List.rev (square 10f 10f 40f 40f)
                    List.rev (square 60f 60f 90f 90f)
                    square 200f 0f 220f 20f ]

              let mesh = PathTessellator.fill (polygon NonZero contours) 0.25f
              expectFilled mesh 25f 25f false
              expectFilled mesh 75f 75f false
              expectFilled mesh 50f 50f true
              expectFilled mesh 25f 75f true
              expectFilled mesh 210f 10f true
              expectFilled mesh 150f 50f false)

          testCase "Fill agrees with a reference winding number on complex paths" (fun _ ->
              let rng = Random(7)

              let randomLoop count =
                  [ for _ in 1..count -> float32 (rng.Next(0, 200)) + 0.37f, float32 (rng.Next(0, 200)) + 0.11f ]

              for rule in [ NonZero; EvenOdd ] do
                  for trial in 1..20 do
                      let path = polygon rule [ randomLoop 7; randomLoop 5 ]
                      let mesh = PathTessellator.fill path 0.25f

                      for gx in 0..19 do
                          for gy in 0..19 do
                              let x = float32 gx * 10f + 3.31f
                              let y = float32 gy * 10f + 4.17f
                              let winding = windingAt path (float x) (float y)

                              let expected =
                                  match rule with
                                  | NonZero -> winding <> 0
                                  | EvenOdd -> winding % 2 <> 0

                              let covered = coverage mesh x y
                              Expect.isLessThanOrEqual covered 1 $"trial {trial} ({x},{y}) double covered"
                              Expect.equal (covered = 1) expected $"{rule} trial {trial} ({x},{y}) winding {winding}")

          testCase "Circles and curves still fill as a single coverage" (fun _ ->
              let mesh = PathTessellator.fill (Path.Circle(pt 50f 50f, 40f)) 0.1f
              expectFilled mesh 50f 50f true
              expectFilled mesh 85f 50f true
              expectFilled mesh 95f 50f false
              expectFilled mesh 12f 12f false) ]

let private blendProbe mode check =
    withFrame
        60
        40
        (fun canvas ->
            canvas.Clear(Color.rgb 200uy 100uy 50uy)

            canvas.PushLayer
                { LayerOptions.Default with
                    BlendMode = mode }

            canvas.DrawRect(rect 20f 10f 20f 20f, fill (Color.rgb 128uy 128uy 128uy), None)
            canvas.PopLayer())
        check

let tests =
    testList
        "Fenix.Render.Defects"
        [ pathFillTests

          testCase "Hard gradient stops split a path into exact halves on the CPU" (fun _ ->
              let red = Color.rgb 255uy 0uy 0uy
              let blue = Color.rgb 0uy 0uy 255uy

              let halves =
                  { Direction = GradientDirection.ToRight
                    Stops =
                      [| { Color = red; Offset = 0f }
                         { Color = red; Offset = 0.5f }
                         { Color = blue; Offset = 0.5f }
                         { Color = blue; Offset = 1f } |] }

              let path = polygon NonZero [ [ 0f, 0f; 100f, 0f; 50f, 100f ] ]
              let mesh = PathTessellator.fill path 0.25f
              let shaded = PathGradient.shade mesh path.Bounds halves

              let area (a: System.Numerics.Vector2) (b: System.Numerics.Vector2) (c: System.Numerics.Vector2) =
                  abs ((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y)) / 2f

              let total =
                  [ for index in 0 .. shaded.Length / 3 - 1 do
                        let struct (a, _) = shaded[index * 3]
                        let struct (b, _) = shaded[index * 3 + 1]
                        let struct (c, _) = shaded[index * 3 + 2]
                        area a b c ]
                  |> List.sum

              Expect.floatClose Accuracy.medium (float total) 5000.0 "the pieces cover the triangle once"

              for struct (point, color) in shaded do
                  if point.X < 49.9f then
                      Expect.equal color.Z 0f $"point at x {point.X} is red"
                  elif point.X > 50.1f then
                      Expect.equal color.X 0f $"point at x {point.X} is blue")

          testCase "A path filled with a sash gradient paints both colours on the GPU" (fun _ ->
              let white = Color.rgb 255uy 255uy 255uy
              let red = Color.rgb 255uy 0uy 0uy

              // A diagonal band from the top-left to the bottom-right corner, as on a sashed shirt.
              let sash =
                  { Direction = GradientDirection.ToBottomRight
                    Stops =
                      [| { Color = white; Offset = 0f }
                         { Color = white; Offset = 0.4f }
                         { Color = red; Offset = 0.4f }
                         { Color = red; Offset = 0.6f }
                         { Color = white; Offset = 0.6f }
                         { Color = white; Offset = 1f } |] }

              withFrame 64 64 (fun canvas ->
                  canvas.Clear(Color.rgb 0uy 0uy 0uy)
                  CanvasPaths.drawPathGradient canvas (polygon NonZero [ square 0f 0f 64f 64f ]) sash None)
              <| fun frame ->
                  expectPixel frame 32 32 (255, 0, 0, 255) 2
                  expectPixel frame 4 4 (255, 255, 255, 255) 2
                  expectPixel frame 60 60 (255, 255, 255, 255) 2
                  expectPixel frame 60 4 (255, 0, 0, 255) 2)

          testCase "Quads and paths keep paint order when they alternate in one layer" (fun _ ->
              // Quads and paths are batched into separate draws. Before the flush on a kind
              // switch, every quad was drawn after every path, so a number tag painted on a
              // shirt path vanished underneath it.
              let red = Color.rgb 255uy 0uy 0uy
              let green = Color.rgb 0uy 255uy 0uy
              let blue = Color.rgb 0uy 0uy 255uy

              withFrame 64 32 (fun canvas ->
                  canvas.DrawPath(polygon NonZero [ square 0f 0f 32f 32f ], fill red, None)
                  canvas.DrawRect(rect 8f 8f 16f 16f, fill green, None)
                  canvas.DrawRect(rect 32f 0f 32f 32f, fill green, None)
                  canvas.DrawPath(polygon NonZero [ square 40f 8f 56f 24f ], fill blue, None))
              <| fun frame ->
                  expectPixel frame 16 16 (0, 255, 0, 255) 2
                  expectPixel frame 2 2 (255, 0, 0, 255) 2
                  expectPixel frame 48 16 (0, 0, 255, 255) 2
                  expectPixel frame 34 2 (0, 255, 0, 255) 2)

          testCase "The recording canvas reports path clips in order" (fun _ ->
              let canvas = RecordingCanvas()
              let circle = Path.Circle(pt 10f 10f, 5f)
              CanvasPaths.pushClipPath canvas circle
              (canvas :> ICanvas).DrawRect(rect 0f 0f 20f 20f, fill Color.White, None)
              (canvas :> ICanvas).PopClip()

              match canvas.Ops with
              | [ OpPushClipPath path; OpRect _; OpPopClip ] ->
                  Expect.equal path circle "the clip path is recorded in order"
              | ops -> failtest $"expected a clip path, a rect and a pop, got {ops}")

          testCase "A path clip cuts drawing to the path" (fun _ ->
              let red = Color.rgb 255uy 0uy 0uy
              let blue = Color.rgb 0uy 0uy 255uy

              withFrame 64 64 (fun canvas ->
                  canvas.Clear(Color.rgb 0uy 0uy 0uy)
                  canvas.DrawRect(rect 0f 0f 64f 64f, fill red, None)
                  CanvasPaths.pushClipPath canvas (Path.Circle(pt 32f 32f, 24f))
                  canvas.DrawRect(rect 0f 0f 64f 64f, fill blue, None)
                  canvas.PopClip())
              <| fun frame ->
                  expectPixel frame 32 32 (0, 0, 255, 255) 2
                  expectPixel frame 32 10 (0, 0, 255, 255) 2
                  expectPixel frame 6 6 (255, 0, 0, 255) 2
                  expectPixel frame 60 32 (255, 0, 0, 255) 2)

          testCase "Nested path clips intersect and PopClip restores the parent clip" (fun _ ->
              let red = Color.rgb 255uy 0uy 0uy
              let green = Color.rgb 0uy 255uy 0uy
              let yellow = Color.rgb 255uy 255uy 0uy

              withFrame 64 64 (fun canvas ->
                  canvas.Clear(Color.rgb 0uy 0uy 0uy)
                  canvas.DrawRect(rect 0f 0f 64f 64f, fill red, None)
                  CanvasPaths.pushClipPath canvas (Path.Circle(pt 24f 32f, 20f))
                  CanvasPaths.pushClipPath canvas (Path.Circle(pt 40f 32f, 20f))
                  canvas.DrawRect(rect 0f 0f 64f 64f, fill green, None)
                  canvas.PopClip()
                  canvas.PopClip())
              <| fun frame ->
                  expectPixel frame 32 32 (0, 255, 0, 255) 2
                  expectPixel frame 8 32 (255, 0, 0, 255) 2
                  expectPixel frame 40 16 (255, 0, 0, 255) 2
                  expectPixel frame 48 32 (255, 0, 0, 255) 2

              withFrame 64 64 (fun canvas ->
                  canvas.Clear(Color.rgb 0uy 0uy 0uy)
                  canvas.DrawRect(rect 0f 0f 64f 64f, fill red, None)
                  CanvasPaths.pushClipPath canvas (Path.Circle(pt 24f 32f, 20f))
                  canvas.DrawRect(rect 0f 0f 64f 64f, fill green, None)
                  canvas.PopClip()
                  canvas.DrawRect(rect 48f 24f 8f 16f, fill yellow, None))
              <| fun frame ->
                  expectPixel frame 24 32 (0, 255, 0, 255) 2
                  expectPixel frame 8 32 (0, 255, 0, 255) 2
                  expectPixel frame 52 32 (255, 255, 0, 255) 2)

          testCase "A rect clip nested with a path clip keeps both" (fun _ ->
              let red = Color.rgb 255uy 0uy 0uy
              let blue = Color.rgb 0uy 0uy 255uy

              withFrame 64 64 (fun canvas ->
                  canvas.Clear(Color.rgb 0uy 0uy 0uy)
                  canvas.DrawRect(rect 0f 0f 64f 64f, fill red, None)
                  canvas.PushClip(rect 0f 0f 32f 64f)
                  CanvasPaths.pushClipPath canvas (Path.Circle(pt 24f 32f, 20f))
                  canvas.DrawRect(rect 0f 0f 64f 64f, fill blue, None)
                  canvas.PopClip()
                  canvas.PopClip())
              <| fun frame ->
                  expectPixel frame 24 32 (0, 0, 255, 255) 2
                  expectPixel frame 12 32 (0, 0, 255, 255) 2
                  expectPixel frame 40 32 (255, 0, 0, 255) 2
                  expectPixel frame 2 2 (255, 0, 0, 255) 2
                  expectPixel frame 24 58 (255, 0, 0, 255) 2)

          testCase "Clips that do not touch leave nothing to draw on" (fun _ ->
              withFrame 64 64 (fun canvas ->
                  canvas.Clear(Color.rgb 0uy 0uy 0uy)
                  canvas.PushClip(rect 0f 0f 20.5f 64f)
                  canvas.PushClip(rect 40.5f 0f 20f 64f)
                  canvas.DrawRect(rect 0f 0f 64f 64f, fill (Color.rgb 255uy 0uy 0uy), None)
                  canvas.DrawPath(Path.Circle(pt 32f 32f, 40f), fill (Color.rgb 0uy 255uy 0uy), None)

                  canvas.DrawLine(
                      pt 0f 32f,
                      pt 64f 32f,
                      { Width = 8f
                        Color = Color.rgb 0uy 0uy 255uy }
                  )

                  canvas.PopClip()
                  canvas.PopClip())
              <| fun frame ->
                  for x in 0..63 do
                      expectPixel frame x 32 (0, 0, 0, 255) 0
                      expectPixel frame x 10 (0, 0, 0, 255) 0)

          testCase "Multiply and Screen layers leave the base untouched where the layer is transparent" (fun _ ->
              blendProbe Multiply (fun frame ->
                  expectPixel frame 5 5 (200, 100, 50, 255) 1
                  expectPixel frame 55 35 (200, 100, 50, 255) 1
                  expectPixel frame 30 20 (100, 50, 25, 255) 3)

              blendProbe Screen (fun frame ->
                  expectPixel frame 5 5 (200, 100, 50, 255) 1
                  expectPixel frame 55 35 (200, 100, 50, 255) 1
                  expectPixel frame 30 20 (228, 178, 152, 255) 3)

              blendProbe Additive (fun frame ->
                  expectPixel frame 5 5 (200, 100, 50, 255) 1
                  expectPixel frame 30 20 (255, 228, 178, 255) 3)

              blendProbe Normal (fun frame ->
                  expectPixel frame 5 5 (200, 100, 50, 255) 1
                  expectPixel frame 30 20 (128, 128, 128, 255) 2))

          testCase "Partially covered layer pixels blend proportionally" (fun _ ->
              withFrame 40 20 (fun canvas ->
                  canvas.Clear(Color.rgb 255uy 255uy 255uy)

                  canvas.PushLayer
                      { LayerOptions.Default with
                          BlendMode = Multiply }

                  canvas.DrawRect(rect 10f 0f 20f 20f, fill (Color.rgba 0uy 0uy 0uy 128uy), None)
                  canvas.PopLayer())
              <| fun frame ->
                  expectPixel frame 2 10 (255, 255, 255, 255) 1
                  expectPixel frame 20 10 (127, 127, 127, 255) 3

              withFrame 40 20 (fun canvas ->
                  canvas.Clear(Color.rgb 255uy 255uy 255uy)

                  canvas.PushLayer
                      { LayerOptions.Default with
                          Opacity = 0.5f }

                  canvas.DrawRect(rect 10f 0f 20f 20f, fill (Color.rgba 0uy 0uy 0uy 128uy), None)
                  canvas.PopLayer())
              <| fun frame -> expectPixel frame 20 10 (191, 191, 191, 255) 3)

          testCase "ImageFit.ScaleDown never upscales and Contain does" (fun _ ->
              let image = ImageHandle(solid 8 255uy 0uy 0uy)

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawImage(
                      image,
                      rect 0f 0f 64f 64f,
                      { ImageOptions.Default with
                          Fit = ImageFit.ScaleDown }
                  ))
              <| fun frame ->
                  expectPixel frame 32 32 (255, 0, 0, 255) 2
                  expectPixel frame 27 27 (255, 255, 255, 255) 2
                  expectPixel frame 36 36 (255, 255, 255, 255) 2
                  expectPixel frame 5 5 (255, 255, 255, 255) 2

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawImage(
                      image,
                      rect 0f 0f 64f 64f,
                      { ImageOptions.Default with
                          Fit = ImageFit.Contain }
                  ))
              <| fun frame -> expectPixel frame 5 5 (255, 0, 0, 255) 2

              withFrame 64 32 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawImage(
                      ImageHandle(solid 40 0uy 0uy 255uy),
                      rect 0f 0f 64f 32f,
                      { ImageOptions.Default with
                          Fit = ImageFit.ScaleDown }
                  ))
              <| fun frame ->
                  expectPixel frame 32 16 (0, 0, 255, 255) 2
                  expectPixel frame 32 2 (0, 0, 255, 255) 2
                  expectPixel frame 32 29 (0, 0, 255, 255) 2
                  expectPixel frame 5 16 (255, 255, 255, 255) 2
                  expectPixel frame 60 16 (255, 255, 255, 255) 2)

          testCase "Linear gradients are smooth and start at the first stop" (fun _ ->
              let gradient direction stops =
                  { Direction = direction
                    Stops = stops |> Array.map (fun (offset, color) -> { Color = color; Offset = offset }) }

              let red = Color.rgb 255uy 0uy 0uy
              let blue = Color.rgb 0uy 0uy 255uy

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White
                  canvas.DrawRectGradient(rect 0f 0f 64f 64f, gradient ToBottom [| 0f, red; 1f, blue |], None))
              <| fun frame ->
                  let r0, _, b0, _ = pixel frame 32 1
                  let r1, _, b1, _ = pixel frame 32 62
                  Expect.isGreaterThan r0 240 "top is the first stop"
                  Expect.isGreaterThan b1 240 "bottom is the last stop"
                  Expect.isLessThan b0 15 "top has little blue"
                  Expect.isLessThan r1 15 "bottom has little red"

                  let distinct =
                      [ 0..63 ]
                      |> List.map (fun y -> let r, _, _, _ = pixel frame 32 y in r)
                      |> List.distinct

                  Expect.isGreaterThan distinct.Length 40 "a smooth ramp has many distinct levels"

                  let steps =
                      [ 3..61 ]
                      |> List.map (fun y ->
                          let a, _, _, _ = pixel frame 32 (y - 1)
                          let b, _, _, _ = pixel frame 32 y
                          abs (a - b))

                  Expect.isLessThanOrEqual (List.max steps) 8 "neighbouring rows differ by a small step"

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White
                  canvas.DrawRectGradient(rect 0f 0f 64f 64f, gradient ToRight [| 0f, red; 1f, blue |], None))
              <| fun frame ->
                  expectPixel frame 1 32 (252, 0, 3, 255) 8
                  expectPixel frame 62 32 (3, 0, 252, 255) 8

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White
                  canvas.DrawRectGradient(rect 0f 0f 64f 64f, gradient ToTop [| 0f, red; 1f, blue |], None))
              <| fun frame ->
                  expectPixel frame 32 62 (252, 0, 3, 255) 8
                  expectPixel frame 32 1 (3, 0, 252, 255) 8

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White
                  canvas.DrawRectGradient(rect 0f 0f 64f 64f, gradient ToBottomRight [| 0f, red; 1f, blue |], None))
              <| fun frame ->
                  let r0, _, _, _ = pixel frame 2 2
                  let _, _, b1, _ = pixel frame 61 61
                  Expect.isGreaterThan r0 235 "top left is the first stop"
                  Expect.isGreaterThan b1 235 "bottom right is the last stop"

              withFrame 90 20 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectGradient(
                      rect 0f 0f 90f 20f,
                      gradient
                          ToRight
                          [| 0f, Color.rgb 255uy 0uy 0uy
                             0.5f, Color.rgb 0uy 255uy 0uy
                             1f, Color.rgb 0uy 0uy 255uy |],
                      None
                  ))
              <| fun frame ->
                  expectPixel frame 45 10 (0, 255, 0, 255) 12
                  expectPixel frame 22 10 (128, 128, 0, 255) 14
                  expectPixel frame 67 10 (0, 128, 128, 255) 14
                  let r, g, b, _ = pixel frame 44 10
                  let r2, g2, b2, _ = pixel frame 46 10
                  Expect.isLessThan (abs (r - r2) + abs (g - g2) + abs (b - b2)) 20 "no seam at the middle stop"

              withFrame 90 20 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectGradient(
                      rect 0f 0f 90f 20f,
                      gradient
                          ToRight
                          [| 0f, Color.rgb 255uy 0uy 0uy
                             0.5f, Color.rgb 255uy 0uy 0uy
                             0.5f, Color.rgb 0uy 0uy 255uy
                             1f, Color.rgb 0uy 0uy 255uy |],
                      None
                  ))
              <| fun frame ->
                  expectPixel frame 20 10 (255, 0, 0, 255) 2
                  expectPixel frame 70 10 (0, 0, 255, 255) 2

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRoundedRectGradient(
                      rect 0f 0f 64f 64f,
                      24f,
                      gradient ToBottom [| 0f, red; 1f, blue |],
                      None
                  ))
              <| fun frame ->
                  expectPixel frame 0 0 (255, 255, 255, 255) 2
                  expectPixel frame 63 63 (255, 255, 255, 255) 2
                  let r, _, _, _ = pixel frame 32 2
                  Expect.isGreaterThan r 230 "rounded body is filled")

          testCase "Shadows are soft Gaussian falloffs honouring blur, offset and spread" (fun _ ->
              let luma frame x y =
                  let r, _, _, _ = pixel frame x y
                  r

              withFrame 120 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectShadow(
                      rect 40f 30f 40f 30f,
                      Shadow.Drop(0f, 0f, 16f, Color.rgb 0uy 0uy 0uy),
                      None,
                      None
                  ))
              <| fun frame ->
                  Expect.isLessThan (luma frame 60 45) 30 "inside the box the shadow is nearly opaque"
                  let edge = luma frame 40 45
                  Expect.isTrue (edge > 100 && edge < 160) $"the edge is about half covered, was {edge}"
                  Expect.isGreaterThan (luma frame 4 45) 250 "far outside the blur radius is untouched"

                  let ramp = [ 10..40 ] |> List.map (fun x -> luma frame x 45)
                  Expect.isTrue (List.pairwise ramp |> List.forall (fun (a, b) -> b <= a + 1)) "the ramp is monotonic"
                  Expect.isGreaterThan (ramp |> List.distinct |> List.length) 18 "the ramp has many levels, not bands"

                  let steps = List.pairwise ramp |> List.map (fun (a, b) -> abs (a - b))
                  Expect.isLessThan (List.max steps) 20 "no hard bands"

              withFrame 120 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectShadow(
                      rect 40f 30f 40f 30f,
                      Shadow.Drop(20f, 0f, 8f, Color.rgb 0uy 0uy 0uy),
                      None,
                      None
                  ))
              <| fun frame ->
                  Expect.isGreaterThan (luma frame 30 45) 235 "an offset shadow leaves the left side clean"
                  Expect.isLessThan (luma frame 85 45) 30 "an offset shadow lands on the right"

              withFrame 120 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectShadow(
                      rect 40f 30f 40f 30f,
                      { Shadow.Drop(0f, 0f, 4f, Color.rgb 0uy 0uy 0uy) with
                          Spread = 10f },
                      None,
                      None
                  ))
              <| fun frame ->
                  Expect.isLessThan (luma frame 33 45) 30 "spread grows the opaque area"
                  Expect.isGreaterThan (luma frame 20 45) 235 "spread plus blur ends before the margin"

              withFrame 120 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRoundedRectShadow(
                      rect 40f 30f 40f 30f,
                      14f,
                      Shadow.Drop(0f, 0f, 6f, Color.rgb 0uy 0uy 0uy),
                      None,
                      None
                  ))
              <| fun frame ->
                  Expect.isGreaterThan
                      (luma frame 41 31)
                      (luma frame 41 45 + 40)
                      "the rounded corner is lighter than the straight edge"

              withFrame 120 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectShadow(
                      rect 40f 30f 40f 30f,
                      Shadow.Drop(0f, 0f, 0f, Color.rgb 0uy 0uy 0uy),
                      None,
                      None
                  ))
              <| fun frame ->
                  expectPixel frame 60 45 (0, 0, 0, 255) 2
                  expectPixel frame 36 45 (255, 255, 255, 255) 2)

          test "a rectangle turns with the transform" {
              withFrame 100 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.PushTransform(
                      System.Numerics.Matrix3x2.CreateRotation(MathF.PI / 4f)
                      * System.Numerics.Matrix3x2.CreateTranslation(50f, 50f)
                  )

                  canvas.DrawRect(
                      rect -40f -5f 80f 10f,
                      fill (Color.rgb 0uy 0uy 0uy),
                      Some
                          { Width = 2f
                            Color = Color.rgb 255uy 0uy 0uy }
                  )

                  canvas.PopTransform())
              <| fun frame ->
                  expectPixel frame 50 50 (0, 0, 0, 255) 2
                  expectPixel frame 70 70 (0, 0, 0, 255) 2
                  expectPixel frame 70 30 (255, 255, 255, 255) 2
                  expectPixel frame 53 47 (255, 0, 0, 255) 40
          } ]
