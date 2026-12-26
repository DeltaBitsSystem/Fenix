namespace Fenix.Platform.Sdl

open System
open System.Runtime.InteropServices
open System.Threading.Tasks
open Fenix.Core
open Fenix.Platform

/// What SDL needs until the user answers: filters stay in native memory, as SDL reads them while the dialog is open.
type internal SdlDialogCall(filters: FileFilter list) =
    let texts = ResizeArray<nativeint>()

    let text (value: string) =
        let pointer = Marshal.StringToCoTaskMemUTF8 value
        texts.Add pointer
        pointer

    let table =
        if filters.IsEmpty then
            nativeint 0
        else
            let table = Marshal.AllocCoTaskMem(filters.Length * 2 * IntPtr.Size)

            filters
            |> List.iteri (fun index filter ->
                let pattern =
                    if filter.Extensions.IsEmpty then
                        "*"
                    else
                        String.Join(';', filter.Extensions)

                Marshal.WriteIntPtr(table, index * 2 * IntPtr.Size, text filter.Name)
                Marshal.WriteIntPtr(table, (index * 2 + 1) * IntPtr.Size, text pattern))

            table

    let completion =
        TaskCompletionSource<FileDialogResult>(TaskCreationOptions.RunContinuationsAsynchronously)

    member _.Filters = table
    member _.Text value = text value
    member _.Task = completion.Task

    member _.Finish(result: FileDialogResult) =
        for pointer in texts do
            Marshal.FreeCoTaskMem pointer

        texts.Clear()

        if table <> nativeint 0 then
            Marshal.FreeCoTaskMem table

        completion.TrySetResult result |> ignore

module internal SdlDialogAnswer =
    /// SDL answers with no list on failure, an empty one when the user cancels, or paths up to a null.
    let read (files: nativeint) (error: unit -> string) : FileDialogResult =
        if files = nativeint 0 then
            Unavailable(error ())
        else
            let paths =
                Seq.initInfinite (fun index -> Marshal.ReadIntPtr(files, index * IntPtr.Size))
                |> Seq.takeWhile ((<>) (nativeint 0))
                |> Seq.map Marshal.PtrToStringUTF8
                |> List.ofSeq

            if paths.IsEmpty then Cancelled else Chosen paths

    // Kept in a static field: SDL calls it after the call that showed the dialog returned, maybe from another thread.
    let callback =
        SdlDialogCallback(fun userData files _ ->
            try
                let handle = GCHandle.FromIntPtr userData
                let call = handle.Target :?> SdlDialogCall
                handle.Free()
                call.Finish(read files SdlNative.lastError)
            with error ->
                Logger.error LogArea.Platform (obj ()) (sprintf "File dialog answer failed: %O" error))

type internal SdlFileDialogs(nativeWindow: nativeint, dispatcher: IDispatcher) =
    interface IFileDialogs with
        member _.Show request =
            let call = SdlDialogCall request.Filters

            let show () =
                let userData = GCHandle.ToIntPtr(GCHandle.Alloc call)

                let location =
                    request.Location |> Option.map call.Text |> Option.defaultValue (nativeint 0)

                let callback = SdlDialogAnswer.callback

                match request.Kind with
                | OpenFile
                | OpenFiles ->
                    SdlNative.SDL_ShowOpenFileDialog(
                        callback,
                        userData,
                        nativeWindow,
                        call.Filters,
                        request.Filters.Length,
                        location,
                        (request.Kind = OpenFiles)
                    )
                | SaveFile ->
                    SdlNative.SDL_ShowSaveFileDialog(
                        callback,
                        userData,
                        nativeWindow,
                        call.Filters,
                        request.Filters.Length,
                        location
                    )
                | OpenFolder -> SdlNative.SDL_ShowOpenFolderDialog(callback, userData, nativeWindow, location, false)

            // SDL shows dialogs from the thread of the window only.
            if dispatcher.CheckAccess() then
                show ()
            else
                dispatcher.Post show

            call.Task
