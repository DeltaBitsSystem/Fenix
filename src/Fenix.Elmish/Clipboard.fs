namespace Fenix.Elmish

open System.Threading
open System.Threading.Tasks
open Fenix.Core
open Fenix.Platform

/// The system clipboard as commands. The runtime attaches the window's
/// clipboard when it starts; before that (and in snapshots) commands log a
/// warning and do nothing.
module Clipboard =
    let mutable private current: IClipboard option = None

    /// Called by the runtime. Tests can attach a fake clipboard.
    let attach (clipboard: IClipboard) = current <- Some clipboard

    let detach () = current <- None

    /// Copies `text`, then dispatches `onDone` with the outcome.
    let copyThen (text: string) (onDone: Result<unit, string> -> 'msg) : Cmd<'msg> =
        [ fun dispatch ->
              match current with
              | None -> dispatch (onDone (Error "No clipboard attached."))
              | Some clipboard ->
                  clipboard
                      .SetText(text, CancellationToken.None)
                      .AsTask()
                      .ContinueWith(fun (completed: Task) ->
                          if completed.IsFaulted then
                              dispatch (onDone (Error(completed.Exception.GetBaseException().Message)))
                          else
                              dispatch (onDone (Ok())))
                  |> ignore ]

    /// Copies `text`; failures are logged.
    let copy (text: string) : Cmd<'msg> =
        [ fun _ ->
              match current with
              | None -> Logger.warn LogArea.Platform (obj ()) "Clipboard.copy: no clipboard attached"
              | Some clipboard ->
                  clipboard
                      .SetText(text, CancellationToken.None)
                      .AsTask()
                      .ContinueWith(fun (completed: Task) ->
                          if completed.IsFaulted then
                              Logger.warn
                                  LogArea.Platform
                                  (obj ())
                                  (sprintf "Clipboard write failed: %O" completed.Exception))
                  |> ignore ]

    let private started (work: IClipboard -> Task) (failed: string -> unit) =
        match current with
        | None -> failed "no clipboard attached"
        | Some clipboard ->
            (work clipboard)
                .ContinueWith(fun (completed: Task) ->
                    if completed.IsFaulted then
                        failed (completed.Exception.GetBaseException().Message))
            |> ignore

    /// Copies one thing in several forms, the richest first: HTML and text, or an image. Failures are logged.
    let copyData (items: ClipboardItem list) : Cmd<'msg> =
        [ fun _ ->
              started (fun clipboard -> clipboard.SetData(items, CancellationToken.None).AsTask()) (fun problem ->
                  Logger.warn LogArea.Platform (obj ()) $"Clipboard write failed: {problem}") ]

    /// Reads the first of some kinds that the clipboard has: `[ ClipboardKind.Html; ClipboardKind.Text ]`.
    let readData (kinds: string list) (onItem: ClipboardItem option -> 'msg) : Cmd<'msg> =
        [ fun dispatch ->
              match current with
              | None -> dispatch (onItem None)
              | Some clipboard ->
                  clipboard
                      .GetData(kinds, CancellationToken.None)
                      .AsTask()
                      .ContinueWith(fun (completed: Task<ClipboardItem option>) ->
                          dispatch (onItem (if completed.IsFaulted then None else completed.Result)))
                  |> ignore ]

    /// Reads the clipboard text (None when empty or not text).
    let read (onText: string option -> 'msg) : Cmd<'msg> =
        [ fun dispatch ->
              match current with
              | None -> dispatch (onText None)
              | Some clipboard ->
                  clipboard
                      .GetText(CancellationToken.None)
                      .AsTask()
                      .ContinueWith(fun (completed: Task<string option>) ->
                          dispatch (onText (if completed.IsFaulted then None else completed.Result)))
                  |> ignore ]
