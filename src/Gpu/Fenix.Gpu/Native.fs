#nowarn "9" "51"

namespace Fenix.Gpu

open System
open System.Runtime.InteropServices
open Microsoft.FSharp.NativeInterop

/// Unmanaged scratch memory for one descriptor build. Everything is freed at once on disposal, so
/// nested descriptor pointers stay valid until the WebGPU call returns.
type internal NativeArena() =
    let blocks = ResizeArray<nativeint>()

    member _.Alloc<'T when 'T: unmanaged>(count: int) : nativeptr<'T> =
        let address = Marshal.AllocHGlobal(max 1 count * sizeof<'T>)
        blocks.Add address
        NativePtr.ofNativeInt<'T> address

    member this.Array<'T when 'T: unmanaged>(values: 'T[]) : nativeptr<'T> =
        let pointer = this.Alloc<'T> values.Length

        for index in 0 .. values.Length - 1 do
            NativePtr.set pointer index values[index]

        pointer

    member this.One<'T when 'T: unmanaged>(value: 'T) = this.Array [| value |]

    member _.Utf8(text: string) : nativeptr<byte> =
        let address = Marshal.StringToCoTaskMemUTF8(if isNull text then "" else text)
        blocks.Add(-address)
        NativePtr.ofNativeInt<byte> address

    interface IDisposable with
        member _.Dispose() =
            for address in blocks do
                if address < 0n then
                    Marshal.FreeCoTaskMem(-address)
                else
                    Marshal.FreeHGlobal address

            blocks.Clear()

/// Small interop helpers shared by the WebGPU layer.
module internal Native =
    let inline isNull (pointer: nativeptr<'T>) = NativePtr.toNativeInt pointer = 0n

    let checkPointer (label: string) (pointer: nativeptr<'T>) =
        if isNull pointer then
            invalidOp $"WebGPU could not create {label}."

    let nullVoid = NativePtr.toVoidPtr (NativePtr.nullPtr<byte>)

    let utf8 (text: string) = Marshal.StringToCoTaskMemUTF8 text

    let pointer (address: nativeint) = NativePtr.ofNativeInt<byte> address

    let stringFromUtf8 (pointer: nativeptr<byte>) =
        if isNull pointer then
            ""
        else
            Marshal.PtrToStringUTF8(NativePtr.toNativeInt pointer)

    /// Writes a struct into stack storage and returns its address.
    /// The pointer is only valid until the current function returns.
    let inline stackStruct (value: 'T) =
        let storage = NativePtr.stackalloc<'T> 1
        NativePtr.write storage value
        storage

    /// Reinterprets the address of a chained struct as the common link header.
    /// Every WGPU chain struct starts with ChainedStruct, so this is sound.
    let asChain (pointer: nativeptr<'T>) =
        NativePtr.ofNativeInt<Silk.NET.WebGPU.ChainedStruct> (NativePtr.toNativeInt pointer)
