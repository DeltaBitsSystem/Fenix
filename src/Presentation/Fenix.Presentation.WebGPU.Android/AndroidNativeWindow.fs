namespace Fenix.Presentation.WebGPU.Android

open System
open System.Runtime.InteropServices
open Android.Runtime
open Android.Views

module internal AndroidNativeMethods =
    [<DllImport("android", CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint ANativeWindow_fromSurface(nativeint env, nativeint surface)

    [<DllImport("android", CallingConvention = CallingConvention.Cdecl)>]
    extern void ANativeWindow_release(nativeint window)

type internal AndroidNativeWindowHandle(handle: nativeint) =
    let mutable released = false

    static member TryFromSurface(surface: Surface) : AndroidNativeWindowHandle option =
        if isNull surface || not surface.IsValid then
            None
        else
            let handle =
                AndroidNativeMethods.ANativeWindow_fromSurface(JNIEnv.Handle, surface.Handle)

            if handle = 0n then
                None
            else
                Some(new AndroidNativeWindowHandle(handle))

    member _.Handle = handle

    interface IDisposable with
        member _.Dispose() =
            if not released then
                released <- true

                if handle <> 0n then
                    AndroidNativeMethods.ANativeWindow_release(handle)
