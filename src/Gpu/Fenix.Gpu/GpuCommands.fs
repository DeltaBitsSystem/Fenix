#nowarn "9" "51"

namespace Fenix.Gpu

open System
open Fenix.Core
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

[<Struct>]
type ColorLoad =
    | ClearColor of r: float * g: float * b: float * a: float
    | LoadColor

[<Struct>]
type DepthLoad =
    | ClearDepth of depth: float32
    | LoadDepth

[<Struct>]
type ColorAttachment =
    { View: nativeptr<TextureView>
      ResolveTarget: nativeptr<TextureView>
      Load: ColorLoad
      Store: StoreOp }

module ColorAttachment =
    let clear view r g b a =
        { View = view
          ResolveTarget = NativePtr.nullPtr<TextureView>
          Load = ClearColor(r, g, b, a)
          Store = StoreOp.Store }

    let load view =
        { View = view
          ResolveTarget = NativePtr.nullPtr<TextureView>
          Load = LoadColor
          Store = StoreOp.Store }

    /// Renders into a multisampled `view`, resolves into `resolveTarget` and discards the samples.
    let resolve view resolveTarget load =
        { View = view
          ResolveTarget = resolveTarget
          Load = load
          Store = StoreOp.Discard }

[<Struct>]
type StencilAttachment =
    { Load: LoadOp
      Store: StoreOp
      Clear: uint32 }

[<Struct>]
type DepthAttachment =
    { View: nativeptr<TextureView>
      Load: DepthLoad
      Store: StoreOp
      ReadOnly: bool
      Stencil: StencilAttachment voption }

module DepthAttachment =
    let clear view depth store =
        { View = view
          Load = ClearDepth depth
          Store = store
          ReadOnly = false
          Stencil = ValueNone }

    let load view store =
        { View = view
          Load = LoadDepth
          Store = store
          ReadOnly = false
          Stencil = ValueNone }

    let readOnly view =
        { View = view
          Load = LoadDepth
          Store = StoreOp.Store
          ReadOnly = true
          Stencil = ValueNone }

/// One render pass. A struct over the native encoder: no allocation per pass or per draw.
/// `End` closes and releases the pass; it must be called exactly once.
[<Struct>]
type RenderPass internal (api: WebGPU, handle: nativeptr<RenderPassEncoder>) =
    member _.Handle = handle

    member _.SetPipeline(pipeline: GpuRenderPipeline) =
        api.RenderPassEncoderSetPipeline(handle, pipeline.Handle)

    member _.SetBindGroup(index: int, group: GpuBindGroup) =
        api.RenderPassEncoderSetBindGroup(handle, uint32 index, group.Handle, 0un, NativePtr.nullPtr<uint32>)

    member _.SetBindGroup(index: int, group: GpuBindGroup, dynamicOffset: uint32) =
        let mutable offset = dynamicOffset
        api.RenderPassEncoderSetBindGroup(handle, uint32 index, group.Handle, 1un, &&offset)

    member _.SetVertexBuffer(slot: int, buffer: GpuBuffer) =
        api.RenderPassEncoderSetVertexBuffer(handle, uint32 slot, buffer.Handle, 0UL, buffer.Size)

    member _.SetVertexBuffer(slot: int, buffer: GpuBuffer, offset: uint64, size: uint64) =
        api.RenderPassEncoderSetVertexBuffer(handle, uint32 slot, buffer.Handle, offset, size)

    member _.SetIndexBuffer(buffer: GpuBuffer, format: IndexFormat) =
        api.RenderPassEncoderSetIndexBuffer(handle, buffer.Handle, format, 0UL, buffer.Size)

    member _.SetIndexBuffer(buffer: GpuBuffer, format: IndexFormat, offset: uint64, size: uint64) =
        api.RenderPassEncoderSetIndexBuffer(handle, buffer.Handle, format, offset, size)

    member _.SetViewport(x: float32, y: float32, width: float32, height: float32) =
        api.RenderPassEncoderSetViewport(handle, x, y, width, height, 0f, 1f)

    member _.SetScissor(x: int, y: int, width: int, height: int) =
        api.RenderPassEncoderSetScissorRect(handle, uint32 x, uint32 y, uint32 width, uint32 height)

    member _.SetStencilReference(reference: uint32) =
        api.RenderPassEncoderSetStencilReference(handle, reference)

    member _.Draw(vertexCount: int, instanceCount: int, firstVertex: int, firstInstance: int) =
        api.RenderPassEncoderDraw(
            handle,
            uint32 vertexCount,
            uint32 instanceCount,
            uint32 firstVertex,
            uint32 firstInstance
        )

    member _.Draw(vertexCount: int) =
        api.RenderPassEncoderDraw(handle, uint32 vertexCount, 1u, 0u, 0u)

    member _.DrawIndexed(indexCount: int, instanceCount: int, firstIndex: int, baseVertex: int, firstInstance: int) =
        api.RenderPassEncoderDrawIndexed(
            handle,
            uint32 indexCount,
            uint32 instanceCount,
            uint32 firstIndex,
            baseVertex,
            uint32 firstInstance
        )

    member _.DrawIndexed(indexCount: int) =
        api.RenderPassEncoderDrawIndexed(handle, uint32 indexCount, 1u, 0u, 0, 0u)

    member _.End() =
        api.RenderPassEncoderEnd handle
        api.RenderPassEncoderRelease handle

