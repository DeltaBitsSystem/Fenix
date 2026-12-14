#nowarn "9" "51" "3391"

namespace Fenix.Gpu

open System
open System.Collections.Concurrent
open System.IO
open System.Runtime.InteropServices
open System.Threading
open Fenix.Core
open Microsoft.FSharp.NativeInterop
open Silk.NET.Core.Contexts
open Silk.NET.WebGPU

/// A native window surface source understood by wgpu-native.
/// Pointers come from the platform layer, never from managed memory.
type SurfaceSource =
    | Wayland of display: nativeint * surface: nativeint
    | Xlib of display: nativeint * window: uint64
    | Win32 of hwnd: nativeint * hinstance: nativeint
    | Metal of layer: nativeint
    /// An `ANativeWindow*` obtained from `ANativeWindow_fromSurface`.
    | AndroidNativeWindow of window: nativeint

type GpuValidationError = { Kind: string; Message: string }

exception GpuValidationException of errors: GpuValidationError list

type GpuLimits =
    { MaxTextureDimension1D: int
      MaxTextureDimension2D: int
      MaxTextureDimension3D: int
      MaxTextureArrayLayers: int
      MaxBindGroups: int
      MaxVertexBuffers: int
      MaxVertexAttributes: int
      MaxBufferSize: uint64
      MaxUniformBufferBindingSize: uint64
      MaxSampledTexturesPerShaderStage: int
      MaxSamplersPerShaderStage: int }

type GpuCapabilities =
    { Backend: string
      AdapterName: string
      DriverDescription: string
      AdapterType: string
      VendorId: uint32
      DeviceId: uint32
      Features: string list
      Timestamps: bool
      Limits: GpuLimits }

    member this.MaxTextureSize = this.Limits.MaxTextureDimension2D

type internal GpuResourceTracker() =
    let mutable count = 0
    let mutable bytes = 0L
    let live = Collections.Generic.Dictionary<string, int>()

    member _.Add(label: string, bytesToAdd: int64) =
        count <- count + 1
        bytes <- bytes + max 0L bytesToAdd

        live[label] <-
            (match live.TryGetValue label with
             | true, value -> value + 1
             | _ -> 1)

    member _.Remove(label: string, bytesToRelease: int64) =
        count <- max 0 (count - 1)
        bytes <- max 0L (bytes - max 0L bytesToRelease)

        match live.TryGetValue label with
        | true, value when value <= 1 -> live.Remove label |> ignore
        | true, value -> live[label] <- value - 1
        | _ -> ()

    member _.Count = count
    member _.Bytes = bytes
    member internal _.Live = live

type GpuBuffer
    internal (api: WebGPU, handle: nativeptr<Buffer>, size: uint64, usage: BufferUsage, release: unit -> unit) =
    let mutable disposed = false

    member _.Handle = handle
    member _.Size = size
    member _.Usage = usage

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull handle) then
                    api.BufferRelease handle

                release ()

type GpuTexture
    internal
    (
        api: WebGPU,
        handle: nativeptr<Texture>,
        view: nativeptr<TextureView>,
        width: int,
        height: int,
        format: TextureFormat,
        usage: TextureUsage,
        bytes: int64,
        release: unit -> unit
    ) =
    let mutable disposed = false

    member _.Handle = handle
    member _.View = view
    member _.Width = width
    member _.Height = height
    member _.Format = format
    member _.Usage = usage
    member _.Bytes = bytes

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull view) then
                    api.TextureViewRelease view

                if not (Native.isNull handle) then
                    api.TextureRelease handle

                release ()


type GpuSampler internal (api: WebGPU, handle: nativeptr<Sampler>, release: unit -> unit) =
    let mutable disposed = false

    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull handle) then
                    api.SamplerRelease handle

                release ()

type GpuShader internal (api: WebGPU, handle: nativeptr<ShaderModule>, release: unit -> unit) =
    let mutable disposed = false

    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull handle) then
                    api.ShaderModuleRelease handle

                release ()

type GpuBindGroupLayout internal (api: WebGPU, handle: nativeptr<BindGroupLayout>, release: unit -> unit) =
    let mutable disposed = false

    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull handle) then
                    api.BindGroupLayoutRelease handle

                release ()

type GpuPipelineLayout internal (api: WebGPU, handle: nativeptr<PipelineLayout>, release: unit -> unit) =
    let mutable disposed = false

    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull handle) then
                    api.PipelineLayoutRelease handle

                release ()

type GpuBindGroup internal (api: WebGPU, handle: nativeptr<BindGroup>, release: unit -> unit) =
    let mutable disposed = false

    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull handle) then
                    api.BindGroupRelease handle

                release ()

