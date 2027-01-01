namespace Fenix.Platform.Sdl

open System
open System.Runtime.InteropServices
open Fenix.Core
open Fenix.Platform

module internal SdlTrayProperties =
    [<Literal>]
    let Icon = "SDL.tray.create.icon"

    [<Literal>]
    let Tooltip = "SDL.tray.create.tooltip"

    [<Literal>]
    let Activate = "SDL.tray.create.activate_callback"

/// SDL calls back from its event pump, on the thread that created the tray.
type internal SdlTrayIcon private (content: TrayContent) =
    let events = Event<TrayEvent>()
    let mutable tray = nativeint 0
    let mutable menu = nativeint 0
    let mutable entries: (nativeint * int) list = []
    let mutable shown = content
    let mutable disposed = false

    // Held by the object: SDL keeps only the function pointers.
    let entryCallback =
        SdlTrayEntryCallback(fun _ entry ->
            entries
            |> List.tryFind (fun (pointer, _) -> pointer = entry)
            |> Option.iter (fun (_, index) -> events.Trigger(TrayCommandChosen index)))

    let activateCallback =
        SdlTrayActivateCallback(fun _ _ _ -> events.Trigger TrayActivated)

    let fill (next: TrayContent) =
        for pointer, _ in entries do
            SdlNative.SDL_RemoveTrayEntry pointer

        entries <-
            next.Entries
            |> List.mapi (fun index entry ->
                match entry with
                | TrayCommand label ->
                    let pointer =
                        SdlNative.SDL_InsertTrayEntryAt(menu, -1, label, SdlNative.TrayEntryButton)

                    if pointer <> nativeint 0 then
                        SdlNative.SDL_SetTrayEntryCallback(pointer, entryCallback, nativeint 0)

                    pointer, index
                | TraySeparator -> SdlNative.SDL_InsertTrayEntryAt(menu, -1, null, 0u), index)
            |> List.filter (fun (pointer, _) -> pointer <> nativeint 0)

    let surfaceOf (icon: ImageData) (use': nativeint -> unit) =
        if
            icon.Width > 0
            && icon.Height > 0
            && icon.Pixels.Length = icon.Width * icon.Height * 4
        then
            let pinned = GCHandle.Alloc(icon.Pixels, GCHandleType.Pinned)

            try
                let surface =
                    SdlNative.SDL_CreateSurfaceFrom(
                        icon.Width,
                        icon.Height,
                        SdlNative.PixelFormatRgbaBytes,
                        pinned.AddrOfPinnedObject(),
                        icon.Width * 4
                    )

                try
                    use' surface
                finally
                    if surface <> nativeint 0 then
                        SdlNative.SDL_DestroySurface surface
            finally
                pinned.Free()
        else
            use' (nativeint 0)

    member private _.Open(icon: ImageData option) =
        let properties = SdlNative.SDL_CreateProperties()

        try
            SdlNative.SDL_SetStringProperty(properties, SdlTrayProperties.Tooltip, content.Tooltip)
            |> ignore

            SdlNative.SDL_SetPointerProperty(
                properties,
                SdlTrayProperties.Activate,
                Marshal.GetFunctionPointerForDelegate activateCallback
            )
            |> ignore

            let create surface =
                if surface <> nativeint 0 then
                    SdlNative.SDL_SetPointerProperty(properties, SdlTrayProperties.Icon, surface)
                    |> ignore

                // The system keeps its own copy of the picture.
                tray <- SdlNative.SDL_CreateTrayWithProperties properties

            match icon with
            | Some icon -> surfaceOf icon create
            | None -> create (nativeint 0)
        finally
            SdlNative.SDL_DestroyProperties properties

        if tray <> nativeint 0 then
            menu <- SdlNative.SDL_CreateTrayMenu tray

            if menu <> nativeint 0 then
                fill content

        tray <> nativeint 0

    static member TryCreate(icon: ImageData option, content: TrayContent) : ITrayIcon option =
        let created = new SdlTrayIcon(content)

        if created.Open icon then
            Some(created :> ITrayIcon)
        else
            Logger.warn LogArea.Platform (obj ()) (sprintf "No tray icon: %s" (SdlNative.lastError ()))
            None

    interface ITrayIcon with
        member _.Events = events.Publish

        member _.Update next =
            if not disposed && next <> shown then
                if next.Tooltip <> shown.Tooltip then
                    SdlNative.SDL_SetTrayTooltip(tray, next.Tooltip)

                if next.Entries <> shown.Entries && menu <> nativeint 0 then
                    fill next

                shown <- next

        member _.Dispose() =
            if not disposed then
                disposed <- true
                entries <- []

                if tray <> nativeint 0 then
                    SdlNative.SDL_DestroyTray tray
                    tray <- nativeint 0

                GC.KeepAlive entryCallback
                GC.KeepAlive activateCallback
