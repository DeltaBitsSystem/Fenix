namespace Fenix.Engine.Core

open System
open System.IO
open System.Text

/// How the blocks of 4 by 4 texels of a texture are stored. Every card of a desktop reads the three.
type BlockFormat =
    /// One channel, half a byte a texel.
    | Bc4
    /// Two independent channels, a byte a texel.
    | Bc5
    /// Up to four channels, a byte a texel.
    | Bc7

/// A texture compressed for the GPU, with every mip down to one texel, largest first and tightly packed.
type TextureData =
    {
        Format: BlockFormat
        /// The colours are in sRGB, and a shader reads them as light.
        IsSrgb: bool
        Width: int
        Height: int
        Data: ReadOnlyMemory<byte>
    }

module TextureData =
    let blockBytes format =
        match format with
        | Bc4 -> 8
        | Bc5
        | Bc7 -> 16

    let mipCount width height =
        1 + int (floor (log (float (max width height)) / log 2.0 + 1e-9))

    let mipBytes format width height level =
        let blocks side = (max 1 (side >>> level) + 3) / 4
        blocks width * blocks height * blockBytes format

    let totalBytes format width height =
        Seq.sumBy (mipBytes format width height) (seq { 0 .. mipCount width height - 1 })

    let mip level (texture: TextureData) =
        let start =
            Seq.sumBy (mipBytes texture.Format texture.Width texture.Height) (seq { 0 .. level - 1 })

        texture.Data.Slice(start, mipBytes texture.Format texture.Width texture.Height level)

    /// The same texture without its `count` largest mips, for a card with little memory. Copies nothing.
    let withoutLargest count (texture: TextureData) =
        let count = Math.Clamp(count, 0, mipCount texture.Width texture.Height - 1)

        let skipped =
            Seq.sumBy (mipBytes texture.Format texture.Width texture.Height) (seq { 0 .. count - 1 })

        { texture with
            Width = max 1 (texture.Width >>> count)
            Height = max 1 (texture.Height >>> count)
            Data = texture.Data.Slice skipped }

/// A file of textures that are used together, such as the colour, the relief and the gloss of a material.
module TextureFile =
    let private magic = "FXTEXTUR"
    let private version = 1u

    let private nameOf format =
        match format with
        | Bc4 -> "bc4"
        | Bc5 -> "bc5"
        | Bc7 -> "bc7"

    let write (textures: (string * TextureData) list) : byte[] =
        for name, texture in textures do
            if name = "" || name |> Seq.exists Char.IsWhiteSpace then
                invalidArg (nameof textures) $"'{name}' is not the name of a texture."

            let expected = TextureData.totalBytes texture.Format texture.Width texture.Height

            if texture.Data.Length <> expected then
                invalidArg (nameof textures) $"'{name}' needs {expected} bytes and has {texture.Data.Length}."

        let index =
            textures
            |> List.map (fun (name, texture) ->
                let space = if texture.IsSrgb then "srgb" else "linear"
                $"{name} {nameOf texture.Format} {space} {texture.Width} {texture.Height}")
            |> String.concat "\n"

        let chunks =
            textures
            |> List.mapi (fun number (_, texture) ->
                { Id = $"T%03d{number}"
                  Data = texture.Data })

        let strides =
            dict
                [ "INDX", 1
                  for number, (_, texture) in List.indexed textures do
                      $"T%03d{number}", TextureData.blockBytes texture.Format ]

        { Id = "INDX"
          Data = ReadOnlyMemory(Encoding.UTF8.GetBytes index) }
        :: chunks
        |> ChunkFile.writePacked magic version (fun id -> strides[id])

    let read (path: string) (bytes: byte[]) : Result<Map<string, TextureData>, AssetError> =
        let parse (file: ChunkFile) (number: int) (line: string) =
            let data =
                match ChunkFile.tryChunk $"T%03d{number}" file with
                | Some chunk -> chunk.Data
                | None -> ReadOnlyMemory.Empty

            match line.Split ' ' with
            | [| name; format; space; width; height |] ->
                match
                    List.tryFind (fun known -> nameOf known = format) [ Bc4; Bc5; Bc7 ],
                    Int32.TryParse width,
                    Int32.TryParse height
                with
                | Some format, (true, width), (true, height) when
                    width > 0
                    && height > 0
                    && width <= 16384
                    && height <= 16384
                    && data.Length = TextureData.totalBytes format width height
                    ->
                    Some(
                        name,
                        { Format = format
                          IsSrgb = (space = "srgb")
                          Width = width
                          Height = height
                          Data = data }
                    )
                | _ -> None
            | _ -> None

        ChunkFile.read path magic version bytes
        |> Result.bind (fun file ->
            match ChunkFile.tryChunk "INDX" file with
            | None -> Error(AssetInvalid(path, "it has no index"))
            | Some index ->
                let lines = Encoding.UTF8.GetString(index.Data.Span).Split '\n'
                let textures = lines |> Array.mapi (parse file) |> Array.choose id

                if textures.Length = lines.Length then
                    Ok(Map.ofArray textures)
                else
                    Error(AssetInvalid(path, "its index does not describe its textures")))

    let load (path: string) =
        if File.Exists path then
            read path (File.ReadAllBytes path)
        else
            Error(AssetMissing path)
