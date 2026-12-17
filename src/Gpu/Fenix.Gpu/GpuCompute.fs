namespace Fenix.Gpu

open System
open System.Runtime.InteropServices
open Silk.NET.WebGPU

/// A typed storage buffer for compute: `Length` elements of `'T`, bounds-checked writes and a
/// synchronous readback that reuses one staging buffer. `'T` must match the WGSL element layout
/// (std430: vec3 pads to 16 bytes).
[<Sealed>]
type StorageBuffer<'T when 'T: unmanaged and 'T: struct and 'T :> ValueType and 'T: (new: unit -> 'T)>
    private (gpu: GpuDevice, buffer: GpuBuffer, length: int) =
    let mutable staging: GpuBuffer option = None
    let byteLength = uint64 length * uint64 sizeof<'T>

    static member Create(gpu: GpuDevice, label: string, length: int, extraUsage: BufferUsage) =
        if length <= 0 then
            invalidArg (nameof length) $"Storage buffer '{label}' needs at least one element."

        let usage =
            BufferUsage.Storage
            ||| BufferUsage.CopyDst
            ||| BufferUsage.CopySrc
            ||| extraUsage

        let buffer = gpu.CreateBuffer(label, usage, uint64 length * uint64 sizeof<'T>)
        new StorageBuffer<'T>(gpu, buffer, length)

    static member Create(gpu: GpuDevice, label: string, length: int) =
        StorageBuffer<'T>.Create(gpu, label, length, BufferUsage.None)

    member _.Buffer = buffer
    member _.Length = length
    member _.ByteLength = byteLength
    member _.Label = buffer.Label

    /// Binding entry covering the whole typed range.
    member _.Binding(binding: uint32) =
        BindGroups.bufferRange binding buffer 0UL buffer.Size

    member _.Write(data: ReadOnlySpan<'T>, offsetElements: int) =
        if offsetElements < 0 || offsetElements + data.Length > length then
            invalidArg
                (nameof offsetElements)
                $"Writing {data.Length} elements at {offsetElements} exceeds '{buffer.Label}' of {length}."

        let bytes = MemoryMarshal.AsBytes data

        if bytes.Length % 4 = 0 then
            buffer.Write(bytes, uint64 offsetElements * uint64 sizeof<'T>)
        else
            invalidArg (nameof data) "Storage writes must cover a multiple of 4 bytes."

    member this.Write(data: ReadOnlySpan<'T>) = this.Write(data, 0)

    /// Copies the whole buffer back to `destination` (at least `Length` elements). Submits its own
    /// copy and waits for the GPU, so work encoded earlier on the queue is complete.
    member _.ReadBack(destination: Span<'T>) =
        if destination.Length < length then
            invalidArg (nameof destination) $"Readback of '{buffer.Label}' needs {length} elements."

        let target =
            match staging with
            | Some existing -> existing
            | None ->
                let created =
                    gpu.CreateBuffer(
                        $"{buffer.Label} staging",
                        BufferUsage.MapRead ||| BufferUsage.CopyDst,
                        buffer.Size
                    )

                staging <- Some created
                created

        gpu.CopyForReadback(buffer, 0UL, target, buffer.Size)
        let bytes = MemoryMarshal.AsBytes(destination.Slice(0, length))
        gpu.MapAndRead(buffer.Label, target, 0UL, bytes)

    member this.ReadBack() : 'T[] =
        let values = Array.zeroCreate<'T> length
        this.ReadBack(Span<'T>(values))
        values

    interface IDisposable with
        member _.Dispose() =
            staging |> Option.iter (fun value -> (value :> IDisposable).Dispose())
            staging <- None
            (buffer :> IDisposable).Dispose()
