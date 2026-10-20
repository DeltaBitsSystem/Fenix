namespace Fenix.Platform.Sdl

open System
open System.Collections.Generic
open System.Runtime.InteropServices
open System.Threading
open System.Threading.Tasks
open Fenix.Core
open Fenix.Platform

type internal SdlClipboard() =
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
                        (sprintf "Clipboard write failed: %s" (SdlNative.SDL_GetError()))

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
                        (sprintf "Text input start deferred: %s" (SdlNative.SDL_GetError()))

        member _.Update _ = ()

        member _.Stop() =
            if nativeWindow <> nativeint 0 then
                SdlNative.SDL_StopTextInput nativeWindow
