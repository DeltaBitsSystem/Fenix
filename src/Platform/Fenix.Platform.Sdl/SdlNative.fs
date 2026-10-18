namespace Fenix.Platform.Sdl

open System
open System.Runtime.InteropServices

module internal SdlNative =
    [<Literal>]
    let Library = "SDL3"
    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern int SDL_Init(uint32 flags)
    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_CreateWindow(string title, int width, int height, uint64 flags)
    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_DestroyWindow(nativeint window)
    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_ShowWindow(nativeint window)
    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_HideWindow(nativeint window)
    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_PumpEvents()
    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_Quit()