type GpuRenderPipeline internal (api: WebGPU, handle: nativeptr<RenderPipeline>, release: unit -> unit) =
    let mutable disposed = false

    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull handle) then
                    api.RenderPipelineRelease handle

                release ()

/// One scene submission: the same encoder the UI uses, the offscreen target and the
/// frame clock. Keeping time explicit makes simulation and rendering separable.
type SceneFrame =
    { Encoder: nativeptr<CommandEncoder>
      Target: GpuTexture
      Width: int
      Height: int
      Timestamp: int64
      Elapsed: TimeSpan }

/// Content rendered into the offscreen scene texture before the Fenix UI composes
/// it as the frame background. The engine implements this; the presenter calls it.
type ISceneRenderer =
    abstract member Render: SceneFrame -> unit
    /// Format of the scene texture the presenter allocates. An sRGB format keeps a
    /// tone-mapped HDR image free of banding in the dark end; the UI samples it
    /// linearly either way, so composition does not change.
    abstract member TargetFormat: TextureFormat
    /// True while the scene animates on its own (a running match, a moving camera).
    /// The presenter then requests the next frame after each present, so the scene
    /// runs at the display rate; false lets an idle scene cost nothing.
    abstract member WantsNextFrame: bool

[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type internal WgpuDevicePoll = delegate of device: nativeint * wait: byte * submission: nativeint -> byte

/// One window surface: native surface handle, chosen configuration and present
/// lifecycle. A GpuDevice can own several surfaces.
type GpuSurface
    internal
    (
        api: WebGPU,
        instance: nativeptr<Instance>,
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
    do tracker.Add("surface", 0L)

    member _.Handle = handle

    /// sRGB surfaces blend in linear light (right for 3D). UI surfaces set
    /// this to false so alpha blends in sRGB space like CSS and design tools.
    member val PreferSrgb = true with get, set

    member _.Format = format
    member _.IsSrgb = isSrgb
    member _.Width = width
    member _.Height = height
    member _.AlphaMode = alphaMode
    member _.PresentMode = presentMode
    member internal _.DeviceHandle = device
    member internal _.Api = api

    member this.Configure(requestedWidth: int, requestedHeight: int) =
        if requestedWidth > 0 && requestedHeight > 0 then
            let mutable capabilities = SurfaceCapabilities()
            api.SurfaceGetCapabilities(handle, adapter, &capabilities)

            try
                let formats =
                    if capabilities.FormatCount = 0un then
                        [||]
                    else
                        Array.init (int capabilities.FormatCount) (fun index ->
                            NativePtr.get capabilities.Formats index)

                let presentModes =
                    if capabilities.PresentModeCount = 0un then
                        [||]
                    else
                        Array.init (int capabilities.PresentModeCount) (fun index ->
                            NativePtr.get capabilities.PresentModes index)

                let alphaModes =
                    if capabilities.AlphaModeCount = 0un then
                        [||]
                    else
                        Array.init (int capabilities.AlphaModeCount) (fun index ->
                            NativePtr.get capabilities.AlphaModes index)

                let preference =
                    let srgb = [ TextureFormat.Bgra8UnormSrgb; TextureFormat.Rgba8UnormSrgb ]
                    let unorm = [ TextureFormat.Bgra8Unorm; TextureFormat.Rgba8Unorm ]
                    if this.PreferSrgb then srgb @ unorm else unorm @ srgb

                let chosenFormat =
                    match
                        preference
                        |> List.tryFind (fun candidate -> formats |> Array.contains candidate)
                    with
                    | Some candidate -> candidate
                    | None when formats.Length > 0 -> formats[0]
                    | None -> invalidOp "The WebGPU surface reports no supported texture formats."

                let chosenPresentMode =
                    if presentModes |> Array.contains PresentMode.Fifo then
                        PresentMode.Fifo
                    elif presentModes.Length > 0 then
                        presentModes[0]
                    else
                        PresentMode.Fifo

                let chosenAlphaMode =
                    if alphaModes |> Array.contains CompositeAlphaMode.Opaque then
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

                isSrgb <-
                    chosenFormat = TextureFormat.Bgra8UnormSrgb
                    || chosenFormat = TextureFormat.Rgba8UnormSrgb

                alphaMode <- chosenAlphaMode
                presentMode <- chosenPresentMode
                width <- requestedWidth
                height <- requestedHeight
            finally
                api.SurfaceCapabilitiesFreeMembers capabilities

    member _.Acquire() =
        let mutable current = SurfaceTexture()
        api.SurfaceGetCurrentTexture(handle, &current)
        struct (current.Status, current.Texture)

    member _.Present() = api.SurfacePresent handle

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull handle) then
                    api.SurfaceRelease handle

                tracker.Remove("surface", 0L)

/// One WebGPU instance, adapter, device and queue. All engine, presentation and
/// UI rendering for an application share this device.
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
    let mutable disposed = false

    member _.Api = api
    member _.Instance = instance
    member _.Adapter = adapter
    member _.DeviceHandle = device
    member _.Queue = queue
    member _.Capabilities = capabilities
    member _.IsLost = fst health.Value
    member _.DeviceLostMessage = snd health.Value
    member _.ResourceCount = tracker.Count
    member _.EstimatedGpuBytes = tracker.Bytes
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
        let handle = GpuDevice.CreateSurface(api, instance, source)
        new GpuSurface(api, instance, adapter, device, handle, tracker)

    member private _.Track (label: string) (bytes: int64) =
        tracker.Add(label, bytes)
        fun () -> tracker.Remove(label, bytes)

    member this.CreateBuffer(usage: BufferUsage, size: uint64, label: string) : GpuBuffer =
        let mutable descriptor = BufferDescriptor()
        descriptor.Usage <- usage
        descriptor.Size <- max 4UL size
        descriptor.MappedAtCreation <- 0u
        let release = this.Track ($"buffer:{label}") (int64 descriptor.Size)

        try
            Native.withUtf8 label (fun labelPtr ->
                descriptor.Label <- labelPtr
                let handle = api.DeviceCreateBuffer(device, &descriptor)
                Native.checkPointer $"buffer '{label}'" handle
                new GpuBuffer(api, handle, descriptor.Size, usage, release))
        with _ ->
            release ()
            reraise ()

    member _.WriteBuffer<'T when 'T: unmanaged>(buffer: GpuBuffer, data: 'T[]) =
        if data.Length > 0 then
            use pinned = fixed data

            api.QueueWriteBuffer(
                queue,
                buffer.Handle,
                0UL,
                NativePtr.toVoidPtr pinned,
                unativeint (sizeof<'T> * data.Length)
            )

    member _.WriteBuffer<'T when 'T: unmanaged>(buffer: GpuBuffer, data: 'T[], offsetBytes: uint64) =
        if data.Length > 0 then
            use pinned = fixed data

            api.QueueWriteBuffer(
                queue,
                buffer.Handle,
                offsetBytes,
                NativePtr.toVoidPtr pinned,
                unativeint (sizeof<'T> * data.Length)
            )

    member private _.TextureBytes(width: int, height: int, format: TextureFormat, sampleCount: int) =
        let bytesPerPixel =
            match format with
            | TextureFormat.R8Unorm -> 1
            | TextureFormat.Rgba16float -> 8
            | TextureFormat.Rgba32float -> 16
            | TextureFormat.Depth16Unorm -> 2
            | _ -> 4

        int64 (max 1 width)
        * int64 (max 1 height)
        * int64 (max 1 sampleCount)
        * int64 bytesPerPixel

    member this.CreateTexture
        (width: int, height: int, format: TextureFormat, usage: TextureUsage, label: string)
        : GpuTexture =
        this.CreateTextureWithSamples(width, height, format, usage, 1, label)

    /// Creates a texture with an explicit sample count. Use 1 for sampled textures
    /// and the MSAA count for render attachments that resolve into a sample-1 target.
    member private this.CreateTextureInternal
        (
            width: int,
            height: int,
            format: TextureFormat,
            usage: TextureUsage,
            sampleCount: int,
            mipLevels: int,
            label: string
        ) : GpuTexture =
        let mutable descriptor = TextureDescriptor()
        descriptor.Usage <- usage
        descriptor.Dimension <- TextureDimension.Dimension2D
        let mutable size = Extent3D()
        size.Width <- uint32 (max 1 width)
        size.Height <- uint32 (max 1 height)
        size.DepthOrArrayLayers <- 1u
        descriptor.Size <- size
        descriptor.Format <- format
        descriptor.MipLevelCount <- uint32 (max 1 mipLevels)
        descriptor.SampleCount <- uint32 (max 1 sampleCount)
        let bytes = this.TextureBytes(width, height, format, sampleCount)
        let release = this.Track ($"texture:{label}") bytes

        try
            Native.withUtf8 label (fun labelPtr ->
                descriptor.Label <- labelPtr
                let handle = api.DeviceCreateTexture(device, &descriptor)
                Native.checkPointer $"texture '{label}'" handle

                try
                    let view = api.TextureCreateView(handle, NativePtr.nullPtr<TextureViewDescriptor>)
                    Native.checkPointer $"texture view '{label}'" view

                    new GpuTexture(api, handle, view, max 1 width, max 1 height, format, usage, bytes, release)
                with _ ->
                    api.TextureRelease handle
                    reraise ())
        with _ ->
            release ()
            reraise ()

    member this.CreateTextureWithSamples
        (width: int, height: int, format: TextureFormat, usage: TextureUsage, sampleCount: int, label: string)
        : GpuTexture =
        this.CreateTextureInternal(width, height, format, usage, sampleCount, 1, label)

    member this.CreateTextureWithMips
        (width: int, height: int, format: TextureFormat, usage: TextureUsage, mipLevels: int, label: string)
        : GpuTexture =
        this.CreateTextureInternal(width, height, format, usage, 1, mipLevels, label)

    member this.WriteTexture
        (texture: GpuTexture, x: int, y: int, width: int, height: int, bytesPerRow: int, data: byte[])
        =
        this.WriteTexture(texture, 0, x, y, width, height, bytesPerRow, data)

    member _.WriteTexture
        (texture: GpuTexture, mipLevel: int, x: int, y: int, width: int, height: int, bytesPerRow: int, data: byte[])
        =
        if width > 0 && height > 0 && data.Length > 0 then
            // WebGPU requires the source row pitch to be a multiple of 256 bytes.
            let alignedBytesPerRow = ((bytesPerRow + 255) / 256) * 256

            let upload =
                if alignedBytesPerRow = bytesPerRow then
                    data
                else
                    let padded = Array.zeroCreate<byte> (alignedBytesPerRow * height)

                    for row in 0 .. height - 1 do
                        Buffer.BlockCopy(data, row * bytesPerRow, padded, row * alignedBytesPerRow, bytesPerRow)

                    padded

            use pinned = fixed upload
            let mutable origin = Origin3D()
            origin.X <- uint32 x
            origin.Y <- uint32 y
            origin.Z <- 0u

            let mutable destination = ImageCopyTexture()
            destination.Texture <- texture.Handle
            destination.MipLevel <- uint32 mipLevel
            destination.Origin <- origin
            destination.Aspect <- TextureAspect.All

            let mutable layout = TextureDataLayout()
            layout.Offset <- 0UL
            layout.BytesPerRow <- uint32 alignedBytesPerRow
            layout.RowsPerImage <- uint32 height

            let mutable extent = Extent3D()
            extent.Width <- uint32 width
            extent.Height <- uint32 height
            extent.DepthOrArrayLayers <- 1u

            api.QueueWriteTexture(
                queue,
                &destination,
                NativePtr.toVoidPtr pinned,
                unativeint upload.Length,
                &layout,
                &extent
            )

    member this.CreateSampler
        (addressModeU: AddressMode, addressModeV: AddressMode, magFilter: FilterMode, minFilter: FilterMode)
        : GpuSampler =
        let release = this.Track "resource" 0L
        let mutable descriptor = SamplerDescriptor()
        descriptor.AddressModeU <- addressModeU
        descriptor.AddressModeV <- addressModeV
        descriptor.AddressModeW <- addressModeU
        descriptor.MagFilter <- magFilter
        descriptor.MinFilter <- minFilter

        descriptor.MipmapFilter <-
            if minFilter = FilterMode.Linear then
                MipmapFilterMode.Linear
            else
                MipmapFilterMode.Nearest

        descriptor.LodMinClamp <- 0f
        descriptor.LodMaxClamp <- 32f
        descriptor.Compare <- CompareFunction.Undefined
        descriptor.MaxAnisotropy <- 8us

        try
            let handle = api.DeviceCreateSampler(device, &descriptor)
            Native.checkPointer "sampler" handle
            new GpuSampler(api, handle, release)
        with _ ->
            release ()
            reraise ()

    member this.CreateSampler() : GpuSampler =
        this.CreateSampler(AddressMode.ClampToEdge, AddressMode.ClampToEdge, FilterMode.Linear, FilterMode.Linear)

    member this.CreateComparisonSampler() : GpuSampler =
        let release = this.Track "resource" 0L
        let mutable descriptor = SamplerDescriptor()
        descriptor.AddressModeU <- AddressMode.ClampToEdge
        descriptor.AddressModeV <- AddressMode.ClampToEdge
        descriptor.AddressModeW <- AddressMode.ClampToEdge
        descriptor.MagFilter <- FilterMode.Linear
        descriptor.MinFilter <- FilterMode.Linear
        descriptor.MipmapFilter <- MipmapFilterMode.Linear
        descriptor.LodMinClamp <- 0f
        descriptor.LodMaxClamp <- 32f
        descriptor.Compare <- CompareFunction.LessEqual
        descriptor.MaxAnisotropy <- 8us

        try
            let handle = api.DeviceCreateSampler(device, &descriptor)
            Native.checkPointer "comparison sampler" handle
            new GpuSampler(api, handle, release)
        with _ ->
            release ()
            reraise ()

    member this.CreateShader(label: string, wgsl: string) : GpuShader =
        let release = this.Track "resource" 0L

        try
            Native.withUtf8 wgsl (fun codePtr ->
                let mutable descriptor = ShaderModuleWGSLDescriptor()
                descriptor.Chain.SType <- SType.ShaderModuleWgslDescriptor
                descriptor.Code <- codePtr
                let chain = Native.stackStruct descriptor

                let mutable moduleDescriptor = ShaderModuleDescriptor()
                moduleDescriptor.NextInChain <- Native.asChain chain

                Native.withUtf8 label (fun labelPtr ->
                    moduleDescriptor.Label <- labelPtr
                    let handle = api.DeviceCreateShaderModule(device, &moduleDescriptor)
                    Native.checkPointer $"shader '{label}'" handle
                    new GpuShader(api, handle, release)))
        with _ ->
            release ()
            reraise ()

    member this.CreateBindGroupLayout(label: string, entries: BindGroupLayoutEntry[]) : GpuBindGroupLayout =
        let release = this.Track "resource" 0L
        use pinnedEntries = fixed entries

        let mutable descriptor = BindGroupLayoutDescriptor()
        descriptor.EntryCount <- unativeint entries.Length
        descriptor.Entries <- pinnedEntries

        try
            Native.withUtf8 label (fun labelPtr ->
                descriptor.Label <- labelPtr
                let handle = api.DeviceCreateBindGroupLayout(device, &descriptor)
                Native.checkPointer $"bind group layout '{label}'" handle
                new GpuBindGroupLayout(api, handle, release))
        with _ ->
            release ()
            reraise ()

    member this.CreatePipelineLayout(label: string, layouts: GpuBindGroupLayout[]) : GpuPipelineLayout =
        let release = this.Track "resource" 0L
        let handles = layouts |> Array.map (fun layout -> layout.Handle)
        use pinnedHandles = fixed handles

        let mutable descriptor = PipelineLayoutDescriptor()
        descriptor.BindGroupLayoutCount <- unativeint handles.Length
        descriptor.BindGroupLayouts <- NativePtr.ofNativeInt (NativePtr.toNativeInt pinnedHandles)

        try
            Native.withUtf8 label (fun labelPtr ->
                descriptor.Label <- labelPtr
                let handle = api.DeviceCreatePipelineLayout(device, &descriptor)
                Native.checkPointer $"pipeline layout '{label}'" handle
                new GpuPipelineLayout(api, handle, release))
        with _ ->
            release ()
            reraise ()

    member this.CreateBindGroup(label: string, layout: GpuBindGroupLayout, entries: BindGroupEntry[]) : GpuBindGroup =
        let release = this.Track "resource" 0L
        use pinnedEntries = fixed entries

        let mutable descriptor = BindGroupDescriptor()
        descriptor.Layout <- layout.Handle
        descriptor.EntryCount <- unativeint entries.Length
        descriptor.Entries <- pinnedEntries

        try
            Native.withUtf8 label (fun labelPtr ->
                descriptor.Label <- labelPtr
                let handle = api.DeviceCreateBindGroup(device, &descriptor)
                Native.checkPointer $"bind group '{label}'" handle
                new GpuBindGroup(api, handle, release))
        with _ ->
            release ()
            reraise ()

    member this.CreateRenderPipeline(label: string, descriptor: RenderPipelineDescriptor) : GpuRenderPipeline =
        let release = this.Track "resource" 0L
        let mutable descriptor = descriptor

        try
            Native.withUtf8 label (fun labelPtr ->
                descriptor.Label <- labelPtr
                let handle = api.DeviceCreateRenderPipeline(device, &descriptor)
                Native.checkPointer $"render pipeline '{label}'" handle
                new GpuRenderPipeline(api, handle, release))
        with _ ->
            release ()
            reraise ()

    /// Copies a texture into CPU memory. Intended for tests, screenshots and tooling,
    /// never for the interactive frame path.
    member this.ReadTexture(texture: GpuTexture, bytesPerRow: int) : byte[] =
        // WebGPU requires the source row pitch to be a multiple of 256 bytes.
        let alignedBytesPerRow = ((bytesPerRow + 255) / 256) * 256
        let size = uint64 (alignedBytesPerRow * texture.Height)

        use staging =
            this.CreateBuffer(BufferUsage.MapRead ||| BufferUsage.CopyDst, size, "readback")

        let mutable encoderDescriptor = CommandEncoderDescriptor()
        let encoder = api.DeviceCreateCommandEncoder(device, &encoderDescriptor)
        Native.checkPointer "command encoder" encoder

        try
            let mutable origin = Origin3D()
            origin.X <- 0u
            origin.Y <- 0u
            origin.Z <- 0u

            let mutable source = ImageCopyTexture()
            source.Texture <- texture.Handle
            source.MipLevel <- 0u
            source.Origin <- origin
            source.Aspect <- TextureAspect.All

            let mutable layout = TextureDataLayout()
            layout.Offset <- 0UL
            layout.BytesPerRow <- uint32 alignedBytesPerRow
            layout.RowsPerImage <- uint32 texture.Height

            let mutable destination = ImageCopyBuffer()
            destination.Buffer <- staging.Handle
            destination.Layout <- layout

            let mutable extent = Extent3D()
            extent.Width <- uint32 texture.Width
            extent.Height <- uint32 texture.Height
            extent.DepthOrArrayLayers <- 1u

            api.CommandEncoderCopyTextureToBuffer(encoder, &source, &destination, &extent)

            let mutable commands =
                api.CommandEncoderFinish(encoder, NativePtr.nullPtr<CommandBufferDescriptor>)

            Native.checkPointer "command buffer" commands
            api.QueueSubmit(queue, 1un, &&commands)
            api.CommandBufferRelease commands
        finally
            api.CommandEncoderRelease encoder

        let mutable mapped = false
        let mutable mapStatus = BufferMapAsyncStatus.Unknown

        let callback =
            BufferMapCallback(fun status _ ->
                mapStatus <- status
                mapped <- true)

        use callbackPtr = PfnBufferMapCallback.From(callback)
        api.BufferMapAsync(staging.Handle, MapMode.Read, 0un, unativeint size, callbackPtr, Native.nullVoid)

        let mutable spins = 0

        while not mapped && spins < 10_000 do
            this.Poll(true)
            Thread.Sleep 1
            spins <- spins + 1

        if not mapped then
            invalidOp "Timed out waiting for WebGPU texture readback."

        if mapStatus <> BufferMapAsyncStatus.Success then
            invalidOp $"WebGPU texture readback failed: {mapStatus}."

        try
            let pointer = api.BufferGetConstMappedRange(staging.Handle, 0un, unativeint size)

            let address = NativePtr.toNativeInt (NativePtr.ofVoidPtr<byte> pointer)

            if address = 0n then
                invalidOp "WebGPU returned an empty mapped range."

            let bytes = Array.zeroCreate<byte> (int size)
            Marshal.Copy(address, bytes, 0, bytes.Length)

            if alignedBytesPerRow = bytesPerRow then
                bytes
            else
                let packed = Array.zeroCreate<byte> (bytesPerRow * texture.Height)

                for row in 0 .. texture.Height - 1 do
                    Buffer.BlockCopy(bytes, row * alignedBytesPerRow, packed, row * bytesPerRow, bytesPerRow)

                packed
        finally
            api.BufferUnmap staging.Handle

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
               Path.Combine(AppContext.BaseDirectory, "runtimes", "linux-x64", "native", fileName) |]

        candidates
        |> Array.tryFind File.Exists
        |> Option.defaultWith (fun () ->
            if OperatingSystem.IsAndroid() then
                fileName
            else
                let searched = String.Join("\n", candidates)

                invalidOp
                    $"The WebGPU native runtime was not found. Looked in:\n{searched}\nBuild the application with Silk.NET.WebGPU.Native.Wgpu referenced.")

    static member private CreateSurface(api: WebGPU, instance: nativeptr<Instance>, source: SurfaceSource) =
        let mutable descriptor = SurfaceDescriptor()
        let mutable chainAddress = 0n

        let chain (value: obj) (size: int) =
            chainAddress <- Marshal.AllocHGlobal size
            Marshal.StructureToPtr(value, chainAddress, false)
            NativePtr.ofNativeInt<ChainedStruct> chainAddress

        try
            match source with
            | Wayland(display, surface) ->
                let mutable chainValue = SurfaceDescriptorFromWaylandSurface()
                chainValue.Chain.SType <- SType.SurfaceDescriptorFromWaylandSurface
                chainValue.Display <- NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> display)
                chainValue.Surface <- NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> surface)
                descriptor.NextInChain <- chain chainValue (sizeof<SurfaceDescriptorFromWaylandSurface>)
            | Xlib(display, window) ->
                let mutable chainValue = SurfaceDescriptorFromXlibWindow()
                chainValue.Chain.SType <- SType.SurfaceDescriptorFromXlibWindow
                chainValue.Display <- NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> display)
                chainValue.Window <- window
                descriptor.NextInChain <- chain chainValue (sizeof<SurfaceDescriptorFromXlibWindow>)
            | Win32(hwnd, hinstance) ->
                let mutable chainValue = SurfaceDescriptorFromWindowsHWND()
                chainValue.Chain.SType <- SType.SurfaceDescriptorFromWindowsHwnd
                chainValue.Hwnd <- NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> hwnd)
                chainValue.Hinstance <- NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> hinstance)
                descriptor.NextInChain <- chain chainValue (sizeof<SurfaceDescriptorFromWindowsHWND>)
            | Metal layer ->
                let mutable chainValue = SurfaceDescriptorFromMetalLayer()
                chainValue.Chain.SType <- SType.SurfaceDescriptorFromMetalLayer
                chainValue.Layer <- NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> layer)
                descriptor.NextInChain <- chain chainValue (sizeof<SurfaceDescriptorFromMetalLayer>)
            | AndroidNativeWindow window ->
                let mutable chainValue = SurfaceDescriptorFromAndroidNativeWindow()
                chainValue.Chain.SType <- SType.SurfaceDescriptorFromAndroidNativeWindow
                chainValue.Window <- NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> window)
                descriptor.NextInChain <- chain chainValue (sizeof<SurfaceDescriptorFromAndroidNativeWindow>)

            let surface = api.InstanceCreateSurface(instance, &descriptor)
            Native.checkPointer "window surface" surface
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
          Timestamps = features |> List.contains "TimestampQuery"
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
              MaxSampledTexturesPerShaderStage = int limits.MaxSampledTexturesPerShaderStage
              MaxSamplersPerShaderStage = int limits.MaxSamplersPerShaderStage } }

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
                invalidOp
                    $"FENIX_GPU_ADAPTER='{other}' is not a backend name. Use vulkan, d3d12, metal, opengl, webgpu or null."

    static member private CreateWithSurfaceSource
        (surfaceSource: SurfaceSource option)
        : GpuDevice * nativeptr<Surface> option =
        let libraryPath = GpuDevice.NativeLibraryPath()
        Logger.info LogArea.Render (obj ()) $"Loading WebGPU native runtime: {libraryPath}"
        let nativeContext = new DefaultNativeContext(libraryPath)
        let api = new WebGPU(nativeContext)

        let mutable instanceDescriptor = InstanceDescriptor()
        let instance = api.CreateInstance(&instanceDescriptor)
        Native.checkPointer "WebGPU instance" instance

        let surfaceHandle =
            surfaceSource
            |> Option.map (fun source -> GpuDevice.CreateSurface(api, instance, source))

        let backend = GpuDevice.BackendFromEnvironment()
        let allowFallback = Environment.GetEnvironmentVariable("FENIX_GPU_FALLBACK") = "1"

        let makeOptions preference forceFallback =
            let mutable options = RequestAdapterOptions()

            options.CompatibleSurface <-
                (match surfaceHandle with
                 | Some handle -> handle
                 | None -> NativePtr.nullPtr<Surface>)

            options.PowerPreference <- preference
            options.BackendType <- defaultArg backend BackendType.Undefined
            options.ForceFallbackAdapter <- Silk.NET.Core.Bool32(if forceFallback then 1u else 0u)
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
            surfaceHandle
            |> Option.iter (fun handle ->
                api.SurfaceRelease handle
                ())

            let hint =
                if allowFallback then
                    ""
                else
                    " Set FENIX_GPU_FALLBACK=1 to allow a fallback adapter."

            failwithf $"WebGPU could not provide an adapter.%s{hint} Last adapter error: {adapterError}"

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

        api.AdapterRequestDevice(adapterPointer, &descriptor, deviceCallbackPtr, Native.nullVoid)

        if Native.isNull devicePointer then
            surfaceHandle
            |> Option.iter (fun handle ->
                api.SurfaceRelease handle
                ())

            failwithf $"WebGPU device request failed: %s{deviceError}"

        let queue = api.DeviceGetQueue(devicePointer)
        Native.checkPointer "WebGPU queue" queue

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
            failwith "The WebGPU native runtime does not export wgpuDevicePoll."

        let devicePoll = Marshal.GetDelegateForFunctionPointer<WgpuDevicePoll>(pollAddress)

        let poll wait =
            devicePoll.Invoke(NativePtr.toNativeInt devicePointer, (if wait then 1uy else 0uy), 0n)
            |> ignore

        let capabilities = GpuDevice.ReadCapabilities api adapterPointer

        let context =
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

        Logger.info
            LogArea.Render
            (obj ())
            $"WebGPU limits: max texture {capabilities.Limits.MaxTextureDimension2D}, max buffer {capabilities.Limits.MaxBufferSize}, timestamps {capabilities.Timestamps}"

        context, surfaceHandle

    /// Creates a device without a window surface. Tests and offscreen tools use this.
    static member Create() : GpuDevice =
        fst (GpuDevice.CreateWithSurfaceSource None)

    /// Creates a device and its first surface in one step.
    static member CreateWithSurface(source: SurfaceSource) : GpuDevice * GpuSurface =
        let device, surface = GpuDevice.CreateWithSurfaceSource(Some source)
        let handle = surface.Value

        let value =
            new GpuSurface(device.Api, device.Instance, device.Adapter, device.DeviceHandle, handle, device.Tracker)

        device, value

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                api.DeviceRelease device
                api.AdapterRelease adapter
                api.InstanceRelease instance
                deviceLostCallback.Dispose()
                errorCallback.Dispose()
                nativeContext.Dispose()

    // The callbacks must stay reachable for the device lifetime.
    member internal _.ErrorCallback = errorCallback
    member internal _.DeviceLostCallback = deviceLostCallback

