namespace Fenix.Platform.Sdl

open System
open System.Collections.Generic
open System.Runtime.InteropServices
open System.Threading
open System.Threading.Tasks
open Fenix.Core
open Fenix.Platform

[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type internal ClipboardDataCallback = delegate of userdata: nativeint * kind: nativeint * size: nativeint -> nativeint

type internal SdlClipboard(nativeWindow: nativeint) =
    /// Windows wants to know which window copies.
    let window =
        lazy
            (if nativeWindow = 0n then
                 0n
             else
                 SdlNative.SDL_GetPointerProperty(
                     SdlNative.SDL_GetWindowProperties nativeWindow,
                     "SDL.window.win32.hwnd",
                     0n
                 ))

    // What was copied stays here, in memory that does not move, until something else is.
    let mutable held: (string * nativeint * int) list = []

    let give =
        ClipboardDataCallback(fun _ kind size ->
            let kind = Marshal.PtrToStringUTF8 kind

            match held |> List.tryFind (fun (name, _, _) -> name = kind) with
            | Some(_, memory, length) ->
                Marshal.WriteIntPtr(size, nativeint length)
                memory
            | None ->
                Marshal.WriteIntPtr(size, 0n)
                0n)

    let callback = Marshal.GetFunctionPointerForDelegate give

    /// Programs of Linux look for text under several names.
    let withNames (items: ClipboardItem list) =
        [ for item in items do
              yield item.Kind, item.Data

              if item.Kind = ClipboardKind.Text then
                  for name in [ "text/plain"; "TEXT"; "UTF8_STRING"; "STRING" ] do
                      yield name, item.Data ]

    let setData (items: ClipboardItem list) =
        let before = held

        held <-
            [ for name, data in withNames items do
                  let memory = Marshal.AllocHGlobal(max 1 data.Length)
                  Marshal.Copy(data, 0, memory, data.Length)
                  name, memory, data.Length ]

        let names = [| for name, _, _ in held -> Marshal.StringToCoTaskMemUTF8 name |]

        try
            SdlNative.SDL_SetClipboardData(callback, 0n, 0n, names, unativeint names.Length)
        finally
            for name in names do
                Marshal.FreeCoTaskMem name

            for _, memory, _ in before do
                Marshal.FreeHGlobal memory

    let getData (kinds: string list) =
        kinds
        |> List.tryPick (fun kind ->
            if not (SdlNative.SDL_HasClipboardData kind) then
                None
            else
                let mutable size = 0un
                let pointer = SdlNative.SDL_GetClipboardData(kind, &size)

                if pointer = 0n then
                    None
                else
                    try
                        let data = Array.zeroCreate<byte> (int size)
                        Marshal.Copy(pointer, data, 0, data.Length)
                        Some { Kind = kind; Data = data }
                    finally
                        SdlNative.SDL_free pointer)

    interface IClipboard with
        member _.GetText token =
            if token.IsCancellationRequested then
                ValueTask.FromCanceled<string option> token
            else
                let text =
                    if SdlNative.SDL_HasClipboardText() then
                        let pointer = SdlNative.SDL_GetClipboardText()

                        if pointer = nativeint 0 then
                            None
                        else
                            try
                                Marshal.PtrToStringUTF8 pointer
                                |> Option.ofObj
                                |> Option.filter (String.IsNullOrEmpty >> not)
                            finally
                                SdlNative.SDL_free pointer
                    else
                        None

                ValueTask<string option> text

        member _.SetText(text, token) =
            if token.IsCancellationRequested then
                ValueTask.FromCanceled token
            else
                if not (SdlNative.SDL_SetClipboardText text) then
                    Logger.warn
                        LogArea.Platform
                        (obj ())
                        (sprintf "Clipboard write failed: %s" (SdlNative.lastError ()))

                ValueTask()

        member _.GetData(kinds, token) =
            if token.IsCancellationRequested then
                ValueTask.FromCanceled<ClipboardItem option> token
            elif OperatingSystem.IsWindows() then
                ValueTask<ClipboardItem option>(WindowsClipboard.get window.Value kinds)
            else
                ValueTask<ClipboardItem option>(getData kinds)

        member _.SetData(items, token) =
            if token.IsCancellationRequested then
                ValueTask.FromCanceled token
            else
                let isDone =
                    if OperatingSystem.IsWindows() then
                        WindowsClipboard.set window.Value items
                    else
                        setData items

                if not isDone then
                    Logger.warn LogArea.Platform (obj ()) "Clipboard write failed."

                ValueTask()

type internal SdlCursorService() =
    let cursors = Dictionary<int, nativeint>()
    let mutable disposed = false

    let cursorHandle id =
        match cursors.TryGetValue id with
        | true, handle -> handle
        | _ ->
            let handle = SdlNative.SDL_CreateSystemCursor id

            if handle <> nativeint 0 then
                cursors.[id] <- handle

            handle

    member _.Dispose() =
        if not disposed then
            disposed <- true

            for KeyValue(_, handle) in cursors do
                SdlNative.SDL_DestroyCursor handle

            cursors.Clear()

    interface ICursorService with
        member _.SetCursor cursor =
            if not disposed then
                match SdlInput.mapCursor cursor with
                | Some id ->
                    let handle = cursorHandle id

                    if handle <> nativeint 0 then
                        SdlNative.SDL_SetCursor handle |> ignore

                    SdlNative.SDL_ShowCursor() |> ignore
                | None -> SdlNative.SDL_HideCursor() |> ignore

type internal SdlTextInputService(nativeWindow: nativeint) =
    interface ITextInputService with
        member _.Start _ =
            if nativeWindow <> nativeint 0 then
                if not (SdlNative.SDL_StartTextInput nativeWindow) then
                    Logger.verbose
                        LogArea.Platform
                        (obj ())
                        (sprintf "Text input start deferred: %s" (SdlNative.lastError ()))

        member _.Update _ = ()

        member _.Place area =
            let mutable rect: SdlRect =
                { X = int area.X
                  Y = int area.Y
                  W = max 1 (int area.Width)
                  H = max 1 (int area.Height) }

            if nativeWindow <> nativeint 0 then
                SdlNative.SDL_SetTextInputArea(nativeWindow, &rect, 0) |> ignore

        member _.Stop() =
            if nativeWindow <> nativeint 0 then
                SdlNative.SDL_StopTextInput nativeWindow
