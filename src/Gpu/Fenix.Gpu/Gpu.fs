#nowarn "9" "51" "3391"

namespace Fenix.Gpu

open System
open System.Collections.Concurrent
open System.Collections.Generic
open System.Runtime.InteropServices
open System.Threading
open Fenix.Core
open Microsoft.FSharp.NativeInterop

/// How finished frames reach the screen. The surface uses the first mode the platform offers.
[<RequireQualifiedAccess>]
type PresentPreference =
    /// Waits for the display and never drops a frame: the least power, the most latency.
    | VSync
    /// Shows the newest finished frame at each refresh without tearing or blocking the renderer.
    | LowLatency
    /// Shows each frame at once and may tear.
    | Immediate

module PresentPreference =
    let private candidates preference =
        match preference with
        | PresentPreference.VSync -> [ PresentMode.Fifo ]
        | PresentPreference.LowLatency -> [ PresentMode.Mailbox; PresentMode.Immediate; PresentMode.Fifo ]
        | PresentPreference.Immediate -> [ PresentMode.Immediate; PresentMode.Mailbox; PresentMode.Fifo ]

    let choose (preference: PresentPreference) (available: PresentMode[]) =
        candidates preference
        |> List.tryFind (fun mode -> Array.contains mode available)
        |> Option.orElse (Array.tryHead available)
        |> Option.defaultValue PresentMode.Fifo

