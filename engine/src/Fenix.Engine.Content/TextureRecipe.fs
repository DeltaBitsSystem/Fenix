namespace Fenix.Engine.Content

open System
open System.IO
open System.Net.Http
open System.Security.Cryptography
open System.Text.Json
open Fenix.Core
open Fenix.Engine.Core
open Fenix.Render

/// Where an image came from, so that anybody can fetch the same one again.
type ImageSource =
    {
        Url: string
        /// In hexadecimal.
        Sha256: string
    }

type TextureImage =
    | Whole of file: string
    /// Red, green, blue and alpha, each from a channel (0 to 3) of a file. Those missing are full.
    | Channels of (string * int) list

type TextureSize =
    /// Shrinks by halves until no side is above this many texels.
    | Largest of int
    /// Exactly this width and height.
    | Exactly of int * int

type TextureStep =
    { Name: string
      Kind: TextureKind
      Size: TextureSize
      Image: TextureImage }

/// Which images make which texture files: what a project keeps in its repository instead of the steps done by hand.
///
///     { "sources": { "brick.jpg": { "url": "https://...", "sha256": "..." } },
///       "files": { "brick.texture": {
///         "color": { "kind": "color", "size": [2048, 2048], "image": "brick.jpg" },
///         "surface": { "kind": "data", "size": 1024, "image": ["arm.jpg:r", "arm.jpg:g", "arm.jpg:b", "height.jpg:r"] } } } }
type TextureRecipe =
    { Sources: Map<string, ImageSource>
      Files: (string * TextureStep list) list }

module TextureRecipe =
    let private kindOf name =
        match name with
        | "color" -> TextureKind.Color
        | "data" -> TextureKind.Data
        | "normal" -> TextureKind.Normal
        | "relief" -> TextureKind.Relief
        | "mask" -> TextureKind.Mask
        | other -> failwith $"'{other}' is not a kind of texture: color, data, normal, relief or mask."

    let private channelOf (text: string) =
        match text.LastIndexOf ':' with
        | at when at > 0 && at = text.Length - 2 && "rgba".Contains text[at + 1] ->
            text.Substring(0, at), "rgba".IndexOf text[at + 1]
        | _ -> failwith $"'{text}' does not say a file and a channel, such as 'stone.jpg:r'."

    let private sizeOf (size: JsonElement) =
        let side (value: JsonElement) =
            match value.GetInt32() with
            | side when side > 0 && side <= 16384 -> side
            | side -> failwith $"A texture cannot have a side of {side}."

        if size.ValueKind = JsonValueKind.Array then
            Exactly(side size[0], side size[1])
        else
            Largest(side size)

    /// A file name alone: a recipe does not reach outside of its folders.
    let private fileName (name: string) =
        if name = "" || name <> Path.GetFileName name || name = ".." then
            failwith $"'{name}' is not the name of a file."

        name

    let parse (json: string) : Result<TextureRecipe, string> =
        try
            use document = JsonDocument.Parse json
            let text (element: JsonElement) (name: string) = element.GetProperty(name).GetString()

            let sources =
                match document.RootElement.TryGetProperty "sources" with
                | true, sources ->
                    Map.ofList
                        [ for source in sources.EnumerateObject() do
                              fileName source.Name,
                              { Url = text source.Value "url"
                                Sha256 = text source.Value "sha256" } ]
                | _ -> Map.empty

            let files =
                [ for file in document.RootElement.GetProperty("files").EnumerateObject() do
                      fileName file.Name,
                      [ for step in file.Value.EnumerateObject() do
                            let image = step.Value.GetProperty "image"

                            { Name = step.Name
                              Kind = kindOf (text step.Value "kind")
                              Size = sizeOf (step.Value.GetProperty "size")
                              Image =
                                if image.ValueKind = JsonValueKind.Array then
                                    Channels
                                        [ for channel in image.EnumerateArray() -> channelOf (channel.GetString()) ]
                                else
                                    Whole(fileName (image.GetString())) } ] ]

            Ok { Sources = sources; Files = files }
        with error ->
            Error error.Message

    /// The images a file of the recipe is made from.
    let images (steps: TextureStep list) =
        steps
        |> List.collect (fun step ->
            match step.Image with
            | Whole file -> [ file ]
            | Channels channels -> List.map fst channels)
        |> List.distinct

    /// Downloads the images that are not in the folder yet, and keeps only what matches its hash.
    let fetch (folder: string) (recipe: TextureRecipe) (report: string -> unit) : Result<unit, string> =
        let missing =
            recipe.Sources
            |> Map.toList
            |> List.filter (fun (name, _) -> not (File.Exists(Path.Combine(folder, name))))

        if missing.IsEmpty then
            Ok()
        else
            Directory.CreateDirectory folder |> ignore
            use client = new HttpClient()
            client.DefaultRequestHeaders.UserAgent.ParseAdd "fenix"

            try
                for name, source in missing do
                    let bytes = client.GetByteArrayAsync(source.Url).GetAwaiter().GetResult()
                    let actual = Convert.ToHexString(SHA256.HashData bytes)

                    if not (actual.Equals(source.Sha256, StringComparison.OrdinalIgnoreCase)) then
                        failwith $"{name} is not the image the recipe describes: its SHA-256 is {actual}."

                    File.WriteAllBytes(Path.Combine(folder, name), bytes)
                    report $"fetched {name}"

                Ok()
            with error ->
                Error error.Message

    let private load (folder: string) (name: string) =
        let path = Path.Combine(folder, name)

        if not (File.Exists path) then
            failwith $"The image {path} is missing."

        match ImageFile.decode (File.ReadAllBytes path) with
        | Ok image -> image
        | Error message -> failwith $"{name}: {message}"

    /// The image of a step, put together from the files of the folder.
    let image (folder: string) (step: TextureStep) : ImageData =
        match step.Image with
        | Whole file -> load folder file
        | Channels channels ->
            let files =
                channels
                |> List.map fst
                |> List.distinct
                |> List.map (fun name -> name, load folder name)
                |> Map.ofList

            let first = files[fst channels.Head]
            let pixels = Array.create (first.Width * first.Height * 4) 255uy

            channels
            |> List.iteri (fun target (name, source) ->
                let image = files[name]

                if image.Width <> first.Width || image.Height <> first.Height then
                    failwith $"{name} and {fst channels.Head} are not the same size."

                for index in 0 .. first.Width * first.Height - 1 do
                    pixels[index * 4 + target] <- image.Pixels[index * 4 + source])

            { first with Pixels = pixels }

    /// Makes one file. Gives its bytes and, for each texture that did not shrink, its quality in decibels.
    let build (folder: string) (steps: TextureStep list) : byte[] * (string * float) list =
        let made =
            steps
            |> List.map (fun step ->
                let image = image folder step

                let image, largest =
                    match step.Size with
                    | Largest side -> image, side
                    | Exactly(width, height) -> TextureBuilder.resize step.Kind width height image, max width height

                let texture = TextureBuilder.ofImage step.Kind largest image

                let quality =
                    if texture.Width = image.Width then
                        Some(step.Name, TextureBuilder.quality step.Kind image texture)
                    else
                        None

                (step.Name, texture), quality)

        TextureFile.write (List.map fst made), List.choose snd made
