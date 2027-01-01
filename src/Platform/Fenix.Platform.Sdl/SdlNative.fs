namespace Fenix.Platform.Sdl

open System.Runtime.InteropServices

[<Struct; StructLayout(LayoutKind.Sequential)>]
type internal SdlRect = { X: int; Y: int; W: int; H: int }

/// `userData`, a null ended list of UTF-8 paths and the index of the filter in use.
[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type internal SdlDialogCallback = delegate of nativeint * nativeint * int -> unit

/// `userData` and the entry that was chosen.
[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type internal SdlTrayEntryCallback = delegate of nativeint * nativeint -> unit

/// `userData`, the tray and the screen position of the click, which may be null.
[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type internal SdlTrayActivateCallback = delegate of nativeint * nativeint * nativeint -> unit

module internal SdlNative =
    [<Literal>]
    let Library = "SDL3"

    [<Literal>]
    let InitVideo = 0x00000020u

    [<Literal>]
    let InitEvents = 0x00004000u

    [<Literal>]
    let WindowResizable = 0x0000000000000020UL

    [<Literal>]
    let EventQuit = 0x100u

    [<Literal>]
    let EventKeyDown = 0x300u

    [<Literal>]
    let EventKeyUp = 0x301u

    [<Literal>]
    let EventTextEditing = 0x302u

    [<Literal>]
    let EventTextInput = 0x303u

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
    let EventMouseMotion = 0x400u

    [<Literal>]
    let EventMouseButtonDown = 0x401u

    [<Literal>]
    let EventMouseButtonUp = 0x402u

    [<Literal>]
    let EventMouseWheel = 0x403u

    [<Literal>]
    let EventFingerDown = 0x700u

    [<Literal>]
    let EventFingerUp = 0x701u

    [<Literal>]
    let EventFingerMotion = 0x702u

    [<Literal>]
    let EventFingerCanceled = 0x703u

    [<Literal>]
    let EventPenProximityIn = 0x1300u

    [<Literal>]
    let EventPenProximityOut = 0x1301u

    [<Literal>]
    let EventPenDown = 0x1302u

    [<Literal>]
    let EventPenUp = 0x1303u

    [<Literal>]
    let EventPenButtonDown = 0x1304u

    [<Literal>]
    let EventPenButtonUp = 0x1305u

    [<Literal>]
    let EventPenMotion = 0x1306u

    [<Literal>]
    let EventPenAxis = 0x1307u

    [<Literal>]
    let EventDropFile = 0x1000u

    [<Literal>]
    let EventUser = 0x8000u

    let eventSize = 128

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_Init(uint32 flags)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_GetError()

    /// SDL owns the text, so it is copied: marshalled as a returned string, .NET would free SDL's memory.
    let lastError () =
        match Marshal.PtrToStringUTF8(SDL_GetError()) with
        | null -> ""
        | message -> message

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_ShowOpenFileDialog(
        SdlDialogCallback callback,
        nativeint userData,
        nativeint window,
        nativeint filters,
        int filterCount,
        nativeint location,
        [<MarshalAs(UnmanagedType.I1)>] bool allowMany
    )

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_ShowSaveFileDialog(
        SdlDialogCallback callback,
        nativeint userData,
        nativeint window,
        nativeint filters,
        int filterCount,
        nativeint location
    )

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_ShowOpenFolderDialog(
        SdlDialogCallback callback,
        nativeint userData,
        nativeint window,
        nativeint location,
        [<MarshalAs(UnmanagedType.I1)>] bool allowMany
    )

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
    extern uint64 SDL_GetTicksNS()

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetWindowRelativeMouseMode(nativeint window, [<MarshalAs(UnmanagedType.I1)>] bool enabled)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern uint16 SDL_GetModState()

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_CreateWindow(string title, int width, int height, uint64 flags)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_DestroyWindow(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern uint32 SDL_GetWindowID(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetWindowTitle(nativeint window, string title)

    /// SDL_PIXELFORMAT_ABGR8888: bytes R, G, B, A in memory on the little-endian machines .NET runs on.
    [<Literal>]
    let PixelFormatRgbaBytes = 0x16762004u

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_CreateSurfaceFrom(int width, int height, uint32 format, nativeint pixels, int pitch)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_DestroySurface(nativeint surface)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetWindowIcon(nativeint window, nativeint icon)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetWindowSize(nativeint window, int width, int height)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetWindowFullscreen(nativeint window, [<MarshalAs(UnmanagedType.I1)>] bool fullscreen)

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
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_HasClipboardText()

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_GetClipboardText()

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetClipboardText(string text)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_HasClipboardData(string kind)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_GetClipboardData(string kind, unativeint& size)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetClipboardData(
        nativeint callback,
        nativeint cleanup,
        nativeint userdata,
        nativeint[] kinds,
        unativeint count
    )

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetTextInputArea(nativeint window, SdlRect& area, int cursor)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_CreateSystemCursor(int id)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetCursor(nativeint cursor)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_DestroyCursor(nativeint cursor)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_ShowCursor()

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_HideCursor()

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_StartTextInput(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_StopTextInput(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern uint32 SDL_GetWindowProperties(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_GetPointerProperty(uint32 properties, string name, nativeint fallback)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_free(nativeint memory)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_QuitSubSystem(uint32 flags)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern uint32 SDL_CreateProperties()

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_DestroyProperties(uint32 properties)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetPointerProperty(uint32 properties, string name, nativeint value)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_SetStringProperty(
        uint32 properties,
        string name,
        [<MarshalAs(UnmanagedType.LPUTF8Str)>] string value
    )

    [<Literal>]
    let TrayEntryButton = 0x00000001u

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_CreateTrayWithProperties(uint32 properties)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_SetTrayTooltip(nativeint tray, [<MarshalAs(UnmanagedType.LPUTF8Str)>] string tooltip)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_CreateTrayMenu(nativeint tray)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_InsertTrayEntryAt(
        nativeint menu,
        int position,
        [<MarshalAs(UnmanagedType.LPUTF8Str)>] string label,
        uint32 flags
    )

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_SetTrayEntryCallback(nativeint entry, SdlTrayEntryCallback callback, nativeint userData)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_RemoveTrayEntry(nativeint entry)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_DestroyTray(nativeint tray)
