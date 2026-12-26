namespace Fenix.Platform.Android

open System
open System.IO
open System.Threading.Tasks
open Android.App
open Android.Content
open Android.Provider
open Fenix.Platform

/// Files on Android, where other applications give streams and not paths.
///
/// Opening shows the system's picker and copies what is chosen into the application's own documents folder, so the
/// program gets a real path that it can keep and write to; the original does not change. Saving has no dialog: it gives a
/// free name in that same folder, which the user finds under Android/data with a file manager or over USB.
[<Sealed>]
type AndroidFileDialogs(context: Context) =
    // Request codes of an activity are 16 bits; this one is unlikely to be anyone else's.
    let requestCode = 0x4658
    let mutable waiting: TaskCompletionSource<FileDialogResult> option = None

    let documents () =
        let folder =
            match context.GetExternalFilesDir "Documents" with
            | null -> Path.Combine(context.FilesDir.AbsolutePath, "Documents")
            | folder -> folder.AbsolutePath

        Directory.CreateDirectory folder |> ignore
        folder

    /// The name with a number when there is already a file with it.
    let freePath (name: string) =
        let safe =
            Path.GetInvalidFileNameChars()
            |> Array.fold (fun (name: string) c -> name.Replace(c, '_')) (Path.GetFileName name)

        let safe = if String.IsNullOrWhiteSpace safe then "document" else safe
        let folder = documents ()

        Seq.initInfinite (fun n ->
            if n = 0 then
                safe
            else
                $"{Path.GetFileNameWithoutExtension safe} ({n + 1}){Path.GetExtension safe}")
        |> Seq.map (fun name -> Path.Combine(folder, name))
        |> Seq.find (File.Exists >> not)

    let nameOf (uri: Android.Net.Uri) =
        use cursor =
            context.ContentResolver.Query(uri, [| IOpenableColumns.DisplayName |], null, null, null)

        if not (isNull cursor) && cursor.MoveToFirst() && not (cursor.IsNull 0) then
            cursor.GetString 0
        else
            match uri.LastPathSegment with
            | null -> "document"
            | segment -> segment

    let copy (uri: Android.Net.Uri) =
        let path = freePath (nameOf uri)
        use input = context.ContentResolver.OpenInputStream uri
        use output = File.Create path
        input.CopyTo output
        path

    /// Called by the activity with what the picker answered. False when the answer was for someone else.
    member _.Complete(code: int, result: Result, data: Intent) =
        match waiting with
        | Some source when code = requestCode ->
            waiting <- None

            if result <> Result.Ok || isNull data then
                source.TrySetResult Cancelled |> ignore
            else
                let uris =
                    match data.ClipData with
                    | null -> [ data.Data ]
                    | clip -> [ for n in 0 .. clip.ItemCount - 1 -> clip.GetItemAt(n).Uri ]

                // Copying can wait for the network, when the file is in the cloud.
                Task.Run(fun () ->
                    try
                        match uris |> List.filter (isNull >> not) |> List.map copy with
                        | [] -> source.TrySetResult Cancelled |> ignore
                        | paths -> source.TrySetResult(Chosen paths) |> ignore
                    with error ->
                        source.TrySetResult(Unavailable error.Message) |> ignore)
                |> ignore

            true
        | _ -> false

    interface IFileDialogs with
        member _.Show request =
            match request.Kind, context with
            | SaveFile, _ ->
                let name =
                    request.Location
                    |> Option.map Path.GetFileName
                    |> Option.defaultValue "document"

                Task.FromResult(Chosen [ freePath name ])
            | OpenFolder, _ -> Task.FromResult(Unavailable "Folders are not offered on Android.")
            | (OpenFile | OpenFiles), (:? Activity as activity) when waiting.IsNone ->
                let source = TaskCompletionSource<FileDialogResult>()
                let several = request.Kind = OpenFiles
                waiting <- Some source
                let intent = new Intent(Intent.ActionOpenDocument)
                intent.AddCategory Intent.CategoryOpenable |> ignore
                // Extensions have no reliable type on Android, so every file is offered and the program judges it.
                intent.SetType "*/*" |> ignore
                intent.PutExtra(Intent.ExtraAllowMultiple, several) |> ignore

                try
                    activity.StartActivityForResult(intent, requestCode)
                with :? ActivityNotFoundException as error ->
                    waiting <- None
                    source.TrySetResult(Unavailable error.Message) |> ignore

                source.Task
            | _ -> Task.FromResult Cancelled
