#nowarn "9" "51"

namespace Fenix.Engine.Render.WebGPU

open System
open System.Collections.Generic
open System.Numerics
open System.Runtime.InteropServices
open Fenix.Engine.Core
open Fenix.Gpu
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

module private Native =
    let withUtf8 (text: string) (action: nativeptr<byte> -> 'T) =
        let address = Marshal.StringToCoTaskMemUTF8 text

        try
            action (NativePtr.ofNativeInt<byte> address)
        finally
            Marshal.FreeCoTaskMem address

    let checkPointer (label: string) (pointer: nativeptr<'T>) =
        if NativePtr.toNativeInt pointer = 0n then
            invalidOp $"WebGPU could not create {label}."

type private GpuMesh =
    { VertexBuffer: GpuBuffer
      IndexBuffer: GpuBuffer
      VertexBytes: uint64
      IndexBytes: uint64
      IndexCount: uint32 }

/// Renders an engine Scene into the offscreen colour texture the Fenix presenter
/// composes. The scene is a pure function of time, so the renderer owns no
/// simulation state: it only owns GPU resources.
type WebGpuSceneRenderer(gpu: GpuDevice, sceneAt: TimeSpan -> Scene) =

    let FrameBytes = 368UL
    let ObjectStrideBytes = 256
    let ObjectUniformBytes = 160UL
    let InitialObjectCapacity = 64
    let SampleCount = 4u
    let ShadowSize = 2048

    let frameUniforms =
        gpu.CreateBuffer(BufferUsage.Uniform ||| BufferUsage.CopyDst, FrameBytes, "scene frame uniforms")

    let bufferLayoutEntry (binding: uint32) (visibility: ShaderStage) (dynamicOffset: bool) (minSize: uint64) =
        let mutable layout = BufferBindingLayout()
        layout.Type <- BufferBindingType.Uniform
        layout.HasDynamicOffset <- Silk.NET.Core.Bool32(dynamicOffset)
        layout.MinBindingSize <- minSize

        let mutable entry = BindGroupLayoutEntry()
        entry.Binding <- binding
        entry.Visibility <- visibility
        entry.Buffer <- layout
        entry

    let frameTextureEntry =
        let mutable texture = TextureBindingLayout()
        texture.SampleType <- TextureSampleType.Float
        texture.ViewDimension <- TextureViewDimension.Dimension2D
        texture.Multisampled <- Silk.NET.Core.Bool32(false)

        let mutable entry = BindGroupLayoutEntry()
        entry.Binding <- 1u
        entry.Visibility <- ShaderStage.Fragment
        entry.Texture <- texture
        entry

    let frameSamplerEntry =
        let mutable sampler = SamplerBindingLayout()
        sampler.Type <- SamplerBindingType.Filtering

        let mutable entry = BindGroupLayoutEntry()
        entry.Binding <- 2u
        entry.Visibility <- ShaderStage.Fragment
        entry.Sampler <- sampler
        entry

    let frameLayout =
        gpu.CreateBindGroupLayout(
            "scene frame",
            [| bufferLayoutEntry 0u (ShaderStage.Vertex ||| ShaderStage.Fragment) false FrameBytes
               frameTextureEntry
               frameSamplerEntry |]
        )

    let environmentSampler =
        gpu.CreateSampler(AddressMode.Repeat, AddressMode.ClampToEdge, FilterMode.Linear, FilterMode.Linear)

    let environmentFallback =
        let texture =
            gpu.CreateTexture(
                1,
                1,
                TextureFormat.Rgba8Unorm,
                TextureUsage.TextureBinding ||| TextureUsage.CopyDst,
                "environment fallback"
            )

        gpu.WriteTexture(texture, 0, 0, 1, 1, 4, [| 0uy; 0uy; 0uy; 255uy |])
        texture

    let objectLayout =
        gpu.CreateBindGroupLayout(
            "scene object",
            [| bufferLayoutEntry 0u (ShaderStage.Vertex ||| ShaderStage.Fragment) true ObjectUniformBytes |]
        )

    let textureLayout =
        let mutable texture = TextureBindingLayout()
        texture.SampleType <- TextureSampleType.Float
        texture.ViewDimension <- TextureViewDimension.Dimension2D
        texture.Multisampled <- Silk.NET.Core.Bool32(false)

        let mutable sampler = SamplerBindingLayout()
        sampler.Type <- SamplerBindingType.Filtering

        let textureEntry (binding: uint32) =
            let mutable entry = BindGroupLayoutEntry()
            entry.Binding <- binding
            entry.Visibility <- ShaderStage.Fragment
            entry.Texture <- texture
            entry

        let samplerEntry (binding: uint32) =
            let mutable entry = BindGroupLayoutEntry()
            entry.Binding <- binding
            entry.Visibility <- ShaderStage.Fragment
            entry.Sampler <- sampler
            entry

        gpu.CreateBindGroupLayout(
            "scene material",
            [| textureEntry 0u
               samplerEntry 1u
               textureEntry 2u
               samplerEntry 3u
               textureEntry 4u
               samplerEntry 5u
               textureEntry 6u
               samplerEntry 7u
               textureEntry 8u
               samplerEntry 9u |]
        )

    let shadowLayout =
        let mutable texture = TextureBindingLayout()
        texture.SampleType <- TextureSampleType.Depth
        texture.ViewDimension <- TextureViewDimension.Dimension2D
        texture.Multisampled <- Silk.NET.Core.Bool32(false)

        let mutable textureEntry = BindGroupLayoutEntry()
        textureEntry.Binding <- 0u
        textureEntry.Visibility <- ShaderStage.Fragment
        textureEntry.Texture <- texture

        let mutable sampler = SamplerBindingLayout()
        sampler.Type <- SamplerBindingType.Comparison

        let mutable samplerEntry = BindGroupLayoutEntry()
        samplerEntry.Binding <- 1u
        samplerEntry.Visibility <- ShaderStage.Fragment
        samplerEntry.Sampler <- sampler

        gpu.CreateBindGroupLayout("scene shadow", [| textureEntry; samplerEntry |])

    let framePipelineLayout = gpu.CreatePipelineLayout("scene frame", [| frameLayout |])

    let cubePipelineLayout =
        gpu.CreatePipelineLayout("scene object", [| frameLayout; objectLayout; textureLayout; shadowLayout |])

    let shader = gpu.CreateShader("scene", SceneShader.source)

    let shadowTexture =
        gpu.CreateTexture(
            ShadowSize,
            ShadowSize,
            TextureFormat.Depth32float,
            TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding,
            "scene shadow map"
        )

    let shadowSampler = gpu.CreateComparisonSampler()

    let shadowBindGroup =
        let mutable textureEntry = BindGroupEntry()
        textureEntry.Binding <- 0u
        textureEntry.TextureView <- shadowTexture.View

        let mutable samplerEntry = BindGroupEntry()
        samplerEntry.Binding <- 1u
        samplerEntry.Sampler <- shadowSampler.Handle

        gpu.CreateBindGroup("scene shadow", shadowLayout, [| textureEntry; samplerEntry |])

    let bufferBinding (binding: uint32) (buffer: GpuBuffer) (size: uint64) =
        let mutable entry = BindGroupEntry()
        entry.Binding <- binding
        entry.Buffer <- buffer.Handle
        entry.Offset <- 0UL
        entry.Size <- size
        entry

    let makeFrameBindGroup (texture: GpuTexture) =
        let mutable textureEntry = BindGroupEntry()
        textureEntry.Binding <- 1u
        textureEntry.TextureView <- texture.View

        let mutable samplerEntry = BindGroupEntry()
        samplerEntry.Binding <- 2u
        samplerEntry.Sampler <- environmentSampler.Handle

        gpu.CreateBindGroup(
            "scene frame",
            frameLayout,
            [| bufferBinding 0u frameUniforms FrameBytes; textureEntry; samplerEntry |]
        )

    let mutable frameBindGroup = makeFrameBindGroup environmentFallback

    let mutable objectCapacity = InitialObjectCapacity
    let objectFloats = ObjectStrideBytes / sizeof<float32>

    let mutable objectUniformData =
        Array.zeroCreate<float32> (InitialObjectCapacity * objectFloats)

    let mutable objectUniforms =
        gpu.CreateBuffer(
            BufferUsage.Uniform ||| BufferUsage.CopyDst,
            uint64 (InitialObjectCapacity * ObjectStrideBytes),
            "scene object uniforms"
        )

    let mutable objectBindGroup =
        gpu.CreateBindGroup("scene object", objectLayout, [| bufferBinding 0u objectUniforms ObjectUniformBytes |])

    let addressMode =
        function
        | TextureWrap.Repeat -> AddressMode.Repeat
        | TextureWrap.MirroredRepeat -> AddressMode.MirrorRepeat
        | TextureWrap.ClampToEdge -> AddressMode.ClampToEdge

    let filterMode =
        function
        | TextureFilter.Nearest -> FilterMode.Nearest
        | TextureFilter.Linear -> FilterMode.Linear

    let samplers =
        Dictionary<Fenix.Engine.Core.TextureSampler, GpuSampler>(HashIdentity.Structural)

    let getSampler (sampler: Fenix.Engine.Core.TextureSampler) =
        match samplers.TryGetValue sampler with
        | true, value -> value
        | _ ->
            let value =
                gpu.CreateSampler(
                    addressMode sampler.WrapU,
                    addressMode sampler.WrapV,
                    filterMode sampler.MagFilter,
                    filterMode sampler.MinFilter
                )

            samplers[sampler] <- value
            value

    let defaultSampler = gpu.CreateSampler()

    let createDefaultTexture (label: string) (format: TextureFormat) (pixels: byte[]) =
        let texture =
            gpu.CreateTexture(1, 1, format, TextureUsage.TextureBinding ||| TextureUsage.CopyDst, label)

        gpu.WriteTexture(texture, 0, 0, 1, 1, 4, pixels)
        texture

    let whiteSrgb =
        createDefaultTexture "scene white srgb" TextureFormat.Rgba8UnormSrgb [| 255uy; 255uy; 255uy; 255uy |]

    let whiteLinear =
        createDefaultTexture "scene white linear" TextureFormat.Rgba8Unorm [| 255uy; 255uy; 255uy; 255uy |]

    let flatNormal =
        createDefaultTexture "scene flat normal" TextureFormat.Rgba8Unorm [| 128uy; 128uy; 255uy; 255uy |]

    let textures =
        Dictionary<struct (string * Fenix.Engine.Core.TextureColorSpace), GpuTexture>(HashIdentity.Structural)

    let getGpuTexture (texture: Fenix.Engine.Core.Texture option) (fallback: GpuTexture) =
        match texture with
        | None -> fallback
        | Some value when value.Width <= 0 || value.Height <= 0 -> fallback
        | Some value ->
            let key = struct (value.Id, value.ColorSpace)

            match textures.TryGetValue key with
            | true, gpuTexture -> gpuTexture
            | _ ->
                let format =
                    match value.ColorSpace with
                    | Fenix.Engine.Core.TextureColorSpace.Srgb -> TextureFormat.Rgba8UnormSrgb
                    | Fenix.Engine.Core.TextureColorSpace.Linear -> TextureFormat.Rgba8Unorm

                let gpuTexture =
                    gpu.CreateTextureWithMips(
                        value.Width,
                        value.Height,
                        format,
                        TextureUsage.TextureBinding ||| TextureUsage.CopyDst,
                        value.Mips.Length,
                        value.Id
                    )

                value.Mips
                |> List.iteri (fun level pixels ->
                    let mipWidth = max 1 (value.Width >>> level)
                    let mipHeight = max 1 (value.Height >>> level)

                    gpu.WriteTexture(gpuTexture, level, 0, 0, mipWidth, mipHeight, mipWidth * 4, pixels))

                textures[key] <- gpuTexture
                gpuTexture

    let makeTextureEntry (binding: uint32) (texture: GpuTexture) =
        let mutable entry = BindGroupEntry()
        entry.Binding <- binding
        entry.TextureView <- texture.View
        entry

    let makeSamplerEntry (binding: uint32) (sampler: GpuSampler) =
        let mutable entry = BindGroupEntry()
        entry.Binding <- binding
        entry.Sampler <- sampler.Handle
        entry

    let buildMaterialBindGroup (label: string) (textureSet: Fenix.Engine.Core.TextureSet option) =
        let getChannel (channel: Fenix.Engine.Core.Texture option) (fallback: GpuTexture) =
            getGpuTexture channel fallback

        let samplerOf (channel: Fenix.Engine.Core.Texture option) =
            channel
            |> Option.map (fun texture -> getSampler texture.Sampler)
            |> Option.defaultValue defaultSampler

        let baseColor, normal, metallicRoughness, occlusion, emissive =
            match textureSet with
            | None -> None, None, None, None, None
            | Some value -> value.BaseColor, value.Normal, value.MetallicRoughness, value.Occlusion, value.Emissive

        gpu.CreateBindGroup(
            label,
            textureLayout,
            [| makeTextureEntry 0u (getChannel baseColor whiteSrgb)
               makeSamplerEntry 1u (samplerOf baseColor)
               makeTextureEntry 2u (getChannel normal flatNormal)
               makeSamplerEntry 3u (samplerOf normal)
               makeTextureEntry 4u (getChannel metallicRoughness whiteLinear)
               makeSamplerEntry 5u (samplerOf metallicRoughness)
               makeTextureEntry 6u (getChannel occlusion whiteLinear)
               makeSamplerEntry 7u (samplerOf occlusion)
               makeTextureEntry 8u (getChannel emissive whiteSrgb)
               makeSamplerEntry 9u (samplerOf emissive) |]
        )

    let defaultMaterialBindGroup = buildMaterialBindGroup "scene material default" None

    let materialBindGroups =
        Dictionary<Fenix.Engine.Core.TextureSet, GpuBindGroup>(HashIdentity.Reference)

    let getMaterialBindGroup (textureSet: Fenix.Engine.Core.TextureSet option) =
        match textureSet with
        | None -> defaultMaterialBindGroup
        | Some value ->
            match materialBindGroups.TryGetValue value with
            | true, bindGroup -> bindGroup
            | _ ->
                let bindGroup = buildMaterialBindGroup "scene material" textureSet
                materialBindGroups[value] <- bindGroup
                bindGroup

    let mutable frameEnvironmentKey = "fallback"

    let ensureFrameBindGroup (scene: Scene) =
        let environment = scene.Environment |> Option.bind (fun value -> value.Texture)

        let key =
            environment
            |> Option.map (fun texture -> texture.Id)
            |> Option.defaultValue "fallback"

        if key <> frameEnvironmentKey then
            (frameBindGroup :> IDisposable).Dispose()

            let texture =
                match environment with
                | Some value -> getGpuTexture (Some value) environmentFallback
                | None -> environmentFallback

            frameBindGroup <- makeFrameBindGroup texture
            frameEnvironmentKey <- key

    let vertexAttributes =
        [| let mutable position = VertexAttribute()
           position.Format <- VertexFormat.Float32x3
           position.Offset <- 0UL
           position.ShaderLocation <- 0u
           position

           let mutable normal = VertexAttribute()
           normal.Format <- VertexFormat.Float32x3
           normal.Offset <- 12UL
           normal.ShaderLocation <- 1u
           normal

           let mutable uv = VertexAttribute()
           uv.Format <- VertexFormat.Float32x2
           uv.Offset <- 24UL
           uv.ShaderLocation <- 2u
           uv |]

    let depthStencilState (write: bool) (compare: CompareFunction) =
        let mutable face = StencilFaceState()
        face.Compare <- CompareFunction.Always
        face.FailOp <- StencilOperation.Keep
        face.DepthFailOp <- StencilOperation.Keep
        face.PassOp <- StencilOperation.Keep

        let mutable state = DepthStencilState()
        state.Format <- TextureFormat.Depth24Plus
        state.DepthWriteEnabled <- Silk.NET.Core.Bool32(write)
        state.DepthCompare <- compare
        state.StencilFront <- face
        state.StencilBack <- face
        state

    let createPipeline
        (label: string)
        (vertexEntry: string)
        (fragmentEntry: string)
        (pipelineLayout: GpuPipelineLayout)
        (hasVertexBuffer: bool)
        (blendEnabled: bool)
        (depthWrite: bool)
        (depthCompare: CompareFunction)
        (cullMode: CullMode)
        =
        use pinnedAttributes = fixed vertexAttributes

        let mutable vertexBuffer = VertexBufferLayout()

        if hasVertexBuffer then
            vertexBuffer.ArrayStride <- 32UL
            vertexBuffer.StepMode <- VertexStepMode.Vertex
            vertexBuffer.AttributeCount <- unativeint vertexAttributes.Length
            vertexBuffer.Attributes <- pinnedAttributes

        let mutable primitive = PrimitiveState()
        primitive.Topology <- PrimitiveTopology.TriangleList
        primitive.StripIndexFormat <- IndexFormat.Undefined
        primitive.FrontFace <- FrontFace.Ccw
        primitive.CullMode <- cullMode

        let mutable multisample = MultisampleState()
        multisample.Count <- SampleCount
        multisample.Mask <- 0xFFFFFFFFu
        multisample.AlphaToCoverageEnabled <- Silk.NET.Core.Bool32(false)

        let mutable blend = BlendState()

        if blendEnabled then
            let mutable color = BlendComponent()
            color.Operation <- BlendOperation.Add
            color.SrcFactor <- BlendFactor.SrcAlpha
            color.DstFactor <- BlendFactor.OneMinusSrcAlpha

            let mutable alpha = BlendComponent()
            alpha.Operation <- BlendOperation.Add
            alpha.SrcFactor <- BlendFactor.One
            alpha.DstFactor <- BlendFactor.OneMinusSrcAlpha

            blend.Color <- color
            blend.Alpha <- alpha
        else
            let mutable color = BlendComponent()
            color.Operation <- BlendOperation.Add
            color.SrcFactor <- BlendFactor.One
            color.DstFactor <- BlendFactor.Zero

            let mutable alpha = BlendComponent()
            alpha.Operation <- BlendOperation.Add
            alpha.SrcFactor <- BlendFactor.One
            alpha.DstFactor <- BlendFactor.Zero

            blend.Color <- color
            blend.Alpha <- alpha

        let mutable target = ColorTargetState()
        target.Format <- TextureFormat.Rgba16float
        target.Blend <- &&blend
        target.WriteMask <- ColorWriteMask.All

        let mutable depth = depthStencilState depthWrite depthCompare

        Native.withUtf8 vertexEntry (fun vertexEntryPtr ->
            Native.withUtf8 fragmentEntry (fun fragmentEntryPtr ->
                let mutable fragment = FragmentState()
                fragment.Module <- shader.Handle
                fragment.EntryPoint <- fragmentEntryPtr
                fragment.TargetCount <- 1un
                fragment.Targets <- &&target

                let mutable vertex = VertexState()
                vertex.Module <- shader.Handle
                vertex.EntryPoint <- vertexEntryPtr
                vertex.BufferCount <- (if hasVertexBuffer then 1un else 0un)

                vertex.Buffers <-
                    (if hasVertexBuffer then
                         &&vertexBuffer
                     else
                         NativePtr.nullPtr<VertexBufferLayout>)

                let mutable descriptor = RenderPipelineDescriptor()
                descriptor.Layout <- pipelineLayout.Handle
                descriptor.Vertex <- vertex
                descriptor.Primitive <- primitive
                descriptor.DepthStencil <- &&depth
                descriptor.Multisample <- multisample
                descriptor.Fragment <- &&fragment

                gpu.CreateRenderPipeline(label, descriptor)))

    let shadowPipelineLayout =
        gpu.CreatePipelineLayout("scene shadow", [| frameLayout; objectLayout |])

    let shadowPipeline =
        use pinnedAttributes = fixed vertexAttributes

        let mutable vertexBuffer = VertexBufferLayout()
        vertexBuffer.ArrayStride <- 32UL
        vertexBuffer.StepMode <- VertexStepMode.Vertex
        vertexBuffer.AttributeCount <- unativeint vertexAttributes.Length
        vertexBuffer.Attributes <- pinnedAttributes

        let mutable primitive = PrimitiveState()
        primitive.Topology <- PrimitiveTopology.TriangleList
        primitive.StripIndexFormat <- IndexFormat.Undefined
        primitive.FrontFace <- FrontFace.Ccw
        primitive.CullMode <- CullMode.Front

        let mutable multisample = MultisampleState()
        multisample.Count <- 1u
        multisample.Mask <- 0xFFFFFFFFu
        multisample.AlphaToCoverageEnabled <- Silk.NET.Core.Bool32(false)

        let mutable face = StencilFaceState()
        face.Compare <- CompareFunction.Always
        face.FailOp <- StencilOperation.Keep
        face.DepthFailOp <- StencilOperation.Keep
        face.PassOp <- StencilOperation.Keep

        let mutable depth = DepthStencilState()
        depth.Format <- TextureFormat.Depth32float
        depth.DepthWriteEnabled <- Silk.NET.Core.Bool32(true)
        depth.DepthCompare <- CompareFunction.LessEqual
        depth.StencilFront <- face
        depth.StencilBack <- face

        Native.withUtf8 "shadow_vertex" (fun entryPoint ->
            let mutable vertex = VertexState()
            vertex.Module <- shader.Handle
            vertex.EntryPoint <- entryPoint
            vertex.BufferCount <- 1un
            vertex.Buffers <- &&vertexBuffer

            let mutable descriptor = RenderPipelineDescriptor()
            descriptor.Layout <- shadowPipelineLayout.Handle
            descriptor.Vertex <- vertex
            descriptor.Primitive <- primitive
            descriptor.DepthStencil <- &&depth
            descriptor.Multisample <- multisample

            gpu.CreateRenderPipeline("scene shadow", descriptor))

    let postShader = gpu.CreateShader("post", PostShader.source)
    let postSampler = gpu.CreateSampler()

    let postTextureEntry (binding: uint32) =
        let mutable texture = TextureBindingLayout()
        texture.SampleType <- TextureSampleType.Float
        texture.ViewDimension <- TextureViewDimension.Dimension2D
        texture.Multisampled <- Silk.NET.Core.Bool32(false)

        let mutable entry = BindGroupLayoutEntry()
        entry.Binding <- binding
        entry.Visibility <- ShaderStage.Fragment
        entry.Texture <- texture
        entry

    let postSamplerEntry (binding: uint32) =
        let mutable sampler = SamplerBindingLayout()
        sampler.Type <- SamplerBindingType.Filtering

        let mutable entry = BindGroupLayoutEntry()
        entry.Binding <- binding
        entry.Visibility <- ShaderStage.Fragment
        entry.Sampler <- sampler
        entry

    let postSourceLayout =
        gpu.CreateBindGroupLayout(
            "post source",
            [| bufferLayoutEntry 0u ShaderStage.Fragment false 48UL
               postTextureEntry 1u
               postSamplerEntry 2u |]
        )

    let postCompositeLayout =
        gpu.CreateBindGroupLayout(
            "post composite",
            [| bufferLayoutEntry 0u ShaderStage.Fragment false 48UL
               postTextureEntry 1u
               postSamplerEntry 2u
               postTextureEntry 3u
               postSamplerEntry 4u
               postTextureEntry 5u
               postSamplerEntry 6u |]
        )

    let postSourcePipelineLayout =
        gpu.CreatePipelineLayout("post source", [| postSourceLayout |])

    let postCompositePipelineLayout =
        gpu.CreatePipelineLayout("post composite", [| postCompositeLayout |])

    let createPostPipeline (label: string) (fragmentEntry: string) (layout: GpuPipelineLayout) (format: TextureFormat) =
        let mutable blend = BlendState()
        let mutable color = BlendComponent()
        color.Operation <- BlendOperation.Add
        color.SrcFactor <- BlendFactor.One
        color.DstFactor <- BlendFactor.Zero
        let mutable alpha = BlendComponent()
        alpha.Operation <- BlendOperation.Add
        alpha.SrcFactor <- BlendFactor.One
        alpha.DstFactor <- BlendFactor.Zero
        blend.Color <- color
        blend.Alpha <- alpha

        let mutable target = ColorTargetState()
        target.Format <- format
        target.Blend <- &&blend
        target.WriteMask <- ColorWriteMask.All

        let mutable primitive = PrimitiveState()
        primitive.Topology <- PrimitiveTopology.TriangleList
        primitive.StripIndexFormat <- IndexFormat.Undefined
        primitive.FrontFace <- FrontFace.Ccw
        primitive.CullMode <- CullMode.None

        let mutable multisample = MultisampleState()
        multisample.Count <- 1u
        multisample.Mask <- 0xFFFFFFFFu
        multisample.AlphaToCoverageEnabled <- Silk.NET.Core.Bool32(false)

        Native.withUtf8 "fullscreen_vertex" (fun vertexEntry ->
            Native.withUtf8 fragmentEntry (fun fragmentEntryPtr ->
                let mutable fragment = FragmentState()
                fragment.Module <- postShader.Handle
                fragment.EntryPoint <- fragmentEntryPtr
                fragment.TargetCount <- 1un
                fragment.Targets <- &&target

                let mutable vertex = VertexState()
                vertex.Module <- postShader.Handle
                vertex.EntryPoint <- vertexEntry
                vertex.BufferCount <- 0un

                let mutable descriptor = RenderPipelineDescriptor()
                descriptor.Layout <- layout.Handle
                descriptor.Vertex <- vertex
                descriptor.Primitive <- primitive
                descriptor.Multisample <- multisample
                descriptor.Fragment <- &&fragment

                gpu.CreateRenderPipeline(label, descriptor)))

    let postBrightPipeline =
        createPostPipeline "post bright" "bloom_bright_fragment" postSourcePipelineLayout TextureFormat.Rgba16float

    let postBlurPipeline =
        createPostPipeline "post blur" "blur_fragment" postSourcePipelineLayout TextureFormat.Rgba16float

    let postCompositePipeline =
        createPostPipeline "post composite" "composite_fragment" postCompositePipelineLayout TextureFormat.Rgba8Unorm

    let ssaoShader = gpu.CreateShader("ssao", SsaoShader.source)

    let ssaoLayout =
        let mutable depth = TextureBindingLayout()
        depth.SampleType <- TextureSampleType.Depth
        depth.ViewDimension <- TextureViewDimension.Dimension2D
        depth.Multisampled <- Silk.NET.Core.Bool32(true)

        let mutable depthEntry = BindGroupLayoutEntry()
        depthEntry.Binding <- 1u
        depthEntry.Visibility <- ShaderStage.Fragment
        depthEntry.Texture <- depth

        gpu.CreateBindGroupLayout("ssao", [| bufferLayoutEntry 0u ShaderStage.Fragment false 160UL; depthEntry |])

    let ssaoPipelineLayout = gpu.CreatePipelineLayout("ssao", [| ssaoLayout |])

    let ssaoPipeline =
        let mutable blend = BlendState()
        let mutable color = BlendComponent()
        color.Operation <- BlendOperation.Add
        color.SrcFactor <- BlendFactor.One
        color.DstFactor <- BlendFactor.Zero
        let mutable alpha = BlendComponent()
        alpha.Operation <- BlendOperation.Add
        alpha.SrcFactor <- BlendFactor.One
        alpha.DstFactor <- BlendFactor.Zero
        blend.Color <- color
        blend.Alpha <- alpha

        let mutable target = ColorTargetState()
        target.Format <- TextureFormat.R8Unorm
        target.Blend <- &&blend
        target.WriteMask <- ColorWriteMask.All

        let mutable primitive = PrimitiveState()
        primitive.Topology <- PrimitiveTopology.TriangleList
        primitive.StripIndexFormat <- IndexFormat.Undefined
        primitive.FrontFace <- FrontFace.Ccw
        primitive.CullMode <- CullMode.None

        let mutable multisample = MultisampleState()
        multisample.Count <- 1u
        multisample.Mask <- 0xFFFFFFFFu
        multisample.AlphaToCoverageEnabled <- Silk.NET.Core.Bool32(false)

        Native.withUtf8 "fullscreen_vertex" (fun vertexEntry ->
            Native.withUtf8 "ssao_fragment" (fun fragmentEntry ->
                let mutable fragment = FragmentState()
                fragment.Module <- ssaoShader.Handle
                fragment.EntryPoint <- fragmentEntry
                fragment.TargetCount <- 1un
                fragment.Targets <- &&target

                let mutable vertex = VertexState()
                vertex.Module <- ssaoShader.Handle
                vertex.EntryPoint <- vertexEntry
                vertex.BufferCount <- 0un

                let mutable descriptor = RenderPipelineDescriptor()
                descriptor.Layout <- ssaoPipelineLayout.Handle
                descriptor.Vertex <- vertex
                descriptor.Primitive <- primitive
                descriptor.Multisample <- multisample
                descriptor.Fragment <- &&fragment

                gpu.CreateRenderPipeline("ssao", descriptor)))

    let ssaoUniforms =
        gpu.CreateBuffer(BufferUsage.Uniform ||| BufferUsage.CopyDst, 160UL, "ssao uniforms")

    let writeSsaoUniforms (scene: Scene) (width: int) (height: int) =
        let viewProjection = scene.Camera.ViewProjection(float32 width / float32 height)
        let mutable inverse = Matrix4x4.Identity

        let inverseViewProjection =
            if Matrix4x4.Invert(viewProjection, &inverse) then
                inverse
            else
                Matrix4x4.Identity

        let data = Array.zeroCreate<float32> 40
        Math.writeColumnMajor data 0 (Math.toGpuMatrix inverseViewProjection)
        Math.writeColumnMajor data 16 (Math.toGpuMatrix viewProjection)
        data[32] <- float32 width
        data[33] <- float32 height
        data[34] <- 0.45f
        data[35] <- 0.03f
        data[36] <- 0.6f
        gpu.WriteBuffer(ssaoUniforms, data)

    let makePostBuffer label =
        gpu.CreateBuffer(BufferUsage.Uniform ||| BufferUsage.CopyDst, 48UL, label)

    let brightUniforms = makePostBuffer "post bright uniforms"
    let blurHorizontalUniforms = makePostBuffer "post blur horizontal"
    let blurVerticalUniforms = makePostBuffer "post blur vertical"
    let compositeUniforms = makePostBuffer "post composite uniforms"

    let writePostUniforms
        (buffer: GpuBuffer)
        (texelX: float32)
        (texelY: float32)
        (threshold: float32)
        (softKnee: float32)
        (directionX: float32)
        (directionY: float32)
        (intensity: float32)
        (exposure: float32)
        (vignette: float32)
        (saturation: float32)
        (contrast: float32)
        =
        let data = Array.zeroCreate<float32> 12
        data[0] <- texelX
        data[1] <- texelY
        data[2] <- threshold
        data[3] <- softKnee
        data[4] <- directionX
        data[5] <- directionY
        data[6] <- intensity
        data[7] <- exposure
        data[8] <- vignette
        data[9] <- saturation
        data[10] <- contrast
        gpu.WriteBuffer(buffer, data)

    let postBufferBinding (binding: uint32) (buffer: GpuBuffer) =
        let mutable entry = BindGroupEntry()
        entry.Binding <- binding
        entry.Buffer <- buffer.Handle
        entry.Offset <- 0UL
        entry.Size <- 48UL
        entry

    let postTextureBinding (binding: uint32) (texture: GpuTexture) =
        let mutable entry = BindGroupEntry()
        entry.Binding <- binding
        entry.TextureView <- texture.View
        entry

    let postSamplerBinding (binding: uint32) =
        let mutable entry = BindGroupEntry()
        entry.Binding <- binding
        entry.Sampler <- postSampler.Handle
        entry

    let skyPipeline =
        createPipeline
            "scene sky"
            "sky_vertex"
            "sky_fragment"
            framePipelineLayout
            false
            false
            false
            CompareFunction.Always
            CullMode.None

    let gridPipeline =
        createPipeline
            "scene grid"
            "grid_vertex"
            "grid_fragment"
            framePipelineLayout
            true
            true
            false
            CompareFunction.LessEqual
            CullMode.None

    let cubePipeline =
        createPipeline
            "scene cube"
            "cube_vertex"
            "cube_fragment"
            cubePipelineLayout
            true
            false
            true
            CompareFunction.LessEqual
            CullMode.Back

    let meshes = Dictionary<Mesh, GpuMesh>(HashIdentity.Reference)

    let getMesh (mesh: Mesh) =
        match meshes.TryGetValue mesh with
        | true, value -> value
        | _ ->
            let vertexData = Array.zeroCreate<float32> (mesh.Vertices.Length * 8)

            for index in 0 .. mesh.Vertices.Length - 1 do
                let vertex = mesh.Vertices[index]
                let offset = index * 8
                vertexData[offset] <- vertex.Position.X
                vertexData[offset + 1] <- vertex.Position.Y
                vertexData[offset + 2] <- vertex.Position.Z
                vertexData[offset + 3] <- vertex.Normal.X
                vertexData[offset + 4] <- vertex.Normal.Y
                vertexData[offset + 5] <- vertex.Normal.Z
                vertexData[offset + 6] <- vertex.Uv.X
                vertexData[offset + 7] <- vertex.Uv.Y

            let vertexBytes = uint64 (vertexData.Length * sizeof<float32>)

            let vertexBuffer =
                gpu.CreateBuffer(BufferUsage.Vertex ||| BufferUsage.CopyDst, vertexBytes, "mesh vertices")

            gpu.WriteBuffer(vertexBuffer, vertexData)

            let indexBytes = uint64 (mesh.Indices.Length * sizeof<uint32>)

            let indexBuffer =
                gpu.CreateBuffer(BufferUsage.Index ||| BufferUsage.CopyDst, indexBytes, "mesh indices")

            gpu.WriteBuffer(indexBuffer, mesh.Indices)

            let value =
                { VertexBuffer = vertexBuffer
                  IndexBuffer = indexBuffer
                  VertexBytes = vertexBytes
                  IndexBytes = indexBytes
                  IndexCount = uint32 mesh.Indices.Length }

            meshes[mesh] <- value
            value

    let groundMesh = getMesh (Meshes.plane 150f)

    let mutable depthTexture: GpuTexture option = None
    let mutable msaaTexture: GpuTexture option = None
    let mutable hdrTexture: GpuTexture option = None
    let mutable bloomATexture: GpuTexture option = None
    let mutable bloomBTexture: GpuTexture option = None
    let mutable brightGroup: GpuBindGroup option = None
    let mutable blurHorizontalGroup: GpuBindGroup option = None
    let mutable blurVerticalGroup: GpuBindGroup option = None
    let mutable compositeGroup: GpuBindGroup option = None
    let mutable ssaoTexture: GpuTexture option = None
    let mutable ssaoGroup: GpuBindGroup option = None
    let mutable sceneTargetSize = (0, 0)

    let disposeGroup (group: GpuBindGroup option) =
        group |> Option.iter (fun value -> (value :> IDisposable).Dispose())

    let ensureSceneTargets (width: int) (height: int) =
        if sceneTargetSize <> (width, height) then
            depthTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            msaaTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            hdrTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            bloomATexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            bloomBTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            disposeGroup brightGroup
            disposeGroup blurHorizontalGroup
            disposeGroup blurVerticalGroup
            disposeGroup compositeGroup
            disposeGroup ssaoGroup
            ssaoTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())

            let depth =
                gpu.CreateTextureWithSamples(
                    width,
                    height,
                    TextureFormat.Depth24Plus,
                    TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding,
                    int SampleCount,
                    "scene depth"
                )

            let msaa =
                gpu.CreateTextureWithSamples(
                    width,
                    height,
                    TextureFormat.Rgba16float,
                    TextureUsage.RenderAttachment,
                    int SampleCount,
                    "scene hdr msaa"
                )

            let hdr =
                gpu.CreateTexture(
                    width,
                    height,
                    TextureFormat.Rgba16float,
                    TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding,
                    "scene hdr"
                )

            let bloomWidth = max 1 (width / 2)
            let bloomHeight = max 1 (height / 2)

            let bloomA =
                gpu.CreateTexture(
                    bloomWidth,
                    bloomHeight,
                    TextureFormat.Rgba16float,
                    TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding,
                    "scene bloom a"
                )

            let bloomB =
                gpu.CreateTexture(
                    bloomWidth,
                    bloomHeight,
                    TextureFormat.Rgba16float,
                    TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding,
                    "scene bloom b"
                )

            let ssao =
                gpu.CreateTexture(
                    bloomWidth,
                    bloomHeight,
                    TextureFormat.R8Unorm,
                    TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding,
                    "scene ssao"
                )

            writePostUniforms brightUniforms (1f / float32 width) (1f / float32 height) 0.60f 0.30f 0f 0f 0f 0f 0f 0f 0f

            writePostUniforms
                blurHorizontalUniforms
                (1f / float32 bloomWidth)
                (1f / float32 bloomHeight)
                0f
                0f
                1f
                0f
                0f
                0f
                0f
                0f
                0f

            writePostUniforms
                blurVerticalUniforms
                (1f / float32 bloomWidth)
                (1f / float32 bloomHeight)
                0f
                0f
                0f
                1f
                0f
                0f
                0f
                0f
                0f

            writePostUniforms compositeUniforms 0f 0f 0f 0f 0f 0f 0.9f 1.0f 0.25f 1.12f 1.18f

            depthTexture <- Some depth
            msaaTexture <- Some msaa
            hdrTexture <- Some hdr
            bloomATexture <- Some bloomA
            bloomBTexture <- Some bloomB
            ssaoTexture <- Some ssao

            brightGroup <-
                Some(
                    gpu.CreateBindGroup(
                        "post bright",
                        postSourceLayout,
                        [| postBufferBinding 0u brightUniforms
                           postTextureBinding 1u hdr
                           postSamplerBinding 2u |]
                    )
                )

            blurHorizontalGroup <-
                Some(
                    gpu.CreateBindGroup(
                        "post blur horizontal",
                        postSourceLayout,
                        [| postBufferBinding 0u blurHorizontalUniforms
                           postTextureBinding 1u bloomA
                           postSamplerBinding 2u |]
                    )
                )

            blurVerticalGroup <-
                Some(
                    gpu.CreateBindGroup(
                        "post blur vertical",
                        postSourceLayout,
                        [| postBufferBinding 0u blurVerticalUniforms
                           postTextureBinding 1u bloomB
                           postSamplerBinding 2u |]
                    )
                )

            compositeGroup <-
                Some(
                    gpu.CreateBindGroup(
                        "post composite",
                        postCompositeLayout,
                        [| postBufferBinding 0u compositeUniforms
                           postTextureBinding 1u hdr
                           postSamplerBinding 2u
                           postTextureBinding 3u bloomA
                           postSamplerBinding 4u
                           postTextureBinding 5u ssao
                           postSamplerBinding 6u |]
                    )
                )

            ssaoGroup <-
                Some(
                    gpu.CreateBindGroup(
                        "ssao",
                        ssaoLayout,
                        [| bufferBinding 0u ssaoUniforms 160UL
                           (let mutable entry = BindGroupEntry()
                            entry.Binding <- 1u
                            entry.TextureView <- depth.View
                            entry) |]
                    )
                )

            sceneTargetSize <- (width, height)

    let ensureObjectCapacity (count: int) =
        if count > objectCapacity then
            let capacity = max count (objectCapacity * 2)
            (objectUniforms :> IDisposable).Dispose()
            (objectBindGroup :> IDisposable).Dispose()

            objectUniforms <-
                gpu.CreateBuffer(
                    BufferUsage.Uniform ||| BufferUsage.CopyDst,
                    uint64 (capacity * ObjectStrideBytes),
                    "scene object uniforms"
                )

            objectBindGroup <-
                gpu.CreateBindGroup(
                    "scene object",
                    objectLayout,
                    [| bufferBinding 0u objectUniforms ObjectUniformBytes |]
                )

            objectCapacity <- capacity
            objectUniformData <- Array.zeroCreate<float32> (capacity * objectFloats)

    let writeMatrix (data: float32[]) (offset: int) (matrix: Matrix4x4) =
        Math.writeColumnMajor data offset matrix

    let writeColor (data: float32[]) (offset: int) (color: Vector3) (alpha: float32) =
        data[offset] <- color.X
        data[offset + 1] <- color.Y
        data[offset + 2] <- color.Z
        data[offset + 3] <- alpha

    let computeLightViewProjection (scene: Scene) =
        match scene.Shadow with
        | None -> Matrix4x4.Identity
        | Some settings ->
            let sun = Vector3.Normalize scene.SunDirection
            let eye = settings.Center + sun * (settings.Extent * 2f + 10f)
            let view = Matrix4x4.CreateLookAt(eye, settings.Center, Vector3.UnitY)

            let projection =
                Matrix4x4.CreateOrthographicOffCenter(
                    -settings.Extent,
                    settings.Extent,
                    -settings.Extent,
                    settings.Extent,
                    0.1f,
                    settings.Extent * 4f + 20f
                )

            view * projection

    let writeFrameUniforms (scene: Scene) (aspect: float32) =
        let data = Array.zeroCreate<float32> 92
        let cameraViewProjection = scene.Camera.ViewProjection aspect
        let viewProjection = Math.toGpuMatrix cameraViewProjection
        writeMatrix data 0 viewProjection
        let camera = scene.Camera.Position
        data[16] <- camera.X
        data[17] <- camera.Y
        data[18] <- camera.Z
        data[19] <- 0f
        let sun = Vector3.Normalize scene.SunDirection
        data[20] <- sun.X
        data[21] <- sun.Y
        data[22] <- sun.Z
        data[23] <- scene.Ambient
        writeColor data 24 scene.SunColor 1f
        let grid = scene.Grid |> Option.defaultValue GridSettings.Default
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

        let lightViewProjection = computeLightViewProjection scene
        writeMatrix data 56 (Math.toGpuMatrix lightViewProjection)

        match scene.Shadow with
        | Some settings ->
            data[72] <- settings.Bias
            data[73] <- 1f / float32 ShadowSize
            data[74] <- 1f
        | None ->
            data[72] <- 0f
            data[73] <- 1f / float32 ShadowSize
            data[74] <- 0f

        data[75] <- if scene.Environment.IsSome then 1f else 0f

        let mutable inverse = Matrix4x4.Identity

        let inverseViewProjection =
            if Matrix4x4.Invert(cameraViewProjection, &inverse) then
                inverse
            else
                Matrix4x4.Identity

        writeMatrix data 76 (Math.toGpuMatrix inverseViewProjection)
        gpu.WriteBuffer(frameUniforms, data)

    let writeObjectUniforms (objects: SceneObject[]) =
        ensureObjectCapacity objects.Length

        let data = objectUniformData
        let floatsPerObject = objectFloats

        for index in 0 .. objects.Length - 1 do
            let sceneObject = objects[index]
            let baseOffset = index * floatsPerObject
            let model = sceneObject.Transform.Matrix
            let normalMatrix = Math.normalMatrix model
            writeMatrix data baseOffset (Math.toGpuMatrix model)
            // Three mat3x3 columns, each padded to 16 bytes.
            data[baseOffset + 16] <- normalMatrix.M11
            data[baseOffset + 17] <- normalMatrix.M21
            data[baseOffset + 18] <- normalMatrix.M31
            data[baseOffset + 19] <- 0f
            data[baseOffset + 20] <- normalMatrix.M12
            data[baseOffset + 21] <- normalMatrix.M22
            data[baseOffset + 22] <- normalMatrix.M32
            data[baseOffset + 23] <- 0f
            data[baseOffset + 24] <- normalMatrix.M13
            data[baseOffset + 25] <- normalMatrix.M23
            data[baseOffset + 26] <- normalMatrix.M33
            data[baseOffset + 27] <- 0f
            writeColor data (baseOffset + 28) sceneObject.Material.Albedo sceneObject.Material.Metallic
            writeColor data (baseOffset + 32) sceneObject.Material.Emissive sceneObject.Material.Roughness
            data[baseOffset + 36] <- sceneObject.Material.NormalScale
            data[baseOffset + 37] <- sceneObject.Material.OcclusionStrength
            data[baseOffset + 38] <- 0f
            data[baseOffset + 39] <- 0f

        if objects.Length > 0 then
            gpu.WriteBuffer(objectUniforms, data)

    let recordShadow (frame: SceneFrame) (scene: Scene) =
        match scene.Shadow with
        | None -> ()
        | Some _ ->
            let visible =
                SceneCulling.visibleIndices (computeLightViewProjection scene) scene.Objects

            let mutable depthAttachment = RenderPassDepthStencilAttachment()
            depthAttachment.View <- shadowTexture.View
            depthAttachment.DepthLoadOp <- LoadOp.Clear
            depthAttachment.DepthStoreOp <- StoreOp.Store
            depthAttachment.DepthClearValue <- 1f
            depthAttachment.DepthReadOnly <- Silk.NET.Core.Bool32(false)

            let mutable descriptor = RenderPassDescriptor()
            descriptor.ColorAttachmentCount <- 0un
            descriptor.ColorAttachments <- NativePtr.nullPtr<RenderPassColorAttachment>
            descriptor.DepthStencilAttachment <- &&depthAttachment

            let pass = gpu.Api.CommandEncoderBeginRenderPass(frame.Encoder, &descriptor)
            Native.checkPointer "shadow render pass" pass

            try
                gpu.Api.RenderPassEncoderSetViewport(pass, 0f, 0f, float32 ShadowSize, float32 ShadowSize, 0f, 1f)

                gpu.Api.RenderPassEncoderSetPipeline(pass, shadowPipeline.Handle)
                gpu.Api.RenderPassEncoderSetBindGroup(pass, 0u, frameBindGroup.Handle, 0un, NativePtr.nullPtr<uint32>)

                for index in visible do
                    let sceneObject = scene.Objects[index]
                    let mesh = getMesh sceneObject.Mesh
                    let mutable offset = uint32 (index * ObjectStrideBytes)

                    gpu.Api.RenderPassEncoderSetBindGroup(pass, 1u, objectBindGroup.Handle, 1un, &&offset)

                    gpu.Api.RenderPassEncoderSetVertexBuffer(pass, 0u, mesh.VertexBuffer.Handle, 0UL, mesh.VertexBytes)

                    gpu.Api.RenderPassEncoderSetIndexBuffer(
                        pass,
                        mesh.IndexBuffer.Handle,
                        IndexFormat.Uint32,
                        0UL,
                        mesh.IndexBytes
                    )

                    gpu.Api.RenderPassEncoderDrawIndexed(pass, mesh.IndexCount, 1u, 0u, 0, 0u)

                gpu.Api.RenderPassEncoderEnd pass
            finally
                gpu.Api.RenderPassEncoderRelease pass

    let recordPostPass
        (encoder: nativeptr<CommandEncoder>)
        (targetView: nativeptr<TextureView>)
        (targetWidth: int)
        (targetHeight: int)
        (pipeline: GpuRenderPipeline)
        (group: GpuBindGroup)
        =
        let mutable clear = Silk.NET.WebGPU.Color()
        clear.R <- 0.0
        clear.G <- 0.0
        clear.B <- 0.0
        clear.A <- 1.0

        let mutable attachment = RenderPassColorAttachment()
        attachment.View <- targetView
        attachment.ResolveTarget <- NativePtr.nullPtr<TextureView>
        attachment.LoadOp <- LoadOp.Clear
        attachment.StoreOp <- StoreOp.Store
        attachment.ClearValue <- clear

        let mutable descriptor = RenderPassDescriptor()
        descriptor.ColorAttachmentCount <- 1un
        descriptor.ColorAttachments <- &&attachment

        let pass = gpu.Api.CommandEncoderBeginRenderPass(encoder, &descriptor)
        Native.checkPointer "post render pass" pass

        try
            gpu.Api.RenderPassEncoderSetViewport(pass, 0f, 0f, float32 targetWidth, float32 targetHeight, 0f, 1f)

            gpu.Api.RenderPassEncoderSetPipeline(pass, pipeline.Handle)
            gpu.Api.RenderPassEncoderSetBindGroup(pass, 0u, group.Handle, 0un, NativePtr.nullPtr<uint32>)
            gpu.Api.RenderPassEncoderDraw(pass, 3u, 1u, 0u, 0u)
            gpu.Api.RenderPassEncoderEnd pass
        finally
            gpu.Api.RenderPassEncoderRelease pass

    let recordPost (frame: SceneFrame) =
        match
            brightGroup,
            blurHorizontalGroup,
            blurVerticalGroup,
            compositeGroup,
            bloomATexture,
            bloomBTexture,
            ssaoTexture,
            ssaoGroup
        with
        | Some bright, Some blurH, Some blurV, Some composite, Some bloomA, Some bloomB, Some ssao, Some ssaoBind ->
            let bloomWidth = max 1 (frame.Width / 2)
            let bloomHeight = max 1 (frame.Height / 2)

            recordPostPass frame.Encoder ssao.View bloomWidth bloomHeight ssaoPipeline ssaoBind
            recordPostPass frame.Encoder bloomA.View bloomWidth bloomHeight postBrightPipeline bright
            recordPostPass frame.Encoder bloomB.View bloomWidth bloomHeight postBlurPipeline blurH
            recordPostPass frame.Encoder bloomA.View bloomWidth bloomHeight postBlurPipeline blurV
            recordPostPass frame.Encoder frame.Target.View frame.Width frame.Height postCompositePipeline composite
        | _ -> ()

    let record (frame: SceneFrame) (scene: Scene) (visible: int[]) =
        let width = frame.Width
        let height = frame.Height
        let aspect = float32 width / float32 height
        let depth = depthTexture.Value
        let msaa = msaaTexture.Value
        let hdr = hdrTexture.Value
        let background = scene.SkyColor

        let mutable clear = Silk.NET.WebGPU.Color()
        clear.R <- float background.X
        clear.G <- float background.Y
        clear.B <- float background.Z
        clear.A <- 1.0

        let mutable colorAttachment = RenderPassColorAttachment()
        colorAttachment.View <- msaa.View
        colorAttachment.ResolveTarget <- hdr.View
        colorAttachment.LoadOp <- LoadOp.Clear
        colorAttachment.StoreOp <- StoreOp.Discard
        colorAttachment.ClearValue <- clear

        let mutable depthAttachment = RenderPassDepthStencilAttachment()
        depthAttachment.View <- depth.View
        depthAttachment.DepthLoadOp <- LoadOp.Clear
        depthAttachment.DepthStoreOp <- StoreOp.Discard
        depthAttachment.DepthClearValue <- 1f
        depthAttachment.DepthReadOnly <- Silk.NET.Core.Bool32(false)

        let mutable descriptor = RenderPassDescriptor()
        descriptor.ColorAttachmentCount <- 1un
        descriptor.ColorAttachments <- &&colorAttachment
        descriptor.DepthStencilAttachment <- &&depthAttachment

        let pass = gpu.Api.CommandEncoderBeginRenderPass(frame.Encoder, &descriptor)
        Native.checkPointer "scene render pass" pass

        try
            gpu.Api.RenderPassEncoderSetViewport(pass, 0f, 0f, float32 width, float32 height, 0f, 1f)

            gpu.Api.RenderPassEncoderSetPipeline(pass, skyPipeline.Handle)
            gpu.Api.RenderPassEncoderSetBindGroup(pass, 0u, frameBindGroup.Handle, 0un, NativePtr.nullPtr<uint32>)
            gpu.Api.RenderPassEncoderDraw(pass, 3u, 1u, 0u, 0u)

            if scene.Objects.Length > 0 then
                gpu.Api.RenderPassEncoderSetPipeline(pass, cubePipeline.Handle)
                gpu.Api.RenderPassEncoderSetBindGroup(pass, 0u, frameBindGroup.Handle, 0un, NativePtr.nullPtr<uint32>)
                gpu.Api.RenderPassEncoderSetBindGroup(pass, 3u, shadowBindGroup.Handle, 0un, NativePtr.nullPtr<uint32>)

                for index in visible do
                    let sceneObject = scene.Objects[index]
                    let mesh = getMesh sceneObject.Mesh
                    let mutable offset = uint32 (index * ObjectStrideBytes)

                    gpu.Api.RenderPassEncoderSetBindGroup(pass, 1u, objectBindGroup.Handle, 1un, &&offset)

                    gpu.Api.RenderPassEncoderSetBindGroup(
                        pass,
                        2u,
                        (getMaterialBindGroup sceneObject.Material.Textures).Handle,
                        0un,
                        NativePtr.nullPtr<uint32>
                    )

                    gpu.Api.RenderPassEncoderSetVertexBuffer(pass, 0u, mesh.VertexBuffer.Handle, 0UL, mesh.VertexBytes)

                    gpu.Api.RenderPassEncoderSetIndexBuffer(
                        pass,
                        mesh.IndexBuffer.Handle,
                        IndexFormat.Uint32,
                        0UL,
                        mesh.IndexBytes
                    )

                    gpu.Api.RenderPassEncoderDrawIndexed(pass, mesh.IndexCount, 1u, 0u, 0, 0u)

            // Transparent grid goes last: opaque geometry writes depth first, so the
            // grid is correctly occluded without writing depth itself.
            scene.Grid
            |> Option.iter (fun _ ->
                gpu.Api.RenderPassEncoderSetPipeline(pass, gridPipeline.Handle)
                gpu.Api.RenderPassEncoderSetBindGroup(pass, 0u, frameBindGroup.Handle, 0un, NativePtr.nullPtr<uint32>)

                gpu.Api.RenderPassEncoderSetVertexBuffer(
                    pass,
                    0u,
                    groundMesh.VertexBuffer.Handle,
                    0UL,
                    groundMesh.VertexBytes
                )

                gpu.Api.RenderPassEncoderSetIndexBuffer(
                    pass,
                    groundMesh.IndexBuffer.Handle,
                    IndexFormat.Uint32,
                    0UL,
                    groundMesh.IndexBytes
                )

                gpu.Api.RenderPassEncoderDrawIndexed(pass, groundMesh.IndexCount, 1u, 0u, 0, 0u))

            gpu.Api.RenderPassEncoderEnd pass
        finally
            gpu.Api.RenderPassEncoderRelease pass

        recordPost frame

    interface ISceneRenderer with
        // The post pipeline was built for an 8-bit linear target.
        member _.TargetFormat = TextureFormat.Rgba8Unorm
        // Scenes are functions of time, so they always animate.
        member _.WantsNextFrame = true

        member _.Render(frame) =
            if frame.Width > 0 && frame.Height > 0 then
                let scene = sceneAt frame.Elapsed
                ensureSceneTargets frame.Width frame.Height
                ensureFrameBindGroup scene
                writeFrameUniforms scene (float32 frame.Width / float32 frame.Height)
                writeSsaoUniforms scene frame.Width frame.Height
                writeObjectUniforms scene.Objects

                let visible =
                    SceneCulling.visibleIndices
                        (scene.Camera.ViewProjection(float32 frame.Width / float32 frame.Height))
                        scene.Objects

                recordShadow frame scene
                record frame scene visible

    interface IDisposable with
        member _.Dispose() =
            for mesh in meshes.Values do
                (mesh.VertexBuffer :> IDisposable).Dispose()
                (mesh.IndexBuffer :> IDisposable).Dispose()

            msaaTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            hdrTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            bloomATexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            bloomBTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            depthTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            disposeGroup brightGroup
            disposeGroup blurHorizontalGroup
            disposeGroup blurVerticalGroup
            disposeGroup compositeGroup
            disposeGroup ssaoGroup
            ssaoTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            (postBrightPipeline :> IDisposable).Dispose()
            (postBlurPipeline :> IDisposable).Dispose()
            (postCompositePipeline :> IDisposable).Dispose()
            (ssaoPipeline :> IDisposable).Dispose()
            (ssaoShader :> IDisposable).Dispose()
            (ssaoLayout :> IDisposable).Dispose()
            (ssaoPipelineLayout :> IDisposable).Dispose()
            (ssaoUniforms :> IDisposable).Dispose()
            (postShader :> IDisposable).Dispose()
            (postSampler :> IDisposable).Dispose()
            (postSourceLayout :> IDisposable).Dispose()
            (postCompositeLayout :> IDisposable).Dispose()
            (postSourcePipelineLayout :> IDisposable).Dispose()
            (postCompositePipelineLayout :> IDisposable).Dispose()
            (brightUniforms :> IDisposable).Dispose()
            (blurHorizontalUniforms :> IDisposable).Dispose()
            (blurVerticalUniforms :> IDisposable).Dispose()
            (compositeUniforms :> IDisposable).Dispose()

            for bindGroup in materialBindGroups.Values do
                (bindGroup :> IDisposable).Dispose()

            for texture in textures.Values do
                (texture :> IDisposable).Dispose()

            for sampler in samplers.Values do
                (sampler :> IDisposable).Dispose()

            (defaultMaterialBindGroup :> IDisposable).Dispose()
            (whiteSrgb :> IDisposable).Dispose()
            (whiteLinear :> IDisposable).Dispose()
            (flatNormal :> IDisposable).Dispose()
            (defaultSampler :> IDisposable).Dispose()
            (textureLayout :> IDisposable).Dispose()
            (shadowBindGroup :> IDisposable).Dispose()
            (shadowSampler :> IDisposable).Dispose()
            (shadowTexture :> IDisposable).Dispose()
            (shadowLayout :> IDisposable).Dispose()
            (shadowPipeline :> IDisposable).Dispose()
            (shadowPipelineLayout :> IDisposable).Dispose()
            (objectBindGroup :> IDisposable).Dispose()
            (objectUniforms :> IDisposable).Dispose()
            (frameBindGroup :> IDisposable).Dispose()
            (cubePipeline :> IDisposable).Dispose()
            (gridPipeline :> IDisposable).Dispose()
            (skyPipeline :> IDisposable).Dispose()
            (shader :> IDisposable).Dispose()
            (cubePipelineLayout :> IDisposable).Dispose()
            (framePipelineLayout :> IDisposable).Dispose()
            (objectLayout :> IDisposable).Dispose()
            (frameLayout :> IDisposable).Dispose()
            (frameUniforms :> IDisposable).Dispose()
            (environmentFallback :> IDisposable).Dispose()
            (environmentSampler :> IDisposable).Dispose()
