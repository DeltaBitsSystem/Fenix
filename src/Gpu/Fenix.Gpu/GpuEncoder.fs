#nowarn "9" "51"

namespace Fenix.Gpu

open System
open Fenix.Core
open Microsoft.FSharp.NativeInterop

/// Hands out timestamp query indices for named passes; `GpuPassTimer` is the implementation.
type IPassTimestampSource =
    abstract Pass: name: string -> PassTimestamps voption

/// Feeds recorded commands to the native encoder. The only place where a `GpuCommand` gets its meaning.
module private NativeEncoding =
    let private noOffsets = NativePtr.nullPtr<uint32>

    let private offset (command: inref<GpuCommand>) = uint32 command.Offset

    let render (pass: nativeptr<Wgpu.RenderPassEncoder>) (commands: ReadOnlySpan<GpuCommand>) =
        for index in 0 .. commands.Length - 1 do
            let command = &commands[index]

            match command.Kind with
            | GpuCommandKind.SetPipeline ->
                Wgpu.renderPassEncoderSetPipeline (pass, (command.Resource :?> GpuRenderPipeline).Handle)
            | GpuCommandKind.SetBindGroup ->
                let group = (command.Resource :?> GpuBindGroup).Handle

                if command.A = 1 then
                    let mutable dynamicOffset = offset &command
                    Wgpu.renderPassEncoderSetBindGroup (pass, uint32 command.Slot, group, 1un, &&dynamicOffset)
                else
                    Wgpu.renderPassEncoderSetBindGroup (pass, uint32 command.Slot, group, 0un, noOffsets)
            | GpuCommandKind.SetVertexBuffer ->
                let buffer = (command.Resource :?> GpuBuffer).Handle
                Wgpu.renderPassEncoderSetVertexBuffer (pass, uint32 command.Slot, buffer, command.Offset, command.Size)
            | GpuCommandKind.SetIndexBuffer ->
                let buffer = (command.Resource :?> GpuBuffer).Handle

                Wgpu.renderPassEncoderSetIndexBuffer (
                    pass,
                    buffer,
                    enum<IndexFormat> command.A,
                    command.Offset,
                    command.Size
                )
            | GpuCommandKind.SetViewport ->
                let value (bits: int) = BitConverter.Int32BitsToSingle bits

                Wgpu.renderPassEncoderSetViewport (
                    pass,
                    value command.A,
                    value command.B,
                    value command.C,
                    value command.D,
                    0f,
                    1f
                )
            | GpuCommandKind.SetScissor ->
                Wgpu.renderPassEncoderSetScissorRect (
                    pass,
                    uint32 command.A,
                    uint32 command.B,
                    uint32 command.C,
                    uint32 command.D
                )
            | GpuCommandKind.SetStencilReference -> Wgpu.renderPassEncoderSetStencilReference (pass, offset &command)
            | GpuCommandKind.SetBlendConstant ->
                let number (bits: int) =
                    float (BitConverter.Int32BitsToSingle bits)

                let mutable color = Wgpu.Color()
                color.R <- number command.A
                color.G <- number command.B
                color.B <- number command.C
                color.A <- number command.D
                Wgpu.renderPassEncoderSetBlendConstant (pass, &&color)
            | GpuCommandKind.Draw ->
                Wgpu.renderPassEncoderDraw (
                    pass,
                    uint32 command.A,
                    uint32 command.B,
                    uint32 command.C,
                    uint32 command.D
                )
            | GpuCommandKind.DrawIndexed ->
                Wgpu.renderPassEncoderDrawIndexed (
                    pass,
                    uint32 command.A,
                    uint32 command.B,
                    uint32 command.C,
                    command.Slot,
                    uint32 command.D
                )
            | GpuCommandKind.DrawIndirect ->
                Wgpu.renderPassEncoderDrawIndirect (pass, (command.Resource :?> GpuBuffer).Handle, command.Offset)
            | GpuCommandKind.DrawIndexedIndirect ->
                Wgpu.renderPassEncoderDrawIndexedIndirect (
                    pass,
                    (command.Resource :?> GpuBuffer).Handle,
                    command.Offset
                )
            | kind -> invalidOp $"{kind} does not belong in a render pass."

    let compute (pass: nativeptr<Wgpu.ComputePassEncoder>) (commands: ReadOnlySpan<GpuCommand>) =
        for index in 0 .. commands.Length - 1 do
            let command = &commands[index]

            match command.Kind with
            | GpuCommandKind.SetPipeline ->
                Wgpu.computePassEncoderSetPipeline (pass, (command.Resource :?> GpuComputePipeline).Handle)
            | GpuCommandKind.SetBindGroup ->
                let group = (command.Resource :?> GpuBindGroup).Handle

                if command.A = 1 then
                    let mutable dynamicOffset = offset &command
                    Wgpu.computePassEncoderSetBindGroup (pass, uint32 command.Slot, group, 1un, &&dynamicOffset)
                else
                    Wgpu.computePassEncoderSetBindGroup (pass, uint32 command.Slot, group, 0un, noOffsets)
            | GpuCommandKind.Dispatch ->
                Wgpu.computePassEncoderDispatchWorkgroups (pass, uint32 command.A, uint32 command.B, uint32 command.C)
            | GpuCommandKind.DispatchIndirect ->
                Wgpu.computePassEncoderDispatchWorkgroupsIndirect (
                    pass,
                    (command.Resource :?> GpuBuffer).Handle,
                    command.Offset
                )
            | kind -> invalidOp $"{kind} does not belong in a compute pass."

