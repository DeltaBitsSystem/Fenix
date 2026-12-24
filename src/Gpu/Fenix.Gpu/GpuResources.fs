#nowarn "9"

namespace Fenix.Gpu

open System
open System.Collections.Generic
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

/// Counts live GPU objects and their estimated bytes, per label. Thread-safe: resources may be
/// released from a different thread than the one that created them.
type internal GpuResourceTracker() =
    let gate = obj ()
    let mutable count = 0
    let mutable bytes = 0L
    let live = Dictionary<string, int>()

    member _.Add(label: string, bytesToAdd: int64) =
        lock gate (fun () ->
            count <- count + 1
            bytes <- bytes + max 0L bytesToAdd

            live[label] <-
                match live.TryGetValue label with
                | true, value -> value + 1
                | _ -> 1)

    member _.Remove(label: string, bytesToRelease: int64) =
        lock gate (fun () ->
            count <- max 0 (count - 1)
            bytes <- max 0L (bytes - max 0L bytesToRelease)

            match live.TryGetValue label with
            | true, value when value <= 1 -> live.Remove label |> ignore
            | true, value -> live[label] <- value - 1
            | _ -> ())

    member _.Count = count
    member _.Bytes = bytes

    member _.Live() =
        lock gate (fun () -> live |> Seq.map (fun pair -> pair.Key, pair.Value) |> List.ofSeq)

/// Base of every tracked WebGPU object. Disposal releases the native handle once and untracks it.
[<AbstractClass>]
type GpuResource internal (label: string, tracker: GpuResourceTracker, trackKey: string, bytes: int64) =
    let mutable disposed = false
    do tracker.Add(trackKey, bytes)

    member _.Label = label
    member _.Bytes = bytes
    member _.IsDisposed = disposed
    abstract member ReleaseNative: unit -> unit

    member internal this.ThrowIfDisposed() =
        if disposed then
            raise (ObjectDisposedException(this.GetType().Name, label))

    interface IDisposable with
        member this.Dispose() =
            if not disposed then
                disposed <- true
                this.ReleaseNative()
                tracker.Remove(trackKey, bytes)

