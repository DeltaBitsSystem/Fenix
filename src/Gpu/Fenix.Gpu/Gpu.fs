#nowarn "9" "51" "3391"

namespace Fenix.Gpu

open System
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

type GpuBuffer internal (api: WebGPU, handle: nativeptr<Buffer>, size: uint64, usage: BufferUsage) =
    member _.Handle = handle
    member _.Size = size
    member _.Usage = usage

    interface IDisposable with
        member _.Dispose() =
            if not (Native.isNull handle) then
                api.BufferRelease handle

type GpuTexture
    internal
    (
        api: WebGPU,
        handle: nativeptr<Texture>,
        view: nativeptr<TextureView>,
        width: int,
        height: int,
        format: TextureFormat,
        usage: TextureUsage
    ) =
    member _.Handle = handle
    member _.View = view
    member _.Width = width
    member _.Height = height
    member _.Format = format
    member _.Usage = usage

    interface IDisposable with
        member _.Dispose() =
            if not (Native.isNull view) then
                api.TextureViewRelease view

            if not (Native.isNull handle) then
                api.TextureRelease handle

type GpuSampler internal (api: WebGPU, handle: nativeptr<Sampler>) =
    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not (Native.isNull handle) then
                api.SamplerRelease handle

type GpuShader internal (api: WebGPU, handle: nativeptr<ShaderModule>) =
    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not (Native.isNull handle) then
                api.ShaderModuleRelease handle

type GpuBindGroupLayout internal (api: WebGPU, handle: nativeptr<BindGroupLayout>) =
    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not (Native.isNull handle) then
                api.BindGroupLayoutRelease handle

type GpuPipelineLayout internal (api: WebGPU, handle: nativeptr<PipelineLayout>) =
    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not (Native.isNull handle) then
                api.PipelineLayoutRelease handle

type GpuBindGroup internal (api: WebGPU, handle: nativeptr<BindGroup>) =
    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not (Native.isNull handle) then
                api.BindGroupRelease handle

type GpuRenderPipeline internal (api: WebGPU, handle: nativeptr<RenderPipeline>) =
    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not (Native.isNull handle) then
                api.RenderPipelineRelease handle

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

