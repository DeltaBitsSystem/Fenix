module Fenix.Replay.Program

open System
open System.Collections.Generic
open System.IO
open System.Runtime.InteropServices
open Fenix.Gpu
open Fenix.Render

let private usage =
    """Looks at a frame captured with FrameCapture or FENIX_GPU_CAPTURE.

  info <file>                          its steps, in order
  replay <file> <out.png> [--step N]   draws it, or up to step N, and saves the picture
  time <file> [--frames N]             median GPU time of every step

  --with <folder>                      before any command: files of this folder replace those of the capture

A capture is a zip. Unpack shaders/*.wgsl, edit one, and compare the picture or the time with and without --with."""

let private toSrgb (linear: float32) =
    let value = Math.Clamp(linear, 0f, 1f)

    if value <= 0.0031308f then
        value * 12.92f
    else
        1.055f * MathF.Pow(value, 1f / 2.4f) - 0.055f

let private toByte (value: float32) =
    byte (Math.Clamp(value, 0f, 1f) * 255f + 0.5f)

/// Depth stretched between its nearest and farthest values, since most of it sits close together.
let private grayscale (values: float32[]) =
    let low, high = Array.min values, Array.max values
    let range = max 1e-9f (high - low)

    values
    |> Array.collect (fun value ->
        let shade = toByte ((value - low) / range)
        [| shade; shade; shade; 255uy |])

let private toRgba format (data: byte[]) =
    match format with
    | TextureFormat.RGBA8Unorm
    | TextureFormat.RGBA8UnormSrgb -> Some data
    | TextureFormat.BGRA8Unorm
    | TextureFormat.BGRA8UnormSrgb ->
        Some(Array.init data.Length (fun index -> data[index + [| 2; 0; -2; 0 |][index &&& 3]]))
    | TextureFormat.R8Unorm -> data |> Array.collect (fun value -> [| value; value; value; 255uy |]) |> Some
    | TextureFormat.RGBA16Float ->
        MemoryMarshal.Cast<byte, Half>(ReadOnlySpan data).ToArray()
        |> Array.mapi (fun index value ->
            if index &&& 3 = 3 then
                255uy
            else
                toByte (toSrgb (Half.op_Explicit value)))
        |> Some
    | TextureFormat.R32Float
    | TextureFormat.Depth32Float ->
        MemoryMarshal.Cast<byte, float32>(ReadOnlySpan data).ToArray()
        |> grayscale
        |> Some
    | TextureFormat.Depth16Unorm ->
        MemoryMarshal.Cast<byte, uint16>(ReadOnlySpan data).ToArray()
        |> Array.map float32
        |> grayscale
        |> Some
    | _ -> None

let private describe step =
    match step with
    | RenderStep(label, colors, depth, _, count) ->
        let targets =
            [ for color in colors do
                  $"{color.View.Width}x{color.View.Height} {color.View.Format}"

              match depth with
              | ValueSome depth -> $"{depth.View.Width}x{depth.View.Height} {depth.View.Format}"
              | ValueNone -> () ]
            |> String.concat ", "

        $"draw     {label}: {count} commands into {targets}"
    | ComputeStep(label, _, count) -> $"compute  {label}: {count} commands"
    | CopyBufferStep(source, _, destination, _, size) -> $"copy     {source.Label} to {destination.Label}: {size} bytes"
    | CopyTextureStep(source, destination) -> $"copy     {source.Label} to {destination.Label}"

let private warnMissing (frame: FrameReplay) =
    if frame.Missing.Count > 0 then
        let names = String.concat ", " frame.Missing
        eprintfn $"Starting empty, because their contents could not be saved: {names}"

let private info (frame: FrameReplay) =
    frame.Steps
    |> Seq.iteri (fun index step -> printfn "%3d  %s" index (describe step))

    warnMissing frame
    0

