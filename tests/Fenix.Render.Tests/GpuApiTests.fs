module Fenix.Render.Tests.GpuApiTests

open System
open Expecto
open Fenix.Gpu
open Fenix.Render

let private tryGpu () =
    try
        Some(GpuDevice.Create())
    with ex ->
        if
            Environment.GetEnvironmentVariable("FENIX_GPU_REQUIRED") = "1"
            || Environment.GetEnvironmentVariable("FENIX_GPU_SMOKE") = "1"
        then
            reraise ()
        else
            printfn "WebGPU is unavailable in this environment: %s" ex.Message
            None

let private withGpu (body: GpuDevice -> unit) =
    match tryGpu () with
    | None -> Tests.skiptest "WebGPU is unavailable."
    | Some gpu ->
        use gpu = gpu
        body gpu
        gpu.ThrowIfValidationErrors()

let private doubleShader =
    """
@group(0) @binding(0) var<storage, read_write> values: array<f32>;

@compute @workgroup_size(64)
fn main(@builtin(global_invocation_id) id: vec3<u32>) {
    if (id.x < arrayLength(&values)) {
        values[id.x] = values[id.x] * 2.0 + 1.0;
    }
}
"""

let private solidShader =
    """
@vertex
fn vs(@builtin(vertex_index) index: u32) -> @builtin(position) vec4<f32> {
    let uv = vec2<f32>(f32((index << 1u) & 2u), f32(index & 2u));
    return vec4<f32>(uv * 2.0 - 1.0, 0.0, 1.0);
}

@fragment
fn fs() -> @location(0) vec4<f32> {
    return vec4<f32>(0.0, 1.0, 0.0, 1.0);
}
"""

let private volumeShader =
    """
@group(0) @binding(0) var<storage, read_write> values: array<f32>;
@group(0) @binding(1) var volume: texture_3d<f32>;
@group(0) @binding(2) var smooth_: sampler;

@compute @workgroup_size(1)
fn main() {
    values[0] = textureSampleLevel(volume, smooth_, vec3f(0.5, 0.5, 0.5), 0.0).r;
    values[1] = textureSampleLevel(volume, smooth_, vec3f(0.5, 0.5, 2.0 / 3.0), 0.0).r;
}
"""