[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type internal WgpuDevicePoll = delegate of device: nativeint * wait: byte * submission: nativeint -> byte

/// One WebGPU instance, adapter, device and queue, optionally bound to a window surface.
/// All engine, presentation and UI rendering share this single context.
type GpuContext
    private
    (
        api: WebGPU,
        nativeContext: DefaultNativeContext,
        instance: nativeptr<Instance>,
        surface: nativeptr<Surface> option,
        adapter: nativeptr<Adapter>,
        device: nativeptr<Device>,
        queue: nativeptr<Queue>,
        poll: bool -> unit,
        errorCallback: PfnErrorCallback
    ) =

    let mutable disposed = false
    let mutable surfaceFormat = TextureFormat.Undefined
    let mutable surfaceIsSrgb = false

    member _.Api = api
    member _.Instance = instance
    member _.Surface = surface
    member _.Adapter = adapter
    member _.Device = device
    member _.Queue = queue
    member _.SurfaceFormat = surfaceFormat
    member _.SurfaceIsSrgb = surfaceIsSrgb

    member _.Poll(wait: bool) = poll wait

    member this.ConfigureSurface(width: int, height: int) =
        match surface with
        | None -> invalidOp "This GpuContext has no window surface."
        | Some handle when width <= 0 || height <= 0 -> ()
        | Some handle ->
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

                let chosenFormat =
                    if formats |> Array.contains TextureFormat.Bgra8Unorm then
                        TextureFormat.Bgra8Unorm
                    elif formats |> Array.contains TextureFormat.Rgba8Unorm then
                        TextureFormat.Rgba8Unorm
                    elif formats |> Array.contains TextureFormat.Bgra8UnormSrgb then
                        TextureFormat.Bgra8UnormSrgb
                    elif formats |> Array.contains TextureFormat.Rgba8UnormSrgb then
                        TextureFormat.Rgba8UnormSrgb
                    elif formats.Length > 0 then
                        formats[0]
                    else
                        invalidOp "The WebGPU surface reports no supported texture formats."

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
                configuration.Width <- uint32 width
                configuration.Height <- uint32 height
                configuration.PresentMode <- chosenPresentMode

                api.SurfaceConfigure(handle, &configuration)
                surfaceFormat <- chosenFormat

                surfaceIsSrgb <-
                    chosenFormat = TextureFormat.Bgra8UnormSrgb
                    || chosenFormat = TextureFormat.Rgba8UnormSrgb
            finally
                api.SurfaceCapabilitiesFreeMembers capabilities

    member _.AcquireSurfaceTexture() =
        match surface with
        | None -> invalidOp "This GpuContext has no window surface."
        | Some handle ->
            let mutable current = SurfaceTexture()
            api.SurfaceGetCurrentTexture(handle, &current)
            current

    member _.PresentSurface() =
        surface |> Option.iter (fun handle -> api.SurfacePresent handle)

    member _.CreateBuffer(usage: BufferUsage, size: uint64, label: string) : GpuBuffer =
        let mutable descriptor = BufferDescriptor()
        descriptor.Usage <- usage
        descriptor.Size <- max 4UL size
        descriptor.MappedAtCreation <- 0u

        Native.withUtf8 label (fun labelPtr ->
            descriptor.Label <- labelPtr
            let handle = api.DeviceCreateBuffer(device, &descriptor)
            Native.checkPointer $"buffer '{label}'" handle
            new GpuBuffer(api, handle, descriptor.Size, usage))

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

    member this.CreateTexture
        (
            width: int,
            height: int,
            format: TextureFormat,
            usage: TextureUsage,
            label: string
        ) : GpuTexture =
        this.CreateTextureWithSamples(width, height, format, usage, 1, label)

    /// Creates a texture with an explicit sample count. Use 1 for sampled textures
    /// and the MSAA count for render attachments that resolve into a sample-1 target.
    member _.CreateTextureWithSamples
        (
            width: int,
            height: int,
            format: TextureFormat,
            usage: TextureUsage,
            sampleCount: int,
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
        descriptor.MipLevelCount <- 1u
        descriptor.SampleCount <- uint32 (max 1 sampleCount)

        Native.withUtf8 label (fun labelPtr ->
            descriptor.Label <- labelPtr
            let handle = api.DeviceCreateTexture(device, &descriptor)
            Native.checkPointer $"texture '{label}'" handle

            try
                let view = api.TextureCreateView(handle, NativePtr.nullPtr<TextureViewDescriptor>)
                Native.checkPointer $"texture view '{label}'" view
                new GpuTexture(api, handle, view, max 1 width, max 1 height, format, usage)
            with _ ->
                api.TextureRelease handle
                reraise ())

    member _.WriteTexture
        (
            texture: GpuTexture,
            x: int,
            y: int,
            width: int,
            height: int,
            bytesPerRow: int,
            data: byte[]
        ) =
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
            destination.MipLevel <- 0u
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

    member _.CreateSampler() : GpuSampler =
        let mutable descriptor = SamplerDescriptor()
        descriptor.AddressModeU <- AddressMode.ClampToEdge
        descriptor.AddressModeV <- AddressMode.ClampToEdge
        descriptor.AddressModeW <- AddressMode.ClampToEdge
        descriptor.MagFilter <- FilterMode.Linear
        descriptor.MinFilter <- FilterMode.Linear
        descriptor.MipmapFilter <- MipmapFilterMode.Linear
        descriptor.LodMinClamp <- 0f
        descriptor.LodMaxClamp <- 32f
        descriptor.Compare <- CompareFunction.Undefined
        descriptor.MaxAnisotropy <- 1us

        let handle = api.DeviceCreateSampler(device, &descriptor)
        Native.checkPointer "sampler" handle
        new GpuSampler(api, handle)

    member _.CreateShader(label: string, wgsl: string) : GpuShader =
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
                new GpuShader(api, handle)))

    member _.CreateBindGroupLayout(label: string, entries: BindGroupLayoutEntry[]) : GpuBindGroupLayout =
        use pinnedEntries = fixed entries

        let mutable descriptor = BindGroupLayoutDescriptor()
        descriptor.EntryCount <- unativeint entries.Length
        descriptor.Entries <- pinnedEntries

        Native.withUtf8 label (fun labelPtr ->
            descriptor.Label <- labelPtr
            let handle = api.DeviceCreateBindGroupLayout(device, &descriptor)
            Native.checkPointer $"bind group layout '{label}'" handle
            new GpuBindGroupLayout(api, handle))

    member _.CreatePipelineLayout(label: string, layouts: GpuBindGroupLayout[]) : GpuPipelineLayout =
        let handles = layouts |> Array.map (fun layout -> layout.Handle)
        use pinnedHandles = fixed handles

        let mutable descriptor = PipelineLayoutDescriptor()
        descriptor.BindGroupLayoutCount <- unativeint handles.Length
        descriptor.BindGroupLayouts <- NativePtr.ofNativeInt (NativePtr.toNativeInt pinnedHandles)

        Native.withUtf8 label (fun labelPtr ->
            descriptor.Label <- labelPtr
            let handle = api.DeviceCreatePipelineLayout(device, &descriptor)
            Native.checkPointer $"pipeline layout '{label}'" handle
            new GpuPipelineLayout(api, handle))

    member _.CreateBindGroup(label: string, layout: GpuBindGroupLayout, entries: BindGroupEntry[]) : GpuBindGroup =
        use pinnedEntries = fixed entries

        let mutable descriptor = BindGroupDescriptor()
        descriptor.Layout <- layout.Handle
        descriptor.EntryCount <- unativeint entries.Length
        descriptor.Entries <- pinnedEntries

        Native.withUtf8 label (fun labelPtr ->
            descriptor.Label <- labelPtr
            let handle = api.DeviceCreateBindGroup(device, &descriptor)
            Native.checkPointer $"bind group '{label}'" handle
            new GpuBindGroup(api, handle))

    member _.CreateRenderPipeline(label: string, descriptor: RenderPipelineDescriptor) : GpuRenderPipeline =
        let mutable descriptor = descriptor

        Native.withUtf8 label (fun labelPtr ->
            descriptor.Label <- labelPtr
            let handle = api.DeviceCreateRenderPipeline(device, &descriptor)
            Native.checkPointer $"render pipeline '{label}'" handle
            new GpuRenderPipeline(api, handle))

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

            let surface = api.InstanceCreateSurface(instance, &descriptor)
            Native.checkPointer "window surface" surface
            surface
        finally
            if chainAddress <> 0n then
                Marshal.FreeHGlobal chainAddress

    static member Create(surfaceSource: SurfaceSource option) : GpuContext =
        let libraryPath = GpuContext.NativeLibraryPath()
        Logger.info LogArea.Render (obj ()) $"Loading WebGPU native runtime: {libraryPath}"
        let nativeContext = new DefaultNativeContext(libraryPath)
        let api = new WebGPU(nativeContext)

        let mutable instanceDescriptor = InstanceDescriptor()
        let instance = api.CreateInstance(&instanceDescriptor)
        Native.checkPointer "WebGPU instance" instance

        let surface =
            surfaceSource
            |> Option.map (fun source -> GpuContext.CreateSurface(api, instance, source))

        let mutable adapterPointer = NativePtr.nullPtr<Adapter>
        let mutable adapterError = ""

        let adapterCallback =
            RequestAdapterCallback(fun status value message _ ->
                if status = RequestAdapterStatus.Success then
                    adapterPointer <- value
                else
                    adapterError <- Native.stringFromUtf8 message)

        use adapterCallbackPtr = PfnRequestAdapterCallback.From(adapterCallback)
        let mutable options = RequestAdapterOptions()
        options.PowerPreference <- PowerPreference.HighPerformance
        surface |> Option.iter (fun handle -> options.CompatibleSurface <- handle)
        api.InstanceRequestAdapter(instance, &options, adapterCallbackPtr, Native.nullVoid)
        Native.checkPointer $"surface-compatible adapter ({adapterError})" adapterPointer

        if adapterError <> "" then
            failwithf "WebGPU adapter request failed: %s" adapterError

        let mutable devicePointer = NativePtr.nullPtr<Device>
        let mutable deviceError = ""

        let deviceCallback =
            RequestDeviceCallback(fun status value message _ ->
                if status = RequestDeviceStatus.Success then
                    devicePointer <- value
                else
                    deviceError <- Native.stringFromUtf8 message)

        use deviceCallbackPtr = PfnRequestDeviceCallback.From(deviceCallback)

        api.AdapterRequestDevice(
            adapterPointer,
            NativePtr.nullPtr<DeviceDescriptor>,
            deviceCallbackPtr,
            Native.nullVoid
        )

        Native.checkPointer $"WebGPU device ({deviceError})" devicePointer

        if deviceError <> "" then
            failwithf "WebGPU device request failed: %s" deviceError

        let queue = api.DeviceGetQueue(devicePointer)
        Native.checkPointer "WebGPU queue" queue

        let errorCallback =
            PfnErrorCallback.From(
                ErrorCallback(fun errorType message _ ->
                    let text = Native.stringFromUtf8 message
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

        let context =
            new GpuContext(
                api,
                nativeContext,
                instance,
                surface,
                adapterPointer,
                devicePointer,
                queue,
                poll,
                errorCallback
            )

        let mutable properties = AdapterProperties()
        api.AdapterGetProperties(adapterPointer, &properties)
        let name = Native.stringFromUtf8 properties.Name
        let backend = properties.BackendType
        Logger.info LogArea.Render (obj ()) $"WebGPU adapter: {name} ({backend})"
        context

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                surface |> Option.iter (fun handle -> api.SurfaceRelease handle)
                api.DeviceRelease device
                api.AdapterRelease adapter
                api.InstanceRelease instance
                nativeContext.Dispose()