/// One acquired frame: encoder, surface texture and color view. The presenter
/// owns at most one frame at a time and must dispose it after submit.
type GpuFrame
    internal
    (
        device: GpuDevice,
        surface: GpuSurface,
        encoder: nativeptr<CommandEncoder>,
        texture: nativeptr<Texture>,
        view: nativeptr<TextureView>,
        width: int,
        height: int,
        timestamp: int64,
        elapsed: TimeSpan
    ) =
    let mutable commandEncoder = encoder
    let mutable disposed = false
    let mutable submitted = false

    member _.Device = device
    member _.Surface = surface
    member _.Encoder = commandEncoder
    member _.ColorView = view
    member _.Width = width
    member _.Height = height
    member _.Timestamp = timestamp
    member _.Elapsed = elapsed
    member _.IsSubmitted = submitted

    member _.Submit() =
        if submitted then
            true
        elif Native.isNull commandEncoder then
            false
        else
            let mutable commands =
                device.Api.CommandEncoderFinish(commandEncoder, NativePtr.nullPtr<CommandBufferDescriptor>)

            if Native.isNull commands then
                false
            else
                try
                    device.Api.QueueSubmit(device.Queue, 1un, &&commands)
                    device.Poll false
                    surface.Present()
                    submitted <- true
                    true
                finally
                    device.Api.CommandBufferRelease commands
                    device.Api.CommandEncoderRelease commandEncoder
                    commandEncoder <- NativePtr.nullPtr<CommandEncoder>

    static member Begin(device: GpuDevice, surface: GpuSurface, timestamp: int64, elapsed: TimeSpan) : GpuFrame option =
        if device.IsLost then
            invalidOp $"WebGPU device is lost: {device.DeviceLostMessage}"

        match surface.Acquire() with
        | struct (SurfaceGetCurrentTextureStatus.Success, texture) when not (Native.isNull texture) ->
            let mutable descriptor = CommandEncoderDescriptor()

            let encoder =
                device.Api.DeviceCreateCommandEncoder(device.DeviceHandle, &descriptor)

            if Native.isNull encoder then
                device.Api.TextureRelease texture
                None
            else
                let view =
                    device.Api.TextureCreateView(texture, NativePtr.nullPtr<TextureViewDescriptor>)

                if Native.isNull view then
                    device.Api.CommandEncoderRelease encoder
                    device.Api.TextureRelease texture
                    None
                else
                    Some(
                        new GpuFrame(
                            device,
                            surface,
                            encoder,
                            texture,
                            view,
                            surface.Width,
                            surface.Height,
                            timestamp,
                            elapsed
                        )
                    )
        | struct (SurfaceGetCurrentTextureStatus.Outdated, texture)
        | struct (SurfaceGetCurrentTextureStatus.Lost, texture) ->
            if not (Native.isNull texture) then
                device.Api.TextureRelease texture

            Logger.debug LogArea.Render (obj ()) "WebGPU surface was outdated or lost; reconfiguring."

            if surface.Width > 0 && surface.Height > 0 then
                surface.Configure(surface.Width, surface.Height)

            None
        | struct (_, texture) ->
            if not (Native.isNull texture) then
                device.Api.TextureRelease texture

            None

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                if not (Native.isNull view) then
                    device.Api.TextureViewRelease view

                if not (Native.isNull texture) then
                    device.Api.TextureRelease texture

                if not (Native.isNull commandEncoder) then
                    device.Api.CommandEncoderRelease commandEncoder
                    commandEncoder <- NativePtr.nullPtr<CommandEncoder>
