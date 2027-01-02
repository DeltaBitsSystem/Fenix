namespace Fenix.Engine.Content

open System
open System.Buffers.Binary

/// The 128 bits of a block, from the lowest up.
[<Struct>]
type internal BlockBits =
    val mutable Low: uint64
    val mutable High: uint64
    val mutable At: int

    member this.Put(value: int, count: int) =
        let value = uint64 value

        if this.At < 64 then
            this.Low <- this.Low ||| (value <<< this.At)

            if this.At + count > 64 then
                this.High <- this.High ||| (value >>> (64 - this.At))
        else
            this.High <- this.High ||| (value <<< (this.At - 64))

        this.At <- this.At + count

    member this.Take(count: int) =
        let value =
            if this.At >= 64 then
                this.High >>> (this.At - 64)
            elif this.At = 0 then
                this.Low
            else
                (this.Low >>> this.At) ||| (this.High <<< (64 - this.At))

        this.At <- this.At + count
        int (value &&& ((1UL <<< count) - 1UL))

    member this.WriteTo(target: Span<byte>) =
        BinaryPrimitives.WriteUInt64LittleEndian(target, this.Low)
        BinaryPrimitives.WriteUInt64LittleEndian(target.Slice 8, this.High)

    static member Read(source: ReadOnlySpan<byte>) =
        let mutable bits = BlockBits()
        bits.Low <- BinaryPrimitives.ReadUInt64LittleEndian source
        bits.High <- BinaryPrimitives.ReadUInt64LittleEndian(source.Slice 8)
        bits
