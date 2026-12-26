module Fenix.Engine.Render.Tests.RenderBlockTests

open System
open System.Numerics
open Expecto
open Fenix.Engine.Core
open Fenix.Engine.Render.WebGPU
open Fenix.Gpu

let private gpuRequested () =
    Environment.GetEnvironmentVariable("FENIX_GPU_REQUIRED") = "1"
    || Environment.GetEnvironmentVariable("FENIX_GPU_SMOKE") = "1"

let private withGpu (body: GpuDevice -> unit) =
    if not (gpuRequested ()) then
        Tests.skiptest "Set FENIX_GPU_SMOKE=1 to run the engine GPU tests."

    use gpu = GpuDevice.Create()
    body gpu
    gpu.ThrowIfValidationErrors()

let private halfBytes (values: float32[]) =
    let bytes = Array.zeroCreate<byte> (values.Length * 2)

    for index in 0 .. values.Length - 1 do
        BitConverter.TryWriteBytes(Span(bytes, index * 2, 2), Half.op_Explicit values[index])
        |> ignore

    bytes

/// A 4x4 HDR texture filled with one linear color.
let private hdrSource (gpu: GpuDevice) (r: float32) (g: float32) (b: float32) =
    let texture =
        gpu.CreateTexture(
            TextureSpec.create
                "hdr source"
                4
                4
                SceneTargets.hdrFormat
                (TextureUsage.TextureBinding
                 ||| TextureUsage.CopyDst
                 ||| TextureUsage.RenderAttachment)
        )

    texture.WriteMip(0, ReadOnlySpan(halfBytes (Array.init 64 (fun index -> [| r; g; b; 1f |][index % 4]))))
    texture

