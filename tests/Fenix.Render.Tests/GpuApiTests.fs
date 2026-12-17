module Fenix.Render.Tests.GpuApiTests

open System
open Expecto
open Fenix.Gpu
open Silk.NET.WebGPU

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
                  let pass = encoder.BeginComputePass()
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

          test "a RenderPipelineSpec renders into RenderTargets and resolves MSAA" {
              withGpu (fun gpu ->
                  use targets =
                      RenderTargets.Create(
                          gpu,
                          { Label = "spec test"
                            Width = 32
                            Height = 16
                            Samples = 4
                            ColorFormat = TextureFormat.Rgba8Unorm
                            DepthFormat = None }
                      )

                  use shader = gpu.CreateShader("solid", solidShader)
                  use layout = gpu.CreatePipelineLayout("solid", [||])
                  use cache = new PipelineCache<RenderPipelineSpec, GpuRenderPipeline>()

                  let spec =
                      RenderPipelineSpec.create "solid" layout shader "vs" "fs" TextureFormat.Rgba8Unorm
                      |> RenderPipelineSpec.withSamples 4

                  let pipeline = cache.GetOrAdd(spec, gpu.CreateRenderPipeline)
                  let same = cache.GetOrAdd({ spec with Label = "solid" }, gpu.CreateRenderPipeline)
                  Expect.isTrue (obj.ReferenceEquals(pipeline, same)) "equal specs share one pipeline"

                  use encoder = GpuEncoder.Create(gpu, "spec test")

                  let pass =
                      encoder.BeginRenderPass(targets.ColorAttachment(ClearColor(1.0, 0.0, 0.0, 1.0)), ValueNone)

                  pass.SetPipeline pipeline
                  pass.Draw 3
                  pass.End()
                  encoder.Submit()

                  let pixels = gpu.ReadTexture targets.Output
                  Expect.equal pixels.Length (32 * 16 * 4) "tightly packed rows"

                  Expect.equal
                      (pixels[0], pixels[1], pixels[2], pixels[3])
                      (0uy, 255uy, 0uy, 255uy)
                      "the triangle covers the target"

                  Expect.isTrue (targets.Resize(64, 64)) "a new size rebuilds the attachments"
                  Expect.isFalse (targets.Resize(64, 64)) "the same size keeps them"
                  Expect.equal targets.Output.Width 64 "the resolve follows the size")
          }

          test "textures upload regions and read back" {
              withGpu (fun gpu ->
                  use texture =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "upload"
                              4
                              2
                              TextureFormat.Rgba8Unorm
                              (TextureUsage.CopyDst ||| TextureUsage.CopySrc ||| TextureUsage.TextureBinding)
                      )

                  let data = Array.init (4 * 2 * 4) byte
                  texture.WriteMip(0, ReadOnlySpan data)
                  Expect.equal (gpu.ReadTexture texture) data "the bytes round-trip"

                  Expect.throwsT<ArgumentException>
                      (fun () -> texture.Write(TextureRegion.rect 0 0 4 2, 16, ReadOnlySpan(Array.zeroCreate<byte> 8)))
                      "a short upload is rejected")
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
