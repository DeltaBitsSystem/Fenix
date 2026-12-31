#nowarn "9" "51"

namespace Fenix.Gpu

open System
open System.Collections.Generic
open System.IO
open System.Runtime.InteropServices
open System.Text
open Microsoft.FSharp.NativeInterop

/// Unmanaged memory for one descriptor build. Everything is freed at once on disposal, so nested
/// descriptor pointers stay valid until the WebGPU call returns.
type internal NativeArena() =
    let blocks = ResizeArray<nativeint>()

    member _.Alloc<'T when 'T: unmanaged>(count: int) : nativeptr<'T> =
        let address = Marshal.AllocHGlobal(max 1 count * sizeof<'T>)
        blocks.Add address
        NativePtr.ofNativeInt<'T> address

    member this.Array<'T when 'T: unmanaged>(values: 'T[]) : nativeptr<'T> =
        if values.Length = 0 then
            NativePtr.nullPtr<'T>
        else
            let pointer = this.Alloc<'T> values.Length

            for index in 0 .. values.Length - 1 do
                NativePtr.set pointer index values[index]

            pointer

    member this.One<'T when 'T: unmanaged>(value: 'T) =
        let pointer = this.Alloc<'T> 1
        NativePtr.write pointer value
        pointer

    member this.Text(text: string) : Wgpu.StringView =
        let mutable view = Wgpu.StringView()

        if not (String.IsNullOrEmpty text) then
            let length = Encoding.UTF8.GetByteCount text
            view.Data <- this.Alloc<byte> length
            view.Length <- unativeint length

            Encoding.UTF8.GetBytes(text.AsSpan(), Span<byte>(NativePtr.toVoidPtr view.Data, length))
            |> ignore

        view

    interface IDisposable with
        member _.Dispose() =
            for address in blocks do
                Marshal.FreeHGlobal address

            blocks.Clear()

module internal Native =
    let inline isNull (pointer: nativeptr<'T>) = NativePtr.toNativeInt pointer = 0n

    let bool (value: bool) = if value then 1u else 0u

    let text (view: Wgpu.StringView) =
        if isNull view.Data || view.Length = 0un then
            ""
        elif view.Length = UIntPtr.MaxValue then
            Marshal.PtrToStringUTF8(NativePtr.toNativeInt view.Data)
        else
            Marshal.PtrToStringUTF8(NativePtr.toNativeInt view.Data, int view.Length)

    /// The link header every chained struct starts with.
    let asChain (pointer: nativeptr<'T>) =
        NativePtr.ofNativeInt<Wgpu.ChainedStruct> (NativePtr.toNativeInt pointer)

    let callback (handler: #Delegate) =
        Marshal.GetFunctionPointerForDelegate handler

/// Labels of the passes of every frame, kept as UTF-8 so that naming a pass allocates nothing.
type internal LabelCache() =
    let labels = Dictionary<string, Wgpu.StringView>()
    let arena = new NativeArena()

    member _.Get(label: string) =
        let mutable view = Wgpu.StringView()
        let mutable locked = false

        try
            Threading.Monitor.Enter(labels, &locked)

            if not (labels.TryGetValue(label, &view)) then
                view <- arena.Text label
                labels[label] <- view

            view
        finally
            if locked then
                Threading.Monitor.Exit labels

    interface IDisposable with
        member _.Dispose() = (arena :> IDisposable).Dispose()

/// Finds the wgpu-native library next to the application.
module internal NativeLibraryLocation =
    let private fileName =
        if OperatingSystem.IsWindows() then "wgpu_native.dll"
        elif OperatingSystem.IsMacOS() then "libwgpu_native.dylib"
        else "libwgpu_native.so"

    let private candidates =
        lazy
            let system =
                if OperatingSystem.IsWindows() then "win"
                elif OperatingSystem.IsMacOS() then "osx"
                else "linux"

            let architecture =
                (string RuntimeInformation.ProcessArchitecture).ToLowerInvariant()

            let runtime = Path.Combine("runtimes", $"{system}-{architecture}", "native")

            [| for folder in
                   [ AppContext.BaseDirectory
                     // A single-file application unpacks its native libraries in a folder only its host can name.
                     match AppContext.GetData "NATIVE_DLL_SEARCH_DIRECTORIES" with
                     | :? string as folders ->
                         yield! folders.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                     | _ -> () ] do
                   Path.Combine(folder, runtime, fileName)
                   Path.Combine(folder, fileName) |]

    let find () =
        match Array.tryFind File.Exists candidates.Value with
        | Some path -> Ok path
        // Android loads libraries from the APK by name.
        | None when OperatingSystem.IsAndroid() -> Ok fileName
        | None -> Error(String.Join("\n", candidates.Value))

    let private registration =
        lazy
            NativeLibrary.SetDllImportResolver(
                typeof<NativeArena>.Assembly,
                fun name _ _ ->
                    if name = Wgpu.Library then
                        match find () with
                        | Ok path -> NativeLibrary.Load path
                        | Error _ -> 0n
                    else
                        0n
            )

    let register () = registration.Force()
