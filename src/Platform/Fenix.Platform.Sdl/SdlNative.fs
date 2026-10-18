namespace Fenix.Platform.Sdl

open System.Runtime.InteropServices

[<Struct; StructLayout(LayoutKind.Sequential)>]
type internal SdlRect = { X: int; Y: int; W: int; H: int }

module internal SdlNative =
    [<Literal>]
    let Library = "SDL3"

    [<Literal>]
    let InitVideo = 0x00000020u

    [<Literal>]
    let InitEvents = 0x00004000u

    [<Literal>]
    let EventQuit = 0x100u

    [<Literal>]
    let EventWindowShown = 0x202u

    [<Literal>]
    let EventWindowHidden = 0x203u

    [<Literal>]
    let EventWindowExposed = 0x204u

    [<Literal>]
    let EventWindowResized = 0x206u

    [<Literal>]
    let EventWindowPixelSizeChanged = 0x207u

    [<Literal>]
    let EventWindowMinimized = 0x209u

    [<Literal>]
    let EventWindowMaximized = 0x20Au

    [<Literal>]
    let EventWindowRestored = 0x20Bu

    [<Literal>]
    let EventWindowFocusGained = 0x20Eu

    [<Literal>]
    let EventWindowFocusLost = 0x20Fu

    [<Literal>]
    let EventWindowCloseRequested = 0x210u

    [<Literal>]
    let EventUser = 0x8000u

    let eventSize = 160

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_Init(uint32 flags)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern string SDL_GetError()

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern uint32 SDL_RegisterEvents(int numevents)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_WaitEventTimeout(nativeint evt, int timeoutMs)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_PollEvent(nativeint evt)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_PushEvent(nativeint evt)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern uint64 SDL_GetTicks()

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_CreateWindow(string title, int width, int height, uint64 flags)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_DestroyWindow(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern uint32 SDL_GetWindowID(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetWindowTitle(nativeint window, string title)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_ShowWindow(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_HideWindow(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_GetWindowSize(nativeint window, int& w, int& h)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_GetWindowSizeInPixels(nativeint window, int& w, int& h)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern float32 SDL_GetWindowDisplayScale(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_GetWindowSafeArea(nativeint window, SdlRect& rect)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_Quit()