/// One window surface: native surface handle, chosen configuration and present lifecycle.
/// A GpuDevice can own several surfaces.
[<Sealed>]
type GpuSurface
    internal
    (
        adapter: nativeptr<Wgpu.Adapter>,
        device: nativeptr<Wgpu.Device>,
        handle: nativeptr<Wgpu.Surface>,
        tracker: GpuResourceTracker
    ) =
    let mutable format = TextureFormat.Undefined
    let mutable isSrgb = false
    let mutable width = 0
    let mutable height = 0
    let mutable alphaMode = CompositeAlphaMode.Auto
    let mutable presentMode = PresentMode.Fifo
    let mutable disposed = false
    // Between `Acquire` and `Release` the surface cannot be configured; the last request waits.
    let mutable acquired = false
    let mutable waiting = ValueNone
    do tracker.Add("surface", 0L)

    /// sRGB surfaces blend in linear light (right for 3D). UI surfaces set this to false so
    /// alpha blends in sRGB space like CSS and design tools.
    member val PreferSrgb = true with get, set

    /// Takes effect at the next `Configure`.
    member val PresentPreference = PresentPreference.VSync with get, set

    member _.Format = format
    member _.IsSrgb = isSrgb
    member _.Width = width
    member _.Height = height
    member _.AlphaMode = alphaMode
    member _.PresentMode = presentMode

    /// Asked for during a frame, it happens when the frame ends.
    member this.Configure(requestedWidth: int, requestedHeight: int) =
        if acquired then
            waiting <- ValueSome(struct (requestedWidth, requestedHeight))
        elif requestedWidth > 0 && requestedHeight > 0 then
            let mutable capabilities = Wgpu.SurfaceCapabilities()

            if
                Wgpu.surfaceGetCapabilities (handle, adapter, &&capabilities)
                <> Wgpu.Status.Success
            then
                Gpu.fail (CreationFailed("a surface configuration", "the adapter cannot present to this window"))

            try
                let read (count: unativeint) (pointer: nativeptr<'T>) =
                    Array.init (int count) (fun index -> NativePtr.get pointer index)

                let formats = read capabilities.FormatCount capabilities.Formats
                let presentModes = read capabilities.PresentModeCount capabilities.PresentModes
                let alphaModes = read capabilities.AlphaModeCount capabilities.AlphaModes

                let preference =
                    let srgb = [ TextureFormat.BGRA8UnormSrgb; TextureFormat.RGBA8UnormSrgb ]
                    let unorm = [ TextureFormat.BGRA8Unorm; TextureFormat.RGBA8Unorm ]
                    if this.PreferSrgb then srgb @ unorm else unorm @ srgb

                let chosenFormat =
                    match preference |> List.tryFind (fun candidate -> Array.contains candidate formats) with
                    | Some candidate -> candidate
                    | None when formats.Length > 0 -> formats[0]
                    | None -> Gpu.fail (CreationFailed("a surface configuration", "no supported texture formats"))

                let chosenPresentMode = PresentPreference.choose this.PresentPreference presentModes

                let chosenAlphaMode =
                    if Array.contains CompositeAlphaMode.Opaque alphaModes then
                        CompositeAlphaMode.Opaque
                    elif alphaModes.Length > 0 then
                        alphaModes[0]
                    else
                        CompositeAlphaMode.Auto

                let mutable configuration = Wgpu.SurfaceConfiguration()
                configuration.Device <- device
                configuration.Format <- chosenFormat
                configuration.Usage <- TextureUsage.RenderAttachment
                configuration.AlphaMode <- chosenAlphaMode
                configuration.Width <- uint32 requestedWidth
                configuration.Height <- uint32 requestedHeight
                configuration.PresentMode <- chosenPresentMode
                Wgpu.surfaceConfigure (handle, &&configuration)
                format <- chosenFormat
                isSrgb <- TextureFormats.isSrgb chosenFormat
                alphaMode <- chosenAlphaMode
                presentMode <- chosenPresentMode
                width <- requestedWidth
                height <- requestedHeight
            finally
                Wgpu.surfaceCapabilitiesFreeMembers capabilities

    member internal _.Acquire() =
        let mutable current = Wgpu.SurfaceTexture()
        Wgpu.surfaceGetCurrentTexture (handle, &&current)
        acquired <- not (Native.isNull current.Texture)
        struct (current.Status, current.Texture)

    member internal _.Present() = Wgpu.surfacePresent handle |> ignore

    /// Gives back what `Acquire` returned.
    member internal this.Release(texture: nativeptr<Wgpu.Texture>) =
        if not (Native.isNull texture) then
            Wgpu.textureRelease texture

        acquired <- false

        match waiting with
        | ValueSome(struct (width, height)) ->
            waiting <- ValueNone
            this.Configure(width, height)
        | ValueNone -> ()

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                Wgpu.surfaceRelease handle
                tracker.Remove("surface", 0L)

/// Every buffer and texture can be copied out, so that any frame of any application can be captured.
module private Capturable =
    let buffer (usage: BufferUsage) =
        // WebGPU allows nothing but the matching copy next to a mapped usage.
        if usage &&& (BufferUsage.MapRead ||| BufferUsage.MapWrite) = BufferUsage.None then
            usage ||| BufferUsage.CopySrc
        else
            usage

/// The callbacks a device holds for its whole life. The runtime calls them through raw addresses, so
/// something managed must keep them alive.
type internal DeviceCallbacks() =
    let validationErrors = ConcurrentQueue<GpuValidationError>()
    let mutable lost = false
    let mutable lostMessage = ""

    let onLost =
        Wgpu.DeviceLostCallback(fun _ reason message _ _ ->
            // Closing the application destroys the device too; that is not a loss.
            if reason <> Wgpu.DeviceLostReason.Destroyed then
                lostMessage <- Native.text message
                lost <- true)

    let onError =
        Wgpu.UncapturedErrorCallback(fun _ kind message _ _ ->
            let text = Native.text message

            validationErrors.Enqueue { Kind = string kind; Message = text }

            Logger.error LogArea.Render (obj ()) $"WebGPU {kind}: {text}")

    member _.Lost = lost
    member _.LostMessage = lostMessage
    member _.ValidationErrors = validationErrors
    member _.OnLost = Native.callback onLost
    member _.OnError = Native.callback onError

/// One WebGPU instance, adapter, device and queue: the only factory for GPU objects. Engine,
/// presentation and UI rendering of an application share one device. Do not close one while another
/// of the process draws: AMD drivers lose the other device, and once brought Windows down.
[<Sealed>]
type GpuDevice
    private
    (
        instance: nativeptr<Wgpu.Instance>,
        adapter: nativeptr<Wgpu.Adapter>,
        device: nativeptr<Wgpu.Device>,
        queue: nativeptr<Wgpu.Queue>,
        capabilities: GpuCapabilities,
        callbacks: DeviceCallbacks,
        tracker: GpuResourceTracker
    ) =
    let creationGate = obj ()
    let mutable scopeMessage = ""

    let onScope =
        Wgpu.PopErrorScopeCallback(fun status kind message _ _ ->
            if status <> Wgpu.PopErrorScopeStatus.Success || kind <> Wgpu.ErrorType.NoError then
                scopeMessage <- $"{kind}: {Native.text message}")

    let labels = new LabelCache()
    let commandLists = Stack<FrameCommands>()
    let mutable disposed = false

    /// Runs one native creation inside a validation error scope so the driver's message becomes
    /// the `GpuError`, instead of an anonymous null handle.
    let validated (label: string) (onError: string -> GpuError) (release: nativeptr<'T> -> unit) create =
        lock creationGate (fun () ->
            scopeMessage <- ""
            Wgpu.devicePushErrorScope (device, Wgpu.ErrorFilter.Validation)
            let handle: nativeptr<'T> = create ()
            let mutable popped = Wgpu.PopErrorScopeCallbackInfo()
            popped.Mode <- Wgpu.CallbackMode.AllowSpontaneous
            popped.Callback <- Native.callback onScope
            Wgpu.devicePopErrorScope (device, popped) |> ignore

            if scopeMessage <> "" then
                if not (Native.isNull handle) then
                    release handle

                Gpu.fail (onError scopeMessage)
            elif Native.isNull handle then
                Gpu.fail (onError $"the driver returned no {label}")
            else
                handle)

    let creationFailed label message = CreationFailed(label, message)

    member internal _.Handle = device
    member internal _.Queue = queue
    member internal _.Labels = labels
    member internal _.Tracker = tracker
    member _.Capabilities = capabilities
    member _.IsLost = callbacks.Lost
    member _.DeviceLostMessage = callbacks.LostMessage
    member _.ResourceCount = tracker.Count
    member _.EstimatedGpuBytes = tracker.Bytes
    member _.LiveResources = tracker.Live()

    /// `count` timestamp slots, written in pairs by passes.
    member _.CreateTimestampQueries(label: string, count: int) =
        use arena = new NativeArena()
        let mutable descriptor = Wgpu.QuerySetDescriptor()
        descriptor.Label <- arena.Text label
        descriptor.Type <- Wgpu.QueryType.Timestamp
        descriptor.Count <- uint32 count
        let descriptorPtr = arena.One descriptor

        let handle =
            validated label (fun message -> creationFailed $"queries '{label}'" message) Wgpu.querySetRelease (fun () ->
                Wgpu.deviceCreateQuerySet (device, descriptorPtr))

        new GpuQuerySet(handle, label, count, tracker)

    /// Runs the callbacks of finished work, after waiting for all of it when `wait`.
    member _.Poll(wait: bool) =
        Wgpu.devicePoll (device, Native.bool wait, NativePtr.nullPtr<uint64>) |> ignore

    /// Nanoseconds of one tick of a timestamp query.
    member _.TimestampPeriod = Wgpu.queueGetTimestampPeriod queue

    /// Called with the commands of the next frame shown in a window, before they reach the GPU.
    member val internal NextFrame: (FrameCommands -> unit) voption = ValueNone with get, set

    member internal _.RentCommands() =
        lock commandLists (fun () ->
            match commandLists.TryPop() with
            | true, list -> list
            | _ -> FrameCommands())

    member internal _.ReturnCommands(list: FrameCommands) =
        list.Clear()
        lock commandLists (fun () -> commandLists.Push list)

    member _.TakeValidationErrors() =
        [ let mutable current = Unchecked.defaultof<GpuValidationError>

          while callbacks.ValidationErrors.TryDequeue(&current) do
              current ]

    member this.ThrowIfValidationErrors() =
        let errors = this.TakeValidationErrors()

        if not errors.IsEmpty then
            raise (GpuValidationException errors)

    member _.CreateSurface(source: SurfaceSource) : GpuSurface =
        new GpuSurface(adapter, device, GpuDevice.CreateNativeSurface(instance, source), tracker)

    member _.CreateBuffer(label: string, usage: BufferUsage, size: uint64) : GpuBuffer =
        let alignedSize = max 4UL ((size + 3UL) &&& ~~~3UL)
        let mutable descriptor = Wgpu.BufferDescriptor()
        descriptor.Usage <- Capturable.buffer usage
        descriptor.Size <- alignedSize

        use arena = new NativeArena()
        descriptor.Label <- arena.Text label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated "buffer" (creationFailed $"buffer '{label}'") Wgpu.bufferRelease (fun () ->
                Wgpu.deviceCreateBuffer (device, descriptorPtr))

        new GpuBuffer(queue, handle, label, alignedSize, usage, tracker)

    /// Creates a buffer sized to `contents` (rounded up to 4 bytes) and uploads them.
    member this.CreateBufferWithData<'T when 'T: unmanaged and 'T: struct and 'T :> ValueType and 'T: (new: unit -> 'T)>
        (label: string, usage: BufferUsage, contents: ReadOnlySpan<'T>)
        : GpuBuffer =
        let byteCount = uint64 contents.Length * uint64 sizeof<'T>
        let buffer = this.CreateBuffer(label, usage ||| BufferUsage.CopyDst, byteCount)

        if byteCount % 4UL = 0UL then
            buffer.Write(contents, 0UL)
        else
            let padded = Array.zeroCreate<byte> (int buffer.Size)
            MemoryMarshal.AsBytes(contents).CopyTo(Span<byte>(padded))
            buffer.Write(ReadOnlySpan<byte>(padded), 0UL)

        buffer

    member _.CreateTexture(spec: TextureSpec) : GpuTexture =
        let width = max 1 spec.Width
        let height = max 1 spec.Height
        let layers = max 1 spec.Layers

        let spec =
            { spec with
                Width = width
                Height = height
                Layers = layers
                MipLevels = max 1 spec.MipLevels
                Samples = max 1 spec.Samples }

        let mutable descriptor = Wgpu.TextureDescriptor()
        descriptor.Usage <- spec.Usage ||| TextureUsage.CopySrc

        descriptor.Dimension <-
            if spec.IsVolume then
                Wgpu.TextureDimension.D3
            else
                Wgpu.TextureDimension.D2

        descriptor.Size.Width <- uint32 width
        descriptor.Size.Height <- uint32 height
        descriptor.Size.DepthOrArrayLayers <- uint32 layers
        descriptor.Format <- spec.Format
        descriptor.MipLevelCount <- uint32 spec.MipLevels
        descriptor.SampleCount <- uint32 spec.Samples

        use arena = new NativeArena()
        descriptor.Label <- arena.Text spec.Label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated "texture" (creationFailed $"texture '{spec.Label}'") Wgpu.textureRelease (fun () ->
                Wgpu.deviceCreateTexture (device, descriptorPtr))

        let mipBytes =
            let mutable total = 0L

            for level in 0 .. spec.MipLevels - 1 do
                total <-
                    total
                    + TextureFormats.bytesPerImage spec.Format (width >>> level) (height >>> level)

            total

        let bytes = mipBytes * int64 layers * int64 spec.Samples

        new GpuTexture(queue, handle, spec, bytes, tracker)

    member _.CreateSampler(label: string, spec: SamplerSpec) : GpuSampler =
        let mutable descriptor = Wgpu.SamplerDescriptor()
        descriptor.AddressModeU <- spec.AddressU
        descriptor.AddressModeV <- spec.AddressV
        descriptor.AddressModeW <- spec.AddressW
        descriptor.MagFilter <- spec.MagFilter
        descriptor.MinFilter <- spec.MinFilter
        descriptor.MipmapFilter <- spec.MipmapFilter
        descriptor.LodMinClamp <- spec.LodMinClamp
        descriptor.LodMaxClamp <- spec.LodMaxClamp
        descriptor.Compare <- defaultArg spec.Compare CompareFunction.Undefined

        // WebGPU only accepts anisotropy when every filter is linear.
        let allLinear =
            spec.MagFilter = FilterMode.Linear
            && spec.MinFilter = FilterMode.Linear
            && spec.MipmapFilter = MipmapFilterMode.Linear

        descriptor.MaxAnisotropy <- if allLinear then max 1us spec.MaxAnisotropy else 1us

        use arena = new NativeArena()
        descriptor.Label <- arena.Text label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated "sampler" (creationFailed $"sampler '{label}'") Wgpu.samplerRelease (fun () ->
                Wgpu.deviceCreateSampler (device, descriptorPtr))

        new GpuSampler(handle, label, spec, tracker)

    /// Compiles one WGSL module. Compilation errors raise `ShaderCompile` with the driver message.
    member _.CreateShader(label: string, wgsl: string) : GpuShader =
        use arena = new NativeArena()
        let mutable source = Wgpu.ShaderSourceWGSL()
        source.Chain.SType <- Wgpu.SType.ShaderSourceWGSL
        source.Code <- arena.Text wgsl
        let mutable descriptor = Wgpu.ShaderModuleDescriptor()
        descriptor.NextInChain <- Native.asChain (arena.One source)
        descriptor.Label <- arena.Text label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated "shader module" (fun message -> ShaderCompile(label, message)) Wgpu.shaderModuleRelease (fun () ->
                // Out-of-range access stays checked. The counter wgpu can add to every loop to stop an endless one costs
                // a fifth of a frame full of filters, and the shaders come from the application itself.
                Wgpu.deviceCreateShaderModuleTrusted (device, descriptorPtr, Wgpu.ShaderRuntimeChecks.BoundsChecks))

        new GpuShader(handle, label, wgsl, tracker)

    member _.CreateBindGroupLayout(label: string, entries: BindGroupLayoutEntry[]) : GpuBindGroupLayout =
        use arena = new NativeArena()
        let mutable descriptor = Wgpu.BindGroupLayoutDescriptor()
        descriptor.EntryCount <- unativeint entries.Length
        descriptor.Entries <- arena.Array(Array.map NativeBindings.layoutEntry entries)
        descriptor.Label <- arena.Text label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated
                "bind group layout"
                (creationFailed $"bind group layout '{label}'")
                Wgpu.bindGroupLayoutRelease
                (fun () -> Wgpu.deviceCreateBindGroupLayout (device, descriptorPtr))

        new GpuBindGroupLayout(handle, label, entries, tracker)

    member _.CreatePipelineLayout(label: string, layouts: GpuBindGroupLayout[]) : GpuPipelineLayout =
        use arena = new NativeArena()

        let handles =
            layouts |> Array.map (fun layout -> NativePtr.toNativeInt layout.Handle)

        let mutable descriptor = Wgpu.PipelineLayoutDescriptor()
        descriptor.BindGroupLayoutCount <- unativeint handles.Length
        descriptor.BindGroupLayouts <- arena.Array handles
        descriptor.Label <- arena.Text label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated
                "pipeline layout"
                (creationFailed $"pipeline layout '{label}'")
                Wgpu.pipelineLayoutRelease
                (fun () -> Wgpu.deviceCreatePipelineLayout (device, descriptorPtr))

        new GpuPipelineLayout(handle, label, layouts, tracker)

    member _.CreateBindGroup(label: string, layout: GpuBindGroupLayout, entries: BindGroupEntry[]) : GpuBindGroup =
        use arena = new NativeArena()
        let mutable descriptor = Wgpu.BindGroupDescriptor()
        descriptor.Layout <- layout.Handle
        descriptor.EntryCount <- unativeint entries.Length
        descriptor.Entries <- arena.Array(Array.map NativeBindings.groupEntry entries)
        descriptor.Label <- arena.Text label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated "bind group" (creationFailed $"bind group '{label}'") Wgpu.bindGroupRelease (fun () ->
                Wgpu.deviceCreateBindGroup (device, descriptorPtr))

        new GpuBindGroup(handle, label, layout, entries, tracker)

    member _.CreateRenderPipeline(spec: RenderPipelineSpec) : GpuRenderPipeline =
        use arena = new NativeArena()
        let mutable descriptor = Wgpu.RenderPipelineDescriptor()
        descriptor.Label <- arena.Text spec.Label
        descriptor.Layout <- spec.Layout.Handle

        let layouts =
            spec.VertexBuffers
            |> Array.map (fun buffer ->
                let attributes =
                    buffer.Attributes
                    |> Array.map (fun attribute ->
                        let mutable value = Wgpu.VertexAttribute()
                        value.Format <- attribute.Format
                        value.Offset <- attribute.Offset
                        value.ShaderLocation <- attribute.Location
                        value)

                let mutable layout = Wgpu.VertexBufferLayout()
                layout.ArrayStride <- buffer.Stride
                layout.StepMode <- buffer.StepMode
                layout.AttributeCount <- unativeint attributes.Length
                layout.Attributes <- arena.Array attributes
                layout)

        let mutable vertex = Wgpu.VertexState()
        vertex.Module <- spec.Shader.Handle
        vertex.EntryPoint <- arena.Text spec.VertexEntry
        vertex.BufferCount <- unativeint layouts.Length

        vertex.Buffers <- arena.Array layouts

        descriptor.Vertex <- vertex

        spec.Fragment
        |> Option.iter (fun fragment ->
            let targets =
                fragment.Targets
                |> Array.map (fun target ->
                    let mutable state = Wgpu.ColorTargetState()
                    state.Format <- target.Format
                    state.WriteMask <- target.WriteMask

                    let native (value: BlendComponent) =
                        let mutable state = Wgpu.BlendComponent()
                        state.Operation <- value.Operation
                        state.SrcFactor <- value.Source
                        state.DstFactor <- value.Destination
                        state

                    target.Blend.Components
                    |> Option.iter (fun (color, alpha) ->
                        let mutable value = Wgpu.BlendState()
                        value.Color <- native color
                        value.Alpha <- native alpha
                        state.Blend <- arena.One value)

                    state)

            let mutable stage = Wgpu.FragmentState()
            stage.Module <- spec.Shader.Handle
            stage.EntryPoint <- arena.Text fragment.Entry
            stage.TargetCount <- unativeint targets.Length
            stage.Targets <- arena.Array targets
            descriptor.Fragment <- arena.One stage)

        spec.DepthStencil
        |> Option.iter (fun depth ->
            let face (value: StencilFaceSpec) =
                let mutable state = Wgpu.StencilFaceState()
                state.Compare <- value.Compare
                state.FailOp <- value.FailOp
                state.DepthFailOp <- value.DepthFailOp
                state.PassOp <- value.PassOp
                state

            let mutable state = Wgpu.DepthStencilState()
            state.Format <- depth.Format

            state.DepthWriteEnabled <-
                if depth.WriteDepth then
                    Wgpu.OptionalBool.True
                else
                    Wgpu.OptionalBool.False

            state.DepthCompare <- depth.Compare
            state.DepthBias <- depth.Bias
            state.DepthBiasSlopeScale <- depth.SlopeScale
            state.DepthBiasClamp <- depth.BiasClamp
            state.StencilFront <- face depth.StencilFront
            state.StencilBack <- face depth.StencilBack
            state.StencilReadMask <- depth.StencilReadMask
            state.StencilWriteMask <- depth.StencilWriteMask
            descriptor.DepthStencil <- arena.One state)

        descriptor.Primitive.Topology <- spec.Topology
        descriptor.Primitive.StripIndexFormat <- IndexFormat.Undefined
        descriptor.Primitive.FrontFace <- spec.FrontFace
        descriptor.Primitive.CullMode <- spec.CullMode
        descriptor.Multisample.Count <- uint32 (max 1 spec.Samples)
        descriptor.Multisample.Mask <- UInt32.MaxValue
        descriptor.Multisample.AlphaToCoverageEnabled <- Native.bool spec.AlphaToCoverage

        let descriptorPtr = arena.One descriptor

        let handle =
            validated
                "render pipeline"
                (creationFailed $"render pipeline '{spec.Label}'")
                Wgpu.renderPipelineRelease
                (fun () -> Wgpu.deviceCreateRenderPipeline (device, descriptorPtr))

        new GpuRenderPipeline(handle, spec, tracker)

    member _.CreateComputePipeline(spec: ComputePipelineSpec) : GpuComputePipeline =
        use arena = new NativeArena()
        let mutable descriptor = Wgpu.ComputePipelineDescriptor()
        descriptor.Label <- arena.Text spec.Label
        descriptor.Layout <- spec.Layout.Handle
        descriptor.Compute.Module <- spec.Shader.Handle
        descriptor.Compute.EntryPoint <- arena.Text spec.Entry

        let descriptorPtr = arena.One descriptor

        let handle =
            validated
                "compute pipeline"
                (creationFailed $"compute pipeline '{spec.Label}'")
                Wgpu.computePipelineRelease
                (fun () -> Wgpu.deviceCreateComputePipeline (device, descriptorPtr))

        new GpuComputePipeline(handle, spec, tracker)

    /// Submits one finished command buffer and releases it.
    member internal _.SubmitCommands(commands: nativeptr<Wgpu.CommandBuffer>) =
        let mutable list = NativePtr.toNativeInt commands

        try
            // The runtime ends the process when it is given work for a device that is gone.
            if callbacks.Lost then
                Gpu.fail (DeviceLost callbacks.LostMessage)

            Wgpu.queueSubmit (queue, 1un, &&list)
        finally
            Wgpu.commandBufferRelease commands

    /// Maps `staging` (MapRead) and copies `destination.Length` bytes from `offset`. Blocks on the
    /// device until the map completes; for tests, tooling and batch compute, never the frame path.
    member internal this.MapAndRead(label: string, staging: GpuBuffer, offset: uint64, destination: Span<byte>) =
        let size = (uint64 destination.Length + 3UL) &&& ~~~3UL
        let mutable status = ValueNone

        let onMapped =
            Wgpu.BufferMapCallback(fun result _ _ _ -> status <- ValueSome result)

        let mutable mapping = Wgpu.BufferMapCallbackInfo()
        mapping.Mode <- Wgpu.CallbackMode.AllowSpontaneous
        mapping.Callback <- Native.callback onMapped

        Wgpu.bufferMapAsync (staging.Handle, Wgpu.MapMode.Read, unativeint offset, unativeint size, mapping)
        |> ignore

        let deadline = Environment.TickCount64 + 10_000L

        while status.IsNone && Environment.TickCount64 < deadline do
            this.Poll true

            if status.IsNone then
                Thread.Yield() |> ignore

        if status.IsNone then
            Gpu.fail (ReadbackFailed(label, "timed out waiting for the buffer map"))

        GC.KeepAlive onMapped

        if status <> ValueSome Wgpu.MapAsyncStatus.Success then
            Gpu.fail (ReadbackFailed(label, string status.Value))

        try
            let pointer =
                Wgpu.bufferGetConstMappedRange (staging.Handle, unativeint offset, unativeint size)

            if pointer = 0n then
                Gpu.fail (ReadbackFailed(label, "the mapped range is empty"))

            ReadOnlySpan<byte>(NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> pointer), destination.Length)
                .CopyTo(destination)
        finally
            Wgpu.bufferUnmap staging.Handle

    /// Copies `destination.Length` bytes of `source` from `offsetBytes` into CPU memory.
    member this.ReadBuffer(source: GpuBuffer, offsetBytes: uint64, destination: Span<byte>) =
        let size = (uint64 destination.Length + 3UL) &&& ~~~3UL

        use staging =
            this.CreateBuffer($"{source.Label} readback", BufferUsage.MapRead ||| BufferUsage.CopyDst, size)

        this.CopyForReadback(source, offsetBytes, staging, size)
        this.MapAndRead(source.Label, staging, 0UL, destination)

    member internal this.CopyForReadback(source: GpuBuffer, offsetBytes: uint64, staging: GpuBuffer, size: uint64) =
        source.ThrowIfDisposed()

        this.SubmitOnce(fun encoder ->
            Wgpu.commandEncoderCopyBufferToBuffer (encoder, source.Handle, offsetBytes, staging.Handle, 0UL, size))

    /// Records and submits work of Fenix's own that is not part of any frame.
    member internal this.SubmitOnce(record: nativeptr<Wgpu.CommandEncoder> -> unit) =
        let encoder =
            Wgpu.deviceCreateCommandEncoder (device, NativePtr.nullPtr<Wgpu.CommandEncoderDescriptor>)

        if Native.isNull encoder then
            Gpu.fail (CreationFailed("a command encoder", ""))

        try
            record encoder

            Wgpu.commandEncoderFinish (encoder, NativePtr.nullPtr<Wgpu.CommandBufferDescriptor>)
            |> this.SubmitCommands
        finally
            Wgpu.commandEncoderRelease encoder

    /// Copies one mip level of one layer into tightly packed CPU rows. For tests, screenshots and
    /// tooling, never for the interactive frame path.
    member this.ReadTexture(texture: GpuTexture, level: int, layer: int) : byte[] =
        texture.ThrowIfDisposed()
        let format = texture.Format
        let side = TextureFormats.blockSize format
        let columns = TextureFormats.blocks format (max 1 (texture.Width >>> level))
        let rows = TextureFormats.blocks format (max 1 (texture.Height >>> level))
        let bytesPerRow = columns * TextureFormats.bytesPerBlock format
        let alignedBytesPerRow = ((bytesPerRow + 255) / 256) * 256
        let size = uint64 alignedBytesPerRow * uint64 rows

        use staging =
            this.CreateBuffer($"{texture.Label} readback", BufferUsage.MapRead ||| BufferUsage.CopyDst, size)

        this.SubmitOnce(fun encoder ->
            let mutable source = Wgpu.TexelCopyTextureInfo()
            source.Texture <- texture.Handle
            source.MipLevel <- uint32 level
            source.Origin.Z <- uint32 layer

            source.Aspect <-
                if TextureFormats.isDepth format then
                    TextureAspect.DepthOnly
                else
                    TextureAspect.All

            let mutable destination = Wgpu.TexelCopyBufferInfo()
            destination.Buffer <- staging.Handle
            destination.Layout.BytesPerRow <- uint32 alignedBytesPerRow
            destination.Layout.RowsPerImage <- uint32 rows
            let mutable extent = Wgpu.Extent3D()
            extent.Width <- uint32 (columns * side)
            extent.Height <- uint32 (rows * side)
            extent.DepthOrArrayLayers <- 1u
            Wgpu.commandEncoderCopyTextureToBuffer (encoder, &&source, &&destination, &&extent))

        let padded = Array.zeroCreate<byte> (int size)
        this.MapAndRead(texture.Label, staging, 0UL, Span<byte>(padded))

        if alignedBytesPerRow = bytesPerRow then
            padded
        else
            let packed = Array.zeroCreate<byte> (bytesPerRow * rows)

            for row in 0 .. rows - 1 do
                Buffer.BlockCopy(padded, row * alignedBytesPerRow, packed, row * bytesPerRow, bytesPerRow)

            packed

    member this.ReadTexture(texture: GpuTexture) = this.ReadTexture(texture, 0, 0)

    static member private CreateNativeSurface(instance: nativeptr<Wgpu.Instance>, source: SurfaceSource) =
        use arena = new NativeArena()

        let chain =
            match source with
            | Wayland(display, surface) ->
                let mutable value = Wgpu.SurfaceSourceWaylandSurface()
                value.Chain.SType <- Wgpu.SType.SurfaceSourceWaylandSurface
                value.Display <- display
                value.Surface <- surface
                Native.asChain (arena.One value)
            | Xlib(display, window) ->
                let mutable value = Wgpu.SurfaceSourceXlibWindow()
                value.Chain.SType <- Wgpu.SType.SurfaceSourceXlibWindow
                value.Display <- display
                value.Window <- window
                Native.asChain (arena.One value)
            | Win32(hwnd, hinstance) ->
                let mutable value = Wgpu.SurfaceSourceWindowsHWND()
                value.Chain.SType <- Wgpu.SType.SurfaceSourceWindowsHWND
                value.Hwnd <- hwnd
                value.Hinstance <- hinstance
                Native.asChain (arena.One value)
            | Metal layer ->
                let mutable value = Wgpu.SurfaceSourceMetalLayer()
                value.Chain.SType <- Wgpu.SType.SurfaceSourceMetalLayer
                value.Layer <- layer
                Native.asChain (arena.One value)
            | AndroidNativeWindow window ->
                let mutable value = Wgpu.SurfaceSourceAndroidNativeWindow()
                value.Chain.SType <- Wgpu.SType.SurfaceSourceAndroidNativeWindow
                value.Window <- window
                Native.asChain (arena.One value)

        let mutable descriptor = Wgpu.SurfaceDescriptor()
        descriptor.NextInChain <- chain
        let surface = Wgpu.instanceCreateSurface (instance, &&descriptor)

        if Native.isNull surface then
            Gpu.fail (CreationFailed("the window surface", ""))

        surface

    static member private ReadCapabilities(adapter: nativeptr<Wgpu.Adapter>, limits: Wgpu.Limits) =
        let mutable info = Wgpu.AdapterInfo()
        Wgpu.adapterGetInfo (adapter, &&info) |> ignore
        let mutable supported = Wgpu.SupportedFeatures()
        Wgpu.adapterGetFeatures (adapter, &&supported)

        try
            let features =
                [ for index in 0 .. int supported.FeatureCount - 1 do
                      let feature = NativePtr.get supported.Features index

                      if Enum.IsDefined feature then
                          string feature
                      else
                          string (enum<Wgpu.NativeFeature> (int feature)) ]

            { Backend = string info.BackendType
              AdapterName = Native.text info.Device
              DriverDescription = Native.text info.Description
              AdapterType = string info.AdapterType
              VendorId = info.VendorID
              DeviceId = info.DeviceID
              Features = features
              Timestamps = List.contains (string Wgpu.FeatureName.TimestampQuery) features
              BlockCompression = List.contains (string Wgpu.FeatureName.TextureCompressionBC) features
              Limits =
                { MaxTextureDimension1D = int limits.MaxTextureDimension1D
                  MaxTextureDimension2D = int limits.MaxTextureDimension2D
                  MaxTextureDimension3D = int limits.MaxTextureDimension3D
                  MaxTextureArrayLayers = int limits.MaxTextureArrayLayers
                  MaxBindGroups = int limits.MaxBindGroups
                  MaxVertexBuffers = int limits.MaxVertexBuffers
                  MaxVertexAttributes = int limits.MaxVertexAttributes
                  MaxBufferSize = limits.MaxBufferSize
                  MaxUniformBufferBindingSize = limits.MaxUniformBufferBindingSize
                  MaxStorageBufferBindingSize = limits.MaxStorageBufferBindingSize
                  MaxSampledTexturesPerShaderStage = int limits.MaxSampledTexturesPerShaderStage
                  MaxSamplersPerShaderStage = int limits.MaxSamplersPerShaderStage
                  MaxComputeWorkgroupSizeX = int limits.MaxComputeWorkgroupSizeX
                  MaxComputeWorkgroupSizeY = int limits.MaxComputeWorkgroupSizeY
                  MaxComputeWorkgroupSizeZ = int limits.MaxComputeWorkgroupSizeZ
                  MaxComputeInvocationsPerWorkgroup = int limits.MaxComputeInvocationsPerWorkgroup
                  MaxComputeWorkgroupsPerDimension = int limits.MaxComputeWorkgroupsPerDimension } }
        finally
            Wgpu.supportedFeaturesFreeMembers supported
            Wgpu.adapterInfoFreeMembers info

    static member private BackendFromEnvironment() =
        match Environment.GetEnvironmentVariable("FENIX_GPU_ADAPTER") with
        | null
        | "" -> None
        | value ->
            match value.Trim().ToLowerInvariant() with
            | "vulkan" -> Some Wgpu.BackendType.Vulkan
            | "d3d12"
            | "dx12" -> Some Wgpu.BackendType.D3D12
            | "metal" -> Some Wgpu.BackendType.Metal
            | "opengl"
            | "gl" -> Some Wgpu.BackendType.OpenGL
            | "webgpu" -> Some Wgpu.BackendType.WebGPU
            | "null" -> Some Wgpu.BackendType.Null
            | other ->
                Gpu.fail (
                    AdapterUnavailable
                        $"FENIX_GPU_ADAPTER='{other}' is not a backend name. Use vulkan, d3d12, metal, opengl, webgpu or null."
                )

    /// An instance that opens the drivers of one backend, or of all of them with `Undefined`.
    static member private CreateInstance(backend: Wgpu.BackendType) =
        use arena = new NativeArena()
        let mutable extras = Wgpu.InstanceExtras()
        extras.Chain.SType <- enum<Wgpu.SType> (int Wgpu.NativeSType.InstanceExtras)

        extras.Backends <-
            match backend with
            | Wgpu.BackendType.Vulkan -> Wgpu.InstanceBackend.Vulkan
            | Wgpu.BackendType.D3D12 -> Wgpu.InstanceBackend.DX12
            | Wgpu.BackendType.Metal -> Wgpu.InstanceBackend.Metal
            | Wgpu.BackendType.OpenGL -> Wgpu.InstanceBackend.GL
            | Wgpu.BackendType.WebGPU -> Wgpu.InstanceBackend.BrowserWebGPU
            | _ -> Wgpu.InstanceBackend.All

        let mutable descriptor = Wgpu.InstanceDescriptor()
        descriptor.NextInChain <- Native.asChain (arena.One extras)
        let instance = Wgpu.createInstance &&descriptor

        if Native.isNull instance then
            Gpu.fail (CreationFailed("the WebGPU instance", ""))

        instance

    /// The first adapter of a backend, or why there is none.
    static member private RequestAdapter
        (instance, surface: nativeptr<Wgpu.Surface>, backend, isFallback: bool)
        : Result<nativeptr<Wgpu.Adapter>, string> =
        let mutable adapter = NativePtr.nullPtr<Wgpu.Adapter>
        let mutable reason = ""

        let onAdapter =
            Wgpu.RequestAdapterCallback(fun status value message _ _ ->
                if status = Wgpu.RequestAdapterStatus.Success then
                    adapter <- value
                else
                    reason <- Native.text message)

        let preferences =
            if isFallback then
                [ Wgpu.PowerPreference.LowPower ]
            else
                [ Wgpu.PowerPreference.HighPerformance; Wgpu.PowerPreference.LowPower ]

        for preference in preferences do
            if Native.isNull adapter then
                let mutable options = Wgpu.RequestAdapterOptions()
                options.CompatibleSurface <- surface
                options.PowerPreference <- preference
                options.BackendType <- backend
                options.ForceFallbackAdapter <- Native.bool isFallback
                let mutable request = Wgpu.RequestAdapterCallbackInfo()
                request.Mode <- Wgpu.CallbackMode.AllowSpontaneous
                request.Callback <- Native.callback onAdapter
                Wgpu.instanceRequestAdapter (instance, &&options, request) |> ignore

        GC.KeepAlive onAdapter

        if Native.isNull adapter then Error reason else Ok adapter

    /// The instance, surface and adapter of the first backend that has one.
    static member private Open(surfaceSource: SurfaceSource option) =
        // With the Vulkan driver of AMD for Windows, the clock of a card that rests between frames goes down
        // and up 25 times a second, frames take up to three times longer, and the driver now and then ends the
        // process. Direct3D 12 does neither, and an instance of its own never loads that driver.
        let backends =
            match GpuDevice.BackendFromEnvironment() with
            | Some backend -> [ backend ]
            | None when OperatingSystem.IsWindows() -> [ Wgpu.BackendType.D3D12; Wgpu.BackendType.Undefined ]
            | None -> [ Wgpu.BackendType.Undefined ]

        let allowFallback = Environment.GetEnvironmentVariable("FENIX_GPU_FALLBACK") = "1"

        let rec attempt reason candidates =
            match candidates with
            | [] ->
                let hint =
                    if allowFallback then
                        ""
                    else
                        " Set FENIX_GPU_FALLBACK=1 to allow a fallback adapter."

                Gpu.fail (AdapterUnavailable $"{reason}{hint}")
            | struct (backend, isFallback) :: others ->
                let instance = GpuDevice.CreateInstance backend

                let surface =
                    match surfaceSource with
                    | Some source -> GpuDevice.CreateNativeSurface(instance, source)
                    | None -> NativePtr.nullPtr<Wgpu.Surface>

                match GpuDevice.RequestAdapter(instance, surface, backend, isFallback) with
                | Ok adapter -> struct (instance, surface, adapter)
                | Error reason ->
                    if not (Native.isNull surface) then
                        Wgpu.surfaceRelease surface

                    Wgpu.instanceRelease instance
                    attempt reason others

        attempt
            ""
            [ for backend in backends do
                  struct (backend, false)
              if allowFallback then
                  for backend in backends do
                      struct (backend, true) ]

    static member private RequestDevice(adapter, callbacks: DeviceCallbacks, limits: Wgpu.Limits) =
        let mutable device = NativePtr.nullPtr<Wgpu.Device>
        let mutable reason = ""

        let onDevice =
            Wgpu.RequestDeviceCallback(fun status value message _ _ ->
                if status = Wgpu.RequestDeviceStatus.Success then
                    device <- value
                else
                    reason <- Native.text message)

        use arena = new NativeArena()

        let features =
            [| Wgpu.FeatureName.TimestampQuery; Wgpu.FeatureName.TextureCompressionBC |]
            |> Array.filter (fun feature -> Wgpu.adapterHasFeature (adapter, feature) <> 0u)

        let mutable descriptor = Wgpu.DeviceDescriptor()
        // The adapter's own limits: compute needs its storage and workgroup limits, not the conservative defaults.
        descriptor.RequiredLimits <- arena.One limits
        descriptor.RequiredFeatureCount <- unativeint features.Length
        descriptor.RequiredFeatures <- arena.Array features
        descriptor.DeviceLostCallbackInfo.Mode <- Wgpu.CallbackMode.AllowSpontaneous
        descriptor.DeviceLostCallbackInfo.Callback <- callbacks.OnLost
        descriptor.UncapturedErrorCallbackInfo.Callback <- callbacks.OnError
        let mutable request = Wgpu.RequestDeviceCallbackInfo()
        request.Mode <- Wgpu.CallbackMode.AllowSpontaneous
        request.Callback <- Native.callback onDevice
        Wgpu.adapterRequestDevice (adapter, &&descriptor, request) |> ignore
        GC.KeepAlive onDevice

        if Native.isNull device then
            Gpu.fail (DeviceRequestFailed reason)

        device

    static member private CreateWithSurfaceSource(surfaceSource: SurfaceSource option) =
        match NativeLibraryLocation.find () with
        | Error searched ->
            Gpu.fail (RuntimeMissing $"looked in:\n{searched}\nBuild the application with Fenix.Gpu referenced.")
        | Ok path ->
            Logger.info LogArea.Render (obj ()) $"WebGPU native runtime {Wgpu.Version}: {path}"
            NativeLibraryLocation.register ()

        let struct (instance, surface, adapter) = GpuDevice.Open surfaceSource

        try
            let callbacks = DeviceCallbacks()
            let mutable limits = Wgpu.Limits()
            Wgpu.adapterGetLimits (adapter, &&limits) |> ignore
            let device = GpuDevice.RequestDevice(adapter, callbacks, limits)
            let capabilities = GpuDevice.ReadCapabilities(adapter, limits)

            Logger.info
                LogArea.Render
                (obj ())
                $"WebGPU adapter: {capabilities.AdapterName} ({capabilities.Backend}, {capabilities.DriverDescription})"

            let queue = Wgpu.deviceGetQueue device
            new GpuDevice(instance, adapter, device, queue, capabilities, callbacks, GpuResourceTracker()), surface
        with _ ->
            if not (Native.isNull surface) then
                Wgpu.surfaceRelease surface

            Wgpu.instanceRelease instance
            reraise ()

    /// Creates a device without a window surface. Tests, offscreen tools and batch compute use this.
    static member Create() : GpuDevice =
        fst (GpuDevice.CreateWithSurfaceSource None)

    /// Creates a device and its first surface in one step.
    static member CreateWithSurface(source: SurfaceSource) : GpuDevice * GpuSurface =
        let gpu, surface = GpuDevice.CreateWithSurfaceSource(Some source)
        gpu, gpu.Adopt surface

    member private _.Adopt(surface: nativeptr<Wgpu.Surface>) =
        new GpuSurface(adapter, device, surface, tracker)

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                Wgpu.queueRelease queue
                Wgpu.deviceRelease device
                Wgpu.adapterRelease adapter
                Wgpu.instanceRelease instance
                (labels :> IDisposable).Dispose()
                GC.KeepAlive callbacks
                GC.KeepAlive onScope
