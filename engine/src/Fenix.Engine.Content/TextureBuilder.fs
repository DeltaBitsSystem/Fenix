namespace Fenix.Engine.Content

open System
open System.Numerics
open System.Threading.Tasks
open Fenix.Core
open Fenix.Engine.Core

/// What the channels of an image mean, which decides how it shrinks and how it is stored.
type TextureKind =
    /// What the eye sees, in sRGB. Shrinks as light does. BC7.
    | Color
    /// Independent numbers, such as occlusion, roughness, metal and height. BC7.
    | Data
    /// A direction, X in red and Y in green. Keeps its length as it shrinks; the shader works out Z. BC5.
    | Normal
    /// A direction in red, green and blue, and how rough it is in alpha. A mip whose directions disagree is rougher, so a
    /// bumpy surface keeps its dull look from afar. BC7.
    | Relief
    /// One number, in red. BC4.
    | Mask

module TextureBuilder =
    let private toLight =
        Array.init 256 (fun value ->
            let value = float32 value / 255f

            if value <= 0.04045f then
                value / 12.92f
            else
                MathF.Pow((value + 0.055f) / 1.055f, 2.4f))

    let private ofLight (value: float32) =
        let value =
            if value <= 0.0031308f then
                value * 12.92f
            else
                1.055f * MathF.Pow(value, 1f / 2.4f) - 0.055f

        byte (Math.Clamp(value * 255f + 0.5f, 0f, 255f))

    let private ofShare (value: float32) =
        byte (Math.Clamp(value * 255f + 0.5f, 0f, 255f))

    let private towards (direction: Vector3) =
        if direction.LengthSquared() > 1e-8f then
            Vector3.Normalize direction
        else
            Vector3.UnitZ

    /// The mean of several texels, as one of this kind.
    let private settle kind (mean: Vector4) =
        match kind with
        | Normal when mean.LengthSquared() > 1e-8f -> Vector4.Normalize mean
        | Relief ->
            let direction = Vector3(mean.X, mean.Y, mean.Z)
            let spread = Math.Clamp(1f - direction.Length(), 0f, 1f)
            Vector4(towards direction, min 1f (mean.W + spread * 0.5f))
        | _ -> mean

    let private unpack kind (pixels: byte[]) =
        Array.init (pixels.Length / 4) (fun index ->
            let value channel = pixels[index * 4 + channel]
            let share channel = float32 (value channel) / 255f

            match kind with
            | Color -> Vector4(toLight[int (value 0)], toLight[int (value 1)], toLight[int (value 2)], share 3)
            | Data
            | Mask -> Vector4(share 0, share 1, share 2, share 3)
            | Normal ->
                let x = share 0 * 2f - 1f
                let y = share 1 * 2f - 1f
                Vector4(x, y, MathF.Sqrt(max 0f (1f - x * x - y * y)), 0f)
            | Relief ->
                let direction = Vector3(share 0, share 1, share 2) * 2f - Vector3.One
                // What adds up is the spread of the highlight, which grows with the fourth power of the roughness.
                Vector4(towards direction, MathF.Pow(share 3, 4f)))

    let private pack kind (texels: Vector4[]) =
        let pixels = Array.zeroCreate<byte> (texels.Length * 4)

        Parallel.For(
            0,
            (texels.Length + 4095) / 4096,
            fun stretch ->
                for index in stretch * 4096 .. min texels.Length ((stretch + 1) * 4096) - 1 do
                    let value = texels[index]
                    let at = index * 4

                    match kind with
                    | Color ->
                        pixels[at] <- ofLight value.X
                        pixels[at + 1] <- ofLight value.Y
                        pixels[at + 2] <- ofLight value.Z
                        pixels[at + 3] <- ofShare value.W
                    | Data
                    | Mask ->
                        pixels[at] <- ofShare value.X
                        pixels[at + 1] <- ofShare value.Y
                        pixels[at + 2] <- ofShare value.Z
                        pixels[at + 3] <- ofShare value.W
                    | Normal ->
                        pixels[at] <- ofShare (value.X * 0.5f + 0.5f)
                        pixels[at + 1] <- ofShare (value.Y * 0.5f + 0.5f)
                    | Relief ->
                        pixels[at] <- ofShare (value.X * 0.5f + 0.5f)
                        pixels[at + 1] <- ofShare (value.Y * 0.5f + 0.5f)
                        pixels[at + 2] <- ofShare (value.Z * 0.5f + 0.5f)
                        pixels[at + 3] <- ofShare (MathF.Pow(value.W, 0.25f))
        )
        |> ignore

        pixels

    /// Half the size. An odd side repeats its last texel.
    let private halve kind width height (texels: Vector4[]) =
        let wide, high = max 1 (width / 2), max 1 (height / 2)
        let result = Array.zeroCreate<Vector4> (wide * high)

        Parallel.For(
            0,
            high,
            fun y ->
                for x in 0 .. wide - 1 do
                    let at dx dy =
                        texels[min (height - 1) (y * 2 + dy) * width + min (width - 1) (x * 2 + dx)]

                    let mean = (at 0 0 + at 1 0 + at 0 1 + at 1 1) * 0.25f

                    result[y * wide + x] <- settle kind mean
        )
        |> ignore

        result

    let private encodeChannel (texels: byte[]) index (target: Span<byte>) =
        let values = Array.init 16 (fun texel -> texels[texel * 4 + index])
        ChannelBlocks.encode (ReadOnlySpan values) target

    let private decodeChannel (source: ReadOnlySpan<byte>) (texels: byte[]) index =
        let values = Array.zeroCreate<byte> 16
        ChannelBlocks.decode source (Span values)

        for texel in 0..15 do
            texels[texel * 4 + index] <- values[texel]

    /// Another size along one side: each texel is the mean of those it covers.
    let private stretch length (wanted: int) lines (read: int -> int -> Vector4) =
        let result = Array.zeroCreate<Vector4> (wanted * lines)
        let scale = float length / float wanted

        Parallel.For(
            0,
            lines,
            fun line ->
                for index in 0 .. wanted - 1 do
                    let low = float index * scale
                    let high = low + scale
                    let mutable sum = Vector4.Zero

                    for at in int low .. min (length - 1) (int (ceil high) - 1) do
                        let share = min high (float (at + 1)) - max low (float at)
                        sum <- sum + read line at * float32 share

                    result[line * wanted + index] <- sum / float32 scale
        )
        |> ignore

        result

    /// The image at exactly this size, which may change its proportions.
    let resize kind width height (image: ImageData) : ImageData =
        if width = image.Width && height = image.Height then
            image
        else
            let texels = unpack kind image.Pixels

            let wide =
                stretch image.Width width image.Height (fun y x -> texels[y * image.Width + x])

            let turned = stretch image.Height height width (fun x y -> wide[y * width + x])

            { Width = width
              Height = height
              Pixels =
                Array.init (width * height) (fun index -> settle kind turned[index % width * height + index / width])
                |> pack kind }

    /// Blocks of an image of red, green, blue and alpha. Sides that are not multiples of four repeat their edge.
    let encode format width height (pixels: byte[]) : byte[] =
        let across = (width + 3) / 4
        let down = (height + 3) / 4
        let size = TextureData.blockBytes format
        let result = Array.zeroCreate<byte> (across * down * size)

        Parallel.For(
            0,
            down,
            (fun () -> ColorBlockEncoder()),
            (fun row (_: ParallelLoopState) (encoder: ColorBlockEncoder) ->
                let texels = Array.zeroCreate<byte> 64

                for column in 0 .. across - 1 do
                    for texel in 0..15 do
                        let x = min (width - 1) (column * 4 + texel % 4)
                        let y = min (height - 1) (row * 4 + texel / 4)
                        Buffer.BlockCopy(pixels, (y * width + x) * 4, texels, texel * 4, 4)

                    let target = Span(result, (row * across + column) * size, size)

                    match format with
                    | Bc4 -> encodeChannel texels 0 target
                    | Bc5 ->
                        encodeChannel texels 0 (target.Slice(0, 8))
                        encodeChannel texels 1 (target.Slice(8, 8))
                    | Bc7 -> encoder.Encode(ReadOnlySpan texels, target)

                encoder),
            (fun _ -> ())
        )
        |> ignore

        result

    /// The texels a shader would read from blocks, as red, green, blue and alpha.
    let decode format width height (blocks: ReadOnlyMemory<byte>) : byte[] =
        let across = (width + 3) / 4
        let size = TextureData.blockBytes format
        let pixels = Array.zeroCreate<byte> (width * height * 4)

        Parallel.For(
            0,
            (height + 3) / 4,
            fun row ->
                let texels = Array.zeroCreate<byte> 64

                for column in 0 .. across - 1 do
                    let source = blocks.Span.Slice((row * across + column) * size, size)

                    match format with
                    | Bc7 -> ColorBlocks.decode source (Span texels)
                    | Bc4
                    | Bc5 ->
                        for texel in 0..15 do
                            texels[texel * 4 + 3] <- 255uy

                        decodeChannel (source.Slice(0, 8)) texels 0

                        if format = Bc5 then
                            decodeChannel (source.Slice(8, 8)) texels 1

                    for texel in 0..15 do
                        let x = column * 4 + texel % 4
                        let y = row * 4 + texel / 4

                        if x < width && y < height then
                            Buffer.BlockCopy(texels, texel * 4, pixels, (y * width + x) * 4, 4)
        )
        |> ignore

        pixels

    let formatOf kind =
        match kind with
        | Color
        | Data
        | Relief -> Bc7
        | Normal -> Bc5
        | Mask -> Bc4

    /// Compresses mips that are already made, from the largest to the one of a single texel.
    let ofMips kind (mips: ImageData[]) : TextureData =
        let format = formatOf kind
        let first = mips[0]

        if mips.Length <> TextureData.mipCount first.Width first.Height then
            invalidArg (nameof mips) $"A texture of {first.Width} by {first.Height} does not have {mips.Length} mips."

        { Format = format
          IsSrgb = (kind = Color)
          Width = first.Width
          Height = first.Height
          Data =
            mips
            |> Array.map (fun mip -> encode format mip.Width mip.Height mip.Pixels)
            |> Array.concat
            |> ReadOnlyMemory }

    /// Shrinks an image by halves until no side is above `largest`, and makes and compresses every mip from there.
    let ofImage kind largest (image: ImageData) : TextureData =
        let rec levels width height texels =
            seq {
                if max width height <= largest then
                    { Width = width
                      Height = height
                      Pixels = pack kind texels }

                if max width height > 1 then
                    yield! levels (max 1 (width / 2)) (max 1 (height / 2)) (halve kind width height texels)
            }

        // An image that does not shrink goes in as it came, without a trip through light and back.
        let first = unpack kind image.Pixels

        levels image.Width image.Height first
        |> Array.ofSeq
        |> Array.mapi (fun index mip ->
            if index = 0 && mip.Width = image.Width && mip.Height = image.Height then
                image
            else
                mip)
        |> ofMips kind

    /// How far the largest mip stays from the image it came from, in decibels: 40 is hard to see and 45 is not seen.
    /// Counts only the channels the texture keeps.
    let quality kind (image: ImageData) (texture: TextureData) =
        let decoded =
            decode texture.Format texture.Width texture.Height (TextureData.mip 0 texture)

        let channels =
            match kind with
            | Color -> 3
            | Data
            | Relief -> 4
            | Normal -> 2
            | Mask -> 1

        let mutable sum = 0.0

        for index in 0 .. image.Width * image.Height - 1 do
            for channel in 0 .. channels - 1 do
                let miss =
                    float image.Pixels[index * 4 + channel] - float decoded[index * 4 + channel]

                sum <- sum + miss * miss

        let mean = sum / float (image.Width * image.Height * channels)

        if mean = 0.0 then
            Double.PositiveInfinity
        else
            10.0 * log10 (255.0 * 255.0 / mean)