let tests =
    testList
        "Fenix.Gpu API"
        [ test "a compute dispatch transforms a storage buffer and reads it back" {
              withGpu (fun gpu ->
                  let count = 1000
                  use values = StorageBuffer<float32>.Create(gpu, "compute values", count)
                  let input = Array.init count float32
                  values.Write(ReadOnlySpan input)

                  use layout =
                      gpu.CreateBindGroupLayout(
                          "compute layout",
                          [| BindGroupLayouts.storage 0u ShaderStage.Compute false |]
                      )

                  use pipelineLayout =
                      gpu.CreatePipelineLayout("compute pipeline layout", [| layout |])

                  use shader = gpu.CreateShader("double", doubleShader)

                  use pipeline =
                      gpu.CreateComputePipeline
                          { Label = "double"
                            Layout = pipelineLayout
                            Shader = shader
                            Entry = "main" }

                  use group = gpu.CreateBindGroup("compute values", layout, [| values.Binding 0u |])
                  use encoder = GpuEncoder.Create(gpu, "compute test")
                  let pass = encoder.BeginComputePass "double"
                  pass.SetPipeline pipeline
                  pass.SetBindGroup(0, group)
                  pass.DispatchCovering(count, 64)
                  pass.End()
                  encoder.Submit()

                  let output = values.ReadBack()

                  Expect.equal
                      output
                      (input |> Array.map (fun value -> value * 2f + 1f))
                      "every element doubled plus one"

                  let again = Array.zeroCreate<float32> count
                  values.ReadBack(Span again)
                  Expect.equal again output "a second readback reuses the staging buffer")
          }

          test "an invalid shader raises ShaderCompile with the driver message" {
              withGpu (fun gpu ->
                  let error = Gpu.attempt (fun () -> gpu.CreateShader("broken", "fn main( {"))

                  match error with
                  | Error(ShaderCompile(label, message)) ->
                      Expect.equal label "broken" "the label names the shader"
                      Expect.isNotEmpty message "the driver message is kept"
                  | other -> failtestf "Expected ShaderCompile, got %A" other)
          }

          test "buffer writes are bounds and alignment checked" {
              withGpu (fun gpu ->
                  use buffer =
                      gpu.CreateBuffer("small", BufferUsage.Uniform ||| BufferUsage.CopyDst, 16UL)

                  buffer.Write(ReadOnlySpan [| 1f; 2f; 3f; 4f |])

                  Expect.throwsT<ArgumentException>
                      (fun () -> buffer.Write(ReadOnlySpan [| 1f; 2f |], 12UL))
                      "an overrun is rejected"

                  Expect.throwsT<ArgumentException>
                      (fun () -> buffer.Write(ReadOnlySpan [| 1uy; 2uy |], 0UL))
                      "an unaligned size is rejected")
          }

          test "equal pipeline specs share one pipeline" {
              withGpu (fun gpu ->
                  use shader = gpu.CreateShader("solid", solidShader)
                  use layout = gpu.CreatePipelineLayout("solid", [||])
                  use cache = new PipelineCache<RenderPipelineSpec, GpuRenderPipeline>()

                  let spec =
                      RenderPipelineSpec.create "solid" layout shader "vs" "fs" TextureFormat.RGBA8Unorm

                  let pipeline = cache.GetOrAdd(spec, gpu.CreateRenderPipeline)
                  let same = cache.GetOrAdd({ spec with Label = "solid" }, gpu.CreateRenderPipeline)

                  let other =
                      cache.GetOrAdd(RenderPipelineSpec.withSamples 4 spec, gpu.CreateRenderPipeline)

                  Expect.isTrue (obj.ReferenceEquals(pipeline, same)) "the same pipeline"
                  Expect.isFalse (obj.ReferenceEquals(pipeline, other)) "a different one for four samples")
          }

          test "textures upload regions and read back" {
              withGpu (fun gpu ->
                  use texture =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "upload"
                              4
                              2
                              TextureFormat.RGBA8Unorm
                              (TextureUsage.CopyDst ||| TextureUsage.CopySrc ||| TextureUsage.TextureBinding)
                      )

                  let data = Array.init (4 * 2 * 4) byte
                  texture.WriteMip(0, ReadOnlySpan data)
                  Expect.equal (gpu.ReadTexture texture) data "the bytes round-trip"

                  Expect.throwsT<ArgumentException>
                      (fun () -> texture.Write(TextureRegion.rect 0 0 4 2, 16, ReadOnlySpan(Array.zeroCreate<byte> 8)))
                      "a short upload is rejected")
          }

          test "a volume keeps its slices and blends between them" {
              withGpu (fun gpu ->
                  use volume =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "volume"
                              2
                              2
                              TextureFormat.RGBA8Unorm
                              (TextureUsage.CopyDst ||| TextureUsage.TextureBinding)
                          |> TextureSpec.asVolume 3
                      )

                  let slice value = Array.create (2 * 2 * 4) value
                  let bytes = Array.concat [ slice 0uy; slice 100uy; slice 200uy ]

                  volume.Write(
                      { TextureRegion.rect 0 0 2 2 with
                          Layers = 3 },
                      8,
                      ReadOnlySpan bytes
                  )

                  Expect.equal (gpu.ReadTexture(volume, 0, 2)) (slice 200uy) "the last slice"

                  use values = StorageBuffer<float32>.Create(gpu, "sampled", 2)

                  use layout =
                      gpu.CreateBindGroupLayout(
                          "volume",
                          [| BindGroupLayouts.storage 0u ShaderStage.Compute false
                             BindGroupLayouts.volume 1u ShaderStage.Compute
                             BindGroupLayouts.sampler 2u ShaderStage.Compute |]
                      )

                  use pipelineLayout = gpu.CreatePipelineLayout("volume", [| layout |])
                  use shader = gpu.CreateShader("volume", volumeShader)
                  use sampler = gpu.CreateSampler("volume", SamplerSpec.linearClamp)

                  use pipeline =
                      gpu.CreateComputePipeline
                          { Label = "volume"
                            Layout = pipelineLayout
                            Shader = shader
                            Entry = "main" }

                  use group =
                      gpu.CreateBindGroup(
                          "volume",
                          layout,
                          [| values.Binding 0u
                             BindGroups.texture 1u volume
                             BindGroups.sampler 2u sampler |]
                      )

                  use encoder = GpuEncoder.Create(gpu, "volume")
                  let pass = encoder.BeginComputePass "volume"
                  pass.SetPipeline pipeline
                  pass.SetBindGroup(0, group)
                  pass.Dispatch(1, 1, 1)
                  pass.End()
                  encoder.Submit()

                  let sampled = values.ReadBack()
                  Expect.floatClose Accuracy.low (float sampled[0] * 255.) 100. "in the middle slice"
                  Expect.isTrue (abs (sampled[1] * 255f - 150f) < 1f) $"between two: {sampled[1] * 255f}")
          }

          test "compressed textures upload every mip and sample their colour" {
              withGpu (fun gpu ->
                  if not gpu.Capabilities.BlockCompression then
                      Tests.skiptest "The adapter has no BC textures."

                  use texture =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "compressed"
                              8
                              8
                              TextureFormat.BC1RGBAUnorm
                              (TextureUsage.CopyDst ||| TextureUsage.TextureBinding)
                          |> TextureSpec.withMips 4
                      )

                  // Both end points are RGB565 pure green, so every texel of the block is green.
                  let green = [| 0xE0uy; 0x07uy; 0xE0uy; 0x07uy; 0uy; 0uy; 0uy; 0uy |]

                  for level, blocks in [ 0, 4; 1, 1; 2, 1; 3, 1 ] do
                      texture.WriteMip(level, ReadOnlySpan(Array.init blocks (fun _ -> green) |> Array.concat))

                  Expect.equal texture.Bytes 56L "seven blocks of eight bytes"

                  use values = StorageBuffer<float32>.Create(gpu, "sampled", 16)

                  use layout =
                      gpu.CreateBindGroupLayout(
                          "sample",
                          [| BindGroupLayouts.texture2d 0u ShaderStage.Compute
                             BindGroupLayouts.storage 1u ShaderStage.Compute false |]
                      )

                  use shader =
                      gpu.CreateShader(
                          "sample",
                          """
@group(0) @binding(0) var source: texture_2d<f32>;
@group(0) @binding(1) var<storage, read_write> colours: array<vec4<f32>>;

@compute @workgroup_size(1)
fn main(@builtin(global_invocation_id) id: vec3<u32>) {
    colours[id.x] = textureLoad(source, vec2<i32>(0), i32(id.x));
}
"""
                      )

                  use pipelineLayout = gpu.CreatePipelineLayout("sample", [| layout |])

                  use pipeline =
                      gpu.CreateComputePipeline
                          { Label = "sample"
                            Layout = pipelineLayout
                            Shader = shader
                            Entry = "main" }

                  use group =
                      gpu.CreateBindGroup("sample", layout, [| BindGroups.texture 0u texture; values.Binding 1u |])

                  use encoder = GpuEncoder.Create(gpu, "sample")
                  let pass = encoder.BeginComputePass "double"
                  pass.SetPipeline pipeline
                  pass.SetBindGroup(0, group)
                  pass.Dispatch(4, 1, 1)
                  pass.End()
                  encoder.Submit()

                  Expect.equal
                      (values.ReadBack())
                      (Array.init 4 (fun _ -> [| 0f; 1f; 0f; 1f |]) |> Array.concat)
                      "green at every level")
          }

          test "the pass timer reports GPU time per named pass without blocking" {
              withGpu (fun gpu ->
                  match GpuPassTimer.TryCreate(gpu, 4) with
                  | None -> Tests.skiptest "The adapter has no timestamp queries."
                  | Some timer ->
                      use timer = timer

                      Expect.isTrue
                          (timer.NanosecondsPerTick > 0.01 && timer.NanosecondsPerTick < 1000.0)
                          $"a plausible tick period, got {timer.NanosecondsPerTick} ns"

                      let count = 1 <<< 20
                      use values = StorageBuffer<float32>.Create(gpu, "timed values", count)

                      use layout =
                          gpu.CreateBindGroupLayout(
                              "timed layout",
                              [| BindGroupLayouts.storage 0u ShaderStage.Compute false |]
                          )

                      use pipelineLayout = gpu.CreatePipelineLayout("timed pipeline layout", [| layout |])
                      use shader = gpu.CreateShader("timed double", doubleShader)

                      use pipeline =
                          gpu.CreateComputePipeline
                              { Label = "timed double"
                                Layout = pipelineLayout
                                Shader = shader
                                Entry = "main" }

                      use group = gpu.CreateBindGroup("timed values", layout, [| values.Binding 0u |])
                      let mutable frames = 0

                      while timer.Latest("double").IsNone && frames < 200 do
                          timer.BeginFrame()
                          use encoder = GpuEncoder.Create(gpu, "timed frame")

                          let explicitPass = encoder.BeginComputePass("double", timer.Pass "double")
                          explicitPass.SetPipeline pipeline
                          explicitPass.SetBindGroup(0, group)
                          explicitPass.DispatchCovering(count, 64)
                          explicitPass.End()
                          encoder.TimeAs(timer, "double")
                          let scopedPass = encoder.BeginComputePass "double"
                          scopedPass.SetPipeline pipeline
                          scopedPass.SetBindGroup(0, group)
                          scopedPass.DispatchCovering(count, 64)
                          scopedPass.End()
                          encoder.StopTiming()
                          let untimed = encoder.BeginComputePass "double"
                          untimed.End()
                          timer.Resolve encoder
                          encoder.Submit()
                          gpu.Poll true
                          frames <- frames + 1

                      let ms = timer.Latest "double"
                      Expect.isTrue ms.IsSome "a result arrives within a few frames"
                      Expect.isTrue (ms.Value > 0.0 && ms.Value < 1000.0) $"a plausible duration, got {ms.Value} ms"

                      Expect.equal
                          timer.LatestTotal
                          ms
                          "the explicit and the scoped pass sum under one name; the pass after StopTiming is untimed"

                      Expect.equal (timer.Latest "missing") ValueNone "an unrecorded name has no time")
          }

          test "frame timings average per pass in first-seen order" {
              let frame index cpu gpu =
                  { FrameIndex = index
                    Width = 10
                    Height = 10
                    FrameIntervalMs = 20.0
                    CpuFrameMs = cpu
                    GpuTotalMs = gpu
                    Passes =
                      [| { Name = "main"
                           GpuMs = gpu
                           CpuMs = cpu }
                         { Name = "hud"
                           GpuMs = None
                           CpuMs = 1.0 } |] }

              let average =
                  FrameTiming.average [| frame 0L 2.0 (Some 4.0); frame 1L 4.0 None |]
                  |> Option.get

              Expect.equal average.Fps 50.0 "fps from the mean interval"
              Expect.equal average.CpuFrameMs 3.0 "mean CPU time"
              Expect.equal average.GpuTotalMs (Some 4.0) "GPU means only frames that were timed"
              Expect.equal (average.Passes |> Array.map _.Name) [| "main"; "hud" |] "first-seen order"
              Expect.equal average.Passes[1].GpuMs None "an untimed pass stays untimed"
              Expect.isNone (FrameTiming.average [||]) "no frames, no average"
          }

          test "the frame-rate meter reads after two frames and restarts after a stall" {
              let meter = FrameRateMeter()
              Expect.isNone (meter.Presented 0.0) "the first frame has no interval"
              Expect.equal (meter.Presented 10.0) (Some 10.0) "the interval since the previous frame"
              Expect.isNone meter.Reading "one interval is not a reading yet"
              meter.Presented 20.0 |> ignore
              Expect.equal meter.Reading (Some(100.0, 10.0)) "two intervals give a reading"
              meter.Presented 5000.0 |> ignore
              Expect.isNone meter.Reading "a stall restarts the reading"
          }

          test "disposal untracks resources" {
              withGpu (fun gpu ->
                  let before = gpu.ResourceCount

                  do
                      use owner = new GpuOwner()
                      owner.Own(gpu.CreateBuffer("owned a", BufferUsage.Uniform, 64UL)) |> ignore
                      owner.Own(gpu.CreateSampler("owned b", SamplerSpec.linearClamp)) |> ignore
                      Expect.equal gpu.ResourceCount (before + 2) "both are tracked"

                  Expect.equal gpu.ResourceCount before "the owner released both")
          } ]
