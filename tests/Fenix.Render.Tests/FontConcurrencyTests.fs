module Fenix.Render.Tests.FontConcurrencyTests

open System
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Core
open Fenix.Render.WebGPU

let private style family size bold italic =
    { FontFamily = family
      Size = size
      Color = Color.rgb 0uy 0uy 0uy
      Bold = bold
      Italic = italic }

let private styles =
    [| style "Inter" 12f false false
       style "Inter" 17f true false
       style "JetBrains Mono" 13f false true
       style "Barlow Condensed" 22f true false
       style "Inter" 31f true true |]

/// Keeps the GC compacting while the workers run, so any native call that writes through an
/// unpinned managed address lands in moved memory.
let private underCompactingGc (work: unit -> 'T) : 'T =
    use stop = new CancellationTokenSource()

    let pressure =
        Task.Run(fun () ->
            let mutable garbage: obj list = []

            while not stop.IsCancellationRequested do
                garbage <- [ for _ in 1..256 -> box (Array.zeroCreate<byte> 512) ]
                GC.Collect(2, GCCollectionMode.Forced, true, true)

            GC.KeepAlive garbage)

    try
        work ()
    finally
        stop.Cancel()
        pressure.Wait()

let tests =
    testList
        "Font concurrency"
        [ test "font managers on parallel threads initialize FreeType and load faces under compacting GCs" {
              let workers = max 8 (Environment.ProcessorCount * 2)
              let rounds = 12
              let failures = Collections.Concurrent.ConcurrentQueue<exn>()

              underCompactingGc (fun () ->
                  Parallel.For(
                      0,
                      workers,
                      ParallelOptions(MaxDegreeOfParallelism = workers),
                      fun worker ->
                          try
                              for round in 0 .. rounds - 1 do
                                  use fonts = new FontManager()

                                  for index in 0 .. styles.Length - 1 do
                                      let face = fonts.GetFace(styles[(worker + round + index) % styles.Length], 1f)
                                      let glyph = face.LoadGlyph(int 'A' + (worker + round) % 26)
                                      Expect.isGreaterThan glyph.Width 0 "a Latin capital has a bitmap"
                          with error ->
                              failures.Enqueue error
                  )
                  |> ignore)

              Expect.isEmpty (List.ofSeq failures) "no worker failed"
          }

          test "offscreen text renders in parallel on independent devices" {
              let gpuEnabled =
                  Environment.GetEnvironmentVariable("FENIX_GPU_REQUIRED") = "1"
                  || Environment.GetEnvironmentVariable("FENIX_GPU_SMOKE") = "1"

              if not gpuEnabled then
                  Tests.skiptest "Set FENIX_GPU_SMOKE=1 to run GPU concurrency."

              let results =
                  underCompactingGc (fun () ->
                      Array.Parallel.init 6 (fun worker ->
                          let _, _, pixels =
                              CanvasCapture.renderPixels 96 32 1f (Color.rgb 255uy 255uy 255uy) (fun canvas ->
                                  canvas.DrawText(
                                      $"Worker {worker}",
                                      { X = 4f; Y = 22f },
                                      styles[worker % styles.Length]
                                  ))

                          pixels |> Array.exists (fun value -> value < 128uy)))

              Expect.allEqual results true "every worker drew dark glyph pixels"
          } ]
