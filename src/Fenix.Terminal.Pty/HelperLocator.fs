namespace Fenix.Terminal.Pty

open System
open System.IO
open System.Runtime.InteropServices

module HelperLocator =

    let executableName =
        if OperatingSystem.IsWindows() then
            "fenix-pty.exe"
        else
            "fenix-pty"

    let normalizeRid () =
        let architecture =
            match RuntimeInformation.ProcessArchitecture with
            | Architecture.X64 -> Some "x64"
            | Architecture.Arm64 -> Some "arm64"
            | Architecture.X86 -> Some "x86"
            | Architecture.Arm -> Some "arm"
            | _ -> None

        match architecture with
        | Some arch when OperatingSystem.IsWindows() -> sprintf "win-%s" arch
        | Some arch when OperatingSystem.IsMacOS() -> sprintf "osx-%s" arch
        | Some arch when OperatingSystem.IsLinux() -> sprintf "linux-%s" arch
        | _ -> RuntimeInformation.RuntimeIdentifier

    let candidates (baseDirectory: string) (rid: string) (overridePath: string option) =
        [ match overridePath with
          | Some path when not (String.IsNullOrWhiteSpace path) -> yield path
          | _ -> ()

          yield Path.Combine(baseDirectory, "runtimes", rid, "native", executableName)
          yield Path.Combine(baseDirectory, executableName) ]

    let locateIn (baseDirectory: string) (rid: string) (overridePath: string option) =
        let paths = candidates baseDirectory rid overridePath

        match paths |> List.tryFind File.Exists with
        | Some path -> Ok path
        | None -> Error(sprintf "fenix-pty was not found. Searched: %s" (String.concat ", " paths))

    let locate () =
        let overridePath =
            Environment.GetEnvironmentVariable("FENIX_PTY_PATH") |> Option.ofObj

        locateIn AppContext.BaseDirectory (normalizeRid ()) overridePath

    let isAvailable () = locate () |> Result.isOk
