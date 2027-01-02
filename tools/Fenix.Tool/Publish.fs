module Fenix.Tool.Publish

open System
open System.Diagnostics
open System.IO
open System.IO.Compression
open System.Runtime.InteropServices
open Fenix.Engine.Core

type Options =
    {
        Project: string
        /// Such as win-x64.
        Runtime: string
        /// Where the folder and the archive of the game go.
        Target: string
        Name: string
        /// One executable with the libraries of .NET inside, instead of a folder full of them.
        IsSingleFile: bool
        /// More properties for MSBuild, as NAME=VALUE.
        Properties: string list
        /// Names, as *.bin, of the files that are packed without losing anything. The game must read them with AssetFile.
        Packed: string list
    }

let private megabytes (bytes: int64) = $"{float bytes / 1e6:f1} MB"

let private run (file: string) (arguments: string list) =
    let info = ProcessStartInfo(file, UseShellExecute = false)
    List.iter info.ArgumentList.Add arguments
    use child = Process.Start info
    child.WaitForExit()
    child.ExitCode

/// A mark that this folder was made here, so that only such a folder is ever replaced.
let private mark = ".fenix-package"

/// Packs the files of a folder whose names match any of these, where it makes them smaller.
let private pack (folder: string) (names: string list) =
    for name in names do
        let mutable before, after = 0L, 0L

        for path in Directory.GetFiles(folder, name, SearchOption.AllDirectories) do
            let bytes = File.ReadAllBytes path
            before <- before + bytes.LongLength

            match AssetFile.tryPack bytes with
            | Some packed ->
                File.WriteAllBytes(path + AssetFile.packedExtension, packed)
                File.Delete path
                after <- after + packed.LongLength
            | None -> after <- after + bytes.LongLength

        printfn $"{name}: {megabytes before} packed into {megabytes after}"

/// Publishes a game as its players get it: with .NET inside, compiled ahead of time so it opens fast, without what only
/// a programmer uses, and in an archive.
let package options =
    let folder = Path.Combine(options.Target, options.Name)
    let archive = folder + ".zip"

    if options.Name = "" || options.Name <> Path.GetFileName options.Name then
        Error $"'{options.Name}' is not a name for a folder."
    elif
        Directory.Exists folder
        && not (File.Exists(folder + mark))
        && Directory.EnumerateFileSystemEntries folder |> Seq.isEmpty |> not
    then
        Error $"{folder} has files that this command did not put there. Choose another folder, or empty it."
    else
        if Directory.Exists folder then
            Directory.Delete(folder, true)

        Directory.CreateDirectory folder |> ignore
        File.WriteAllText(folder + mark, "")

        let properties =
            [ "PublishReadyToRun=true"
              "DebugType=none"
              "DebugSymbols=false"
              // Fenix brings the GPU library of the machine that builds unless told which one the package is for.
              $"FenixRuntimes={options.Runtime}"
              if options.IsSingleFile then
                  "PublishSingleFile=true"
                  "IncludeNativeLibrariesForSelfExtract=true"
                  "EnableCompressionInSingleFile=true"
              yield! options.Properties ]

        let code =
            run
                "dotnet"
                ([ "publish"
                   options.Project
                   "-c"
                   "Release"
                   "-r"
                   options.Runtime
                   "--self-contained"
                   "true" ]
                 @ [ "-o"; folder; "--nologo"; "-v"; "quiet" ]
                 @ [ for property in properties -> "-p:" + property ])

        if code <> 0 then
            Error $"dotnet publish ended with code {code}."
        else
            pack folder options.Packed
            File.Delete archive

            ZipFile.CreateFromDirectory(folder, archive, CompressionLevel.SmallestSize, true)

            let files = DirectoryInfo(folder).GetFiles("*", SearchOption.AllDirectories)
            printfn $"{folder}: {files.Length} files, {megabytes (files |> Array.sumBy _.Length)}"
            printfn $"{archive}: {megabytes (FileInfo(archive).Length)}"
            Ok()

let standard project =
    { Project = project
      Runtime = RuntimeInformation.RuntimeIdentifier
      Target = Path.Combine("artifacts", "package")
      Name = Path.GetFileNameWithoutExtension(project.TrimEnd('/', '\\'))
      IsSingleFile = false
      Properties = []
      Packed = [] }