[<Sealed>]
type GpuBuffer
    internal
    (
        api: WebGPU,
        queue: nativeptr<Queue>,
        handle: nativeptr<Buffer>,
        label: string,
        size: uint64,
        usage: BufferUsage,
        tracker
    ) =
    inherit GpuResource(label, tracker, "buffer:" + label, int64 size)

    member _.Handle = handle
    member _.Size = size
    member _.Usage = usage

    /// Writes `data` at `offsetBytes` through the queue. WebGPU requires 4-byte aligned offsets
    /// and sizes; out-of-range writes are rejected before they reach the driver.
    member this.Write<'T when 'T: unmanaged>(data: ReadOnlySpan<'T>, offsetBytes: uint64) =
        this.ThrowIfDisposed()
        let byteCount = uint64 data.Length * uint64 sizeof<'T>

        if offsetBytes % 4UL <> 0UL || byteCount % 4UL <> 0UL then
            invalidArg
                (nameof data)
                $"Buffer '{label}' writes need 4-byte aligned offset and size, got {offsetBytes} and {byteCount}."

        if offsetBytes + byteCount > size then
            invalidArg
                (nameof data)
                $"Writing {byteCount} bytes at {offsetBytes} exceeds buffer '{label}' of {size} bytes."

        if byteCount > 0UL then
            use pinned = fixed data

            api.QueueWriteBuffer(queue, handle, offsetBytes, NativePtr.toVoidPtr pinned, unativeint byteCount)

    member this.Write<'T when 'T: unmanaged>(data: ReadOnlySpan<'T>) = this.Write(data, 0UL)

    override _.ReleaseNative() =
        if not (Native.isNull handle) then
            api.BufferRelease handle

[<Sealed>]
type GpuTextureView internal (api: WebGPU, handle: nativeptr<TextureView>, label: string, tracker) =
    inherit GpuResource(label, tracker, "view:" + label, 0L)

    member _.Handle = handle

    override _.ReleaseNative() =
        if not (Native.isNull handle) then
            api.TextureViewRelease handle

[<Sealed>]
type GpuTexture
    internal
    (
        api: WebGPU,
        queue: nativeptr<Queue>,
        handle: nativeptr<Texture>,
        view: nativeptr<TextureView>,
        spec: TextureSpec,
        bytes: int64,
        tracker
    ) =
    inherit GpuResource(spec.Label, tracker, "texture:" + spec.Label, bytes)

    member _.Handle = handle
    /// Default view: every mip and layer (a 2D array view when `Layers > 1`).
    member _.View = view
    member _.Spec = spec
    member _.Width = spec.Width
    member _.Height = spec.Height
    member _.Format = spec.Format
    member _.Usage = spec.Usage
    member _.Layers = spec.Layers
    member _.MipLevels = spec.MipLevels
    member _.Samples = spec.Samples

    /// Uploads tightly packed texel rows into `region`. `bytesPerRow` is the source pitch, of a row of
    /// blocks when the format is compressed; a compressed region starts on a block.
    member this.Write(region: TextureRegion, bytesPerRow: int, data: ReadOnlySpan<byte>) =
        this.ThrowIfDisposed()

        if region.Width > 0 && region.Height > 0 && region.Layers > 0 && data.Length > 0 then
            let side = TextureFormats.blockSize spec.Format
            let blockRows = TextureFormats.blocks spec.Format region.Height
            let required = int64 bytesPerRow * int64 blockRows * int64 region.Layers

            if int64 data.Length < required then
                invalidArg
                    (nameof data)
                    $"Texture '{spec.Label}' upload needs {required} bytes for the region, got {data.Length}."

            if region.MipLevel < 0 || region.MipLevel >= spec.MipLevels then
                invalidArg (nameof region) $"Texture '{spec.Label}' has no mip level {region.MipLevel}."

            if region.Layer < 0 || region.Layer + region.Layers > spec.Layers then
                invalidArg (nameof region) $"Texture '{spec.Label}' has {spec.Layers} layers."

            use pinned = fixed data
            let mutable destination = ImageCopyTexture()
            destination.Texture <- handle
            destination.MipLevel <- uint32 region.MipLevel
            destination.Origin <- Origin3D(uint32 region.X, uint32 region.Y, uint32 region.Layer)
            destination.Aspect <- TextureAspect.All
            let mutable layout = TextureDataLayout()
            layout.Offset <- 0UL
            layout.BytesPerRow <- uint32 bytesPerRow
            layout.RowsPerImage <- uint32 blockRows

            let mutable extent =
                // The last mips of a compressed texture still occupy a whole block.
                Extent3D(
                    uint32 (TextureFormats.blocks spec.Format region.Width * side),
                    uint32 (blockRows * side),
                    uint32 region.Layers
                )

            api.QueueWriteTexture(
                queue,
                &destination,
                NativePtr.toVoidPtr pinned,
                unativeint required,
                &layout,
                &extent
            )

    /// Uploads a whole mip level of layer 0, rows tightly packed.
    member this.WriteMip(level: int, data: ReadOnlySpan<byte>) =
        let region = TextureRegion.mip level spec.Width spec.Height
        this.Write(region, TextureFormats.bytesPerRow spec.Format region.Width, data)

    /// Creates a view over part of the texture, owned by the caller.
    member this.CreateView(viewSpec: TextureViewSpec) =
        this.ThrowIfDisposed()
        let mutable descriptor = TextureViewDescriptor()
        descriptor.Format <- spec.Format
        descriptor.Dimension <- viewSpec.Dimension
        descriptor.BaseMipLevel <- uint32 viewSpec.BaseMipLevel
        descriptor.MipLevelCount <- uint32 (max 1 viewSpec.MipLevelCount)
        descriptor.BaseArrayLayer <- uint32 viewSpec.BaseLayer
        descriptor.ArrayLayerCount <- uint32 (max 1 viewSpec.LayerCount)
        descriptor.Aspect <- viewSpec.Aspect

        use arena = new NativeArena()
        descriptor.Label <- arena.Utf8 viewSpec.Label
        let created = api.TextureCreateView(handle, arena.One descriptor)

        if Native.isNull created then
            Gpu.fail (CreationFailed($"texture view '{viewSpec.Label}'", ""))

        new GpuTextureView(api, created, viewSpec.Label, tracker)

    override _.ReleaseNative() =
        if not (Native.isNull view) then
            api.TextureViewRelease view

        if not (Native.isNull handle) then
            api.TextureRelease handle

[<Sealed>]
type GpuSampler internal (api: WebGPU, handle: nativeptr<Sampler>, label: string, tracker) =
    inherit GpuResource(label, tracker, "sampler:" + label, 0L)

    member _.Handle = handle

    override _.ReleaseNative() =
        if not (Native.isNull handle) then
            api.SamplerRelease handle

[<Sealed>]
type GpuShader internal (api: WebGPU, handle: nativeptr<ShaderModule>, label: string, tracker) =
    inherit GpuResource(label, tracker, "shader:" + label, 0L)

    member _.Handle = handle

    override _.ReleaseNative() =
        if not (Native.isNull handle) then
            api.ShaderModuleRelease handle

[<Sealed>]
type GpuBindGroupLayout internal (api: WebGPU, handle: nativeptr<BindGroupLayout>, label: string, tracker) =
    inherit GpuResource(label, tracker, "bind group layout:" + label, 0L)

    member _.Handle = handle

    override _.ReleaseNative() =
        if not (Native.isNull handle) then
            api.BindGroupLayoutRelease handle

[<Sealed>]
type GpuPipelineLayout internal (api: WebGPU, handle: nativeptr<PipelineLayout>, label: string, tracker) =
    inherit GpuResource(label, tracker, "pipeline layout:" + label, 0L)

    member _.Handle = handle

    override _.ReleaseNative() =
        if not (Native.isNull handle) then
            api.PipelineLayoutRelease handle

[<Sealed>]
type GpuBindGroup internal (api: WebGPU, handle: nativeptr<BindGroup>, label: string, tracker) =
    inherit GpuResource(label, tracker, "bind group:" + label, 0L)

    member _.Handle = handle

    override _.ReleaseNative() =
        if not (Native.isNull handle) then
            api.BindGroupRelease handle

[<Sealed>]
type GpuRenderPipeline internal (api: WebGPU, handle: nativeptr<RenderPipeline>, label: string, tracker) =
    inherit GpuResource(label, tracker, "render pipeline:" + label, 0L)

    member _.Handle = handle

    override _.ReleaseNative() =
        if not (Native.isNull handle) then
            api.RenderPipelineRelease handle

[<Sealed>]
type GpuComputePipeline internal (api: WebGPU, handle: nativeptr<ComputePipeline>, label: string, tracker) =
    inherit GpuResource(label, tracker, "compute pipeline:" + label, 0L)

    member _.Handle = handle

    override _.ReleaseNative() =
        if not (Native.isNull handle) then
            api.ComputePipelineRelease handle

/// Collects disposables in creation order and releases them in reverse. A failed multi-step
/// creation disposes the owner so nothing created before the failure leaks.
[<Sealed>]
type GpuOwner() =
    let releases = Stack<IDisposable>()

    member _.Own(value: 'T :> IDisposable) : 'T =
        releases.Push value
        value

    member _.OnRelease(release: unit -> unit) =
        releases.Push
            { new IDisposable with
                member _.Dispose() = release () }

    interface IDisposable with
        member _.Dispose() =
            while releases.Count > 0 do
                releases.Pop().Dispose()

/// Query indices one pass writes its GPU start and end timestamps to; handed out by `GpuPassTimer`.
[<Struct>]
type PassTimestamps =
    { QuerySet: nativeptr<QuerySet>
      Begin: uint32
      End: uint32 }
