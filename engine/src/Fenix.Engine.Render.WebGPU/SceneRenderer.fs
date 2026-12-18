namespace Fenix.Engine.Render.WebGPU

open System
open System.Collections.Generic
open System.Numerics
open Fenix.Engine.Core
open Fenix.Gpu
open Silk.NET.WebGPU

[<RequireQualifiedAccess>]
type ScenePass =
    | Shadow
    | Main
    | Bloom
    | Output

[<RequireQualifiedAccess>]
type SceneTarget =
    | ShadowMap
    | SceneColor
    | SceneDepth
    | HdrResolve
    | BloomChain
    | FrameTarget

/// The scene renderer's frame, checked once when the module loads.
module SceneFramePlan =
    let passes: PassIo<ScenePass, SceneTarget> list =
        [ { Pass = ScenePass.Shadow
            Reads = []
            Writes = [ SceneTarget.ShadowMap ] }
          // The multisampled color resolves into the HDR target inside the main pass.
          { Pass = ScenePass.Main
            Reads = [ SceneTarget.ShadowMap ]
            Writes = [ SceneTarget.SceneColor; SceneTarget.SceneDepth; SceneTarget.HdrResolve ] }
          { Pass = ScenePass.Bloom
            Reads = [ SceneTarget.HdrResolve ]
            Writes = [ SceneTarget.BloomChain ] }
          { Pass = ScenePass.Output
            Reads = [ SceneTarget.HdrResolve; SceneTarget.BloomChain ]
            Writes = [ SceneTarget.FrameTarget ] } ]

    let plan =
        match FramePlan.create [] [ SceneTarget.FrameTarget ] passes with
        | Ok plan -> plan
        | Error error -> invalidOp (FramePlan.describe error)

type SceneRendererSettings =
    { Samples: int
      Shadow: DirectionalShadowSettings
      Output: HdrOutputSettings }

    static member Default =
        { Samples = 4
          Shadow =
            { DirectionalShadowSettings.Default with
                CacheStatic = false }
          Output =
            { HdrOutputSettings.Default with
                Grade =
                    { ColorGrade.Neutral with
                        Vignette = 0.07f } } }

type private GpuMesh =
    { Vertices: GpuBuffer
      Indices: GpuBuffer
      IndexCount: int }

