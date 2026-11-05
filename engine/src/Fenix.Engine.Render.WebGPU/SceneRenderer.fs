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
type WebGpuSceneRenderer(gpu: GpuContext, sceneAt: TimeSpan -> Scene) =

    let FrameBytes = 224UL
    let ObjectStrideBytes = 256
    let ObjectUniformBytes = 144UL
    let InitialObjectCapacity = 64
    let SampleCount = 4u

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

    let frameLayout =
        gpu.CreateBindGroupLayout(
            "scene frame",
            [| bufferLayoutEntry 0u (ShaderStage.Vertex ||| ShaderStage.Fragment) false FrameBytes |]
        )

    let objectLayout =
        gpu.CreateBindGroupLayout(
            "scene object",
            [| bufferLayoutEntry 0u (ShaderStage.Vertex ||| ShaderStage.Fragment) true ObjectUniformBytes |]
        )

    let framePipelineLayout = gpu.CreatePipelineLayout("scene frame", [| frameLayout |])

    let cubePipelineLayout =
        gpu.CreatePipelineLayout("scene object", [| frameLayout; objectLayout |])

    let shader = gpu.CreateShader("scene", SceneShader.source)

    let bufferBinding (binding: uint32) (buffer: GpuBuffer) (size: uint64) =
        let mutable entry = BindGroupEntry()
        entry.Binding <- binding
        entry.Buffer <- buffer.Handle
        entry.Offset <- 0UL
        entry.Size <- size
        entry

    let frameBindGroup =
        gpu.CreateBindGroup("scene frame", frameLayout, [| bufferBinding 0u frameUniforms FrameBytes |])

    let mutable objectCapacity = InitialObjectCapacity

    let mutable objectUniforms =
        gpu.CreateBuffer(
            BufferUsage.Uniform ||| BufferUsage.CopyDst,
            uint64 (InitialObjectCapacity * ObjectStrideBytes),
            "scene object uniforms"
        )

    let mutable objectBindGroup =
        gpu.CreateBindGroup("scene object", objectLayout, [| bufferBinding 0u objectUniforms ObjectUniformBytes |])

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
           normal |]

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
            vertexBuffer.ArrayStride <- 24UL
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
        target.Format <- TextureFormat.Rgba8Unorm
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
            let vertexData = Array.zeroCreate<float32> (mesh.Vertices.Length * 6)

            for index in 0 .. mesh.Vertices.Length - 1 do
                let vertex = mesh.Vertices[index]
                let offset = index * 6
                vertexData[offset] <- vertex.Position.X
                vertexData[offset + 1] <- vertex.Position.Y
                vertexData[offset + 2] <- vertex.Position.Z
                vertexData[offset + 3] <- vertex.Normal.X
                vertexData[offset + 4] <- vertex.Normal.Y
                vertexData[offset + 5] <- vertex.Normal.Z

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

    let ensureSceneTargets (width: int) (height: int) =
        match depthTexture with
        | Some texture when texture.Width = width && texture.Height = height -> ()
        | current ->
            current |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())

            depthTexture <-
                Some(
                    gpu.CreateTextureWithSamples(
                        width,
                        height,
                        TextureFormat.Depth24Plus,
                        TextureUsage.RenderAttachment,
                        int SampleCount,
                        "scene depth"
                    )
                )

        match msaaTexture with
        | Some texture when texture.Width = width && texture.Height = height -> ()
        | current ->
            current |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())

            msaaTexture <-
                Some(
                    gpu.CreateTextureWithSamples(
                        width,
                        height,
                        TextureFormat.Rgba8Unorm,
                        TextureUsage.RenderAttachment,
                        int SampleCount,
                        "scene msaa"
                    )
                )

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

    let writeMatrix (data: float32[]) (offset: int) (matrix: Matrix4x4) =
        Math.writeColumnMajor data offset matrix

    let writeColor (data: float32[]) (offset: int) (color: Vector3) (alpha: float32) =
        data[offset] <- color.X
        data[offset + 1] <- color.Y
        data[offset + 2] <- color.Z
        data[offset + 3] <- alpha

    let writeFrameUniforms (scene: Scene) (aspect: float32) =
        let data = Array.zeroCreate<float32> 56
        let viewProjection = Math.toGpuMatrix (scene.Camera.ViewProjection aspect)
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
        gpu.WriteBuffer(frameUniforms, data)

    let writeObjectUniforms (objects: SceneObject[]) =
        ensureObjectCapacity objects.Length

        let data =
            Array.zeroCreate<float32> (objects.Length * (ObjectStrideBytes / sizeof<float32>))

        for index in 0 .. objects.Length - 1 do
            let sceneObject = objects[index]
            let baseOffset = index * (ObjectStrideBytes / sizeof<float32>)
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

        if objects.Length > 0 then
            gpu.WriteBuffer(objectUniforms, data)

    let record (frame: SceneFrame) (scene: Scene) =
        let width = frame.Width
        let height = frame.Height
        let aspect = float32 width / float32 height
        let depth = depthTexture.Value
        let msaa = msaaTexture.Value
        let background = scene.SkyColor

        let mutable clear = Silk.NET.WebGPU.Color()
        clear.R <- float background.X
        clear.G <- float background.Y
        clear.B <- float background.Z
        clear.A <- 1.0

        let mutable colorAttachment = RenderPassColorAttachment()
        colorAttachment.View <- msaa.View
        colorAttachment.ResolveTarget <- frame.Target.View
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

                for index in 0 .. scene.Objects.Length - 1 do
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

    interface ISceneRenderer with
        member _.Render(frame) =
            if frame.Width > 0 && frame.Height > 0 then
                let scene = sceneAt frame.Elapsed
                ensureSceneTargets frame.Width frame.Height
                writeFrameUniforms scene (float32 frame.Width / float32 frame.Height)
                writeObjectUniforms scene.Objects
                record frame scene

    interface IDisposable with
        member _.Dispose() =
            for mesh in meshes.Values do
                (mesh.VertexBuffer :> IDisposable).Dispose()
                (mesh.IndexBuffer :> IDisposable).Dispose()

            msaaTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
            depthTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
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
