#nowarn "9" "51"

namespace Fenix.Gpu

open System
open System.Runtime.InteropServices
open Microsoft.FSharp.NativeInterop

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

    /// Keeps a UTF-8 string alive for the duration of an action.
    let withUtf8 (text: string) (action: nativeptr<byte> -> 'T) =
        let address = utf8 text

        try
            action (pointer address)
        finally
            Marshal.FreeCoTaskMem address
