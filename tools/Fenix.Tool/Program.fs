module Fenix.Tool.Program

open System
open System.IO

let private usage =
    """fenix <command>
  textures <recipe.json> [files]    compresses the images of a recipe into texture files
      --images <folder>             where the images are, and where the missing ones are downloaded
      --out <folder>                where the texture files go
  inspect <file.texture>            what a texture file holds and how much it takes on disk and on the card
  publish <project>                 the game as its players get it: with .NET inside, compiled ahead and archived
      --runtime <id>                the system it is for, such as win-x64; this one when missing
      --name <name>                 the name of the folder and of the archive
      --out <folder>                where they go
      --single-file                 one executable instead of a folder of libraries
      --pack <*.bin>                files of data to pack without losing anything; may be repeated
      --property <NAME=VALUE>       one more property for MSBuild; may be repeated"""

/// Splits what starts with two dashes, with its value, from the rest.
let rec private split flags (args: string list) =
    match args with
    | flag :: rest when List.contains flag flags ->
        let options, others = split flags rest
        (flag, "") :: options, others
    | option :: value :: rest when option.StartsWith "--" ->
        let options, others = split flags rest
        (option, value) :: options, others
    | option :: _ when option.StartsWith "--" -> failwith $"{option} needs a value."
    | other :: rest ->
        let options, others = split flags rest
        options, other :: others
    | [] -> [], []

let private only known options =
    match options |> List.tryFind (fun (name, _) -> not (List.contains name known)) with
    | Some(name, _) -> failwith $"{name} is not an option of this command."
    | None -> ()

let private all name options =
    options
    |> List.choose (fun (known, value) -> if known = name then Some value else None)

let private option name fallback options =
    options
    |> List.tryFindBack (fun (known, _) -> known = name)
    |> Option.map snd
    |> Option.defaultValue fallback

let private run args =
    match args with
    | "textures" :: rest ->
        match split [] rest with
        | options, recipe :: files ->
            only [ "--images"; "--out" ] options

            let beside =
                match Path.GetDirectoryName(Path.GetFullPath recipe) with
                | null -> "."
                | folder -> folder

            Textures.build recipe (option "--images" beside options) (option "--out" beside options) files
        | _ -> Error usage
    | [ "inspect"; file ] -> Textures.inspect file
    | "publish" :: rest ->
        match split [ "--single-file" ] rest with
        | options, [ project ] ->
            only [ "--runtime"; "--name"; "--out"; "--single-file"; "--pack"; "--property" ] options
            let standard = Publish.standard project

            Publish.package
                { standard with
                    Runtime = option "--runtime" standard.Runtime options
                    Name = option "--name" standard.Name options
                    Target = option "--out" standard.Target options
                    IsSingleFile = List.exists (fun (name, _) -> name = "--single-file") options
                    Packed = all "--pack" options
                    Properties = all "--property" options }
        | _ -> Error usage
    | _ -> Error usage

[<EntryPoint>]
let main args =
    let result =
        try
            run (List.ofArray args)
        with error ->
            Error error.Message

    match result with
    | Ok() -> 0
    | Error message ->
        eprintfn "%s" message
        1
