#nowarn "9" "51" "3391"

namespace Fenix.Gpu

open System
open System.Collections.Concurrent
open System.IO
open System.Runtime.InteropServices
open System.Text
open System.Threading
open Fenix.Core
open Microsoft.FSharp.NativeInterop
open Silk.NET.Core.Contexts
open Silk.NET.WebGPU

[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type internal WgpuDevicePoll = delegate of device: nativeint * wait: byte * submission: nativeint -> byte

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
type GpuSurface
    internal
    (
        api: WebGPU,
        adapter: nativeptr<Adapter>,
        device: nativeptr<Device>,
        handle: nativeptr<Surface>,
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

    member _.Handle = handle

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
            let mutable capabilities = SurfaceCapabilities()
            api.SurfaceGetCapabilities(handle, adapter, &capabilities)

            try
                let read count (pointer: nativeptr<'T>) =
                    Array.init (int count) (fun index -> NativePtr.get pointer index)

                let formats = read capabilities.FormatCount capabilities.Formats
                let presentModes = read capabilities.PresentModeCount capabilities.PresentModes
                let alphaModes = read capabilities.AlphaModeCount capabilities.AlphaModes

                let preference =
                    let srgb = [ TextureFormat.Bgra8UnormSrgb; TextureFormat.Rgba8UnormSrgb ]
                    let unorm = [ TextureFormat.Bgra8Unorm; TextureFormat.Rgba8Unorm ]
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

                let mutable configuration = SurfaceConfiguration()
                configuration.Device <- device
                configuration.Format <- chosenFormat
                configuration.Usage <- TextureUsage.RenderAttachment
                configuration.AlphaMode <- chosenAlphaMode
                configuration.Width <- uint32 requestedWidth
                configuration.Height <- uint32 requestedHeight
                configuration.PresentMode <- chosenPresentMode
                api.SurfaceConfigure(handle, &configuration)
                format <- chosenFormat
                isSrgb <- TextureFormats.isSrgb chosenFormat
                alphaMode <- chosenAlphaMode
                presentMode <- chosenPresentMode
                width <- requestedWidth
                height <- requestedHeight
            finally
                api.SurfaceCapabilitiesFreeMembers capabilities

    member _.Acquire() =
        let mutable current = SurfaceTexture()
        api.SurfaceGetCurrentTexture(handle, &current)
        acquired <- not (Native.isNull current.Texture)
        struct (current.Status, current.Texture)

    member _.Present() = api.SurfacePresent handle

    /// Gives back what `Acquire` returned.
    member internal this.Release(texture: nativeptr<Texture>) =
        if not (Native.isNull texture) then
            api.TextureRelease texture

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

                if not (Native.isNull handle) then
                    api.SurfaceRelease handle

                tracker.Remove("surface", 0L)

/// One WebGPU instance, adapter, device and queue: the only factory for GPU objects. Engine,
/// presentation and UI rendering of an application share one device.
type GpuDevice
    private
    (
        api: WebGPU,
        nativeContext: DefaultNativeContext,
        instance: nativeptr<Instance>,
        adapter: nativeptr<Adapter>,
        device: nativeptr<Device>,
        queue: nativeptr<Queue>,
        poll: bool -> unit,
        capabilities: GpuCapabilities,
        validationErrors: ConcurrentQueue<GpuValidationError>,
        errorCallback: PfnErrorCallback,
        deviceLostCallback: PfnDeviceLostCallback,
        health: (bool * string) ref,
        tracker: GpuResourceTracker
    ) =
    let creationGate = obj ()
    let scopeMessage = ref ""

    let scopeCallback =
        PfnErrorCallback.From(
            ErrorCallback(fun errorType message _ ->
                if errorType <> ErrorType.NoError then
                    scopeMessage.Value <- $"{errorType}: {Native.stringFromUtf8 message}")
        )

    let mutable disposed = false

    /// Runs one native creation inside a validation error scope so the driver's message becomes
    /// the `GpuError`, instead of an anonymous null handle.
    let validated (label: string) (onError: string -> GpuError) (release: nativeptr<'T> -> unit) create =
        lock creationGate (fun () ->
            scopeMessage.Value <- ""
            api.DevicePushErrorScope(device, ErrorFilter.Validation)
            let handle: nativeptr<'T> = create ()
            api.DevicePopErrorScope(device, scopeCallback, NativePtr.toVoidPtr (NativePtr.nullPtr<byte>))

            if scopeMessage.Value <> "" then
                if not (Native.isNull handle) then
                    release handle

                Gpu.fail (onError scopeMessage.Value)
            elif Native.isNull handle then
                Gpu.fail (onError $"the driver returned no {label}")
            else
                handle)

    let creationFailed label message = CreationFailed(label, message)

    member _.Api = api
    member _.Instance = instance
    member _.Adapter = adapter
    member _.Handle = device
    member _.Queue = queue
    member _.Capabilities = capabilities
    member _.IsLost = fst health.Value
    member _.DeviceLostMessage = snd health.Value
    member _.ResourceCount = tracker.Count
    member _.EstimatedGpuBytes = tracker.Bytes
    member _.LiveResources = tracker.Live()
    member internal _.Tracker = tracker
    member _.Poll(wait: bool) = poll wait

    member _.TakeValidationErrors() =
        let errors = ResizeArray<GpuValidationError>()
        let mutable current = Unchecked.defaultof<GpuValidationError>

        while validationErrors.TryDequeue(&current) do
            errors.Add current

        List.ofSeq errors

    member this.ThrowIfValidationErrors() =
        let errors = this.TakeValidationErrors()

        if not errors.IsEmpty then
            raise (GpuValidationException errors)

    member _.CreateSurface(source: SurfaceSource) : GpuSurface =
        let handle = GpuDevice.CreateNativeSurface(api, instance, source)
        new GpuSurface(api, adapter, device, handle, tracker)

    member _.CreateBuffer(label: string, usage: BufferUsage, size: uint64) : GpuBuffer =
        let alignedSize = max 4UL ((size + 3UL) &&& ~~~3UL)
        let mutable descriptor = BufferDescriptor()
        descriptor.Usage <- usage
        descriptor.Size <- alignedSize
        descriptor.MappedAtCreation <- Silk.NET.Core.Bool32(false)

        use arena = new NativeArena()
        descriptor.Label <- arena.Utf8 label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated "buffer" (creationFailed $"buffer '{label}'") api.BufferRelease (fun () ->
                api.DeviceCreateBuffer(device, descriptorPtr))

        new GpuBuffer(api, queue, handle, label, alignedSize, usage, tracker)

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

        let mutable descriptor = TextureDescriptor()
        descriptor.Usage <- spec.Usage
        descriptor.Dimension <- TextureDimension.Dimension2D
        descriptor.Size <- Extent3D(uint32 width, uint32 height, uint32 layers)
        descriptor.Format <- spec.Format
        descriptor.MipLevelCount <- uint32 spec.MipLevels
        descriptor.SampleCount <- uint32 spec.Samples

        use arena = new NativeArena()
        descriptor.Label <- arena.Utf8 spec.Label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated "texture" (creationFailed $"texture '{spec.Label}'") api.TextureRelease (fun () ->
                api.DeviceCreateTexture(device, descriptorPtr))

        let view = api.TextureCreateView(handle, NativePtr.nullPtr<TextureViewDescriptor>)

        if Native.isNull view then
            api.TextureRelease handle
            Gpu.fail (CreationFailed($"texture view '{spec.Label}'", ""))

        let mipBytes =
            let mutable total = 0L

            for level in 0 .. spec.MipLevels - 1 do
                total <-
                    total
                    + TextureFormats.bytesPerImage spec.Format (width >>> level) (height >>> level)

            total

        let bytes = mipBytes * int64 layers * int64 spec.Samples

        new GpuTexture(api, queue, handle, view, spec, bytes, tracker)

    member _.CreateSampler(label: string, spec: SamplerSpec) : GpuSampler =
        let mutable descriptor = SamplerDescriptor()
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
        descriptor.Label <- arena.Utf8 label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated "sampler" (creationFailed $"sampler '{label}'") api.SamplerRelease (fun () ->
                api.DeviceCreateSampler(device, descriptorPtr))

        new GpuSampler(api, handle, label, tracker)

    /// Compiles one WGSL module. Compilation errors raise `ShaderCompile` with the driver message.
    member _.CreateShader(label: string, wgsl: string) : GpuShader =
        use arena = new NativeArena()
        let mutable source = ShaderModuleWGSLDescriptor()
        source.Chain.SType <- SType.ShaderModuleWgslDescriptor
        source.Code <- arena.Utf8 wgsl
        let mutable descriptor = ShaderModuleDescriptor()
        descriptor.NextInChain <- Native.asChain (arena.One source)
        descriptor.Label <- arena.Utf8 label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated "shader module" (fun message -> ShaderCompile(label, message)) api.ShaderModuleRelease (fun () ->
                api.DeviceCreateShaderModule(device, descriptorPtr))

        new GpuShader(api, handle, label, tracker)

    member _.CreateBindGroupLayout(label: string, entries: BindGroupLayoutEntry[]) : GpuBindGroupLayout =
        use pinned = fixed entries
        let mutable descriptor = BindGroupLayoutDescriptor()
        descriptor.EntryCount <- unativeint entries.Length
        descriptor.Entries <- pinned

        use arena = new NativeArena()
        descriptor.Label <- arena.Utf8 label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated
                "bind group layout"
                (creationFailed $"bind group layout '{label}'")
                api.BindGroupLayoutRelease
                (fun () -> api.DeviceCreateBindGroupLayout(device, descriptorPtr))

        new GpuBindGroupLayout(api, handle, label, tracker)

    member _.CreatePipelineLayout(label: string, layouts: GpuBindGroupLayout[]) : GpuPipelineLayout =
        let handles = layouts |> Array.map (fun layout -> layout.Handle)
        use pinned = fixed handles
        let mutable descriptor = PipelineLayoutDescriptor()
        descriptor.BindGroupLayoutCount <- unativeint handles.Length
        descriptor.BindGroupLayouts <- pinned

        use arena = new NativeArena()
        descriptor.Label <- arena.Utf8 label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated
                "pipeline layout"
                (creationFailed $"pipeline layout '{label}'")
                api.PipelineLayoutRelease
                (fun () -> api.DeviceCreatePipelineLayout(device, descriptorPtr))

        new GpuPipelineLayout(api, handle, label, tracker)

    member _.CreateBindGroup(label: string, layout: GpuBindGroupLayout, entries: BindGroupEntry[]) : GpuBindGroup =
        use pinned = fixed entries
        let mutable descriptor = BindGroupDescriptor()
        descriptor.Layout <- layout.Handle
        descriptor.EntryCount <- unativeint entries.Length
        descriptor.Entries <- pinned

        use arena = new NativeArena()
        descriptor.Label <- arena.Utf8 label
        let descriptorPtr = arena.One descriptor

        let handle =
            validated "bind group" (creationFailed $"bind group '{label}'") api.BindGroupRelease (fun () ->
                api.DeviceCreateBindGroup(device, descriptorPtr))

        new GpuBindGroup(api, handle, label, tracker)

    member _.CreateRenderPipeline(spec: RenderPipelineSpec) : GpuRenderPipeline =
        use arena = new NativeArena()
        let mutable descriptor = RenderPipelineDescriptor()
        descriptor.Label <- arena.Utf8 spec.Label
        descriptor.Layout <- spec.Layout.Handle

        let layouts =
            spec.VertexBuffers
            |> Array.map (fun buffer ->
                let attributes =
                    buffer.Attributes
                    |> Array.map (fun attribute ->
                        let mutable value = VertexAttribute()
                        value.Format <- attribute.Format
                        value.Offset <- attribute.Offset
                        value.ShaderLocation <- attribute.Location
                        value)

                let mutable layout = VertexBufferLayout()
                layout.ArrayStride <- buffer.Stride
                layout.StepMode <- buffer.StepMode
                layout.AttributeCount <- unativeint attributes.Length
                layout.Attributes <- arena.Array attributes
                layout)

        let mutable vertex = VertexState()
        vertex.Module <- spec.Shader.Handle
        vertex.EntryPoint <- arena.Utf8 spec.VertexEntry
        vertex.BufferCount <- unativeint layouts.Length

        vertex.Buffers <-
            if layouts.Length = 0 then
                NativePtr.nullPtr<VertexBufferLayout>
            else
                arena.Array layouts

        descriptor.Vertex <- vertex

        spec.Fragment
        |> Option.iter (fun fragment ->
            let targets =
                fragment.Targets
                |> Array.map (fun target ->
                    let mutable state = ColorTargetState()
                    state.Format <- target.Format
                    state.WriteMask <- target.WriteMask

                    let blendComponent operation source destination =
                        let mutable value = BlendComponent()
                        value.Operation <- operation
                        value.SrcFactor <- source
                        value.DstFactor <- destination
                        value

                    let blend =
                        match target.Blend with
                        | ColorBlend.Replace -> None
                        | ColorBlend.Alpha ->
                            Some(
                                blendComponent BlendOperation.Add BlendFactor.SrcAlpha BlendFactor.OneMinusSrcAlpha,
                                blendComponent BlendOperation.Add BlendFactor.One BlendFactor.OneMinusSrcAlpha
                            )
                        | ColorBlend.Premultiplied ->
                            let premultiplied =
                                blendComponent BlendOperation.Add BlendFactor.One BlendFactor.OneMinusSrcAlpha

                            Some(premultiplied, premultiplied)
                        | ColorBlend.Additive ->
                            let additive = blendComponent BlendOperation.Add BlendFactor.One BlendFactor.One
                            Some(additive, additive)
                        | ColorBlend.Custom(color, alpha) -> Some(color, alpha)

                    blend
                    |> Option.iter (fun (color, alpha) ->
                        let mutable value = BlendState()
                        value.Color <- color
                        value.Alpha <- alpha
                        state.Blend <- arena.One value)

                    state)

            let mutable stage = FragmentState()
            stage.Module <- spec.Shader.Handle
            stage.EntryPoint <- arena.Utf8 fragment.Entry
            stage.TargetCount <- unativeint targets.Length
            stage.Targets <- arena.Array targets
            descriptor.Fragment <- arena.One stage)

        spec.DepthStencil
        |> Option.iter (fun depth ->
            let face (value: StencilFaceSpec) =
                let mutable state = StencilFaceState()
                state.Compare <- value.Compare
                state.FailOp <- value.FailOp
                state.DepthFailOp <- value.DepthFailOp
                state.PassOp <- value.PassOp
                state

            let mutable state = DepthStencilState()
            state.Format <- depth.Format
            state.DepthWriteEnabled <- Silk.NET.Core.Bool32(depth.WriteDepth)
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
        descriptor.Multisample.AlphaToCoverageEnabled <- Silk.NET.Core.Bool32(spec.AlphaToCoverage)

        let descriptorPtr = arena.One descriptor

        let handle =
            validated
                "render pipeline"
                (creationFailed $"render pipeline '{spec.Label}'")
                api.RenderPipelineRelease
                (fun () -> api.DeviceCreateRenderPipeline(device, descriptorPtr))

        new GpuRenderPipeline(api, handle, spec.Label, tracker)

    member _.CreateComputePipeline(spec: ComputePipelineSpec) : GpuComputePipeline =
        use arena = new NativeArena()
        let mutable descriptor = ComputePipelineDescriptor()
        descriptor.Label <- arena.Utf8 spec.Label
        descriptor.Layout <- spec.Layout.Handle
        descriptor.Compute.Module <- spec.Shader.Handle
        descriptor.Compute.EntryPoint <- arena.Utf8 spec.Entry

        let descriptorPtr = arena.One descriptor

        let handle =
            validated
                "compute pipeline"
                (creationFailed $"compute pipeline '{spec.Label}'")
                api.ComputePipelineRelease
                (fun () -> api.DeviceCreateComputePipeline(device, descriptorPtr))

        new GpuComputePipeline(api, handle, spec.Label, tracker)

    /// Submits one finished command buffer and releases it.
    member internal _.SubmitCommands(commands: nativeptr<CommandBuffer>) =
        let mutable commands = commands

        try
            api.QueueSubmit(queue, 1un, &&commands)
        finally
            api.CommandBufferRelease commands

    /// Maps `staging` (MapRead) and copies `destination.Length` bytes from `offset`. Blocks on the
    /// device until the map completes; for tests, tooling and batch compute, never the frame path.
    member internal this.MapAndRead(label: string, staging: GpuBuffer, offset: uint64, destination: Span<byte>) =
        let size = (uint64 destination.Length + 3UL) &&& ~~~3UL
        let mutable status = BufferMapAsyncStatus.Unknown
        let mutable mapped = false

        let callback =
            BufferMapCallback(fun result _ ->
                status <- result
                mapped <- true)

        use callbackPtr = PfnBufferMapCallback.From(callback)

        api.BufferMapAsync(
            staging.Handle,
            MapMode.Read,
            unativeint offset,
            unativeint size,
            callbackPtr,
            NativePtr.toVoidPtr (NativePtr.nullPtr<byte>)
        )

        let deadline = Environment.TickCount64 + 10_000L

        while not mapped && Environment.TickCount64 < deadline do
            this.Poll true

            if not mapped then
                Thread.Yield() |> ignore

        if not mapped then
            Gpu.fail (ReadbackFailed(label, "timed out waiting for the buffer map"))

        if status <> BufferMapAsyncStatus.Success then
            Gpu.fail (ReadbackFailed(label, string status))

        try
            let pointer =
                api.BufferGetConstMappedRange(staging.Handle, unativeint offset, unativeint size)

            if NativePtr.toNativeInt (NativePtr.ofVoidPtr<byte> pointer) = 0n then
                Gpu.fail (ReadbackFailed(label, "the mapped range is empty"))

            ReadOnlySpan<byte>(pointer, destination.Length).CopyTo(destination)
        finally
            api.BufferUnmap staging.Handle

    /// Copies `destination.Length` bytes of `source` from `offsetBytes` into CPU memory.
    member this.ReadBuffer(source: GpuBuffer, offsetBytes: uint64, destination: Span<byte>) =
        let size = (uint64 destination.Length + 3UL) &&& ~~~3UL

        use staging =
            this.CreateBuffer($"{source.Label} readback", BufferUsage.MapRead ||| BufferUsage.CopyDst, size)

        this.CopyForReadback(source, offsetBytes, staging, size)
        this.MapAndRead(source.Label, staging, 0UL, destination)

    member internal this.CopyForReadback(source: GpuBuffer, offsetBytes: uint64, staging: GpuBuffer, size: uint64) =
        let mutable encoderDescriptor = CommandEncoderDescriptor()
        let encoder = api.DeviceCreateCommandEncoder(device, &encoderDescriptor)

        if Native.isNull encoder then
            Gpu.fail (CreationFailed("a readback command encoder", ""))

        try
            api.CommandEncoderCopyBufferToBuffer(encoder, source.Handle, offsetBytes, staging.Handle, 0UL, size)

            let commands =
                api.CommandEncoderFinish(encoder, NativePtr.nullPtr<CommandBufferDescriptor>)

            this.SubmitCommands commands
        finally
            api.CommandEncoderRelease encoder

    /// Copies mip 0, layer 0 of `texture` into tightly packed CPU rows. For tests, screenshots and
    /// tooling, never for the interactive frame path.
    member this.ReadTexture(texture: GpuTexture) : byte[] =
        let bytesPerRow = texture.Width * TextureFormats.bytesPerPixel texture.Format
        let alignedBytesPerRow = ((bytesPerRow + 255) / 256) * 256
        let size = uint64 alignedBytesPerRow * uint64 texture.Height

        use staging =
            this.CreateBuffer($"{texture.Spec.Label} readback", BufferUsage.MapRead ||| BufferUsage.CopyDst, size)

        let mutable encoderDescriptor = CommandEncoderDescriptor()
        let encoder = api.DeviceCreateCommandEncoder(device, &encoderDescriptor)

        if Native.isNull encoder then
            Gpu.fail (CreationFailed("a readback command encoder", ""))

        try
            let mutable source = ImageCopyTexture()
            source.Texture <- texture.Handle
            source.MipLevel <- 0u
            source.Origin <- Origin3D(0u, 0u, 0u)
            source.Aspect <- TextureAspect.All
            let mutable layout = TextureDataLayout()
            layout.Offset <- 0UL
            layout.BytesPerRow <- uint32 alignedBytesPerRow
            layout.RowsPerImage <- uint32 texture.Height
            let mutable destination = ImageCopyBuffer()
            destination.Buffer <- staging.Handle
            destination.Layout <- layout
            let mutable extent = Extent3D(uint32 texture.Width, uint32 texture.Height, 1u)
            api.CommandEncoderCopyTextureToBuffer(encoder, &source, &destination, &extent)

            let commands =
                api.CommandEncoderFinish(encoder, NativePtr.nullPtr<CommandBufferDescriptor>)

            this.SubmitCommands commands
        finally
            api.CommandEncoderRelease encoder

        let padded = Array.zeroCreate<byte> (int size)
        this.MapAndRead(texture.Spec.Label, staging, 0UL, Span<byte>(padded))

        if alignedBytesPerRow = bytesPerRow then
            padded
        else
            let packed = Array.zeroCreate<byte> (bytesPerRow * texture.Height)

            for row in 0 .. texture.Height - 1 do
                Buffer.BlockCopy(padded, row * alignedBytesPerRow, packed, row * bytesPerRow, bytesPerRow)

            packed

    static member private NativeLibraryPath() =
        let fileName =
            if OperatingSystem.IsWindows() then "wgpu_native.dll"
            elif OperatingSystem.IsMacOS() then "libwgpu_native.dylib"
            else "libwgpu_native.so"

        let candidates =
            [| Path.Combine(
                   AppContext.BaseDirectory,
                   "runtimes",
                   RuntimeInformation.RuntimeIdentifier,
                   "native",
                   fileName
               )
               Path.Combine(AppContext.BaseDirectory, fileName)
               Path.Combine(AppContext.BaseDirectory, "runtimes", "linux-x64", "native", fileName)
               // A single-file application unpacks its native libraries in a folder of the host's choosing, which only the
               // host can name.
               match AppContext.GetData "NATIVE_DLL_SEARCH_DIRECTORIES" with
               | :? string as folders ->
                   for folder in folders.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries) do
                       Path.Combine(folder, fileName)
               | _ -> () |]

        match Array.tryFind File.Exists candidates with
        | Some path -> path
        | None when OperatingSystem.IsAndroid() -> fileName
        | None ->
            let searched = String.Join("\n", candidates)

            Gpu.fail (
                RuntimeMissing
                    $"looked in:\n{searched}\nBuild the application with Silk.NET.WebGPU.Native.Wgpu referenced."
            )

    static member private CreateNativeSurface(api: WebGPU, instance: nativeptr<Instance>, source: SurfaceSource) =
        let mutable descriptor = SurfaceDescriptor()
        let mutable chainAddress = 0n

        let chain (value: obj) (size: int) =
            chainAddress <- Marshal.AllocHGlobal size
            Marshal.StructureToPtr(value, chainAddress, false)
            NativePtr.ofNativeInt<ChainedStruct> chainAddress

        let voidPointer (address: nativeint) =
            NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> address)

        try
            match source with
            | Wayland(display, surface) ->
                let mutable value = SurfaceDescriptorFromWaylandSurface()
                value.Chain.SType <- SType.SurfaceDescriptorFromWaylandSurface
                value.Display <- voidPointer display
                value.Surface <- voidPointer surface
                descriptor.NextInChain <- chain value sizeof<SurfaceDescriptorFromWaylandSurface>
            | Xlib(display, window) ->
                let mutable value = SurfaceDescriptorFromXlibWindow()
                value.Chain.SType <- SType.SurfaceDescriptorFromXlibWindow
                value.Display <- voidPointer display
                value.Window <- window
                descriptor.NextInChain <- chain value sizeof<SurfaceDescriptorFromXlibWindow>
            | Win32(hwnd, hinstance) ->
                let mutable value = SurfaceDescriptorFromWindowsHWND()
                value.Chain.SType <- SType.SurfaceDescriptorFromWindowsHwnd
                value.Hwnd <- voidPointer hwnd
                value.Hinstance <- voidPointer hinstance
                descriptor.NextInChain <- chain value sizeof<SurfaceDescriptorFromWindowsHWND>
            | Metal layer ->
                let mutable value = SurfaceDescriptorFromMetalLayer()
                value.Chain.SType <- SType.SurfaceDescriptorFromMetalLayer
                value.Layer <- voidPointer layer
                descriptor.NextInChain <- chain value sizeof<SurfaceDescriptorFromMetalLayer>
            | AndroidNativeWindow window ->
                let mutable value = SurfaceDescriptorFromAndroidNativeWindow()
                value.Chain.SType <- SType.SurfaceDescriptorFromAndroidNativeWindow
                value.Window <- voidPointer window
                descriptor.NextInChain <- chain value sizeof<SurfaceDescriptorFromAndroidNativeWindow>

            let surface = api.InstanceCreateSurface(instance, &descriptor)

            if Native.isNull surface then
                Gpu.fail (CreationFailed("the window surface", ""))

            surface
        finally
            if chainAddress <> 0n then
                Marshal.FreeHGlobal chainAddress

    static member private ReadCapabilities (api: WebGPU) (adapter: nativeptr<Adapter>) =
        let mutable properties = AdapterProperties()
        api.AdapterGetProperties(adapter, &properties)
        let mutable supportedLimits = SupportedLimits()
        api.AdapterGetLimits(adapter, &supportedLimits) |> ignore
        let limits = supportedLimits.Limits

        let features =
            [ for value in Enum.GetValues(typeof<FeatureName>) do
                  let feature = unbox<FeatureName> value

                  if
                      feature <> FeatureName.Undefined
                      && feature <> FeatureName.Force32
                      && api.AdapterHasFeature(adapter, feature)
                  then
                      yield string feature ]

        { Backend = string properties.BackendType
          AdapterName = Native.stringFromUtf8 properties.Name
          DriverDescription = Native.stringFromUtf8 properties.DriverDescription
          AdapterType = string properties.AdapterType
          VendorId = properties.VendorID
          DeviceId = properties.DeviceID
          Features = features
          Timestamps = List.contains "TimestampQuery" features
          BlockCompression = api.AdapterHasFeature(adapter, FeatureName.TextureCompressionBC)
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

    static member private BackendFromEnvironment() =
        match Environment.GetEnvironmentVariable("FENIX_GPU_ADAPTER") with
        | null
        | "" -> None
        | value ->
            match value.Trim().ToLowerInvariant() with
            | "vulkan" -> Some BackendType.Vulkan
            | "d3d12"
            | "dx12" -> Some BackendType.D3D12
            | "metal" -> Some BackendType.Metal
            | "opengl"
            | "gl" -> Some BackendType.OpenGL
            | "webgpu" -> Some BackendType.WebGpu
            | "null" -> Some BackendType.Null
            | other ->
                Gpu.fail (
                    AdapterUnavailable
                        $"FENIX_GPU_ADAPTER='{other}' is not a backend name. Use vulkan, d3d12, metal, opengl, webgpu or null."
                )

    static member private CreateWithSurfaceSource(surfaceSource: SurfaceSource option) =
        let libraryPath = GpuDevice.NativeLibraryPath()
        Logger.info LogArea.Render (obj ()) $"Loading WebGPU native runtime: {libraryPath}"
        let nativeContext = new DefaultNativeContext(libraryPath)
        let api = new WebGPU(nativeContext)
        let mutable instanceDescriptor = InstanceDescriptor()
        let instance = api.CreateInstance(&instanceDescriptor)

        if Native.isNull instance then
            Gpu.fail (CreationFailed("the WebGPU instance", ""))

        let surfaceHandle =
            surfaceSource
            |> Option.map (fun source -> GpuDevice.CreateNativeSurface(api, instance, source))

        let releaseSurface () =
            surfaceHandle |> Option.iter api.SurfaceRelease

        let backend = GpuDevice.BackendFromEnvironment()
        let allowFallback = Environment.GetEnvironmentVariable("FENIX_GPU_FALLBACK") = "1"

        let makeOptions preference forceFallback =
            let mutable options = RequestAdapterOptions()
            options.CompatibleSurface <- defaultArg surfaceHandle (NativePtr.nullPtr<Surface>)
            options.PowerPreference <- preference
            options.BackendType <- defaultArg backend BackendType.Undefined
            options.ForceFallbackAdapter <- Silk.NET.Core.Bool32(forceFallback: bool)
            options

        let attempts =
            [ makeOptions PowerPreference.HighPerformance false
              makeOptions PowerPreference.LowPower false ]
            @ (if allowFallback then
                   [ makeOptions PowerPreference.LowPower true ]
               else
                   [])

        let mutable adapterPointer = NativePtr.nullPtr<Adapter>
        let mutable adapterError = ""

        for options in attempts do
            if Native.isNull adapterPointer then
                adapterError <- ""
                let mutable currentOptions = options

                let adapterCallback =
                    RequestAdapterCallback(fun status value message _ ->
                        if status = RequestAdapterStatus.Success then
                            adapterPointer <- value
                        else
                            adapterError <- Native.stringFromUtf8 message)

                use adapterCallbackPtr = PfnRequestAdapterCallback.From(adapterCallback)
                api.InstanceRequestAdapter(instance, &currentOptions, adapterCallbackPtr, Native.nullVoid)

        if Native.isNull adapterPointer then
            releaseSurface ()

            let hint =
                if allowFallback then
                    ""
                else
                    " Set FENIX_GPU_FALLBACK=1 to allow a fallback adapter."

            Gpu.fail (AdapterUnavailable $"{adapterError}{hint}")

        let mutable devicePointer = NativePtr.nullPtr<Device>
        let mutable deviceError = ""
        let health = ref (false, "")

        let deviceCallback =
            RequestDeviceCallback(fun status value message _ ->
                if status = RequestDeviceStatus.Success then
                    devicePointer <- value
                else
                    deviceError <- Native.stringFromUtf8 message)

        let lostCallback =
            DeviceLostCallback(fun _ message _ -> health.Value <- (true, Native.stringFromUtf8 message))

        use deviceCallbackPtr = PfnRequestDeviceCallback.From(deviceCallback)
        let lostCallbackPtr = PfnDeviceLostCallback.From(lostCallback)
        let mutable descriptor = DeviceDescriptor()
        descriptor.DeviceLostCallback <- lostCallbackPtr

        // Request the adapter's own limits: compute-heavy consumers need its storage and workgroup
        // limits, not the conservative WebGPU defaults.
        let mutable supported = SupportedLimits()
        api.AdapterGetLimits(adapterPointer, &supported) |> ignore
        let mutable required = RequiredLimits()
        required.Limits <- supported.Limits
        descriptor.RequiredLimits <- &&required

        let features =
            [| FeatureName.TimestampQuery; FeatureName.TextureCompressionBC |]
            |> Array.filter (fun feature -> api.AdapterHasFeature(adapterPointer, feature))

        use requiredFeatures = fixed features
        descriptor.RequiredFeatureCount <- unativeint features.Length
        descriptor.RequiredFeatures <- requiredFeatures

        api.AdapterRequestDevice(adapterPointer, &descriptor, deviceCallbackPtr, Native.nullVoid)

        if Native.isNull devicePointer then
            releaseSurface ()
            Gpu.fail (DeviceRequestFailed deviceError)

        let queue = api.DeviceGetQueue(devicePointer)

        if Native.isNull queue then
            Gpu.fail (CreationFailed("the WebGPU queue", ""))

        let validationErrors = ConcurrentQueue<GpuValidationError>()

        let errorCallback =
            PfnErrorCallback.From(
                ErrorCallback(fun errorType message _ ->
                    let text = Native.stringFromUtf8 message

                    validationErrors.Enqueue
                        { Kind = string errorType
                          Message = text }

                    Logger.error LogArea.Render (obj ()) $"WebGPU {errorType}: {text}")
            )

        api.DeviceSetUncapturedErrorCallback(devicePointer, errorCallback, Native.nullVoid)
        let pollAddress = nativeContext.Library.LoadFunction("wgpuDevicePoll")

        if pollAddress = 0n then
            Gpu.fail (RuntimeMissing "the runtime does not export wgpuDevicePoll")

        let devicePoll = Marshal.GetDelegateForFunctionPointer<WgpuDevicePoll>(pollAddress)

        let poll wait =
            devicePoll.Invoke(NativePtr.toNativeInt devicePointer, (if wait then 1uy else 0uy), 0n)
            |> ignore

        let capabilities = GpuDevice.ReadCapabilities api adapterPointer

        let gpu =
            new GpuDevice(
                api,
                nativeContext,
                instance,
                adapterPointer,
                devicePointer,
                queue,
                poll,
                capabilities,
                validationErrors,
                errorCallback,
                lostCallbackPtr,
                health,
                GpuResourceTracker()
            )

        Logger.info
            LogArea.Render
            (obj ())
            $"WebGPU adapter: {capabilities.AdapterName} ({capabilities.Backend}, {capabilities.DriverDescription})"

        gpu, surfaceHandle

    /// Creates a device without a window surface. Tests, offscreen tools and batch compute use this.
    static member Create() : GpuDevice =
        fst (GpuDevice.CreateWithSurfaceSource None)

    /// Creates a device and its first surface in one step.
    static member CreateWithSurface(source: SurfaceSource) : GpuDevice * GpuSurface =
        let gpu, surface = GpuDevice.CreateWithSurfaceSource(Some source)
        gpu, new GpuSurface(gpu.Api, gpu.Adapter, gpu.Handle, surface.Value, gpu.Tracker)

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                api.DeviceRelease device
                api.AdapterRelease adapter
                api.InstanceRelease instance
                scopeCallback.Dispose()
                deviceLostCallback.Dispose()
                errorCallback.Dispose()
                nativeContext.Dispose()
