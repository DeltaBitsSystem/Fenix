#nowarn "9" "51"

namespace Fenix.Gpu

open System
open System.Collections.Generic
open Microsoft.FSharp.NativeInterop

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

/// Base of every WebGPU object. Disposal releases the native handle once and untracks it. Each one
/// remembers what it was made from, so a frame that uses it can be written to a file and made again.
[<AbstractClass; AllowNullLiteral>]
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

[<Sealed; AllowNullLiteral>]
type GpuBuffer
    internal
    (
        queue: nativeptr<Wgpu.Queue>,
        handle: nativeptr<Wgpu.Buffer>,
        label: string,
        size: uint64,
        usage: BufferUsage,
        tracker
    ) =
    inherit GpuResource(label, tracker, "buffer:" + label, int64 size)

    member internal _.Handle = handle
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
            Wgpu.queueWriteBuffer (queue, handle, offsetBytes, NativePtr.toNativeInt pinned, unativeint byteCount)

    member this.Write<'T when 'T: unmanaged>(data: ReadOnlySpan<'T>) = this.Write(data, 0UL)

    override _.ReleaseNative() = Wgpu.bufferRelease handle

/// What a pass draws into and a shader reads: part of a texture, or the picture of a window for one frame.
[<Sealed; AllowNullLiteral>]
type GpuTextureView
    internal
    (
        handle: nativeptr<Wgpu.TextureView>,
        texture: GpuTexture,
        spec: TextureViewSpec,
        format: TextureFormat,
        width: int,
        height: int,
        tracker,
        trackKey
    ) =
    inherit GpuResource(spec.Label, tracker, trackKey, 0L)

    member internal _.Handle = handle
    /// The texture it belongs to; none for the picture of a window, which the system owns.
    member _.Texture = Option.ofObj texture
    member _.Spec = spec
    member _.Format = format
    member _.Width = width
    member _.Height = height

    override _.ReleaseNative() = Wgpu.textureViewRelease handle

and [<Sealed; AllowNullLiteral>] GpuTexture
    internal (queue: nativeptr<Wgpu.Queue>, handle: nativeptr<Wgpu.Texture>, spec: TextureSpec, bytes: int64, tracker) as this
    =
    inherit GpuResource(spec.Label, tracker, "texture:" + spec.Label, bytes)

    let createView (viewSpec: TextureViewSpec) =
        use arena = new NativeArena()
        let mutable descriptor = Wgpu.TextureViewDescriptor()
        descriptor.Label <- arena.Text viewSpec.Label
        descriptor.Format <- spec.Format
        descriptor.Dimension <- viewSpec.Dimension
        descriptor.BaseMipLevel <- uint32 viewSpec.BaseMipLevel
        descriptor.MipLevelCount <- uint32 (max 1 viewSpec.MipLevelCount)
        descriptor.BaseArrayLayer <- uint32 viewSpec.BaseLayer
        descriptor.ArrayLayerCount <- uint32 (max 1 viewSpec.LayerCount)
        descriptor.Aspect <- viewSpec.Aspect
        let created = Wgpu.textureCreateView (handle, &&descriptor)

        if Native.isNull created then
            Gpu.fail (CreationFailed($"texture view '{viewSpec.Label}'", ""))

        new GpuTextureView(
            created,
            this,
            viewSpec,
            spec.Format,
            max 1 (spec.Width >>> viewSpec.BaseMipLevel),
            max 1 (spec.Height >>> viewSpec.BaseMipLevel),
            tracker,
            "view:" + viewSpec.Label
        )

    let view =
        createView
            { Label = spec.Label
              Dimension =
                (if spec.IsVolume then TextureViewDimension.D3
                 elif spec.Layers > 1 then TextureViewDimension.D2Array
                 else TextureViewDimension.D2)
              BaseMipLevel = 0
              MipLevelCount = spec.MipLevels
              BaseLayer = 0
              LayerCount = (if spec.IsVolume then 1 else spec.Layers)
              Aspect = TextureAspect.All }

    member internal _.Handle = handle
    /// Default view: every mip and layer (a 2D array view when `Layers > 1`, a 3D one of a volume).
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
            let mutable destination = Wgpu.TexelCopyTextureInfo()
            destination.Texture <- handle
            destination.MipLevel <- uint32 region.MipLevel
            destination.Origin.X <- uint32 region.X
            destination.Origin.Y <- uint32 region.Y
            destination.Origin.Z <- uint32 region.Layer
            destination.Aspect <- TextureAspect.All
            let mutable layout = Wgpu.TexelCopyBufferLayout()
            layout.BytesPerRow <- uint32 bytesPerRow
            layout.RowsPerImage <- uint32 blockRows
            // The last mips of a compressed texture still occupy a whole block.
            let mutable extent = Wgpu.Extent3D()
            extent.Width <- uint32 (TextureFormats.blocks spec.Format region.Width * side)
            extent.Height <- uint32 (blockRows * side)
            extent.DepthOrArrayLayers <- uint32 region.Layers

            Wgpu.queueWriteTexture (
                queue,
                &&destination,
                NativePtr.toNativeInt pinned,
                unativeint required,
                &&layout,
                &&extent
            )

    /// Uploads a whole mip level of layer 0, rows tightly packed.
    member this.WriteMip(level: int, data: ReadOnlySpan<byte>) =
        let region = TextureRegion.mip level spec.Width spec.Height
        this.Write(region, TextureFormats.bytesPerRow spec.Format region.Width, data)

    /// Creates a view over part of the texture, owned by the caller.
    member this.CreateView(viewSpec: TextureViewSpec) =
        this.ThrowIfDisposed()
        createView viewSpec

    override _.ReleaseNative() =
        (view :> IDisposable).Dispose()
        Wgpu.textureRelease handle

[<Sealed; AllowNullLiteral>]
type GpuSampler internal (handle: nativeptr<Wgpu.Sampler>, label: string, spec: SamplerSpec, tracker) =
    inherit GpuResource(label, tracker, "sampler:" + label, 0L)

    member internal _.Handle = handle
    member _.Spec = spec
    override _.ReleaseNative() = Wgpu.samplerRelease handle

[<Sealed; AllowNullLiteral>]
type GpuShader internal (handle: nativeptr<Wgpu.ShaderModule>, label: string, wgsl: string, tracker) =
    inherit GpuResource(label, tracker, "shader:" + label, 0L)

    member internal _.Handle = handle
    member _.Wgsl = wgsl
    override _.ReleaseNative() = Wgpu.shaderModuleRelease handle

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

/// Timestamp queries of a device, handed out in pairs by `GpuPassTimer`.
[<Sealed>]
type GpuQuerySet internal (handle: nativeptr<Wgpu.QuerySet>, label: string, count: int, tracker) =
    inherit GpuResource(label, tracker, "queries:" + label, 0L)

    member internal _.Handle = handle
    member _.Count = count
    override _.ReleaseNative() = Wgpu.querySetRelease handle

/// Query indices one pass writes its GPU start and end timestamps to; handed out by `GpuPassTimer`.
[<Struct>]
type PassTimestamps =
    { Queries: GpuQuerySet
      Begin: uint32
      End: uint32 }