/// One render pass. A struct: no allocation per pass or per draw. Its commands are recorded as data and
/// reach the GPU encoder at `End`, which must be called exactly once.
[<Struct>]
type RenderPass internal (encoder: GpuEncoder, pass: int) =
    member private _.List: FrameCommands = encoder.Commands

    member this.SetPipeline(pipeline: GpuRenderPipeline) = this.List.SetPipeline(pass, pipeline)

    member this.SetBindGroup(index: int, group: GpuBindGroup) =
        this.List.SetBindGroup(pass, index, group, ValueNone)

    member this.SetBindGroup(index: int, group: GpuBindGroup, dynamicOffset: uint32) =
        this.List.SetBindGroup(pass, index, group, ValueSome dynamicOffset)

    member this.SetVertexBuffer(slot: int, buffer: GpuBuffer) =
        this.List.SetVertexBuffer(pass, slot, buffer, 0UL, buffer.Size)

    member this.SetVertexBuffer(slot: int, buffer: GpuBuffer, offset: uint64, size: uint64) =
        this.List.SetVertexBuffer(pass, slot, buffer, offset, size)

    member this.SetIndexBuffer(buffer: GpuBuffer, format: IndexFormat) =
        this.List.SetIndexBuffer(pass, buffer, format, 0UL, buffer.Size)

    member this.SetIndexBuffer(buffer: GpuBuffer, format: IndexFormat, offset: uint64, size: uint64) =
        this.List.SetIndexBuffer(pass, buffer, format, offset, size)

    member this.SetViewport(x: float32, y: float32, width: float32, height: float32) =
        this.List.SetState(pass, GpuCommand.viewport x y width height)

    member this.SetScissor(x: int, y: int, width: int, height: int) =
        this.List.SetState(pass, GpuCommand.scissor x y width height)

    member this.SetStencilReference(reference: uint32) =
        this.List.SetState(pass, GpuCommand.stencilReference reference)

    /// What `BlendFactor.Constant` stands for in the next draws of this pass.
    member this.SetBlendConstant(red: float32, green: float32, blue: float32, alpha: float32) =
        this.List.SetState(pass, GpuCommand.blendConstant red green blue alpha)

    member this.Draw(vertexCount: int, instanceCount: int, firstVertex: int, firstInstance: int) =
        this.List.Work(pass, GpuCommand.draw vertexCount instanceCount firstVertex firstInstance)

    member this.Draw(vertexCount: int) = this.Draw(vertexCount, 1, 0, 0)

    member this.DrawIndexed(indexCount: int, instanceCount: int, firstIndex: int, baseVertex: int, firstInstance: int) =
        this.List.Work(pass, GpuCommand.drawIndexed indexCount instanceCount firstIndex baseVertex firstInstance)

    member this.DrawIndexed(indexCount: int) =
        this.DrawIndexed(indexCount, 1, 0, 0, 0)

    member this.DrawIndirect(arguments: GpuBuffer, offset: uint64) =
        this.List.Work(pass, GpuCommand.indirect GpuCommandKind.DrawIndirect arguments offset)

    member this.DrawIndexedIndirect(arguments: GpuBuffer, offset: uint64) =
        this.List.Work(pass, GpuCommand.indirect GpuCommandKind.DrawIndexedIndirect arguments offset)

    member internal this.Repeat(command: GpuCommand) = this.List.Repeat(pass, command)
    member _.End() = encoder.EndRender pass