/// One compute pass; `End` closes and releases it.
[<Struct>]
type ComputePass internal (api: WebGPU, handle: nativeptr<ComputePassEncoder>) =
    member _.Handle = handle

    member _.SetPipeline(pipeline: GpuComputePipeline) =
        api.ComputePassEncoderSetPipeline(handle, pipeline.Handle)

    member _.SetBindGroup(index: int, group: GpuBindGroup) =
        api.ComputePassEncoderSetBindGroup(handle, uint32 index, group.Handle, 0un, NativePtr.nullPtr<uint32>)

    member _.Dispatch(x: int, y: int, z: int) =
        api.ComputePassEncoderDispatchWorkgroups(handle, uint32 (max 1 x), uint32 (max 1 y), uint32 (max 1 z))

    /// Dispatches enough workgroups of `workgroupSize` to cover `count` invocations in X.
    member this.DispatchCovering(count: int, workgroupSize: int) =
        this.Dispatch((count + workgroupSize - 1) / max 1 workgroupSize, 1, 1)

    member _.End() =
        api.ComputePassEncoderEnd handle
        api.ComputePassEncoderRelease handle

/// Hands out timestamp query indices for named passes; `GpuPassTimer` is the implementation.
type IPassTimestampSource =
    abstract Pass: name: string -> PassTimestamps voption

