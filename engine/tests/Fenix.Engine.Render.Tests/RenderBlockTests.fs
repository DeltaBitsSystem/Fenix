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

let private record (gpu: GpuDevice) (passes: FramePass<unit> list) (target: GpuTextureView voption) =
    use frame = new FrameRenderer<unit, unit>(gpu, (fun () -> FrameGraph.Create passes))

    use encoder = GpuEncoder.Create(gpu, "test frame")

    match target with
    | ValueSome view -> frame.Run(encoder, (), view, ())
    | ValueNone -> frame.Run(encoder, (), ())

    encoder.Submit()

/// The whole output chain over a finished scene.
let private present (gpu: GpuDevice) (output: HdrOutputPass) (scene: GpuTexture) depth (target: GpuTexture) =
    let scene = FrameTexture.Kept scene
    let depth = depth |> Option.map FrameTexture.Kept |> Option.defaultValue scene

    record
        gpu
        [ yield! output.Prepare(scene, depth)
          output.Present(
              scene,
              depth,
              FrameTexture.output target.Format target.Width target.Height,
              (fun () (_: RenderPass) -> ())
          ) ]
        (ValueSome target.View)

let private shadowPass gpu shader layout change =
    new DirectionalShadowPass(
        gpu,
        change
            { DirectionalShadowSettings.Default with
                Resolution = 64
                DepthBias = 0
                SlopeScale = 0f },
        shader,
        "caster_vertex",
        [||],
        [| layout |]
    )

/// Draws the shadow passes, each caster at the depth `draw` answers for it.
let private castShadows (gpu: GpuDevice) (shadow: DirectionalShadowPass) (layout: GpuBindGroupLayout) draw =
    use owner = new GpuOwner()

    let passes =
        shadow.Passes(fun casters () pass ->
            let struct (depth, half) = draw casters

            let uniform =
                owner.Own(
                    gpu.CreateBufferWithData(
                        "caster",
                        BufferUsage.Uniform,
                        ReadOnlySpan [| depth; (if half then 1f else 0f); 0f; 0f |]
                    )
                )

            pass.SetBindGroup(0, owner.Own(gpu.CreateBindGroup("caster", layout, [| BindGroups.buffer 0u uniform |])))
            pass.Draw 3)

    let receiver =
        FramePass.encode "receiver" (fun () _ -> ())
        |> FramePass.reading shadow.Received

    record gpu (passes @ [ receiver ]) ValueNone

let private depths (gpu: GpuDevice) (texture: GpuTexture) =
    let bytes = gpu.ReadTexture texture
    Array.init (bytes.Length / 4) (fun index -> BitConverter.ToSingle(bytes, index * 4))

