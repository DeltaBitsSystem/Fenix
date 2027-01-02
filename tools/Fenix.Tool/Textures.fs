module Fenix.Tool.Textures

open System
open System.Diagnostics
open System.IO
open Fenix.Engine.Content
open Fenix.Engine.Core

let private megabytes (bytes: int64) = $"{float bytes / 1e6:f1} MB"

/// Makes the texture files of a recipe, or only those named.
let build recipePath images target (only: string list) =
    match TextureRecipe.parse (File.ReadAllText recipePath) with
    | Error message -> Error $"{recipePath}: {message}"
    | Ok recipe ->
        match
            only
            |> List.tryFind (fun name -> recipe.Files |> List.forall (fun (file, _) -> file <> name))
        with
        | Some name -> Error $"The recipe makes no '{name}'."
        | None ->
            TextureRecipe.fetch images recipe (printfn "%s")
            |> Result.map (fun () ->
                Directory.CreateDirectory target |> ignore
                let started = Stopwatch.GetTimestamp()

                let make (name, steps) =
                    let bytes, quality = TextureRecipe.build images steps
                    File.WriteAllBytes(Path.Combine(target, name), bytes)

                    let notes =
                        quality
                        |> List.map (fun (name, decibels) -> $"{name} {decibels:f1} dB")
                        |> String.concat ", "

                    printfn $"{name, -36} {megabytes bytes.LongLength, 9}   {notes}"
                    bytes.LongLength

                // Decoding an image takes one core: a few files at a time keep them all busy without much memory.
                let sizes =
                    recipe.Files
                    |> List.filter (fun (name, _) -> only.IsEmpty || List.contains name only)
                    |> Array.ofList
                    |> Array.chunkBySize 4
                    |> Array.collect (Array.Parallel.map make)

                let seconds = Stopwatch.GetElapsedTime(started).TotalSeconds
                printfn $"{megabytes (Array.sum sizes)} in {seconds:f0} s")

/// What a texture file holds.
let inspect (path: string) =
    match TextureFile.load path with
    | Error error -> Error(AssetError.describe error)
    | Ok textures ->
        let stored = FileInfo(path).Length
        let mutable onCard = 0L

        for KeyValue(name, texture) in textures do
            onCard <- onCard + int64 texture.Data.Length
            let space = if texture.IsSrgb then "sRGB" else "linear"

            printfn
                $"{name, -12} {texture.Format} {space} {texture.Width}x{texture.Height}, {megabytes (int64 texture.Data.Length)} on the card"

        printfn $"{megabytes stored} on disk, {megabytes onCard} on the card"
        Ok()