/// A command encoder. An owned encoder is created with `GpuEncoder.Create` and submitted with
/// `Submit`; a borrowed one wraps the presenter's frame encoder and is submitted by the presenter.
[<Sealed>]
type GpuEncoder private (gpu: GpuDevice, handle: nativeptr<CommandEncoder>, owned: bool) =
    let api = gpu.Api
    let mutable live = true
    let mutable timing: struct (IPassTimestampSource * string) voption = ValueNone

    let scoped () =
        match timing with
        | ValueSome(struct (source, name)) -> source.Pass name
        | ValueNone -> ValueNone

    let ensureLive () =
        if not live then
            invalidOp "The command encoder was already submitted or disposed."

    static member Create(gpu: GpuDevice, label: string) =
        use arena = new NativeArena()
        let mutable descriptor = CommandEncoderDescriptor()
        descriptor.Label <- arena.Utf8 label
        let handle = gpu.Api.DeviceCreateCommandEncoder(gpu.Handle, arena.One descriptor)

        if Native.isNull handle then
            Gpu.fail (CreationFailed($"command encoder '{label}'", ""))

        new GpuEncoder(gpu, handle, true)

    /// Wraps an encoder owned elsewhere. Disposal and `Submit` do not touch it.
    static member Borrow(gpu: GpuDevice, handle: nativeptr<CommandEncoder>) = new GpuEncoder(gpu, handle, false)

    member _.Device = gpu
    member _.Handle = handle

    /// Times every pass begun until `StopTiming` under `name`, including passes that library code begins on this
    /// encoder; several passes under one name report their sum.
    member _.TimeAs(source: IPassTimestampSource, name: string) =
        timing <- ValueSome(struct (source, name))

    member _.StopTiming() = timing <- ValueNone

    member this.BeginRenderPass(colors: ColorAttachment[], depth: DepthAttachment voption) =
        this.BeginRenderPass(colors, depth, scoped ())

    /// `timestamps` records the GPU start and end of the pass into a `GpuPassTimer` query set.
    member _.BeginRenderPass
        (colors: ColorAttachment[], depth: DepthAttachment voption, timestamps: PassTimestamps voption)
        =
        ensureLive ()

        let attachments =
            NativePtr.stackalloc<RenderPassColorAttachment> (max 1 colors.Length)

        for index in 0 .. colors.Length - 1 do
            let color = colors[index]
            let mutable attachment = RenderPassColorAttachment()
            attachment.View <- color.View
            attachment.ResolveTarget <- color.ResolveTarget
            attachment.StoreOp <- color.Store

            match color.Load with
            | ClearColor(r, g, b, a) ->
                attachment.LoadOp <- LoadOp.Clear
                attachment.ClearValue <- Color(r, g, b, a)
            | LoadColor -> attachment.LoadOp <- LoadOp.Load

            NativePtr.set attachments index attachment

        let mutable depthAttachment = RenderPassDepthStencilAttachment()
        let mutable descriptor = RenderPassDescriptor()
        descriptor.ColorAttachmentCount <- unativeint colors.Length

        descriptor.ColorAttachments <-
            if colors.Length = 0 then
                NativePtr.nullPtr<RenderPassColorAttachment>
            else
                attachments

        match depth with
        | ValueSome value ->
            depthAttachment.View <- value.View
            depthAttachment.DepthReadOnly <- Silk.NET.Core.Bool32(value.ReadOnly)

            if not value.ReadOnly then
                depthAttachment.DepthStoreOp <- value.Store

                match value.Load with
                | ClearDepth clear ->
                    depthAttachment.DepthLoadOp <- LoadOp.Clear
                    depthAttachment.DepthClearValue <- clear
                | LoadDepth -> depthAttachment.DepthLoadOp <- LoadOp.Load

            match value.Stencil with
            | ValueSome stencil ->
                depthAttachment.StencilLoadOp <- stencil.Load
                depthAttachment.StencilStoreOp <- stencil.Store
                depthAttachment.StencilClearValue <- stencil.Clear
            | ValueNone -> depthAttachment.StencilReadOnly <- Silk.NET.Core.Bool32(false)

            descriptor.DepthStencilAttachment <- &&depthAttachment
        | ValueNone -> ()

        let mutable timestampWrites = RenderPassTimestampWrites()

        match timestamps with
        | ValueSome writes ->
            timestampWrites.QuerySet <- writes.QuerySet
            timestampWrites.BeginningOfPassWriteIndex <- writes.Begin
            timestampWrites.EndOfPassWriteIndex <- writes.End
            descriptor.TimestampWrites <- &&timestampWrites
        | ValueNone -> ()

        let pass = api.CommandEncoderBeginRenderPass(handle, &descriptor)

        if Native.isNull pass then
            Gpu.fail (CreationFailed("a render pass", ""))

        RenderPass(api, pass)

    member this.BeginRenderPass(color: ColorAttachment, depth: DepthAttachment voption) =
        this.BeginRenderPass([| color |], depth)

    /// A depth-only pass (shadow maps, depth prepasses).
    member this.BeginDepthPass(depth: DepthAttachment) =
        this.BeginRenderPass([||], ValueSome depth)

    member this.BeginComputePass() = this.BeginComputePass(scoped ())

    member _.BeginComputePass(timestamps: PassTimestamps voption) =
        ensureLive ()
        let mutable descriptor = ComputePassDescriptor()
        let mutable timestampWrites = ComputePassTimestampWrites()

        match timestamps with
        | ValueSome writes ->
            timestampWrites.QuerySet <- writes.QuerySet
            timestampWrites.BeginningOfPassWriteIndex <- writes.Begin
            timestampWrites.EndOfPassWriteIndex <- writes.End
            descriptor.TimestampWrites <- &&timestampWrites
        | ValueNone -> ()

        let pass = api.CommandEncoderBeginComputePass(handle, &descriptor)

        if Native.isNull pass then
            Gpu.fail (CreationFailed("a compute pass", ""))

        ComputePass(api, pass)

    member _.CopyBuffer
        (source: GpuBuffer, sourceOffset: uint64, destination: GpuBuffer, destinationOffset: uint64, size: uint64)
        =
        ensureLive ()

        if sourceOffset + size > source.Size || destinationOffset + size > destination.Size then
            invalidArg (nameof size) $"Copying {size} bytes overruns '{source.Label}' or '{destination.Label}'."

        api.CommandEncoderCopyBufferToBuffer(
            handle,
            source.Handle,
            sourceOffset,
            destination.Handle,
            destinationOffset,
            size
        )

    /// Copies mip 0 of every layer. Both textures must share size and format.
    member _.CopyTexture(source: GpuTexture, destination: GpuTexture) =
        ensureLive ()

        if
            source.Width <> destination.Width
            || source.Height <> destination.Height
            || source.Format <> destination.Format
        then
            invalidArg (nameof destination) $"'{source.Label}' and '{destination.Label}' differ in size or format."

        let aspect =
            if TextureFormats.isDepth source.Format then
                TextureAspect.DepthOnly
            else
                TextureAspect.All

        let mutable from = ImageCopyTexture()
        from.Texture <- source.Handle
        from.Aspect <- aspect
        let mutable into = ImageCopyTexture()
        into.Texture <- destination.Handle
        into.Aspect <- aspect

        let mutable extent =
            Extent3D(uint32 source.Width, uint32 source.Height, uint32 (min source.Layers destination.Layers))

        api.CommandEncoderCopyTextureToTexture(handle, &from, &into, &extent)

    /// Finishes and submits an owned encoder. Borrowed encoders are submitted by their owner.
    member _.Submit() =
        ensureLive ()

        if not owned then
            invalidOp "A borrowed encoder is submitted by its owner."

        live <- false

        try
            let commands =
                api.CommandEncoderFinish(handle, NativePtr.nullPtr<CommandBufferDescriptor>)

            if Native.isNull commands then
                Gpu.fail (CreationFailed("a command buffer", ""))

            gpu.SubmitCommands commands
        finally
            api.CommandEncoderRelease handle

    interface IDisposable with
        member _.Dispose() =
            if live then
                live <- false

                if owned then
                    api.CommandEncoderRelease handle

