module Fenix.Render.Tests.FrameGraphTests

open System
open Expecto
open Fenix.Gpu

let private withGpu (body: GpuDevice -> unit) =
    if
        Environment.GetEnvironmentVariable("FENIX_GPU_REQUIRED") <> "1"
        && Environment.GetEnvironmentVariable("FENIX_GPU_SMOKE") <> "1"
    then
        Tests.skiptest "Set FENIX_GPU_SMOKE=1 to run the GPU tests."

    use gpu = GpuDevice.Create()
    body gpu
    gpu.ThrowIfValidationErrors()

let private format = TextureFormat.RGBA8Unorm
let private texture name = FrameTexture.transient name format 8 8
let private output = FrameTexture.output format 8 8
let private nothing () (_: RenderPass) = ()

let private paint name target reads : FramePass<unit> =
    FramePass.draw name [ FrameColor.clear target 0.0 0.0 0.0 1.0 ] None nothing
    |> FramePass.reading reads

let private rejects passes expected message =
    match FrameGraph.Create passes with
    | Ok graph -> failtest $"{message}, but it was accepted:\n{graph.Explain()}"
    | Error error ->
        Expect.equal error expected message
        Expect.isNotEmpty (FrameGraphError.describe error) "and it can be explained"

let private accepted passes =
    FrameGraph.Create passes
    |> Result.defaultWith (fun error -> failtest (FrameGraphError.describe error))

/// Adds one to the red byte of what it reads.
let private stepShader =
    """
@group(0) @binding(0) var source: texture_2d<f32>;

@vertex fn vs(@builtin(vertex_index) index: u32) -> @builtin(position) vec4<f32> {
    return vec4<f32>(f32((index << 1u) & 2u) * 2.0 - 1.0, f32(index & 2u) * 2.0 - 1.0, 0.0, 1.0);
}

@fragment fn fs(@builtin(position) at: vec4<f32>) -> @location(0) vec4<f32> {
    return textureLoad(source, vec2<i32>(at.xy), 0) + vec4<f32>(1.0 / 255.0, 0.0, 0.0, 0.0);
}
"""

/// Passes that each add one to the red of what they read.
let private stepper (gpu: GpuDevice) (owner: GpuOwner) =
    let layout =
        owner.Own(gpu.CreateBindGroupLayout("step", [| BindGroupLayouts.texture2d 0u ShaderStage.Fragment |]))

    let shader = owner.Own(gpu.CreateShader("step", stepShader))
    let pipelineLayout = owner.Own(gpu.CreatePipelineLayout("step", [| layout |]))

    let pipeline =
        owner.Own(gpu.CreateRenderPipeline(RenderPipelineSpec.create "step" pipelineLayout shader "vs" "fs" format))

    fun name source target ->
        FramePass.draw name [ FrameColor.clear target 0.0 0.0 0.0 0.0 ] None (fun _ pass ->
            pass.SetPipeline pipeline
            pass.Draw 3)
        |> FramePass.binding 0 layout [ FrameEntry.Texture(0u, source) ]

let private picture (gpu: GpuDevice) label width height =
    gpu.CreateTexture(
        TextureSpec.create
            label
            width
            height
            format
            (TextureUsage.RenderAttachment
             ||| TextureUsage.CopySrc
             ||| TextureUsage.CopyDst
             ||| TextureUsage.TextureBinding)
    )

let private byteOf (gpu: GpuDevice) texture index =
    let pixels = gpu.ReadTexture texture
    pixels[index]

let private submit (gpu: GpuDevice) record =
    use encoder = GpuEncoder.Create(gpu, "frame graph test")
    record encoder
    encoder.Submit()

