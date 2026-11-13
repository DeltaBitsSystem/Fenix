namespace Fenix.IDE

open System
open System.IO
open Fenix.Designer

module StudioDesign =
    [<Literal>]
    let private resourceName = "Fenix.IDE.Studio.fenix.json"

    let designPath =
        Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "Studio.fenix.json"))

    let projectPath =
        Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "Fenix.IDE.fsproj"))

    let private readEmbedded () =
        let assembly = Reflection.Assembly.GetExecutingAssembly()

        match assembly.GetManifestResourceStream resourceName with
        | null -> Error "El diseño de Studio no está empaquetado."
        | stream ->
            use reader = new StreamReader(stream)
            Ok(reader.ReadToEnd())

    let load () =
        let candidates =
            [ Environment.GetEnvironmentVariable "FENIX_STUDIO_DESIGN"
              designPath
              Path.Combine(AppContext.BaseDirectory, "Studio.fenix.json") ]
            |> List.filter (fun path -> not (String.IsNullOrWhiteSpace path) && File.Exists path)

        let rec loadFirst =
            function
            | [] -> readEmbedded () |> Result.bind DesignerSerializer.deserialize
            | path :: rest ->
                match DesignerSerializer.load path with
                | Ok root -> Ok root
                | Error _ -> loadFirst rest

        loadFirst candidates

    let document = lazy (load ())

    let isStudioPath (path: string) =
        try
            not (String.IsNullOrWhiteSpace path)
            && String.Equals(Path.GetFullPath path, designPath, StringComparison.OrdinalIgnoreCase)
        with _ ->
            false