/// One compute pass, recorded like `RenderPass`; `End` must be called exactly once.
and [<Struct>] ComputePass internal (encoder: GpuEncoder, pass: int) =
    member private _.List: FrameCommands = encoder.Commands

    member this.SetPipeline(pipeline: GpuComputePipeline) = this.List.SetPipeline(pass, pipeline)

    member this.SetBindGroup(index: int, group: GpuBindGroup) =
        this.List.SetBindGroup(pass, index, group, ValueNone)

    member this.SetBindGroup(index: int, group: GpuBindGroup, dynamicOffset: uint32) =
        this.List.SetBindGroup(pass, index, group, ValueSome dynamicOffset)

    member this.Dispatch(x: int, y: int, z: int) =
        this.List.Work(pass, GpuCommand.dispatch (max 1 x) (max 1 y) (max 1 z))

    /// Dispatches enough workgroups of `workgroupSize` to cover `count` invocations in X.
    member this.DispatchCovering(count: int, workgroupSize: int) =
        this.Dispatch((count + workgroupSize - 1) / max 1 workgroupSize, 1, 1)

    member this.DispatchIndirect(arguments: GpuBuffer, offset: uint64) =
        this.List.Work(pass, GpuCommand.indirect GpuCommandKind.DispatchIndirect arguments offset)

    member internal this.Repeat(command: GpuCommand) = this.List.Repeat(pass, command)
    member _.End() = encoder.EndCompute pass