let tests =
    testList
        "FrameGraph"
        [ test "a consistent frame is accepted and explains itself" {
              let graph =
                  accepted [ paint "scene" (texture "hdr") []; paint "output" output [ texture "hdr" ] ]

              Expect.isTrue (graph.IsStored(0, "hdr")) "a later pass reads it"
              Expect.equal (graph.Output |> Option.map _.Width) (Some 8) "the output is known"
              Expect.stringContains (graph.Explain()) "1. output: hdr -> output" "the text names passes and textures"
          }

          test "a blend can use a constant of the pass" {
              withGpu (fun gpu ->
                  use shader =
                      gpu.CreateShader(
                          "constant",
                          stepShader
                              .Replace(
                                  "textureLoad(source, vec2<i32>(at.xy), 0) + vec4<f32>(1.0 / 255.0, 0.0, 0.0, 0.0)",
                                  "vec4<f32>(1.0, 1.0, 1.0, 1.0)"
                              )
                              .Replace("@group(0) @binding(0) var source: texture_2d<f32>;", "")
                      )

                  use layout = gpu.CreatePipelineLayout("constant", [||])
                  let scaled = BlendComponent.add BlendFactor.Constant BlendFactor.Zero

                  use pipeline =
                      gpu.CreateRenderPipeline(
                          RenderPipelineSpec.create "constant" layout shader "vs" "fs" format
                          |> RenderPipelineSpec.withBlend (ColorBlend.Custom(scaled, scaled))
                      )

                  use target = picture gpu "constant" 8 8

                  submit gpu (fun encoder ->
                      let pass =
                          encoder.BeginRenderPass(
                              "constant",
                              [| ColorAttachment.clear target.View 0. 0. 0. 0. |],
                              ValueNone
                          )

                      pass.SetPipeline pipeline
                      pass.SetBlendConstant(0.2f, 0.4f, 0.6f, 1f)
                      pass.Draw 3
                      pass.End())

                  Expect.sequenceEqual ((gpu.ReadTexture target)[..3]) [| 51uy; 102uy; 153uy; 255uy |] "one byte each")
          }

          test "each inconsistency has its own error" {
              let a, b = texture "a", texture "b"
              let show = paint "output" output [ a ]
              rejects [ paint "p" a []; paint "p" output [ a ] ] (DuplicatePass "p") "names are unique"

              rejects
                  [ paint "p" a []; paint "q" (FrameTexture.transient "a" format 4 4) []; show ]
                  (DuplicateTexture "a")
                  "one name, one texture"

              rejects [ show; paint "late" a [] ] (ReadBeforeWrite("output", "a")) "order matters"
              rejects [ paint "p" a [ b; a ] ] (ReadBeforeWrite("p", "b")) "nothing wrote b"
              rejects [ paint "p" a []; paint "q" a [ a ]; show ] (ReadWhileWritten("q", "a")) "no feedback"
              rejects [ paint "p" a []; paint "idle" b []; show ] (DeadPass "idle") "nobody reads b"
              rejects [ paint "p" output []; paint "q" b [ output ] ] (OutputRead "q") "a window cannot be read"

              rejects
                  [ paint "p" a [] |> FramePass.onlyWhen (fun () -> true); show ]
                  (SkippableWrite("p", "a"))
                  "a skipped pass would leave it empty"

              accepted
                  [ paint "p" a []
                    FramePass.draw "over" [ FrameColor.load a ] None (fun () _ -> ())
                    |> FramePass.onlyWhen (fun () -> true)
                    show ]
              |> ignore

              rejects
                  [ paint "p" output []; paint "q" (FrameTexture.output format 4 4) [] ]
                  SeveralOutputs
                  "one picture"

              rejects
                  [ FramePass.draw
                        "p"
                        [ FrameColor.clear output 0.0 0.0 0.0 1.0 ]
                        (Some(FrameDepth.clear (FrameTexture.transient "z" TextureFormat.Depth32Float 4 8) 0f))
                        nothing ]
                  (AttachmentMismatch("p", "output", "z"))
                  "attachments share a size"

              rejects
                  [ FramePass.draw "p" [ FrameColor.load a ] None nothing; show ]
                  (ReadBeforeWrite("p", "a"))
                  "loading is reading"
          }

          test "only what is needed later is stored" {
              let samples = FrameTexture.multisampled "samples" format 8 8 4
              let depth = FrameTexture.multisampled "depth" TextureFormat.Depth32Float 8 8 4
              let resolved = texture "resolved"

              let scene =
                  FramePass.draw
                      "scene"
                      [ FrameColor.clear samples 0.0 0.0 0.0 1.0 |> FrameColor.resolvedInto resolved ]
                      (Some(FrameDepth.clear depth 0f))
                      nothing

              let plain = accepted [ scene; paint "output" output [ resolved ] ]
              Expect.isTrue (plain.IsStored(0, "resolved")) "the output reads it"
              Expect.isFalse (plain.IsStored(0, "samples")) "samples end with the pass"
              Expect.isFalse (plain.IsStored(0, "depth")) "so does depth"
              let deep = accepted [ scene; paint "output" output [ resolved; depth ] ]
              Expect.isTrue (deep.IsStored(0, "depth")) "unless somebody reads it"
          }

          test "textures whose lives do not overlap share memory" {
              let a, b, c = texture "a", texture "b", texture "c"

              let graph =
                  accepted [ paint "1" a []; paint "2" b [ a ]; paint "3" c [ b ]; paint "4" output [ c ] ]

              let memory =
                  graph.Textures |> Seq.map (fun use' -> use'.Texture.Name, use'.Memory) |> Map

              Expect.equal memory["a"] memory["c"] "a is over when c begins"
              Expect.notEqual memory["a"] memory["b"] "b is written while a is read"
          }

          test "a frame runs its passes over shared memory and reuses it between frames and sizes" {
              withGpu (fun gpu ->
                  use owner = new GpuOwner()
                  let step = stepper gpu owner
                  let source = owner.Own(picture gpu "source" 8 8)
                  source.WriteMip(0, ReadOnlySpan(Array.create (8 * 8 * 4) 10uy))
                  let mutable described = 0

                  let describe struct (width, height) =
                      described <- described + 1

                      let texture name =
                          FrameTexture.transient name format width height

                      FrameGraph.Create
                          [ step "1" (FrameTexture.Kept source) (texture "a")
                            step "2" (texture "a") (texture "b")
                            step "3" (texture "b") (texture "c")
                            step "4" (texture "c") (FrameTexture.output format width height) ]

                  use frame = new FrameRenderer<struct (int * int), unit>(gpu, describe)
                  use target = picture gpu "target" 8 8

                  let run (target: GpuTexture) =
                      submit gpu (fun encoder ->
                          frame.Run(encoder, struct (target.Width, target.Height), target.View, ()))

                  run target
                  Expect.equal (byteOf gpu target 0) 14uy "four steps"
                  let resources = gpu.ResourceCount
                  run target
                  run target
                  Expect.equal described 1 "described once"
                  Expect.equal gpu.ResourceCount resources "later frames create nothing"
                  use small = picture gpu "small" 4 4
                  run small
                  Expect.equal (byteOf gpu small 0) 14uy "the same frame at another size"
                  Expect.equal described 2 "described again"

                  Expect.equal
                      gpu.ResourceCount
                      (resources + 2)
                      "the old textures are gone; the new target and its view stay"

                  Expect.throwsT<ArgumentException>
                      (fun () -> submit gpu (fun encoder -> frame.Run(encoder, struct (8, 8), small.View, ())))
                      "an output of the wrong size is refused")
          }

          test "a pass of a frame leaves no garbage" {
              withGpu (fun gpu ->
                  use owner = new GpuOwner()
                  let step = stepper gpu owner
                  use target = picture gpu "target" 8 8

                  /// The least of several frames: a collection charges its own work to whoever is running.
                  let bytes count =
                      let describe () =
                          FrameGraph.Create
                              [ step "0" (FrameTexture.Kept(owner.Own(picture gpu "source" 8 8))) (texture "0")
                                for index in 1..count do
                                    step $"{index}" (texture $"{index - 1}") (texture $"{index}")
                                step "last" (texture $"{count}") output ]

                      use frame = new FrameRenderer<unit, unit>(gpu, describe)

                      let run () =
                          use encoder = GpuEncoder.Create(gpu, "garbage")
                          let before = GC.GetAllocatedBytesForCurrentThread()
                          frame.Run(encoder, (), target.View, ())
                          let after = GC.GetAllocatedBytesForCurrentThread()
                          encoder.Submit()
                          gpu.Poll true
                          after - before

                      List.init 60 (fun _ -> run ()) |> List.min

                  Expect.equal (bytes 20) (bytes 2) "twenty passes cost what two do"
                  Expect.isLessThan (bytes 2) 100L "and that is next to nothing")
          }

          test "a kept texture is redrawn only when asked, and copies restore it" {
              withGpu (fun gpu ->
                  use owner = new GpuOwner()
                  let step = stepper gpu owner
                  let source = owner.Own(picture gpu "source" 8 8)
                  let cache = owner.Own(picture gpu "cache" 8 8)
                  let work = owner.Own(picture gpu "work" 8 8)

                  let fill (value: byte) =
                      source.WriteMip(0, ReadOnlySpan(Array.create (8 * 8 * 4) value))

                  let graph =
                      FrameGraph.Create
                          [ step "cache" (FrameTexture.Kept source) (FrameTexture.Kept cache)
                            |> FramePass.onlyWhen id
                            FramePass.copy "restore" (FrameTexture.Kept cache) (FrameTexture.Redrawn work)
                            step "output" (FrameTexture.Redrawn work) output ]

                  use frame = new FrameRenderer<unit, bool>(gpu, (fun () -> graph))
                  use target = picture gpu "target" 8 8

                  let red wanted =
                      submit gpu (fun encoder -> frame.Run(encoder, (), target.View, wanted))
                      (byteOf gpu target 0)

                  fill 10uy
                  Expect.equal (red true) 12uy "drawn"
                  fill 50uy
                  Expect.equal (red false) 12uy "skipped: the cache still holds the first picture"
                  Expect.equal (red true) 52uy "redrawn")
          }

          test "a pass that fails names the problem and the next frame still works" {
              withGpu (fun gpu ->
                  let mutable broken = true

                  let graph =
                      FrameGraph.Create
                          [ FramePass.draw "output" [ FrameColor.clear output 0.0 1.0 0.0 1.0 ] None (fun () pass ->
                                if broken then
                                    pass.Draw 3) ]

                  use frame = new FrameRenderer<unit, unit>(gpu, (fun () -> graph))
                  use target = picture gpu "target" 8 8

                  let run () =
                      submit gpu (fun encoder -> frame.Run(encoder, (), target.View, ()))

                  Expect.throwsT<InvalidOperationException> run "a draw without a pipeline"
                  broken <- false
                  run ()
                  Expect.equal (byteOf gpu target 1) 255uy "green")
          } ]