let private output (gpu: GpuDevice) format =
    gpu.CreateTexture(
        TextureSpec.create "hdr output" 4 4 format (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
    )

/// Draws one full-screen triangle at a constant depth.
let private casterShader =
    """
struct Caster { depth: vec4<f32> }
@group(0) @binding(0) var<uniform> caster: Caster;

@vertex fn caster_vertex(@builtin(vertex_index) index: u32) -> @builtin(position) vec4<f32> {
    let x = f32((index << 1u) & 2u);
    let y = f32(index & 2u);
    // depth.y < 0.5 covers the whole map; otherwise only the left half.
    let scale = select(2.0, 1.0, caster.depth.y > 0.5);
    return vec4<f32>(x * scale - 1.0, y * 2.0 - 1.0, caster.depth.x, 1.0);
}

// The wide cascade sees the same caster at half its depth, so a test can tell which map it hit.
@vertex fn caster_wide_vertex(@builtin(vertex_index) index: u32) -> @builtin(position) vec4<f32> {
    let x = f32((index << 1u) & 2u);
    let y = f32(index & 2u);
    return vec4<f32>(x * 2.0 - 1.0, y * 2.0 - 1.0, caster.depth.x * 0.5, 1.0);
}
"""

let private depths (gpu: GpuDevice) (texture: GpuTexture) =
    let bytes = gpu.ReadTexture texture
    Array.init (bytes.Length / 4) (fun index -> BitConverter.ToSingle(bytes, index * 4))

let private skinShader =
    SkinShader.declarations 0 0
    + """
struct Input { position: vec4<f32>, joints: vec4<u32>, weights: vec4<f32> }
@group(0) @binding(1) var<storage, read> inputs: array<Input>;
@group(0) @binding(2) var<storage, read_write> outputs: array<vec4<f32>>;

@compute @workgroup_size(64) fn skin(@builtin(global_invocation_id) id: vec3<u32>) {
    if (id.x >= arrayLength(&inputs)) { return; }
    let input = inputs[id.x];
    outputs[id.x] = skinMatrix(input.joints, input.weights) * vec4<f32>(input.position.xyz, 1.0);
}
"""

[<Struct; Runtime.InteropServices.StructLayout(Runtime.InteropServices.LayoutKind.Sequential)>]
type private SkinInput =
    { Position: Vector4
      J0: uint32
      J1: uint32
      J2: uint32
      J3: uint32
      Weights: Vector4 }

let tests =
    testList
        "Fenix.Engine.Render"
        [ test "the scene frame plan is valid and fully live" {
              let plan = SceneFramePlan.plan
              Expect.hasLength plan.Passes 4 "shadow, main, bloom, output"

              Expect.isEmpty
                  (FramePlan.unusedWrites plan
                   |> List.except [ SceneTarget.SceneColor; SceneTarget.SceneDepth ])
                  "only the MSAA attachments are transient"

              Expect.equal (FramePlan.live plan).Length 4 "every pass feeds the output"
          }

          test "stable light matrices move in whole shadow texels" {
              let at x =
                  DirectionalLight.stableViewProjection (Vector3(0.3f, 1f, 0.2f)) (Vector3(x, 0f, 0f)) 10f 1024

              let origin (matrix: Matrix4x4) =
                  let point = Vector4.Transform(Vector4(0f, 0f, 0f, 1f), matrix)
                  point.X * 512f

              for x in [ 0f; 0.013f; 0.4f; 3.71f ] do
                  let texel = origin (at x)
                  Expect.floatClose Accuracy.medium (float texel) (Math.Round(float texel)) $"origin snapped at x = {x}"
          }

          test "a fitted light matrix holds its points, keeps casters toward the light and zooms in steps" {
              let light = Vector3.Normalize(Vector3(0.3f, 1f, 0.2f))

              let fitted (size: float32) (x: float32) =
                  let corners =
                      [| Vector3(x - size, 0f, -size)
                         Vector3(x + size, 0f, -size)
                         Vector3(x + size, 0f, size)
                         Vector3(x - size, 0f, size) |]

                  struct (corners, DirectionalLight.fit light (ReadOnlySpan corners) 20f 1024)

              let project (matrix: Matrix4x4) (point: Vector3) =
                  Vector4.Transform(Vector4(point, 1f), matrix)

              for size in [ 0.4f; 5f; 61f ] do
                  let struct (corners, matrix) = fitted size 7.3f

                  for corner in corners do
                      let clip = project matrix corner
                      Expect.isLessThan (abs clip.X) 1f "inside across"
                      Expect.isLessThan (abs clip.Y) 1f "inside along"
                      let caster = project matrix (corner + light * 19f)
                      Expect.isGreaterThan caster.Z 0f "a caster within reach is in front of the near plane"
                      Expect.isLessThan caster.Z clip.Z "and nearer to the light"
                      Expect.floatClose Accuracy.medium (float caster.X) (float clip.X) "its shadow falls on the corner"

              let scale (matrix: Matrix4x4) =
                  Vector3(matrix.M11, matrix.M21, matrix.M31).Length()

              let struct (_, near) = fitted 10f 0f
              let struct (_, nudged) = fitted 10.02f 0.37f

              Expect.floatClose
                  Accuracy.medium
                  (float (scale near))
                  (float (scale nudged))
                  "a small zoom keeps the texels"

              let moved = (project nudged Vector3.Zero - project near Vector3.Zero) * 512f
              Expect.isLessThan (abs (moved.X - MathF.Round moved.X)) 0.01f "a pan moves whole texels"
              Expect.isLessThan (abs (moved.Y - MathF.Round moved.Y)) 0.01f "on both axes"

              let struct (_, wide) = fitted 60f 0f
              Expect.isGreaterThan (scale near) (4f * scale wide) "a close view gets finer texels"
          }

          test "the HDR output tone maps, grades and encodes sRGB" {
              withGpu (fun gpu ->
                  use source = hdrSource gpu 0.18f 0.18f 0.18f
                  use target = output gpu TextureFormat.RGBA8Unorm

                  use pass =
                      new HdrOutputPass(
                          gpu,
                          TextureFormat.RGBA8Unorm,
                          { HdrOutputSettings.Default with
                              ToneMapping = ToneMapping.Clamp
                              Bloom = BloomSettings.Off }
                      )

                  pass.Bind source
                  use encoder = GpuEncoder.Create(gpu, "hdr test")
                  pass.Encode(encoder, target.View)
                  encoder.Submit()
                  let pixels = gpu.ReadTexture target
                  Expect.isTrue (abs (int pixels[0] - 118) <= 1) $"0.18 linear encodes to ~118, got {pixels[0]}"

                  pass.Settings <-
                      { pass.Settings with
                          Grade =
                              { ColorGrade.Neutral with
                                  ExposureStops = 1f
                                  Tint = Vector3(1f, 0f, 1f) } }

                  use encoder = GpuEncoder.Create(gpu, "hdr test graded")
                  pass.Encode(encoder, target.View)
                  encoder.Submit()
                  let graded = gpu.ReadTexture target
                  Expect.isTrue (abs (int graded[0] - 160) <= 2) $"one stop up, 0.36 encodes to ~160, got {graded[0]}"
                  Expect.isLessThan graded[1] 8uy "the tint removes green")
          }

          test "bloom spreads a bright pixel into its neighbours" {
              withGpu (fun gpu ->
                  use source =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "bloom source"
                              32
                              32
                              SceneTargets.hdrFormat
                              (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                      )

                  let values = Array.zeroCreate<float32> (32 * 32 * 4)

                  for y in 14..17 do
                      for x in 14..17 do
                          let offset = (y * 32 + x) * 4
                          values[offset] <- 40f
                          values[offset + 1] <- 40f
                          values[offset + 2] <- 40f

                  for index in 3..4 .. values.Length - 1 do
                      values[index] <- 1f

                  source.WriteMip(0, ReadOnlySpan(halfBytes values))

                  use target =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "bloom output"
                              32
                              32
                              TextureFormat.RGBA8Unorm
                              (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
                      )

                  let settings bloom =
                      { HdrOutputSettings.Default with
                          Bloom = bloom }

                  use pass =
                      new HdrOutputPass(gpu, TextureFormat.RGBA8Unorm, settings BloomSettings.Off)

                  pass.Bind source

                  let render () =
                      use encoder = GpuEncoder.Create(gpu, "bloom test")
                      pass.Encode(encoder, target.View)
                      encoder.Submit()
                      let pixels = gpu.ReadTexture target
                      pixels[(16 * 32 + 22) * 4]

                  let dark = render ()

                  pass.Settings <-
                      settings
                          { BloomSettings.Default with
                              Mips = 3
                              Intensity = 0.5f }

                  Expect.equal pass.BloomMipCount 3 "the chain follows the settings"
                  let glowing = render ()
                  Expect.equal dark 0uy "without bloom the neighbour stays black"
                  Expect.isGreaterThan glowing 10uy "bloom lights the neighbour")
          }

          test "a scene drawn smaller than its target is enlarged to fill it" {
              withGpu (fun gpu ->
                  use source =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "small scene"
                              2
                              1
                              SceneTargets.hdrFormat
                              (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                      )

                  source.WriteMip(0, ReadOnlySpan(halfBytes [| 0f; 0f; 0f; 1f; 1f; 1f; 1f; 1f |]))

                  use target =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "large output"
                              8
                              4
                              TextureFormat.RGBA8Unorm
                              (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
                      )

                  use pass =
                      new HdrOutputPass(
                          gpu,
                          TextureFormat.RGBA8Unorm,
                          { HdrOutputSettings.Default with
                              ToneMapping = ToneMapping.Clamp
                              Bloom = BloomSettings.Off }
                      )

                  pass.Bind source
                  use encoder = GpuEncoder.Create(gpu, "enlarged output")
                  pass.Encode(encoder, target.View)
                  encoder.Submit()
                  let pixels = gpu.ReadTexture target
                  let red x y = int pixels[(y * 8 + x) * 4]

                  for y in 0..3 do
                      Expect.isLessThan (red 0 y) 5 "the dark half reaches the left edge"
                      Expect.isGreaterThan (red 7 y) 250 "the bright half reaches the right edge"
                      Expect.isTrue (red 3 y > red 0 y && red 3 y < red 4 y) "the step between them is smooth")
          }

          test "ambient occlusion darkens a wall beside a nearer box and nothing without depth" {
              withGpu (fun gpu ->
                  let size = 16

                  use source =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "ao source"
                              size
                              size
                              SceneTargets.hdrFormat
                              (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                      )

                  source.WriteMip(
                      0,
                      ReadOnlySpan(
                          halfBytes (Array.init (size * size * 4) (fun index -> if index % 4 = 3 then 1f else 0.5f))
                      )
                  )

                  use depth =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "ao depth"
                              size
                              size
                              ReversedDepth.format
                              (TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding)
                      )

                  use shader = gpu.CreateShader("caster", casterShader)

                  use layout =
                      gpu.CreateBindGroupLayout("caster", [| BindGroupLayouts.uniform 0u ShaderStage.Vertex 16UL |])

                  use pipelineLayout = gpu.CreatePipelineLayout("caster", [| layout |])

                  use pipeline =
                      gpu.CreateRenderPipeline(
                          RenderPipelineSpec.depthOnly
                              "caster"
                              pipelineLayout
                              shader
                              "caster_vertex"
                              ReversedDepth.opaque
                      )

                  use wall =
                      gpu.CreateBuffer("wall", BufferUsage.Uniform ||| BufferUsage.CopyDst, 16UL)

                  use box = gpu.CreateBuffer("box", BufferUsage.Uniform ||| BufferUsage.CopyDst, 16UL)
                  wall.Write(ReadOnlySpan [| 0.01f; 0f; 0f; 0f |])
                  box.Write(ReadOnlySpan [| 0.011f; 1f; 0f; 0f |])
                  use wallGroup = gpu.CreateBindGroup("wall", layout, [| BindGroups.buffer 0u wall |])
                  use boxGroup = gpu.CreateBindGroup("box", layout, [| BindGroups.buffer 0u box |])

                  do
                      use encoder = GpuEncoder.Create(gpu, "ao depth")

                      let pass =
                          encoder.BeginDepthPass(
                              "test depth",
                              DepthAttachment.clear depth.View ReversedDepth.clear StoreOp.Store
                          )

                      pass.SetPipeline pipeline
                      pass.SetBindGroup(0, wallGroup)
                      pass.Draw 3
                      pass.SetBindGroup(0, boxGroup)
                      pass.Draw 3
                      pass.End()
                      encoder.Submit()

                  use target =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "ao output"
                              size
                              size
                              TextureFormat.RGBA8Unorm
                              (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
                      )

                  use pass =
                      new HdrOutputPass(
                          gpu,
                          TextureFormat.RGBA8Unorm,
                          { HdrOutputSettings.Default with
                              ToneMapping = ToneMapping.Clamp
                              Bloom = BloomSettings.Off
                              AmbientOcclusion =
                                  { AmbientOcclusionSettings.Default with
                                      Intensity = 1f
                                      Radius = 2f } }
                      )

                  pass.SetProjection(0.1f, 100f, 1.0f, 1f)

                  let render () =
                      use encoder = GpuEncoder.Create(gpu, "ao output")
                      pass.Encode(encoder, target.View)
                      encoder.Submit()
                      let pixels = gpu.ReadTexture target
                      let red x = pixels[(2 * size + x) * 4]
                      red 10, red 15

                  pass.Bind source
                  let plainBeside, plainAway = render ()
                  Expect.equal plainBeside plainAway "without depth the image is flat"

                  pass.Bind(source, depth)
                  let beside, away = render ()
                  Expect.isLessThan beside (away - 4uy) "the wall beside the box is occluded"
                  Expect.isTrue (abs (int away - int plainAway) <= 2) "open wall stays lit")
          }

          test "the shadow pass caches static casters and draws dynamic ones on top" {
              withGpu (fun gpu ->
                  use shader = gpu.CreateShader("caster", casterShader)

                  use layout =
                      gpu.CreateBindGroupLayout("caster", [| BindGroupLayouts.uniform 0u ShaderStage.Vertex 16UL |])

                  use uniform =
                      gpu.CreateBuffer("caster", BufferUsage.Uniform ||| BufferUsage.CopyDst, 16UL)

                  use group =
                      gpu.CreateBindGroup("caster", layout, [| BindGroups.buffer 0u uniform |])

                  use shadow =
                      new DirectionalShadowPass(
                          gpu,
                          { DirectionalShadowSettings.Default with
                              Resolution = 64
                              DepthBias = 0
                              SlopeScale = 0f },
                          shader,
                          "caster_vertex",
                          [||],
                          [| layout |]
                      )

                  let draw casters depth half =
                      uniform.Write(ReadOnlySpan [| depth; (if half then 1f else 0f); 0f; 0f |])
                      use encoder = GpuEncoder.Create(gpu, "shadow test")
                      let pass = shadow.Begin(encoder, casters)
                      pass.SetBindGroup(0, group)
                      pass.Draw 3
                      pass.End()
                      encoder.Submit()

                  Expect.isFalse shadow.StaticReady "nothing cached yet"
                  draw ShadowCasters.Static 0.6f false
                  Expect.isTrue shadow.StaticReady "static casters cached"
                  draw ShadowCasters.Dynamic 0.25f true

                  let map = depths gpu shadow.Map
                  let left = map[32 * 64 + 8]
                  let right = map[32 * 64 + 56]
                  Expect.floatClose Accuracy.low (float left) 0.25 "the dynamic caster is nearer on the left"
                  Expect.floatClose Accuracy.low (float right) 0.6 "the cached static depth fills the right"

                  draw ShadowCasters.Dynamic 0.9f true
                  let again = depths gpu shadow.Map

                  Expect.floatClose
                      Accuracy.low
                      (float again[32 * 64 + 8])
                      0.6
                      "each frame restores the cache before dynamic casters"

                  shadow.InvalidateStatic()
                  Expect.isFalse shadow.StaticReady "invalidation drops the cache"
                  draw ShadowCasters.Dynamic 0.4f true
                  let cleared = depths gpu shadow.Map

                  Expect.floatClose
                      Accuracy.low
                      (float cleared[32 * 64 + 56])
                      1.0
                      "without a cache the map clears to far")
          }

          test "the wide cascade holds static casters apart from the main map" {
              withGpu (fun gpu ->
                  use shader = gpu.CreateShader("caster", casterShader)

                  use layout =
                      gpu.CreateBindGroupLayout("caster", [| BindGroupLayouts.uniform 0u ShaderStage.Vertex 16UL |])

                  use uniform =
                      gpu.CreateBuffer("caster", BufferUsage.Uniform ||| BufferUsage.CopyDst, 16UL)

                  use group =
                      gpu.CreateBindGroup("caster", layout, [| BindGroups.buffer 0u uniform |])

                  use shadow =
                      new DirectionalShadowPass(
                          gpu,
                          { DirectionalShadowSettings.Default with
                              Resolution = 64
                              DepthBias = 0
                              SlopeScale = 0f
                              Wide =
                                  Some
                                      { Resolution = 32
                                        VertexEntry = "caster_wide_vertex" } },
                          shader,
                          "caster_vertex",
                          [||],
                          [| layout |]
                      )

                  let draw casters depth =
                      uniform.Write(ReadOnlySpan [| depth; 0f; 0f; 0f |])
                      use encoder = GpuEncoder.Create(gpu, "wide shadow test")
                      let pass = shadow.Begin(encoder, casters)
                      pass.SetBindGroup(0, group)
                      pass.Draw 3
                      pass.End()
                      encoder.Submit()

                  draw ShadowCasters.Static 0.8f
                  draw ShadowCasters.WideStatic 0.8f
                  draw ShadowCasters.Dynamic 1f

                  let wide =
                      match shadow.WideMap with
                      | Some map -> depths gpu map
                      | None -> failtest "a wide cascade was requested"

                  let main = depths gpu shadow.Map
                  Expect.hasLength wide (32 * 32) "the wide map has its own resolution"
                  Expect.floatClose Accuracy.low (float wide[16 * 32 + 16]) 0.4 "the wide caster used its own entry"
                  Expect.floatClose Accuracy.low (float main[32 * 64 + 32]) 0.8 "the main map keeps the static depth"

                  Expect.throwsT<InvalidOperationException>
                      (fun () ->
                          use plain =
                              new DirectionalShadowPass(
                                  gpu,
                                  DirectionalShadowSettings.Default,
                                  shader,
                                  "caster_vertex",
                                  [||],
                                  [| layout |]
                              )

                          use encoder = GpuEncoder.Create(gpu, "no wide cascade")
                          plain.Begin(encoder, ShadowCasters.WideStatic) |> ignore)
                      "a pass without a wide cascade refuses wide casters")
          }

          test "a moving map keeps moving casters apart, and the static map is drawn once" {
              withGpu (fun gpu ->
                  use shader = gpu.CreateShader("caster", casterShader)

                  use layout =
                      gpu.CreateBindGroupLayout("caster", [| BindGroupLayouts.uniform 0u ShaderStage.Vertex 16UL |])

                  use uniform =
                      gpu.CreateBuffer("caster", BufferUsage.Uniform ||| BufferUsage.CopyDst, 16UL)

                  use group =
                      gpu.CreateBindGroup("caster", layout, [| BindGroups.buffer 0u uniform |])

                  use shadow =
                      new DirectionalShadowPass(
                          gpu,
                          { DirectionalShadowSettings.Default with
                              Resolution = 64
                              DepthBias = 0
                              SlopeScale = 0f
                              Moving =
                                  Some
                                      { Resolution = 32
                                        VertexEntry = "caster_wide_vertex" } },
                          shader,
                          "caster_vertex",
                          [||],
                          [| layout |]
                      )

                  let draw casters depth =
                      uniform.Write(ReadOnlySpan [| depth; 0f; 0f; 0f |])
                      use encoder = GpuEncoder.Create(gpu, "moving shadow test")
                      let pass = shadow.Begin(encoder, casters)
                      pass.SetBindGroup(0, group)
                      pass.Draw 3
                      pass.End()
                      encoder.Submit()

                  let moving () =
                      match shadow.MovingMap with
                      | Some map -> (depths gpu map)[16 * 32 + 16]
                      | None -> failtest "a moving map was requested"

                  let still () = (depths gpu shadow.Map)[32 * 64 + 32]

                  draw ShadowCasters.Static 0.8f
                  Expect.isTrue shadow.StaticReady "the static map needs no second pass"
                  draw ShadowCasters.Dynamic 0.5f
                  Expect.floatClose Accuracy.low (float (moving ())) 0.25 "drawn through its own entry"
                  Expect.floatClose Accuracy.low (float (still ())) 0.8 "the static map is left alone"
                  draw ShadowCasters.Dynamic 1f
                  Expect.floatClose Accuracy.low (float (moving ())) 0.5 "the moving map starts empty each frame")
          }

          test "the skin palette drives GPU skinning like the CPU reference" {
              withGpu (fun gpu ->
                  let parents = [| -1; 0 |]

                  let bind =
                      [| BonePose.Identity
                         { BonePose.Identity with
                             Translation = Vector3(1f, 0f, 0f) } |]

                  let skeleton =
                      Skeleton.create [| "root"; "elbow" |] parents (Skeleton.inverseBindFromPoses parents bind)
                      |> Result.defaultWith failwith

                  let poses =
                      [| { BonePose.Identity with
                             Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.7f) }
                         { bind[1] with
                             Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -0.4f) } |]

                  let locals = Array.zeroCreate<Matrix4x4> 2
                  let world = Array.zeroCreate<Matrix4x4> 2
                  let matrices = Array.zeroCreate<Matrix4x4> 2
                  Skeleton.localMatrices (ReadOnlySpan poses) (Span locals)
                  Skeleton.computePalette skeleton (ReadOnlySpan locals) (Span world) (Span matrices)

                  let vertices =
                      [| SkinnedVertex.rigid (Vector3(0.5f, 0.2f, 0f)) Vector3.UnitY Vector2.Zero 0
                         SkinnedVertex.rigid (Vector3(1.8f, -0.1f, 0.3f)) Vector3.UnitY Vector2.Zero 1
                         { SkinnedVertex.rigid (Vector3(1f, 0f, 0f)) Vector3.UnitY Vector2.Zero 0 with
                             Joint1 = 1us
                             Weights = Vector4(0.3f, 0.7f, 0f, 0f) } |]

                  let inputs =
                      vertices
                      |> Array.map (fun vertex ->
                          { Position = Vector4(vertex.Position, 1f)
                            J0 = uint32 vertex.Joint0
                            J1 = uint32 vertex.Joint1
                            J2 = uint32 vertex.Joint2
                            J3 = uint32 vertex.Joint3
                            Weights = vertex.Weights })

                  use palette = new SkinPalette(gpu, "test palette", 2)
                  palette.Upload(ReadOnlySpan matrices)
                  use inputBuffer = StorageBuffer<SkinInput>.Create(gpu, "skin inputs", inputs.Length)
                  inputBuffer.Write(ReadOnlySpan inputs)
                  use outputBuffer = StorageBuffer<Vector4>.Create(gpu, "skin outputs", inputs.Length)

                  use layout =
                      gpu.CreateBindGroupLayout(
                          "skin",
                          [| SkinPalette.LayoutEntry(0u, ShaderStage.Compute)
                             BindGroupLayouts.storage 1u ShaderStage.Compute true
                             BindGroupLayouts.storage 2u ShaderStage.Compute false |]
                      )

                  use pipelineLayout = gpu.CreatePipelineLayout("skin", [| layout |])
                  use shader = gpu.CreateShader("skin", skinShader)

                  use pipeline =
                      gpu.CreateComputePipeline
                          { Label = "skin"
                            Layout = pipelineLayout
                            Shader = shader
                            Entry = "skin" }

                  use group =
                      gpu.CreateBindGroup(
                          "skin",
                          layout,
                          [| palette.Binding 0u; inputBuffer.Binding 1u; outputBuffer.Binding 2u |]
                      )

                  use encoder = GpuEncoder.Create(gpu, "skin test")
                  let pass = encoder.BeginComputePass "test"
                  pass.SetPipeline pipeline
                  pass.SetBindGroup(0, group)
                  pass.DispatchCovering(inputs.Length, 64)
                  pass.End()
                  encoder.Submit()

                  let skinned = outputBuffer.ReadBack()

                  for index in 0 .. vertices.Length - 1 do
                      let expected = SkinnedVertex.skinPosition (ReadOnlySpan matrices) vertices[index]
                      let actual = Vector3(skinned[index].X, skinned[index].Y, skinned[index].Z)

                      Expect.isLessThan
                          (Vector3.Distance(expected, actual))
                          1e-4f
                          $"vertex {index}: {expected} vs {actual}")
          }

          test "the scene renderer draws a frame with shadows and HDR output" {
              withGpu (fun gpu ->
                  let scene =
                      { Scene.Empty with
                          Objects =
                              [| { Mesh = Meshes.cube
                                   Transform = Transform.At(Vector3(0f, 1f, 0f))
                                   Material = Material.Diffuse(Vector3(0.9f, 0.4f, 0.2f)) } |]
                          Shadow =
                              Some
                                  { Center = Vector3.Zero
                                    Extent = 8f
                                    Bias = 0.002f } }

                  use renderer = new WebGpuSceneRenderer(gpu, (fun _ -> scene))

                  use target =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "scene test"
                              160
                              90
                              (renderer :> ISceneRenderer).TargetFormat
                              (TextureUsage.RenderAttachment
                               ||| TextureUsage.CopySrc
                               ||| TextureUsage.TextureBinding)
                      )

                  for _ in 1..2 do
                      use encoder = GpuEncoder.Create(gpu, "scene test")
                      renderer.Record(encoder, target, scene)
                      encoder.Submit()

                  let pixels = gpu.ReadTexture target
                  let center = (45 * 160 + 80) * 4
                  let corner = (2 * 160 + 2) * 4
                  Expect.isGreaterThan pixels[center] pixels[center + 2] "the orange cube fills the center"
                  Expect.isLessThan pixels[corner] pixels[corner + 2] "the blue sky fills the corner"
                  Expect.equal renderer.Targets.Samples 4 "MSAA scene targets"
                  Expect.equal renderer.Targets.Output.Width 160 "targets follow the frame size")
          } ]

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs [| CLIArguments.Sequenced |] argv tests