/// One acquired surface frame: encoder, surface texture and color view. The presenter owns at most
/// one frame at a time and disposes it after `Submit`.
[<Sealed>]
type GpuFrame
    private
    (
        gpu: GpuDevice,
        surface: GpuSurface,
        encoder: nativeptr<CommandEncoder>,
        texture: nativeptr<Texture>,
        view: nativeptr<TextureView>,
        timestamp: int64,
        elapsed: TimeSpan
    ) =
    let api = gpu.Api
    let mutable commandEncoder = encoder
    let mutable disposed = false
    let mutable submitted = false
    let borrowed = GpuEncoder.Borrow(gpu, encoder)

    member _.Device = gpu
    member _.Surface = surface
    member _.Encoder = borrowed
    member _.ColorView = view
    member _.Width = surface.Width
    member _.Height = surface.Height
    member _.Timestamp = timestamp
    member _.Elapsed = elapsed
    member _.IsSubmitted = submitted

    member _.Submit() =
        if submitted then
            true
        elif Native.isNull commandEncoder then
            false
        else
            let commands =
                api.CommandEncoderFinish(commandEncoder, NativePtr.nullPtr<CommandBufferDescriptor>)

            try
                if Native.isNull commands then
                    false
                else
                    gpu.SubmitCommands commands
                    gpu.Poll false
                    surface.Present()
                    submitted <- true
                    true
            finally
                api.CommandEncoderRelease commandEncoder
                commandEncoder <- NativePtr.nullPtr<CommandEncoder>

    static member Begin(gpu: GpuDevice, surface: GpuSurface, timestamp: int64, elapsed: TimeSpan) : GpuFrame option =
        if gpu.IsLost then
            Gpu.fail (DeviceLost gpu.DeviceLostMessage)

        let api = gpu.Api

        match surface.Acquire() with
        | struct (SurfaceGetCurrentTextureStatus.Success, texture) when not (Native.isNull texture) ->
            let mutable descriptor = CommandEncoderDescriptor()
            let encoder = api.DeviceCreateCommandEncoder(gpu.Handle, &descriptor)

            if Native.isNull encoder then
                api.TextureRelease texture
                None
            else
                let view = api.TextureCreateView(texture, NativePtr.nullPtr<TextureViewDescriptor>)

                if Native.isNull view then
                    api.CommandEncoderRelease encoder
                    api.TextureRelease texture
                    None
                else
                    Some(new GpuFrame(gpu, surface, encoder, texture, view, timestamp, elapsed))
        | struct (SurfaceGetCurrentTextureStatus.Outdated, texture)
        | struct (SurfaceGetCurrentTextureStatus.Lost, texture) ->
            if not (Native.isNull texture) then
                api.TextureRelease texture

            Logger.debug LogArea.Render (obj ()) "WebGPU surface was outdated or lost; reconfiguring."

            if surface.Width > 0 && surface.Height > 0 then
                surface.Configure(surface.Width, surface.Height)

            None
        | struct (_, texture) ->
            if not (Native.isNull texture) then
                api.TextureRelease texture

            None

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull view) then
                    api.TextureViewRelease view

                if not (Native.isNull texture) then
                    api.TextureRelease texture

                if not (Native.isNull commandEncoder) then
                    api.CommandEncoderRelease commandEncoder
                    commandEncoder <- NativePtr.nullPtr<CommandEncoder>

/// One scene submission: the encoder the UI also uses, the offscreen target and the frame clock.
/// Keeping time explicit makes simulation and rendering separable.
type SceneFrame =
    { Device: GpuDevice
      Encoder: GpuEncoder
      Target: GpuTexture
      Width: int
      Height: int
      Timestamp: int64
      Elapsed: TimeSpan }

/// Content rendered into the offscreen scene texture before the Fenix UI composes it as the frame
/// background. The engine implements this; the presenter calls it.
type ISceneRenderer =
    abstract member Render: SceneFrame -> unit
    /// Format of the scene texture the presenter allocates.
    abstract member TargetFormat: TextureFormat
    /// True while the scene animates on its own; the presenter then requests the next frame after
    /// each present. False lets an idle scene cost nothing.
    abstract member WantsNextFrame: bool
