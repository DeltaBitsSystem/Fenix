module Fenix.Render.Tests.Golden

#nowarn "9" "51"

open System
open System.IO
open System.IO.Compression
open Fenix.Gpu
open Fenix.Render
open Fenix.Render.WebGPU
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

type Tolerance = { Channel: int; MaxRatio: float }

type Comparison =
    { DifferingPixels: int
      MaxDelta: int
      TotalPixels: int }

type Frame =
    { Width: int
      Height: int
      Pixels: byte[] }

let defaultTolerance = { Channel = 8; MaxRatio = 0.005 }

let private crcTable =
    Array.init 256 (fun n ->
        let mutable c = uint32 n

        for _ in 0..7 do
            c <-
                if c &&& 1u <> 0u then
                    0xEDB88320u ^^^ (c >>> 1)
                else
                    c >>> 1

        c)

let private crc32 (bytes: byte[]) =
    let mutable c = 0xFFFFFFFFu

    for b in bytes do
        c <- crcTable[int ((c ^^^ uint32 b) &&& 0xFFu)] ^^^ (c >>> 8)

    c ^^^ 0xFFFFFFFFu

let private bigEndian (value: uint32) =
    [| byte (value >>> 24); byte (value >>> 16); byte (value >>> 8); byte value |]

let encodePng (frame: Frame) : byte[] =
    use output = new MemoryStream()

    let chunk (kind: string) (data: byte[]) =
        let typed = Array.append (Text.Encoding.ASCII.GetBytes kind) data
        output.Write(bigEndian (uint32 data.Length))
        output.Write typed
        output.Write(bigEndian (crc32 typed))

    output.Write [| 137uy; 80uy; 78uy; 71uy; 13uy; 10uy; 26uy; 10uy |]

    chunk
        "IHDR"
        (Array.concat
            [ bigEndian (uint32 frame.Width)
              bigEndian (uint32 frame.Height)
              [| 8uy; 6uy; 0uy; 0uy; 0uy |] ])

    let stride = frame.Width * 4
    let raw = Array.zeroCreate<byte> ((stride + 1) * frame.Height)

    for y in 0 .. frame.Height - 1 do
        Buffer.BlockCopy(frame.Pixels, y * stride, raw, y * (stride + 1) + 1, stride)

    use compressed = new MemoryStream()

    (use z = new ZLibStream(compressed, CompressionLevel.Optimal, true)
     z.Write raw)

    chunk "IDAT" (compressed.ToArray())
    chunk "IEND" [||]
    output.ToArray()

let decodePng (bytes: byte[]) : Frame =
    match Png.decode bytes with
    | Ok image ->
        { Width = image.Width
          Height = image.Height
          Pixels = image.Pixels }
    | Error message -> failwithf "Golden PNG could not be decoded: %s" message

let compare (tolerance: Tolerance) (expected: Frame) (actual: Frame) : Comparison =
    if expected.Width <> actual.Width || expected.Height <> actual.Height then
        { DifferingPixels = expected.Width * expected.Height
          MaxDelta = 255
          TotalPixels = expected.Width * expected.Height }
    else
        let mutable differing = 0
        let mutable maxDelta = 0

        for pixel in 0 .. expected.Width * expected.Height - 1 do
            let mutable worst = 0

            for channel in 0..3 do
                let delta =
                    abs (
                        int expected.Pixels[pixel * 4 + channel]
                        - int actual.Pixels[pixel * 4 + channel]
                    )

                worst <- max worst delta

            maxDelta <- max maxDelta worst

            if worst > tolerance.Channel then
                differing <- differing + 1

        { DifferingPixels = differing
          MaxDelta = maxDelta
          TotalPixels = expected.Width * expected.Height }

let exceeds (tolerance: Tolerance) (comparison: Comparison) =
    float comparison.DifferingPixels > tolerance.MaxRatio * float comparison.TotalPixels