/// Renders a `Scene` with PBR meshes, a procedural or equirect sky, a ground grid, a directional
/// shadow map and the HDR output chain. Built from the generic blocks of this package: reversed
/// depth scene targets, `DirectionalShadowPass` and `HdrOutputPass`.
[<Sealed>]
type WebGpuSceneRenderer(gpu: GpuDevice, sceneAt: TimeSpan -> Scene, settings: SceneRendererSettings) =
    let targetFormat = TextureFormat.Rgba8Unorm
    let frameFloats = 92
    let objectStrideBytes = 256
    let objectUniformBytes = 160UL
    let objectFloats = objectStrideBytes / sizeof<float32>
    let samples = max 1 settings.Samples
    let owner = new GpuOwner()

    let frameUniforms =
        owner.Own(
            gpu.CreateBuffer("scene frame", BufferUsage.Uniform ||| BufferUsage.CopyDst, uint64 (frameFloats * 4))
        )

    let frameLayout =
        owner.Own(
            gpu.CreateBindGroupLayout(
                "scene frame",
                [| BindGroupLayouts.uniform 0u (ShaderStage.Vertex ||| ShaderStage.Fragment) (uint64 (frameFloats * 4))
                   BindGroupLayouts.texture2d 1u ShaderStage.Fragment
                   BindGroupLayouts.sampler 2u ShaderStage.Fragment |]
            )
        )

    let objectLayout =
        owner.Own(
            gpu.CreateBindGroupLayout(
                "scene object",
                [| BindGroupLayouts.dynamicUniform 0u (ShaderStage.Vertex ||| ShaderStage.Fragment) objectUniformBytes |]
            )
        )

    let materialLayout =
        owner.Own(
            gpu.CreateBindGroupLayout(
                "scene material",
                Array.init 10 (fun index ->
                    if index % 2 = 0 then
                        BindGroupLayouts.texture2d (uint32 index) ShaderStage.Fragment
                    else
                        BindGroupLayouts.sampler (uint32 index) ShaderStage.Fragment)
            )
        )

    let shader = owner.Own(gpu.CreateShader("scene", SceneShader.source))

    let meshLayout =
        VertexBufferSpec.perVertex [ VertexFormat.Float32x3; VertexFormat.Float32x3; VertexFormat.Float32x2 ]

    let shadow =
        owner.Own(
            new DirectionalShadowPass(
                gpu,
                settings.Shadow,
                shader,
                "shadow_vertex",
                [| meshLayout |],
                [| frameLayout; objectLayout |]
            )
        )

    let meshPipelineLayout =
        owner.Own(
            gpu.CreatePipelineLayout(
                "scene mesh",
                [| frameLayout; objectLayout; materialLayout; shadow.ReceiverLayout |]
            )
        )

    let framePipelineLayout =
        owner.Own(gpu.CreatePipelineLayout("scene frame", [| frameLayout |]))

    let meshPipeline =
        owner.Own(
            gpu.CreateRenderPipeline(
                RenderPipelineSpec.create
                    "scene mesh"
                    meshPipelineLayout
                    shader
                    "cube_vertex"
                    "cube_fragment"
                    SceneTargets.hdrFormat
                |> RenderPipelineSpec.withVertexBuffers [| meshLayout |]
                |> RenderPipelineSpec.withDepth ReversedDepth.opaque
                |> RenderPipelineSpec.withCull CullMode.Back
                |> RenderPipelineSpec.withSamples samples
            )
        )

    let skyPipeline =
        owner.Own(
            gpu.CreateRenderPipeline(
                RenderPipelineSpec.create
                    "scene sky"
                    framePipelineLayout
                    shader
                    "sky_vertex"
                    "sky_fragment"
                    SceneTargets.hdrFormat
                |> RenderPipelineSpec.withDepth ReversedDepth.background
                |> RenderPipelineSpec.withSamples samples
            )
        )

    let gridPipeline =
        owner.Own(
            gpu.CreateRenderPipeline(
                RenderPipelineSpec.create
                    "scene grid"
                    meshPipelineLayout
                    shader
                    "grid_vertex"
                    "grid_fragment"
                    SceneTargets.hdrFormat
                |> RenderPipelineSpec.withVertexBuffers [| meshLayout |]
                |> RenderPipelineSpec.withDepth ReversedDepth.testOnly
                |> RenderPipelineSpec.withBlend ColorBlend.Alpha
                |> RenderPipelineSpec.withSamples samples
            )
        )

    let targets = owner.Own(SceneTargets.create gpu "scene" 1 1 samples)
    let output = owner.Own(new HdrOutputPass(gpu, targetFormat, settings.Output))

    let solidTexture label format (pixel: byte[]) =
        let texture =
            owner.Own(
                gpu.CreateTexture(
                    TextureSpec.create label 1 1 format (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                )
            )

        texture.WriteMip(0, ReadOnlySpan pixel)
        texture

    let environmentFallback =
        solidTexture "scene environment fallback" TextureFormat.Rgba8Unorm [| 0uy; 0uy; 0uy; 255uy |]

    let whiteSrgb =
        solidTexture "scene white srgb" TextureFormat.Rgba8UnormSrgb [| 255uy; 255uy; 255uy; 255uy |]

    let whiteLinear =
        solidTexture "scene white linear" TextureFormat.Rgba8Unorm [| 255uy; 255uy; 255uy; 255uy |]

    let flatNormal =
        solidTexture "scene flat normal" TextureFormat.Rgba8Unorm [| 128uy; 128uy; 255uy; 255uy |]

    let environmentSampler =
        owner.Own(
            gpu.CreateSampler(
                "scene environment",
                { SamplerSpec.linearRepeat with
                    AddressV = AddressMode.ClampToEdge }
            )
        )

    let defaultSampler =
        owner.Own(gpu.CreateSampler("scene material default", SamplerSpec.linearRepeat))

    let addressMode wrap =
        match wrap with
        | TextureWrap.Repeat -> AddressMode.Repeat
        | TextureWrap.MirroredRepeat -> AddressMode.MirrorRepeat
        | TextureWrap.ClampToEdge -> AddressMode.ClampToEdge

    let filterMode filter =
        match filter with
        | TextureFilter.Nearest -> FilterMode.Nearest
        | TextureFilter.Linear -> FilterMode.Linear

    let samplers = Dictionary<TextureSampler, GpuSampler>(HashIdentity.Structural)

    let getSampler (sampler: TextureSampler) =
        match samplers.TryGetValue sampler with
        | true, value -> value
        | _ ->
            let value =
                gpu.CreateSampler(
                    "scene material",
                    { SamplerSpec.linearRepeat with
                        AddressU = addressMode sampler.WrapU
                        AddressV = addressMode sampler.WrapV
                        MagFilter = filterMode sampler.MagFilter
                        MinFilter = filterMode sampler.MinFilter }
                )

            samplers[sampler] <- value
            value

    let textures =
        Dictionary<struct (string * TextureColorSpace), GpuTexture>(HashIdentity.Structural)

    let getTexture (texture: Fenix.Engine.Core.Texture option) (fallback: GpuTexture) =
        match texture with
        | Some value when value.Width > 0 && value.Height > 0 && not value.Mips.IsEmpty ->
            let key = struct (value.Id, value.ColorSpace)

            match textures.TryGetValue key with
            | true, uploaded -> uploaded
            | _ ->
                let format =
                    match value.ColorSpace with
                    | TextureColorSpace.Srgb -> TextureFormat.Rgba8UnormSrgb
                    | TextureColorSpace.Linear -> TextureFormat.Rgba8Unorm

                let uploaded =
                    gpu.CreateTexture(
                        TextureSpec.create
                            value.Id
                            value.Width
                            value.Height
                            format
                            (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                        |> TextureSpec.withMips value.Mips.Length
                    )

                value.Mips
                |> List.iteri (fun level pixels -> uploaded.WriteMip(level, ReadOnlySpan pixels))

                textures[key] <- uploaded
                uploaded
        | _ -> fallback

    let buildMaterialGroup (textureSet: TextureSet option) =
        let channels =
            match textureSet with
            | None -> [| None; None; None; None; None |]
            | Some value ->
                [| value.BaseColor
                   value.Normal
                   value.MetallicRoughness
                   value.Occlusion
                   value.Emissive |]

        let fallbacks = [| whiteSrgb; flatNormal; whiteLinear; whiteLinear; whiteSrgb |]

        let entries =
            Array.init 10 (fun binding ->
                let channel = channels[binding / 2]

                if binding % 2 = 0 then
                    BindGroups.texture (uint32 binding) (getTexture channel fallbacks[binding / 2])
                else
                    let sampler =
                        match channel with
                        | Some texture -> getSampler texture.Sampler
                        | None -> defaultSampler

                    BindGroups.sampler (uint32 binding) sampler)

        gpu.CreateBindGroup("scene material", materialLayout, entries)

    let defaultMaterialGroup = owner.Own(buildMaterialGroup None)

    let materialGroups = Dictionary<TextureSet, GpuBindGroup>(HashIdentity.Reference)

    let getMaterialGroup (textureSet: TextureSet option) =
        match textureSet with
        | None -> defaultMaterialGroup
        | Some value ->
            match materialGroups.TryGetValue value with
            | true, group -> group
            | _ ->
                let group = buildMaterialGroup textureSet
                materialGroups[value] <- group
                group

    let makeFrameGroup (environment: GpuTexture) =
        gpu.CreateBindGroup(
            "scene frame",
            frameLayout,
            [| BindGroups.buffer 0u frameUniforms
               BindGroups.texture 1u environment
               BindGroups.sampler 2u environmentSampler |]
        )

    let mutable frameGroup = makeFrameGroup environmentFallback
    let mutable frameEnvironment: Fenix.Engine.Core.Texture option = None

    let ensureFrameGroup (scene: Scene) =
        let environment = scene.Environment |> Option.bind (fun value -> value.Texture)

        let changed =
            match environment, frameEnvironment with
            | None, None -> false
            | Some next, Some current -> not (obj.ReferenceEquals(next, current))
            | _ -> true

        if changed then
            (frameGroup :> IDisposable).Dispose()
            frameGroup <- makeFrameGroup (getTexture environment environmentFallback)
            frameEnvironment <- environment

    let meshes = Dictionary<Mesh, GpuMesh>(HashIdentity.Reference)

    let getMesh (mesh: Mesh) =
        match meshes.TryGetValue mesh with
        | true, value -> value
        | _ ->
            let value =
                { Vertices =
                    gpu.CreateBufferWithData("scene mesh vertices", BufferUsage.Vertex, ReadOnlySpan mesh.Vertices)
                  Indices = gpu.CreateBufferWithData("scene mesh indices", BufferUsage.Index, ReadOnlySpan mesh.Indices)
                  IndexCount = mesh.Indices.Length }

            meshes[mesh] <- value
            value

    let groundMesh = getMesh (Meshes.plane 150f)

    let frameData = Array.zeroCreate<float32> frameFloats
    let mutable objectCapacity = 0
    let mutable objectData: float32[] = [||]
    let mutable objectUniforms: GpuBuffer option = None
    let mutable objectGroup: GpuBindGroup option = None
    let mutable visible: int[] = Array.zeroCreate 64
    let mutable disposed = false

    let ensureObjectCapacity count =
        if count > objectCapacity || objectGroup.IsNone then
            let capacity = max 64 (max count (objectCapacity * 2))
            objectGroup |> Option.iter (fun group -> (group :> IDisposable).Dispose())
            objectUniforms |> Option.iter (fun buffer -> (buffer :> IDisposable).Dispose())

            let buffer =
                gpu.CreateBuffer(
                    "scene objects",
                    BufferUsage.Uniform ||| BufferUsage.CopyDst,
                    uint64 (capacity * objectStrideBytes)
                )

            objectUniforms <- Some buffer

            objectGroup <-
                Some(
                    gpu.CreateBindGroup(
                        "scene objects",
                        objectLayout,
                        [| BindGroups.bufferRange 0u buffer 0UL objectUniformBytes |]
                    )
                )

            objectData <- Array.zeroCreate (capacity * objectFloats)
            objectCapacity <- capacity

    let ensureVisibleCapacity count =
        if visible.Length < count then
            visible <- Array.zeroCreate (max count (visible.Length * 2))

    let writeColor (data: float32[]) offset (color: Vector3) alpha =
        data[offset] <- color.X
        data[offset + 1] <- color.Y
        data[offset + 2] <- color.Z
        data[offset + 3] <- alpha

    let writeFrameUniforms (scene: Scene) (viewProjection: Matrix4x4) (lightViewProjection: Matrix4x4) =
        let data = frameData
        Math.writeGpu data 0 viewProjection
        writeColor data 16 scene.Camera.Position 0f
        writeColor data 20 (Vector3.Normalize scene.SunDirection) scene.Ambient
        writeColor data 24 scene.SunColor 1f

        let grid =
            match scene.Grid with
            | Some value -> value
            | None -> GridSettings.Default

        writeColor data 28 grid.MinorColor 0f
        writeColor data 32 grid.MajorColor 0f
        writeColor data 36 grid.AxisColor 0f
        writeColor data 40 scene.SkyColor 1f
        writeColor data 44 scene.HorizonColor 1f
        data[48] <- grid.Extent
        data[49] <- grid.FadeStart
        data[50] <- grid.FadeEnd
        data[51] <- grid.Strength
        data[52] <- scene.Fog.Start
        data[53] <- scene.Fog.End
        data[54] <- scene.Fog.Strength
        data[55] <- 0f
        Math.writeGpu data 56 lightViewProjection

        match scene.Shadow with
        | Some value ->
            data[72] <- value.Bias
            data[74] <- 1f
        | None ->
            data[72] <- 0f
            data[74] <- 0f

        data[73] <- shadow.TexelSize
        data[75] <- if scene.Environment.IsSome then 1f else 0f

        let mutable inverse = Matrix4x4.Identity

        if not (Matrix4x4.Invert(viewProjection, &inverse)) then
            inverse <- Matrix4x4.Identity

        Math.writeGpu data 76 inverse
        frameUniforms.Write(ReadOnlySpan data)

    let writeObjectUniforms (objects: SceneObject[]) =
        ensureObjectCapacity objects.Length
        let data = objectData

        for index in 0 .. objects.Length - 1 do
            let sceneObject = objects[index]
            let offset = index * objectFloats
            let model = sceneObject.Transform.Matrix
            let normal = Math.normalMatrix model
            Math.writeGpu data offset model
            data[offset + 16] <- normal.M11
            data[offset + 17] <- normal.M21
            data[offset + 18] <- normal.M31
            data[offset + 19] <- 0f
            data[offset + 20] <- normal.M12
            data[offset + 21] <- normal.M22
            data[offset + 22] <- normal.M32
            data[offset + 23] <- 0f
            data[offset + 24] <- normal.M13
            data[offset + 25] <- normal.M23
            data[offset + 26] <- normal.M33
            data[offset + 27] <- 0f
            writeColor data (offset + 28) sceneObject.Material.Albedo sceneObject.Material.Metallic
            writeColor data (offset + 32) sceneObject.Material.Emissive sceneObject.Material.Roughness
            data[offset + 36] <- sceneObject.Material.NormalScale
            data[offset + 37] <- sceneObject.Material.OcclusionStrength
            data[offset + 38] <- 0f
            data[offset + 39] <- 0f

        if objects.Length > 0 then
            objectUniforms.Value.Write(ReadOnlySpan(data, 0, objects.Length * objectFloats))

    let drawMesh (pass: RenderPass) (mesh: GpuMesh) =
        pass.SetVertexBuffer(0, mesh.Vertices)
        pass.SetIndexBuffer(mesh.Indices, IndexFormat.Uint32)
        pass.DrawIndexed mesh.IndexCount

    let lightViewProjection (scene: Scene) =
        match scene.Shadow with
        | Some value ->
            DirectionalLight.stableViewProjection scene.SunDirection value.Center value.Extent shadow.Resolution
        | None -> Matrix4x4.Identity

    let recordShadow (encoder: GpuEncoder) (scene: Scene) (light: Matrix4x4) =
        let count = SceneCulling.visibleInto light scene.Objects (Span visible)
        let pass = shadow.Begin(encoder, ShadowCasters.Dynamic)
        pass.SetBindGroup(0, frameGroup)

        for slot in 0 .. count - 1 do
            let index = visible[slot]
            pass.SetBindGroup(1, objectGroup.Value, uint32 (index * objectStrideBytes))
            drawMesh pass (getMesh scene.Objects[index].Mesh)

        pass.End()

    let recordMain (encoder: GpuEncoder) (scene: Scene) (viewProjection: Matrix4x4) =
        let sky = scene.SkyColor

        let pass =
            encoder.BeginRenderPass(
                targets.ColorAttachment(ClearColor(float sky.X, float sky.Y, float sky.Z, 1.0)),
                ReversedDepth.clearAttachment targets StoreOp.Discard
            )

        let count = SceneCulling.visibleInto viewProjection scene.Objects (Span visible)

        if count > 0 then
            pass.SetPipeline meshPipeline
            pass.SetBindGroup(0, frameGroup)
            pass.SetBindGroup(3, shadow.ReceiverGroup)

            for slot in 0 .. count - 1 do
                let index = visible[slot]
                let sceneObject = scene.Objects[index]
                pass.SetBindGroup(1, objectGroup.Value, uint32 (index * objectStrideBytes))
                pass.SetBindGroup(2, getMaterialGroup sceneObject.Material.Textures)
                drawMesh pass (getMesh sceneObject.Mesh)

        pass.SetPipeline skyPipeline
        pass.SetBindGroup(0, frameGroup)
        pass.Draw 3

        if scene.Grid.IsSome then
            pass.SetPipeline gridPipeline
            pass.SetBindGroup(0, frameGroup)
            pass.SetBindGroup(1, objectGroup.Value, 0u)
            pass.SetBindGroup(2, defaultMaterialGroup)
            pass.SetBindGroup(3, shadow.ReceiverGroup)
            drawMesh pass groundMesh

        pass.End()

    new(gpu: GpuDevice, sceneAt: TimeSpan -> Scene) =
        new WebGpuSceneRenderer(gpu, sceneAt, SceneRendererSettings.Default)

    member _.Plan = SceneFramePlan.plan
    member _.Targets = targets
    member _.Shadow = shadow
    member _.Output = output

    /// Records one frame of `scene` into `target` (a render attachment of `TargetFormat`).
    member _.Record(encoder: GpuEncoder, target: GpuTexture, scene: Scene) =
        if disposed then
            raise (ObjectDisposedException(nameof WebGpuSceneRenderer))

        let width = target.Width
        let height = target.Height
        targets.Resize(width, height) |> ignore

        match targets.Depth with
        | Some depth -> output.Bind(targets.Output, depth)
        | None -> output.Bind targets.Output

        let aspect = float32 width / float32 (max 1 height)
        let camera = scene.Camera
        output.SetProjection(camera.NearPlane, camera.FarPlane, camera.FieldOfView, aspect)
        ensureFrameGroup scene
        ensureVisibleCapacity scene.Objects.Length

        let viewProjection =
            camera.ReversedViewProjection aspect

        let light = lightViewProjection scene
        writeFrameUniforms scene viewProjection light
        writeObjectUniforms scene.Objects

        if scene.Shadow.IsSome then
            recordShadow encoder scene light

        recordMain encoder scene viewProjection
        output.Encode(encoder, target.View)

    interface ISceneRenderer with
        member _.TargetFormat = targetFormat
        member _.WantsNextFrame = true

        member this.Render frame =
            if frame.Width > 0 && frame.Height > 0 then
                this.Record(frame.Encoder, frame.Target, sceneAt frame.Elapsed)

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                for mesh in meshes.Values do
                    (mesh.Vertices :> IDisposable).Dispose()
                    (mesh.Indices :> IDisposable).Dispose()

                for group in materialGroups.Values do
                    (group :> IDisposable).Dispose()

                for texture in textures.Values do
                    (texture :> IDisposable).Dispose()

                for sampler in samplers.Values do
                    (sampler :> IDisposable).Dispose()

                objectGroup |> Option.iter (fun group -> (group :> IDisposable).Dispose())
                objectUniforms |> Option.iter (fun buffer -> (buffer :> IDisposable).Dispose())
                (frameGroup :> IDisposable).Dispose()
                (owner :> IDisposable).Dispose()
