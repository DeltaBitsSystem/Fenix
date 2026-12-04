namespace Fenix.Desktop

open System
open System.Diagnostics
open System.IO
open Fenix.Core
open Fenix.Elmish

/// Opens URLs, files and folders with the user's default application.
module Shell =
    let private launcher () =
        if OperatingSystem.IsWindows() then None
        elif OperatingSystem.IsMacOS() then Some "open"
        else Some "xdg-open"

    /// Opens a URL, file or folder. Returns an error message on failure.
    let openTarget (target: string) : Result<unit, string> =
        try
            let info =
                match launcher () with
                | None -> ProcessStartInfo(target, UseShellExecute = true)
                | Some command ->
                    let info = ProcessStartInfo(command, UseShellExecute = false)
                    info.ArgumentList.Add target
                    info

            use _ = Process.Start info
            Ok()
        with error ->
            Error error.Message

    /// Opens a folder, creating it first if needed.
    let openFolder (path: string) : Result<unit, string> =
        try
            Directory.CreateDirectory path |> ignore
            openTarget path
        with error ->
            Error error.Message

    /// `openTarget` as a command; failures are logged.
    let open' (target: string) : Cmd<'msg> =
        [ fun _ ->
              match openTarget target with
              | Ok() -> ()
              | Error message ->
                  Logger.warn LogArea.Platform (obj ()) (sprintf "Shell.open '%s' failed: %s" target message) ]