let diffImage (tolerance: Tolerance) (expected: Frame) (actual: Frame) : Frame =
    let pixels = Array.zeroCreate<byte> (actual.Width * actual.Height * 4)

    for pixel in 0 .. actual.Width * actual.Height - 1 do
        let worst =
            if expected.Width <> actual.Width || expected.Height <> actual.Height then
                255
            else
                [ 0..3 ]
                |> List.map (fun c -> abs (int expected.Pixels[pixel * 4 + c] - int actual.Pixels[pixel * 4 + c]))
                |> List.max

        let gray = byte (actual.Pixels[pixel * 4] / 4uy)

        if worst > tolerance.Channel then
            pixels[pixel * 4] <- 255uy
            pixels[pixel * 4 + 3] <- 255uy
        else
            pixels[pixel * 4] <- gray
            pixels[pixel * 4 + 1] <- gray
            pixels[pixel * 4 + 2] <- gray
            pixels[pixel * 4 + 3] <- 255uy

    { Width = actual.Width
      Height = actual.Height
      Pixels = pixels }

let private findGoldenDirectory () =
    let rec up (directory: DirectoryInfo) =
        if isNull directory then
            failwith "Could not locate tests/Fenix.Render.Tests/goldens above the test binary."
        else
            let candidate =
                Path.Combine(directory.FullName, "tests", "Fenix.Render.Tests", "goldens")

            if Directory.Exists candidate then
                candidate
            else
                up directory.Parent

    up (DirectoryInfo AppContext.BaseDirectory)

let private failureDirectory () =
    match Environment.GetEnvironmentVariable "FENIX_GOLDEN_OUT" with
    | null
    | "" -> Path.Combine(AppContext.BaseDirectory, "golden-failures")
    | value -> value

let private updating () =
    Environment.GetEnvironmentVariable "FENIX_GOLDEN_UPDATE" = "1"

let check (name: string) (tolerance: Tolerance) (actual: Frame) : unit =
    let goldenPath = Path.Combine(findGoldenDirectory (), name + ".png")

    if updating () then
        File.WriteAllBytes(goldenPath, encodePng actual)
    elif not (File.Exists goldenPath) then
        let output = failureDirectory ()
        Directory.CreateDirectory output |> ignore
        let actualPath = Path.Combine(output, name + ".actual.png")
        File.WriteAllBytes(actualPath, encodePng actual)

        failwithf
            "Golden '%s' does not exist at %s. Actual written to %s. Run with FENIX_GOLDEN_UPDATE=1 to create it."
            name
            goldenPath
            actualPath
    else
        let expected = decodePng (File.ReadAllBytes goldenPath)
        let comparison = compare tolerance expected actual

        if exceeds tolerance comparison then
            let output = failureDirectory ()
            Directory.CreateDirectory output |> ignore
            let actualPath = Path.Combine(output, name + ".actual.png")
            let diffPath = Path.Combine(output, name + ".diff.png")
            File.WriteAllBytes(actualPath, encodePng actual)
            File.WriteAllBytes(diffPath, encodePng (diffImage tolerance expected actual))

            failwithf
                "Golden '%s' mismatch: %d of %d pixels differ by more than %d (max delta %d, allowed ratio %g). Golden: %s Actual: %s Diff: %s"
                name
                comparison.DifferingPixels
                comparison.TotalPixels
                tolerance.Channel
                comparison.MaxDelta
                tolerance.MaxRatio
                goldenPath
                actualPath
                diffPath

let render
    (gpu: GpuDevice)
    (renderer: WebGpuUiRenderer)
    (scale: float32)
    width
    height
    (paint: ICanvas -> unit)
    : Frame =
    use target =
        gpu.CreateTexture(
            width,
            height,
            TextureFormat.Rgba8Unorm,
            TextureUsage.RenderAttachment ||| TextureUsage.CopySrc,
            "golden target"
        )

    let mutable descriptor = CommandEncoderDescriptor()
    let encoder = gpu.Api.DeviceCreateCommandEncoder(gpu.DeviceHandle, &descriptor)

    try
        renderer.BeginFrame(scale, width, height, NativePtr.nullPtr<TextureView>)
        paint (renderer :> ICanvas)
        renderer.Finish(encoder, target.View)

        let mutable commands =
            gpu.Api.CommandEncoderFinish(encoder, NativePtr.nullPtr<CommandBufferDescriptor>)

        try
            gpu.Api.QueueSubmit(gpu.Queue, 1un, &&commands)
        finally
            gpu.Api.CommandBufferRelease commands

        gpu.Poll true
        gpu.ThrowIfValidationErrors()

        { Width = width
          Height = height
          Pixels = gpu.ReadTexture(target, width * 4) }
    finally
        gpu.Api.CommandEncoderRelease encoder
