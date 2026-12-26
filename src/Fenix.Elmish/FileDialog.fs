namespace Fenix.Elmish

open System.Threading.Tasks
open Fenix.Platform

/// The system's file dialogs as commands. The runtime attaches the window's
/// dialogs when it starts; before that (and in snapshots) commands answer `Unavailable`.
module FileDialog =
    let mutable private current: IFileDialogs option = None

    /// Called by the runtime. Tests can attach fake dialogs.
    let attach (dialogs: IFileDialogs) = current <- Some dialogs

    let detach () = current <- None

    let show (request: FileDialogRequest) (onResult: FileDialogResult -> 'msg) : Cmd<'msg> =
        [ fun dispatch ->
              match current with
              | None -> dispatch (onResult (Unavailable "No file dialogs attached."))
              | Some dialogs ->
                  dialogs
                      .Show(request)
                      .ContinueWith(fun (completed: Task<FileDialogResult>) ->
                          let result =
                              if completed.IsCompletedSuccessfully then
                                  completed.Result
                              elif completed.IsFaulted then
                                  Unavailable(completed.Exception.GetBaseException().Message)
                              else
                                  Cancelled

                          dispatch (onResult result))
                  |> ignore ]

    let openFile filters location onResult =
        show
            { Kind = OpenFile
              Filters = filters
              Location = location }
            onResult

    let openFiles filters location onResult =
        show
            { Kind = OpenFiles
              Filters = filters
              Location = location }
            onResult

    let openFolder location onResult =
        show
            { Kind = OpenFolder
              Filters = []
              Location = location }
            onResult

    /// `location` may include a file name to suggest.
    let saveFile filters location onResult =
        show
            { Kind = SaveFile
              Filters = filters
              Location = location }
            onResult
