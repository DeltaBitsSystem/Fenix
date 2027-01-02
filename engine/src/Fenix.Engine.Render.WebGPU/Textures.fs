namespace Fenix.Engine.Render.WebGPU

open Fenix.Engine.Core
open Fenix.Gpu

/// Takes the textures of `TextureFile` to the card as they are, without decompressing anything.
module GpuTextures =
    let formatOf (texture: TextureData) =
        match texture.Format, texture.IsSrgb with
        | Bc4, _ -> TextureFormat.BC4RUnorm
        | Bc5, _ -> TextureFormat.BC5RGUnorm
        | Bc7, true -> TextureFormat.BC7RGBAUnormSrgb
        | Bc7, false -> TextureFormat.BC7RGBAUnorm

    /// One layer for each texture, which must all be alike.
    let createArray (gpu: GpuDevice) label (textures: TextureData[]) : GpuTexture =
        let first = textures[0]

        let describe (texture: TextureData) =
            $"{texture.Width}x{texture.Height} {formatOf texture}"

        match textures |> Array.tryFind (fun texture -> describe texture <> describe first) with
        | Some other -> invalidArg (nameof textures) $"'{label}' mixes {describe first} with {describe other}."
        | None -> ()

        let mips = TextureData.mipCount first.Width first.Height

        let texture =
            gpu.CreateTexture(
                TextureSpec.create
                    label
                    first.Width
                    first.Height
                    (formatOf first)
                    (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                |> TextureSpec.withLayers textures.Length
                |> TextureSpec.withMips mips
            )

        for layer in 0 .. textures.Length - 1 do
            for level in 0 .. mips - 1 do
                let region =
                    { TextureRegion.mip level first.Width first.Height with
                        Layer = layer }

                let pitch = TextureFormats.bytesPerRow (formatOf first) region.Width
                texture.Write(region, pitch, (TextureData.mip level textures[layer]).Span)

        texture

    let create gpu label (texture: TextureData) = createArray gpu label [| texture |]