/// Records the passes and copies of one submission. One made with `GpuEncoder.Create` is submitted with
/// `Submit`; the one of a window's frame is submitted by its `GpuFrame`.
and [<Sealed; AllowNullLiteral>] GpuEncoder
    private (gpu: GpuDevice, handle: nativeptr<Wgpu.CommandEncoder>, label: string, ofFrame: bool) =
    let commands = gpu.RentCommands()
    let mutable live = true
    let mutable timing: struct (IPassTimestampSource * string) voption = ValueNone
    let mutable colors: ColorAttachment[] = [||]
    let mutable depth: DepthAttachment voption = ValueNone
    let mutable timestamps: PassTimestamps voption = ValueNone

    let scoped () =
        match timing with
        | ValueSome(struct (source, name)) -> source.Pass name
        | ValueNone -> ValueNone

    let ensureLive () =
        if not live then
            invalidOp $"The command encoder '{label}' was already submitted or disposed."

    let release () =
        live <- false
        Wgpu.commandEncoderRelease handle
        gpu.ReturnCommands commands

    let writeTimestamps (writes: nativeptr<Wgpu.PassTimestampWrites>) =
        match timestamps with
        | ValueSome value ->
            let mutable native = Wgpu.PassTimestampWrites()
            native.QuerySet <- value.Queries.Handle
            native.BeginningOfPassWriteIndex <- value.Begin
            native.EndOfPassWriteIndex <- value.End
            NativePtr.write writes native
            writes
        | ValueNone -> NativePtr.nullPtr<Wgpu.PassTimestampWrites>

    static let create (gpu: GpuDevice) label ofFrame =
        let mutable descriptor = Wgpu.CommandEncoderDescriptor()
        descriptor.Label <- gpu.Labels.Get label
        let handle = Wgpu.deviceCreateCommandEncoder (gpu.Handle, &&descriptor)

        if Native.isNull handle then
            Gpu.fail (CreationFailed($"command encoder '{label}'", ""))

        new GpuEncoder(gpu, handle, label, ofFrame)

    static member Create(gpu: GpuDevice, label: string) = create gpu label false
    static member internal OfFrame(gpu: GpuDevice) = create gpu "frame" true

    member _.Device = gpu

    /// What was recorded so far. Valid until the encoder is submitted or disposed.
    member _.Commands: FrameCommands = commands

    /// Times every pass begun until `StopTiming` under `name`, including passes that library code begins on this
    /// encoder; several passes under one name report their sum.
    member _.TimeAs(source: IPassTimestampSource, name: string) =
        timing <- ValueSome(struct (source, name))

    member _.StopTiming() = timing <- ValueNone

    member this.BeginRenderPass(label: string, colors: ColorAttachment[], depth: DepthAttachment voption) =
        this.BeginRenderPass(label, colors, depth, scoped ())

    /// `label` names the pass in errors, captures and GPU debuggers. `timestamps` records the GPU start and
    /// end of the pass into a `GpuPassTimer` query set.
    member this.BeginRenderPass
        (
            label: string,
            passColors: ColorAttachment[],
            passDepth: DepthAttachment voption,
            passTimestamps: PassTimestamps voption
        ) =
        ensureLive ()

        for color in passColors do
            color.View.ThrowIfDisposed()

        match passDepth with
        | ValueSome value -> value.View.ThrowIfDisposed()
        | ValueNone -> ()

        let pass = commands.Open label
        colors <- passColors
        depth <- passDepth
        timestamps <- passTimestamps
        RenderPass(this, pass)

    member this.BeginRenderPass(label: string, color: ColorAttachment, depth: DepthAttachment voption) =
        this.BeginRenderPass(label, commands.Single color, depth)

    /// A depth-only pass (shadow maps, depth prepasses).
    member this.BeginDepthPass(label: string, depth: DepthAttachment) =
        this.BeginRenderPass(label, [||], ValueSome depth)

    member this.BeginComputePass(label: string) = this.BeginComputePass(label, scoped ())

    member this.BeginComputePass(label: string, passTimestamps: PassTimestamps voption) =
        ensureLive ()
        let pass = commands.Open label
        timestamps <- passTimestamps
        ComputePass(this, pass)

    member internal _.EndRender(pass: int) =
        ensureLive ()
        commands.Close pass
        let first = commands.PassFirst
        let count = commands.CommandCount - first
        let label = commands.PassLabel
        commands.AddPass(RenderStep(label, colors, depth, first, count))

        let attachments =
            NativePtr.stackalloc<Wgpu.RenderPassColorAttachment> (max 1 colors.Length)

        for index in 0 .. colors.Length - 1 do
            let color = colors[index]
            let mutable attachment = Wgpu.RenderPassColorAttachment()
            attachment.View <- color.View.Handle
            attachment.DepthSlice <- UInt32.MaxValue
            attachment.StoreOp <- color.Store

            match color.ResolveTarget with
            | ValueSome target -> attachment.ResolveTarget <- target.Handle
            | ValueNone -> ()

            match color.Load with
            | ClearColor(r, g, b, a) ->
                attachment.LoadOp <- LoadOp.Clear
                attachment.ClearValue.R <- r
                attachment.ClearValue.G <- g
                attachment.ClearValue.B <- b
                attachment.ClearValue.A <- a
            | LoadColor -> attachment.LoadOp <- LoadOp.Load

            NativePtr.set attachments index attachment

        let mutable depthAttachment = Wgpu.RenderPassDepthStencilAttachment()
        let mutable descriptor = Wgpu.RenderPassDescriptor()
        descriptor.Label <- gpu.Labels.Get label
        descriptor.ColorAttachmentCount <- unativeint colors.Length

        if colors.Length > 0 then
            descriptor.ColorAttachments <- attachments

        match depth with
        | ValueSome value ->
            depthAttachment.View <- value.View.Handle
            depthAttachment.DepthReadOnly <- Native.bool value.ReadOnly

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
            | ValueNone -> ()

            descriptor.DepthStencilAttachment <- &&depthAttachment
        | ValueNone -> ()

        let mutable writes = Wgpu.PassTimestampWrites()
        descriptor.TimestampWrites <- writeTimestamps &&writes
        let native = Wgpu.commandEncoderBeginRenderPass (handle, &&descriptor)

        if Native.isNull native then
            Gpu.fail (CreationFailed($"render pass '{label}'", ""))

        NativeEncoding.render native (commands.Commands(first, count))
        Wgpu.renderPassEncoderEnd native
        Wgpu.renderPassEncoderRelease native

    member internal _.EndCompute(pass: int) =
        ensureLive ()
        commands.Close pass
        let first = commands.PassFirst
        let count = commands.CommandCount - first
        let label = commands.PassLabel
        commands.AddPass(ComputeStep(label, first, count))
        let mutable descriptor = Wgpu.ComputePassDescriptor()
        descriptor.Label <- gpu.Labels.Get label
        let mutable writes = Wgpu.PassTimestampWrites()
        descriptor.TimestampWrites <- writeTimestamps &&writes
        let native = Wgpu.commandEncoderBeginComputePass (handle, &&descriptor)

        if Native.isNull native then
            Gpu.fail (CreationFailed($"compute pass '{label}'", ""))

        NativeEncoding.compute native (commands.Commands(first, count))
        Wgpu.computePassEncoderEnd native
        Wgpu.computePassEncoderRelease native

    member _.CopyBuffer
        (source: GpuBuffer, sourceOffset: uint64, destination: GpuBuffer, destinationOffset: uint64, size: uint64)
        =
        ensureLive ()
        source.ThrowIfDisposed()
        destination.ThrowIfDisposed()

        if sourceOffset + size > source.Size || destinationOffset + size > destination.Size then
            invalidArg (nameof size) $"Copying {size} bytes overruns '{source.Label}' or '{destination.Label}'."

        commands.Add(CopyBufferStep(source, sourceOffset, destination, destinationOffset, size))

        Wgpu.commandEncoderCopyBufferToBuffer (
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
        source.ThrowIfDisposed()
        destination.ThrowIfDisposed()

        if
            source.Width <> destination.Width
            || source.Height <> destination.Height
            || source.Format <> destination.Format
        then
            invalidArg (nameof destination) $"'{source.Label}' and '{destination.Label}' differ in size or format."

        commands.Add(CopyTextureStep(source, destination))
        let mutable from = Wgpu.TexelCopyTextureInfo()
        from.Texture <- source.Handle
        from.Aspect <- TextureAspect.All
        let mutable into = Wgpu.TexelCopyTextureInfo()
        into.Texture <- destination.Handle
        into.Aspect <- TextureAspect.All
        let mutable extent = Wgpu.Extent3D()
        extent.Width <- uint32 source.Width
        extent.Height <- uint32 source.Height
        extent.DepthOrArrayLayers <- uint32 (min source.Layers destination.Layers)
        Wgpu.commandEncoderCopyTextureToTexture (handle, &&from, &&into, &&extent)

    /// Not a step of the frame: a capture has no use for its own timings.
    member internal _.ResolveQueries
        (
            queries: GpuQuerySet,
            first: int,
            count: int,
            resolve: GpuBuffer,
            offset: uint64,
            readback: GpuBuffer,
            size: uint64
        ) =
        ensureLive ()

        Wgpu.commandEncoderResolveQuerySet (handle, queries.Handle, uint32 first, uint32 count, resolve.Handle, offset)

        Wgpu.commandEncoderCopyBufferToBuffer (handle, resolve.Handle, offset, readback.Handle, 0UL, size)

    member internal _.Finish() =
        ensureLive ()

        try
            let finished =
                Wgpu.commandEncoderFinish (handle, NativePtr.nullPtr<Wgpu.CommandBufferDescriptor>)

            if Native.isNull finished then
                Gpu.fail (CreationFailed($"the command buffer of '{label}'", ""))

            gpu.SubmitCommands finished
        finally
            release ()

    /// Finishes and submits the work.
    member this.Submit() =
        if ofFrame then
            invalidOp "The encoder of a window's frame is submitted by its GpuFrame."

        this.Finish()

    interface IDisposable with
        member _.Dispose() =
            if live then
                release ()

/// One acquired surface frame: encoder and color view. The presenter owns at most one frame at a time and
/// disposes it after `Submit`.
[<Sealed>]
type GpuFrame
    private
    (
        gpu: GpuDevice,
        surface: GpuSurface,
        texture: nativeptr<Wgpu.Texture>,
        view: GpuTextureView,
        encoder: GpuEncoder,
        timestamp: int64,
        elapsed: TimeSpan
    ) =
    static let viewSpec =
        { Label = "window"
          Dimension = TextureViewDimension.D2
          BaseMipLevel = 0
          MipLevelCount = 1
          BaseLayer = 0
          LayerCount = 1
          Aspect = TextureAspect.All }

    let mutable disposed = false
    let mutable submitted = false

    member _.Device = gpu
    member _.Surface = surface
    member _.Encoder = encoder
    member _.ColorView = view
    member _.Width = surface.Width
    member _.Height = surface.Height
    member _.Timestamp = timestamp
    member _.Elapsed = elapsed
    member _.IsSubmitted = submitted

    /// Submits the frame and shows it. A second call does nothing.
    member _.Submit() =
        if not submitted then
            match gpu.NextFrame with
            | ValueSome action ->
                gpu.NextFrame <- ValueNone
                action encoder.Commands
            | ValueNone -> ()

            encoder.Finish()
            gpu.Poll false
            surface.Present()
            submitted <- true

    static member Begin(gpu: GpuDevice, surface: GpuSurface, timestamp: int64, elapsed: TimeSpan) : GpuFrame option =
        if gpu.IsLost then
            Gpu.fail (DeviceLost gpu.DeviceLostMessage)

        match surface.Acquire() with
        | struct ((Wgpu.SurfaceGetCurrentTextureStatus.SuccessOptimal | Wgpu.SurfaceGetCurrentTextureStatus.SuccessSuboptimal),
                  texture) when not (Native.isNull texture) ->
            let view =
                Wgpu.textureCreateView (texture, NativePtr.nullPtr<Wgpu.TextureViewDescriptor>)

            if Native.isNull view then
                surface.Release texture
                None
            else
                let view =
                    new GpuTextureView(
                        view,
                        null,
                        viewSpec,
                        surface.Format,
                        surface.Width,
                        surface.Height,
                        gpu.Tracker,
                        "view:window"
                    )

                Some(new GpuFrame(gpu, surface, texture, view, GpuEncoder.OfFrame gpu, timestamp, elapsed))
        | struct ((Wgpu.SurfaceGetCurrentTextureStatus.Outdated | Wgpu.SurfaceGetCurrentTextureStatus.Lost), texture) ->
            surface.Release texture
            Logger.debug LogArea.Render (obj ()) "WebGPU surface was outdated or lost; reconfiguring."

            if surface.Width > 0 && surface.Height > 0 then
                surface.Configure(surface.Width, surface.Height)

            None
        | struct (_, texture) ->
            surface.Release texture
            None

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                (view :> IDisposable).Dispose()
                (encoder :> IDisposable).Dispose()
                surface.Release texture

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
