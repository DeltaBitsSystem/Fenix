namespace Fenix.IDE

open System
open System.IO
open System.Xml.Linq
open Fenix.Core

type FileKind =
    | FSharp
    | Designer
    | Resource

type ProjectFile =
    { RelativePath: string
      Kind: FileKind
      IsOpen: bool
      IsDirty: bool }

type FenixProject =
    { Name: string
      RootPath: string
      ToolkitRootPath: string option
      Files: ProjectFile list
      ActiveFile: string option }

module ProjectSystem =
    let private resolveProjectPath (rootPath: string) (relativePath: string) =
        if Path.IsPathRooted relativePath then
            Error "La ruta del archivo debe ser relativa al proyecto."
        else
            let root = Path.GetFullPath rootPath
            let fullPath = Path.GetFullPath(Path.Combine(root, relativePath))
            let separator = string Path.DirectorySeparatorChar

            let rootPrefix =
                root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + separator

            let comparison =
                if OperatingSystem.IsWindows() then
                    StringComparison.OrdinalIgnoreCase
                else
                    StringComparison.Ordinal

            if fullPath.StartsWith(rootPrefix, comparison) then
                Ok fullPath
            else
                Error "La ruta del archivo sale de la raiz del proyecto."

    let createProject (rootPath: string) (name: string) : FenixProject =
        Directory.CreateDirectory(rootPath) |> ignore

        { Name = name
          RootPath = rootPath
          ToolkitRootPath = None
          Files = []
          ActiveFile = None }

    let addFile (relativePath: string) (kind: FileKind) (project: FenixProject) : FenixProject =
        let file =
            { RelativePath = relativePath
              Kind = kind
              IsOpen = false
              IsDirty = false }

        { project with
            Files = project.Files @ [ file ] }

    let removeFile (relativePath: string) (project: FenixProject) : FenixProject =
        { project with
            Files = project.Files |> List.filter (fun f -> f.RelativePath <> relativePath) }

    let saveFile (relativePath: string) (content: string) (project: FenixProject) : Result<unit, string> =
        try
            match resolveProjectPath project.RootPath relativePath with
            | Error message -> Error message
            | Ok fullPath ->
                let dir = Path.GetDirectoryName(fullPath)

                if not (Directory.Exists(dir)) then
                    Directory.CreateDirectory(dir) |> ignore

                let temporaryPath =
                    Path.Combine(dir, "." + Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp")

                try
                    File.WriteAllText(temporaryPath, content)
                    File.Move(temporaryPath, fullPath, true)
                    Ok()
                finally
                    if File.Exists temporaryPath then
                        File.Delete temporaryPath
        with ex ->
            Error ex.Message

    let loadFile (relativePath: string) (project: FenixProject) : Result<string, string> =
        try
            match resolveProjectPath project.RootPath relativePath with
            | Error message -> Error message
            | Ok fullPath -> Ok(File.ReadAllText(fullPath))
        with ex ->
            Error ex.Message

    let loadOptionalFile relativePath project =
        try
            resolveProjectPath project.RootPath relativePath
            |> Result.bind (fun fullPath ->
                try
                    Ok(Some(File.ReadAllText fullPath))
                with
                | :? FileNotFoundException -> Ok None
                | :? DirectoryNotFoundException -> Ok None
                | ex -> Error ex.Message)
        with ex ->
            Error ex.Message

    let generateFsproj (project: FenixProject) : string =
        let element name (value: string) = XElement(XName.Get name, value)

        let fsFiles =
            project.Files
            |> List.filter (fun f -> f.Kind = FSharp)
            |> List.map (fun f -> XElement(XName.Get "Compile", XAttribute(XName.Get "Include", f.RelativePath)))

        let document =
            XElement(
                XName.Get "Project",
                XAttribute(XName.Get "Sdk", "Microsoft.NET.Sdk"),
                XElement(XName.Get "PropertyGroup", element "OutputType" "WinExe", element "TargetFramework" "net10.0"),
                XElement(XName.Get "ItemGroup", fsFiles)
            )

        match project.ToolkitRootPath with
        | None -> ()
        | Some toolkitRoot ->
            document.AddFirst(
                XElement(
                    XName.Get "Import",
                    XAttribute(XName.Get "Project", Path.Combine(toolkitRoot, "Directory.Packages.props"))
                )
            )

            let references =
                [ "src/Fenix.Elmish/Fenix.Elmish.fsproj"
                  "src/Platform/Fenix.Platform.Sdl/Fenix.Platform.Sdl.fsproj"
                  "src/Presentation/Fenix.Presentation.Skia.Sdl/Fenix.Presentation.Skia.Sdl.fsproj" ]
                |> List.map (fun path ->
                    XElement(
                        XName.Get "ProjectReference",
                        XAttribute(XName.Get "Include", Path.Combine(toolkitRoot, path))
                    ))

            document.Add(XElement(XName.Get "ItemGroup", references))

        document.ToString()

    let saveProject (project: FenixProject) : Result<unit, string> =
        try
            saveFile (project.Name + ".fsproj") (generateFsproj project) project
        with ex ->
            Error ex.Message