let private replay (gpu: GpuDevice) (frame: FrameReplay) (path: string) last =
    warnMissing frame

    match frame.Draw last with
    | None ->
        eprintfn "Nothing up to that step draws a picture."
        1
    | Some view when view.Texture.Value.Samples > 1 ->
        eprintfn "That step draws into a multisampled texture; choose the one that resolves it."
        1
    | Some view ->
        let data =
            gpu.ReadTexture(view.Texture.Value, view.Spec.BaseMipLevel, view.Spec.BaseLayer)

        match toRgba view.Format data with
        | Some pixels ->
            File.WriteAllBytes(path, Png.encode view.Width view.Height pixels)
            printfn $"{path}: {view.Width}x{view.Height} {view.Format}"
            0
        | None ->
            eprintfn $"A picture in {view.Format} cannot be saved as PNG."
            1

let private time (gpu: GpuDevice) (frame: FrameReplay) frames =
    warnMissing frame

    match GpuPassTimer.TryCreate(gpu, frame.Steps.Count) with
    | None ->
        eprintfn "This GPU does not report times."
        1
    | Some timer ->
        use timer = timer
        let samples = Dictionary<string, ResizeArray<float>>()
        let totals = ResizeArray<float>()
        let warmUp = 10

        for index in 0 .. frames + warmUp - 1 do
            timer.BeginFrame()
            use encoder = GpuEncoder.Create(gpu, "replay")
            frame.Record(encoder, frame.Steps.Count - 1, Some timer)
            timer.Resolve encoder
            encoder.Submit()
            gpu.Poll true

            if index >= warmUp then
                timer.LatestTotal |> ValueOption.iter totals.Add

                frame.Steps
                |> Seq.iteri (fun step value ->
                    let name = $"{step} {value.Label}"

                    match timer.Latest name with
                    | ValueNone -> ()
                    | ValueSome ms ->
                        if not (samples.ContainsKey name) then
                            samples[name] <- ResizeArray()

                        samples[name].Add ms)

        let median (values: ResizeArray<float>) =
            let sorted = values.ToArray() |> Array.sort
            sorted[sorted.Length / 2]

        for entry in samples do
            printfn "%8.3f ms  %s" (median entry.Value) entry.Key

        if totals.Count > 0 then
            printfn "%8.3f ms  total" (median totals)

        0

let private option name fallback (arguments: string list) =
    match arguments with
    | [] -> Ok fallback
    | [ flag; value ] when flag = name ->
        match Int32.TryParse value with
        | true, number when number >= 0 -> Ok number
        | _ -> Error $"{name} needs a number, not '{value}'."
    | other ->
        let text = String.concat " " other
        Error $"Unknown arguments: {text}"

let private withFrame changes (path: string) run =
    use gpu = GpuDevice.Create()
    use frame = FrameReplay.Open(gpu, path, ?changes = changes)
    let code = run gpu frame

    match gpu.TakeValidationErrors() with
    | [] -> code
    | errors ->
        errors |> List.iter (fun error -> eprintfn $"{error.Kind}: {error.Message}")
        1

let private run changes arguments =
    let withFrame path action = withFrame changes path action

    match arguments with
    | [ "info"; path ] -> Ok(withFrame path (fun _ frame -> info frame))
    | "replay" :: path :: out :: rest ->
        rest
        |> option "--step" Int32.MaxValue
        |> Result.map (fun last -> withFrame path (fun gpu frame -> replay gpu frame out last))
    | "time" :: path :: rest ->
        rest
        |> option "--frames" 120
        |> Result.map (fun frames -> withFrame path (fun gpu frame -> time gpu frame (max 1 frames)))
    | _ -> Error usage

[<EntryPoint>]
let main arguments =
    try
        let result =
            match List.ofArray arguments with
            | "--with" :: folder :: rest when Directory.Exists folder -> run (Some folder) rest
            | "--with" :: folder :: _ -> Error $"There is no folder '{folder}'."
            | rest -> run None rest

        match result with
        | Ok code -> code
        | Error message ->
            eprintfn $"{message}"
            2
    with
    | GpuException error ->
        eprintfn $"{GpuError.describe error}"
        1
    | :? IOException
    | :? InvalidDataException
    | :? ArgumentException as error ->
        eprintfn $"{error.Message}"
        1