let private depthAt gpu texture index =
    float (Array.item index (depths gpu texture))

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
        [ test "stable light matrices move in whole shadow texels" {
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

                  present gpu pass source None target
                  let pixels = gpu.ReadTexture target
                  Expect.isTrue (abs (int pixels[0] - 118) <= 1) $"0.18 linear encodes to ~118, got {pixels[0]}"

                  pass.Settings <-
                      { pass.Settings with
                          Grade =
                              { ColorGrade.Neutral with
                                  ExposureStops = 1f
                                  Tint = Vector3(1f, 0f, 1f) } }

                  present gpu pass source None target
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


                  let render () =
                      present gpu pass source None target
                      let pixels = gpu.ReadTexture target
                      pixels[(16 * 32 + 22) * 4]

                  let dark = render ()

                  pass.Settings <-
                      settings
                          { BloomSettings.Default with
                              Mips = 3
                              Intensity = 0.5f }

                  Expect.equal pass.Shape.BloomMips 3 "the chain follows the settings"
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

                  present gpu pass source None target
                  let pixels = gpu.ReadTexture target
                  let red x y = int pixels[(y * 8 + x) * 4]

                  for y in 0..3 do
                      Expect.isLessThan (red 0 y) 5 "the dark half reaches the left edge"
                      Expect.isGreaterThan (red 7 y) 250 "the bright half reaches the right edge"
                      Expect.isTrue (red 3 y > red 0 y && red 3 y < red 4 y) "the step between them is smooth")
          }

          test "ambient occlusion darkens a wall beside a nearer box and nothing when it is off" {
              withGpu (fun gpu ->
                  let size = 64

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
                      present gpu pass source (Some depth) target
                      let pixels = gpu.ReadTexture target
                      let red x = pixels[(8 * size + x) * 4]
                      red 40, red 61

                  let occluded = pass.Settings

                  pass.Settings <-
                      { occluded with
                          AmbientOcclusion = AmbientOcclusionSettings.Off }

                  let plainBeside, plainAway = render ()
                  Expect.equal plainBeside plainAway "without occlusion the image is flat"

                  pass.Settings <- occluded
                  let beside, away = render ()
                  Expect.isLessThan beside (away - 4uy) "the wall beside the box is occluded"
                  Expect.isTrue (abs (int away - int plainAway) <= 2) "open wall stays lit")
          }

          test "the shadow pass caches static casters and draws dynamic ones on top" {
              withGpu (fun gpu ->
                  use shader = gpu.CreateShader("caster", casterShader)

                  use layout =
                      gpu.CreateBindGroupLayout("caster", [| BindGroupLayouts.uniform 0u ShaderStage.Vertex 16UL |])

                  use shadow = shadowPass gpu shader layout id
                  let asked = ResizeArray<ShadowCasters>()

                  let draw dynamic =
                      castShadows gpu shadow layout (fun casters ->
                          asked.Add casters

                          match casters with
                          | ShadowCasters.Dynamic -> struct (dynamic, true)
                          | _ -> struct (0.6f, false))

                  draw 0.25f
                  let map = depths gpu shadow.Map

                  Expect.floatClose
                      Accuracy.low
                      (float map[32 * 64 + 8])
                      0.25
                      "the dynamic caster is nearer on the left"

                  Expect.floatClose
                      Accuracy.low
                      (float map[32 * 64 + 56])
                      0.6
                      "the cached static depth fills the right"

                  draw 0.9f

                  Expect.floatClose
                      Accuracy.low
                      (depthAt gpu shadow.Map (32 * 64 + 8))
                      0.6
                      "each frame restores the cache before dynamic casters"

                  shadow.InvalidateStatic()
                  draw 0.9f

                  Expect.sequenceEqual
                      asked
                      [ ShadowCasters.Static
                        ShadowCasters.Dynamic
                        ShadowCasters.Dynamic
                        ShadowCasters.Static
                        ShadowCasters.Dynamic ]
                      "static casters are asked for once, until they are invalidated")
          }

          test "the wide cascade holds static casters apart from the main map" {
              withGpu (fun gpu ->
                  use shader = gpu.CreateShader("caster", casterShader)

                  use layout =
                      gpu.CreateBindGroupLayout("caster", [| BindGroupLayouts.uniform 0u ShaderStage.Vertex 16UL |])

                  use shadow =
                      shadowPass gpu shader layout (fun settings ->
                          { settings with
                              Wide =
                                  Some
                                      { Resolution = 32
                                        VertexEntry = "caster_wide_vertex" } })

                  castShadows gpu shadow layout (function
                      | ShadowCasters.Dynamic -> struct (1f, false)
                      | _ -> struct (0.8f, false))

                  let wide = depths gpu shadow.WideMap.Value
                  let main = depths gpu shadow.Map
                  Expect.hasLength wide (32 * 32) "the wide map has its own resolution"
                  Expect.floatClose Accuracy.low (float wide[16 * 32 + 16]) 0.4 "the wide caster used its own entry"
                  Expect.floatClose Accuracy.low (float main[32 * 64 + 32]) 0.8 "the main map keeps the static depth"
                  Expect.hasLength shadow.Received 2 "receivers read both maps")
          }

          test "a moving map keeps moving casters apart, and the static map is drawn once" {
              withGpu (fun gpu ->
                  use shader = gpu.CreateShader("caster", casterShader)

                  use layout =
                      gpu.CreateBindGroupLayout("caster", [| BindGroupLayouts.uniform 0u ShaderStage.Vertex 16UL |])

                  use shadow =
                      shadowPass gpu shader layout (fun settings ->
                          { settings with
                              Moving =
                                  Some
                                      { Resolution = 32
                                        VertexEntry = "caster_wide_vertex" } })

                  let draw still moving =
                      castShadows gpu shadow layout (function
                          | ShadowCasters.Dynamic -> struct (moving, false)
                          | _ -> struct (still, false))

                  let moving () =
                      depthAt gpu shadow.MovingMap.Value (16 * 32 + 16)

                  let still () = depthAt gpu shadow.Map (32 * 64 + 32)

                  draw 0.8f 0.5f
                  Expect.floatClose Accuracy.low (moving ()) 0.25 "drawn through its own entry"
                  Expect.floatClose Accuracy.low (still ()) 0.8 "the static map holds the static casters"
                  draw 0.3f 1f
                  Expect.floatClose Accuracy.low (moving ()) 0.5 "the moving map starts empty each frame"
                  Expect.floatClose Accuracy.low (still ()) 0.8 "the static map is not drawn again")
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

                  Expect.equal
                      (renderer.Stages |> Seq.map _.Name |> List.ofSeq)
                      [ "shadow"; "scene"; "resolve"; "bloom"; "output" ]
                      "each stage is timed")
          }

          test "a captured frame draws the same picture on another device" {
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
                              "captured"
                              160
                              90
                              (renderer :> ISceneRenderer).TargetFormat
                              TextureUsage.RenderAttachment
                      )

                  let path = IO.Path.Combine(IO.Path.GetTempPath(), $"{Guid.NewGuid()}.fenixframe")

                  try
                      // The second frame keeps the static shadow map of the first, which the capture must save.
                      for index in 1..2 do
                          use encoder = GpuEncoder.Create(gpu, "captured")
                          renderer.Record(encoder, target, scene)

                          if index = 2 then
                              FrameCapture.save path encoder

                          encoder.Submit()

                      let expected = gpu.ReadTexture target

                      use other = GpuDevice.Create()
                      use replay = FrameReplay.Open(other, path)
                      let drawn = replay.Draw() |> Option.bind _.Texture
                      other.ThrowIfValidationErrors()

                      Expect.isEmpty replay.Missing "everything the frame reads was saved"
                      Expect.equal (drawn |> Option.map other.ReadTexture) (Some expected) "the same bytes"
                  finally
                      IO.File.Delete path)
          }

          test "custom compute MSAA resolve preserves uniform color and tames extreme HDR fireflies" {
              withGpu (fun gpu ->
                  use resolve = new MsaaResolvePass(gpu)
                  let targets = SceneTargets.create 16 16 4

                  // Shader writes 0.25 on 3 samples and an extreme 1000.0 firefly on sample 0 via @builtin(sample_mask).
                  let fireflyShader =
                      gpu.CreateShader(
                          "msaa firefly",
                          """
@vertex fn vs(@builtin(vertex_index) index: u32) -> @builtin(position) vec4<f32> {
    let x = f32((index << 1u) & 2u);
    let y = f32(index & 2u);
    return vec4<f32>(x * 2.0 - 1.0, y * 2.0 - 1.0, 0.5, 1.0);
}
struct Out { @location(0) colour: vec4<f32>, @builtin(sample_mask) mask: u32 }
@fragment fn fsSpike() -> Out { return Out(vec4<f32>(1000.0, 1000.0, 1000.0, 1.0), 1u); }
"""
                      )

                  use _shader = fireflyShader
                  use layout = gpu.CreatePipelineLayout("msaa firefly", [||])

                  use pipeline =
                      gpu.CreateRenderPipeline(
                          RenderPipelineSpec.create
                              "msaa firefly"
                              layout
                              fireflyShader
                              "vs"
                              "fsSpike"
                              SceneTargets.hdrFormat
                          |> RenderPipelineSpec.withDepth ReversedDepth.opaque
                          |> RenderPipelineSpec.withSamples 4
                      )

                  use outputPass =
                      new HdrOutputPass(
                          gpu,
                          TextureFormat.RGBA8Unorm,
                          { HdrOutputSettings.Default with
                              ToneMapping = ToneMapping.Clamp
                              Bloom = BloomSettings.Off }
                      )

                  use target =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "msaa resolved out"
                              16
                              16
                              TextureFormat.RGBA8Unorm
                              (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
                      )

                  record
                      gpu
                      [ SceneTargets.draw "scene" targets (0.25, 0.25, 0.25) (fun () pass ->
                            pass.SetPipeline pipeline
                            pass.Draw 3)
                        yield! resolve.Resolve targets
                        yield! outputPass.Prepare(targets.Resolved, targets.Depth)
                        outputPass.Present(
                            targets.Resolved,
                            targets.Depth,
                            FrameTexture.output target.Format target.Width target.Height,
                            (fun () _ -> ())
                        ) ]
                      (ValueSome target.View)

                  let pixels = gpu.ReadTexture target
                  let center = pixels[(8 * 16 + 8) * 4]
                  // A naive linear hardware box resolve would average (1000 + 3*0.25)/4 = 250.2 -> clipped 255.
                  // Karis perceptual weighting keeps the center pixel well below clipping white.
                  Expect.isLessThan center 220uy $"Karis MSAA resolve should tame HDR firefly, got {center}"
                  Expect.isGreaterThan center 100uy $"base gray 0.25 stays preserved, got {center}")
          }

          test "HdrOutputPass RCAS boosts local edge contrast while leaving flat regions unchanged" {
              withGpu (fun gpu ->
                  use source =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "rcas source"
                              16
                              16
                              SceneTargets.hdrFormat
                              (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                      )

                  let values = Array.zeroCreate<float32> (16 * 16 * 4)

                  for y in 0..15 do
                      for x in 0..15 do
                          let v = if x < 8 then 0.20f else 0.45f
                          let o = (y * 16 + x) * 4
                          values[o] <- v
                          values[o + 1] <- v
                          values[o + 2] <- v
                          values[o + 3] <- 1f

                  source.WriteMip(0, ReadOnlySpan(halfBytes values))

                  use target =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "rcas output"
                              16
                              16
                              TextureFormat.RGBA8Unorm
                              (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
                      )

                  let baseSettings =
                      { HdrOutputSettings.Default with
                          ToneMapping = ToneMapping.Clamp
                          Bloom = BloomSettings.Off
                          Sharpness = 0f }

                  use pass = new HdrOutputPass(gpu, TextureFormat.RGBA8Unorm, baseSettings)
                  present gpu pass source None target
                  let soft = gpu.ReadTexture target

                  pass.Settings <- { baseSettings with Sharpness = 0.8f }
                  present gpu pass source None target
                  let sharp = gpu.ReadTexture target

                  let flatSoft = soft[(8 * 16 + 2) * 4]
                  let flatSharp = sharp[(8 * 16 + 2) * 4]
                  Expect.equal flatSharp flatSoft "flat area is untouched by RCAS"

                  let diffSoft = int soft[(8 * 16 + 8) * 4] - int soft[(8 * 16 + 7) * 4]
                  let diffSharp = int sharp[(8 * 16 + 8) * 4] - int sharp[(8 * 16 + 7) * 4]
                  Expect.isGreaterThan diffSharp diffSoft "RCAS increases local contrast across the edge")
          }

          test "HdrOutputPass Lanczos downsampling cleanly reduces a 2x supersampled scene" {
              withGpu (fun gpu ->
                  use source =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "ssaa source"
                              16
                              16
                              SceneTargets.hdrFormat
                              (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                      )

                  let values = Array.zeroCreate<float32> (16 * 16 * 4)

                  for y in 0..15 do
                      for x in 0..15 do
                          let v = if x < 8 then 0.1f else 0.8f
                          let o = (y * 16 + x) * 4
                          values[o] <- v
                          values[o + 1] <- v
                          values[o + 2] <- v
                          values[o + 3] <- 1f

                  source.WriteMip(0, ReadOnlySpan(halfBytes values))

                  use target =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "ssaa output"
                              8
                              8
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

                  present gpu pass source None target
                  let pixels = gpu.ReadTexture target
                  let left = pixels[(4 * 8 + 1) * 4]
                  let right = pixels[(4 * 8 + 6) * 4]
                  Expect.isLessThan left 110uy $"dark side downsamples accurately, got {left}"
                  Expect.isGreaterThan right 210uy $"bright side downsamples accurately, got {right}")
          }

          test "TemporalUpscalePass upscales HDR cleanly, accumulates history and drops it on Reset" {
              withGpu (fun gpu ->
                  use temporal = new TemporalUpscalePass(gpu)

                  use outputPass =
                      new HdrOutputPass(
                          gpu,
                          TextureFormat.RGBA8Unorm,
                          { HdrOutputSettings.Default with
                              ToneMapping = ToneMapping.Clamp
                              Bloom = BloomSettings.Off }
                      )

                  use target =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "temporal output"
                              16
                              16
                              TextureFormat.RGBA8Unorm
                              (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
                      )

                  let vp =
                      Matrix4x4.CreateLookAt(Vector3(0f, 2f, 5f), Vector3.Zero, Vector3.UnitY)
                      * Projection.reversed (Matrix4x4.CreatePerspectiveFieldOfView(1f, 1f, 0.1f, 100f))

                  let mutable inv = Matrix4x4.Identity
                  Matrix4x4.Invert(vp, &inv) |> ignore

                  let runFrame (r, g, b) =
                      let targets = SceneTargets.create 8 8 1
                      let jitter = temporal.NextJitter()
                      temporal.PrepareFrame(vp, inv, jitter, 8, 8, 16, 16, 0.1f, 100f)

                      let upscaled, tPasses =
                          temporal.Resolve(targets.Resolved, targets.Depth, None, 16, 16)

                      record
                          gpu
                          [ SceneTargets.draw "scene" targets (r, g, b) (fun () _ -> ())
                            yield! tPasses
                            yield! outputPass.Prepare(upscaled, targets.Depth)
                            outputPass.Present(
                                upscaled,
                                targets.Depth,
                                FrameTexture.output target.Format target.Width target.Height,
                                (fun () _ -> ())
                            ) ]
                          (ValueSome target.View)

                      gpu.ReadTexture target

                  // Two warm frames of uniform green, then cut to pure red after Reset().
                  let green1 = runFrame (0.0, 0.5, 0.0)
                  let green2 = runFrame (0.0, 0.5, 0.0)
                  let center = (8 * 16 + 8) * 4
                  Expect.isGreaterThan green1[center + 1] 160uy "frame 1 writes green"
                  Expect.isGreaterThan green2[center + 1] 160uy "frame 2 accumulates green cleanly"
                  Expect.isLessThan green2[center] 8uy "no red contamination"

                  temporal.Reset()
                  let cut = runFrame (0.6, 0.0, 0.0)
                  Expect.isGreaterThan cut[center] 180uy "after Reset, new red scene appears immediately"
                  Expect.isLessThan cut[center + 1] 8uy "after Reset, zero green ghosting remains")
          } ]

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs [| CLIArguments.Sequenced |] argv tests
