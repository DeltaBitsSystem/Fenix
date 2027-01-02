namespace Fenix.Engine.Content

open System
open System.Numerics

/// How a mode of BC7 spends the 128 bits of a block.
[<Struct>]
type internal ColorMode =
    {
        Number: int
        Subsets: int
        /// Bits of each channel of an end, without the one that may complete them.
        Bits: int
        /// The lowest bit of every channel of an end is one and the same: 1 when both ends of a subset share it
        /// too, 2 when each end has its own.
        Completing: int
        IndexBits: int
        HasAlpha: bool
    }

module internal ColorModes =
    /// Two shapes, colour alone, many steps.
    let one =
        { Number = 1
          Subsets = 2
          Bits = 6
          Completing = 1
          IndexBits = 3
          HasAlpha = false }

    /// Two shapes, colour alone, exact ends.
    let three =
        { Number = 3
          Subsets = 2
          Bits = 7
          Completing = 2
          IndexBits = 2
          HasAlpha = false }

    /// One line through four channels, with sixteen steps.
    let six =
        { Number = 6
          Subsets = 1
          Bits = 7
          Completing = 2
          IndexBits = 4
          HasAlpha = true }

    /// Two shapes of four channels.
    let seven =
        { Number = 7
          Subsets = 2
          Bits = 5
          Completing = 2
          IndexBits = 2
          HasAlpha = true }

    let weights =
        [| [||]
           [||]
           [| 0; 21; 43; 64 |]
           [| 0; 9; 18; 27; 37; 46; 55; 64 |]
           [| 0; 4; 9; 13; 17; 21; 26; 30; 34; 38; 43; 47; 51; 55; 60; 64 |] |]

    /// Which texels, from the lowest bit, belong to the second subset of each partition of two.
    let partitions =
        [| "0011001100110011"
           "0001000100010001"
           "0111011101110111"
           "0001001100110111"
           "0000000100010011"
           "0011011101111111"
           "0001001101111111"
           "0000000100110111"
           "0000000000010011"
           "0011011111111111"
           "0000000101111111"
           "0000000000010111"
           "0001011111111111"
           "0000000011111111"
           "0000111111111111"
           "0000000000001111"
           "0000100011101111"
           "0111000100000000"
           "0000000010001110"
           "0111001100010000"
           "0011000100000000"
           "0000100011001110"
           "0000000010001100"
           "0111001100110001"
           "0011000100010000"
           "0000100010001100"
           "0110011001100110"
           "0011011001101100"
           "0001011111101000"
           "0000111111110000"
           "0111000110001110"
           "0011100110011100"
           "0101010101010101"
           "0000111100001111"
           "0101101001011010"
           "0011001111001100"
           "0011110000111100"
           "0101010110101010"
           "0110100101101001"
           "0101101010100101"
           "0111001111001110"
           "0001001111001000"
           "0011001001001100"
           "0011101111011100"
           "0110100110010110"
           "0011110011000011"
           "0110011010011001"
           "0000011001100000"
           "0100111001000000"
           "0010011100100000"
           "0000001001110010"
           "0000010011100100"
           "0110110010010011"
           "0011011011001001"
           "0110001110011100"
           "0011100111000110"
           "0110110011001001"
           "0110001100111001"
           "0111111010000001"
           "0001100011100111"
           "0000111100110011"
           "0011001111110000"
           "0010001011101110"
           "0100010001110111" |]
        |> Array.map (fun text ->
            text
            |> Seq.mapi (fun index digit -> if digit = '1' then 1 <<< index else 0)
            |> Seq.sum)

    /// The texel of the second subset whose index always starts with a zero, so that bit is not stored.
    let anchors =
        [| 15
           15
           15
           15
           15
           15
           15
           15
           15
           15
           15
           15
           15
           15
           15
           15
           15
           2
           8
           2
           2
           8
           8
           15
           2
           8
           2
           2
           8
           8
           2
           2
           15
           15
           6
           8
           2
           8
           15
           15
           2
           8
           2
           2
           2
           15
           15
           6
           6
           2
           6
           8
           15
           15
           2
           2
           15
           15
           15
           15
           15
           2
           2
           15 |]

    let expand (value: int) bits =
        let value = value <<< (8 - bits)
        value ||| (value >>> bits)

/// The ends of a line of colours, as they are stored, and where on it each texel falls.
[<AllowNullLiteral>]
type internal ColorLine() =
    /// Red, green, blue and alpha of the first end, and then of the second.
    member val Codes = Array.zeroCreate<int> 8
    member val Completing = Array.zeroCreate<int> 2
    member val Indices = Array.zeroCreate<int> 16
    member val Error = Single.MaxValue with get, set

    member this.CopyFrom(other: ColorLine) =
        Array.blit other.Codes 0 this.Codes 0 8
        Array.blit other.Completing 0 this.Completing 0 2
        Array.blit other.Indices 0 this.Indices 0 16
        this.Error <- other.Error

/// Finds the block of BC7 closest to sixteen texels, trying one and two lines of colours. Not for several threads at
/// once: it works in memory of its own and allocates nothing.
[<Sealed>]
type ColorBlockEncoder() =
    let texels = Array.zeroCreate<Vector4> 16
    let turned = Array.zeroCreate<Vector4> 16
    let palette = Array.zeroCreate<Vector4> 16
    let trial = ColorLine()
    let line = ColorLine()
    let best = [| ColorLine(); ColorLine() |]
    let found = [| ColorLine(); ColorLine() |]
    let partitionErrors = Array.zeroCreate<float32> 64
    let ends = Array.zeroCreate<Vector4> 2
    let mutable bestError = Single.MaxValue
    let mutable bestMode = 0
    let mutable bestPartition = 0
    /// Every texel is solid: an end that stored less than full alpha would leave a hole.
    let mutable isSolid = false

    static let channels = [| Vector4.UnitX; Vector4.UnitY; Vector4.UnitZ; Vector4.UnitW |]

    let pick (value: Vector4) channel = value[channel]

    /// Sets the ends of `trial` to the codes nearest to `a` and `b` that end in these bits.
    let quantize (a: Vector4) (b: Vector4) bits completes first second (mask: Vector4) =
        let total = if completes then bits + 1 else bits
        let scale = float32 ((1 <<< total) - 1) / 255f
        let limit = (1 <<< bits) - 1
        trial.Completing[0] <- first
        trial.Completing[1] <- second

        for index in 0..1 do
            let source = if index = 0 then a else b
            let bit = if index = 0 then first else second
            let mutable value = Vector4.Zero

            for channel in 0..3 do
                let wanted = pick source channel * scale

                let code =
                    if completes then
                        int (MathF.Round((wanted - float32 bit) * 0.5f))
                    else
                        int (MathF.Round wanted)

                let code = Math.Clamp(code, 0, limit)
                trial.Codes[index * 4 + channel] <- code
                let whole = if completes then (code <<< 1) ||| bit else code
                value <- value + channels[channel] * float32 (ColorModes.expand whole total)

            ends[index] <- value * mask

    /// Gives each texel of the subset its nearest step between the ends, and adds up how far they stay.
    let assign (source: Vector4[]) subset indexBits =
        let weights = ColorModes.weights[indexBits]
        let steps = weights.Length

        for index in 0 .. steps - 1 do
            let weight = float32 weights[index]
            // The GPU works in whole numbers.
            let value = (ends[0] * (64f - weight) + ends[1] * weight + Vector4 32f) * (1f / 64f)

            palette[index] <- Vector4.Truncate value

        let along = ends[1] - ends[0]
        let length = along.LengthSquared()
        let scale = if length > 0f then float32 (steps - 1) / length else 0f
        let mutable error = 0f

        for texel in 0..15 do
            if (subset >>> texel) &&& 1 = 1 then
                let value = source[texel]

                let near =
                    Math.Clamp(int (Vector4.Dot(value - ends[0], along) * scale + 0.5f), 0, steps - 1)

                let mutable miss = Single.MaxValue

                for index in max 0 (near - 1) .. min (steps - 1) (near + 1) do
                    let distance = Vector4.DistanceSquared(value, palette[index])

                    if distance < miss then
                        miss <- distance
                        trial.Indices[texel] <- index

                error <- error + miss

        trial.Error <- error

    /// Ends that leave the texels closest to the steps `line` gave them, by least squares.
    let refit (source: Vector4[]) subset indexBits (a: byref<Vector4>) (b: byref<Vector4>) =
        let weights = ColorModes.weights[indexBits]
        let mutable aa = 0f
        let mutable ab = 0f
        let mutable bb = 0f
        let mutable ax = Vector4.Zero
        let mutable bx = Vector4.Zero

        for texel in 0..15 do
            if (subset >>> texel) &&& 1 = 1 then
                let second = float32 weights[line.Indices[texel]] / 64f
                let first = 1f - second
                aa <- aa + first * first
                ab <- ab + first * second
                bb <- bb + second * second
                ax <- ax + source[texel] * first
                bx <- bx + source[texel] * second

        let determinant = aa * bb - ab * ab

        if abs determinant < 1e-5f then
            false
        else
            a <- Vector4.Clamp((ax * bb - bx * ab) / determinant, Vector4.Zero, Vector4 255f)
            b <- Vector4.Clamp((bx * aa - ax * ab) / determinant, Vector4.Zero, Vector4 255f)
            true

    /// The direction a subset spreads along, and how much of it stays away from that line.
    let spread (source: Vector4[]) subset (mean: byref<Vector4>) (axis: byref<Vector4>) =
        let mutable sum = Vector4.Zero
        let mutable count = 0

        for texel in 0..15 do
            if (subset >>> texel) &&& 1 = 1 then
                sum <- sum + source[texel]
                count <- count + 1

        mean <- sum / float32 (max 1 count)
        let mutable x = Vector4.Zero
        let mutable y = Vector4.Zero
        let mutable z = Vector4.Zero
        let mutable w = Vector4.Zero

        for texel in 0..15 do
            if (subset >>> texel) &&& 1 = 1 then
                let offset = source[texel] - mean
                x <- x + offset * offset.X
                y <- y + offset * offset.Y
                z <- z + offset * offset.Z
                w <- w + offset * offset.W

        let total = x.X + y.Y + z.Z + w.W
        // Starts from the channel that changes most, which cannot be square to the answer.
        let mutable guess = x

        if y.Y > x.X then
            guess <- y

        if z.Z > max x.X y.Y then
            guess <- z

        if w.W > max x.X (max y.Y z.Z) then
            guess <- w

        let mutable strength = 0f

        for _ in 1..5 do
            let length = guess.Length()

            if length > 1e-6f then
                let unit = guess / length
                guess <- x * unit.X + y * unit.Y + z * unit.Z + w * unit.W
                strength <- Vector4.Dot(unit, guess)
                axis <- unit

        max 0f (total - strength)

    /// The best line for a subset, left in `line`.
    let fit (source: Vector4[]) subset bits completing indexBits mask rounds =
        let mutable mean = Vector4.Zero
        let mutable axis = Vector4.Zero
        spread source subset &mean &axis |> ignore
        let mutable low = Single.MaxValue
        let mutable high = Single.MinValue

        for texel in 0..15 do
            if (subset >>> texel) &&& 1 = 1 then
                let along = Vector4.Dot(source[texel] - mean, axis)
                low <- min low along
                high <- max high along

        let mutable a = Vector4.Clamp(mean + axis * low, Vector4.Zero, Vector4 255f)
        let mutable b = Vector4.Clamp(mean + axis * high, Vector4.Zero, Vector4 255f)
        line.Error <- Single.MaxValue
        let mutable round = 0

        while round < rounds do
            let before = line.Error

            let last =
                if completing = 2 then 3
                elif completing = 1 then 1
                else 0

            for choice in (if isSolid then last else 0) .. last do
                let first = choice &&& 1
                let second = if completing = 2 then choice >>> 1 else first
                quantize a b bits (completing > 0) first second mask
                assign source subset indexBits

                if trial.Error < line.Error then
                    line.CopyFrom trial

            round <-
                if line.Error > 0f && line.Error < before && refit source subset indexBits &a &b then
                    round + 1
                else
                    rounds

    /// Moves each channel of each end one step at a time while that helps.
    let polish (source: Vector4[]) subset bits completing indexBits (mask: Vector4) =
        let total = if completing > 0 then bits + 1 else bits
        let limit = (1 <<< bits) - 1
        let mutable isBetter = line.Error > 0f
        let mutable round = 0

        while isBetter && round < 3 do
            isBetter <- false
            round <- round + 1

            for place in 0..7 do
                if pick mask (place &&& 3) > 0f then
                    for change in -1..2..1 do
                        trial.CopyFrom line
                        let code = line.Codes[place] + change

                        if code >= 0 && code <= limit then
                            trial.Codes[place] <- code

                            for index in 0..1 do
                                let mutable value = Vector4.Zero

                                for channel in 0..3 do
                                    let code = trial.Codes[index * 4 + channel]

                                    let whole =
                                        if completing > 0 then
                                            (code <<< 1) ||| trial.Completing[index]
                                        else
                                            code

                                    value <- value + channels[channel] * float32 (ColorModes.expand whole total)

                                ends[index] <- value * mask

                            assign source subset indexBits

                            if trial.Error < line.Error then
                                line.CopyFrom trial
                                isBetter <- true

    let mutable turn = 0

    let keep mode partition error =
        if error < bestError then
            bestError <- error
            bestMode <- mode
            bestPartition <- partition
            best[0].CopyFrom found[0]
            best[1].CopyFrom found[1]
            true
        else
            false

    let tryMode (mode: ColorMode) partition rounds =
        let mask =
            if mode.HasAlpha then
                Vector4.One
            else
                Vector4(1f, 1f, 1f, 0f)

        let second =
            if mode.Subsets = 2 then
                ColorModes.partitions[partition]
            else
                0

        let mutable error = 0f
        let mutable subset = 0

        while subset < mode.Subsets do
            let members = if subset = 0 then 0xFFFF ^^^ second else second
            fit texels members mode.Bits mode.Completing mode.IndexBits mask rounds
            polish texels members mode.Bits mode.Completing mode.IndexBits mask
            found[subset].CopyFrom line
            error <- error + line.Error
            subset <- if error >= bestError then 2 else subset + 1

        keep mode.Number partition error |> ignore

    /// Colour on one line and another channel on its own, which may be any of the four.
    let trySeparate rotation =
        for texel in 0..15 do
            let value = texels[texel]

            turned[texel] <-
                match rotation with
                | 0 -> value
                | 1 -> Vector4(value.W, value.Y, value.Z, value.X)
                | 2 -> Vector4(value.X, value.W, value.Z, value.Y)
                | _ -> Vector4(value.X, value.Y, value.W, value.Z)

        fit turned 0xFFFF 7 0 2 (Vector4(1f, 1f, 1f, 0f)) 3

        // The channel apart is not part of that line.
        for texel in 0..15 do
            turned[texel] <- turned[texel] * Vector4(1f, 1f, 1f, 0f) + Vector4(0f, 0f, 0f, turned[texel].W)

        found[0].CopyFrom line
        let color = line.Error
        fit turned 0xFFFF 8 0 2 Vector4.UnitW 3
        polish turned 0xFFFF 8 0 2 Vector4.UnitW
        found[1].CopyFrom line

        if keep 5 0 (color + line.Error) then
            turn <- rotation

    let flip (line: ColorLine) subset anchor indexBits =
        if line.Indices[anchor] >>> (indexBits - 1) = 1 then
            for channel in 0..3 do
                let held = line.Codes[channel]
                line.Codes[channel] <- line.Codes[4 + channel]
                line.Codes[4 + channel] <- held

            let held = line.Completing[0]
            line.Completing[0] <- line.Completing[1]
            line.Completing[1] <- held

            for texel in 0..15 do
                if (subset >>> texel) &&& 1 = 1 then
                    line.Indices[texel] <- (1 <<< indexBits) - 1 - line.Indices[texel]

    let putIndices (bits: byref<BlockBits>) second anchor indexBits =
        for texel in 0..15 do
            let line = best[(second >>> texel) &&& 1]

            let width =
                if texel = 0 || texel = anchor then
                    indexBits - 1
                else
                    indexBits

            bits.Put(line.Indices[texel], width)

    let writeLines (mode: ColorMode) (target: Span<byte>) =
        let mutable bits = BlockBits()

        let second =
            if mode.Subsets = 2 then
                ColorModes.partitions[bestPartition]
            else
                0

        let anchor =
            if mode.Subsets = 2 then
                ColorModes.anchors[bestPartition]
            else
                -1

        flip best[0] (0xFFFF ^^^ second) 0 mode.IndexBits

        if mode.Subsets = 2 then
            flip best[1] second anchor mode.IndexBits

        bits.Put(1 <<< mode.Number, mode.Number + 1)

        if mode.Subsets = 2 then
            bits.Put(bestPartition, 6)

        for channel in 0 .. (if mode.HasAlpha then 3 else 2) do
            for subset in 0 .. mode.Subsets - 1 do
                bits.Put(best[subset].Codes[channel], mode.Bits)
                bits.Put(best[subset].Codes[4 + channel], mode.Bits)

        for subset in 0 .. mode.Subsets - 1 do
            bits.Put(best[subset].Completing[0], 1)

            if mode.Completing = 2 then
                bits.Put(best[subset].Completing[1], 1)

        putIndices &bits second anchor mode.IndexBits
        bits.WriteTo target

    let writeSeparate (target: Span<byte>) =
        let mutable bits = BlockBits()
        flip best[0] 0xFFFF 0 2
        flip best[1] 0xFFFF 0 2
        bits.Put(1 <<< 5, 6)
        bits.Put(turn, 2)

        for channel in 0..2 do
            bits.Put(best[0].Codes[channel], 7)
            bits.Put(best[0].Codes[4 + channel], 7)

        bits.Put(best[1].Codes[3], 8)
        bits.Put(best[1].Codes[7], 8)

        for line in best do
            for texel in 0..15 do
                bits.Put(line.Indices[texel], (if texel = 0 then 1 else 2))

        bits.WriteTo target

    /// Sixteen texels of red, green, blue and alpha, row by row, into sixteen bytes.
    member _.Encode(source: ReadOnlySpan<byte>, target: Span<byte>) =
        let mutable isOpaque = true

        for texel in 0..15 do
            let at = texel * 4
            isOpaque <- isOpaque && source[at + 3] = 255uy

            texels[texel] <-
                Vector4(float32 source[at], float32 source[at + 1], float32 source[at + 2], float32 source[at + 3])

        bestError <- Single.MaxValue
        isSolid <- isOpaque
        tryMode ColorModes.six 0 4
        isSolid <- false

        // Alpha counts for nothing in what follows when it is always full: those modes do not store it.
        if isOpaque then
            for texel in 0..15 do
                texels[texel] <- texels[texel] * Vector4(1f, 1f, 1f, 0f)

        if bestError > 0f then
            if isOpaque then
                // The separate channel is full, and exact.
                for texel in 0..15 do
                    texels[texel] <- texels[texel] + Vector4(0f, 0f, 0f, 255f)

                trySeparate 0

                for texel in 0..15 do
                    texels[texel] <- texels[texel] * Vector4(1f, 1f, 1f, 0f)
            else
                for rotation in 0..3 do
                    trySeparate rotation

        if bestError > 0f then
            let mutable mean = Vector4.Zero
            let mutable axis = Vector4.Zero

            for partition in 0..63 do
                let second = ColorModes.partitions[partition]

                partitionErrors[partition] <-
                    spread texels (0xFFFF ^^^ second) &mean &axis + spread texels second &mean &axis

            let mutable tries = 0

            while tries < 8 && bestError > 0f do
                let mutable partition = 0

                for index in 1..63 do
                    if partitionErrors[index] < partitionErrors[partition] then
                        partition <- index

                // What is already beaten by the distance to the lines cannot win with their steps.
                if partitionErrors[partition] >= bestError then
                    tries <- 8
                else
                    partitionErrors[partition] <- Single.MaxValue
                    tries <- tries + 1

                    if isOpaque then
                        tryMode ColorModes.one partition 3
                        tryMode ColorModes.three partition 3
                    else
                        tryMode ColorModes.seven partition 3

        match bestMode with
        | 1 -> writeLines ColorModes.one target
        | 3 -> writeLines ColorModes.three target
        | 5 -> writeSeparate target
        | 6 -> writeLines ColorModes.six target
        | _ -> writeLines ColorModes.seven target

/// Reads the modes of BC7 that `ColorBlockEncoder` writes, with the whole numbers of the specification.
module ColorBlocks =
    let private blend a b weight =
        ((64 - weight) * a + weight * b + 32) >>> 6

    let private readLines (mode: ColorMode) (bits: byref<BlockBits>) (texels: Span<byte>) =
        let partition = if mode.Subsets = 2 then bits.Take 6 else 0

        let second =
            if mode.Subsets = 2 then
                ColorModes.partitions[partition]
            else
                0

        let ends = Array.zeroCreate<int> 16

        for channel in 0 .. (if mode.HasAlpha then 3 else 2) do
            for index in 0 .. mode.Subsets * 2 - 1 do
                ends[index * 4 + channel] <- bits.Take mode.Bits

        for subset in 0 .. mode.Subsets - 1 do
            let first = bits.Take 1
            let other = if mode.Completing = 2 then bits.Take 1 else first

            for channel in 0..3 do
                let at = subset * 8 + channel
                ends[at] <- ColorModes.expand ((ends[at] <<< 1) ||| first) (mode.Bits + 1)
                ends[at + 4] <- ColorModes.expand ((ends[at + 4] <<< 1) ||| other) (mode.Bits + 1)

        for texel in 0..15 do
            let isAnchor =
                texel = 0 || mode.Subsets = 2 && texel = ColorModes.anchors[partition]

            let index = bits.Take(if isAnchor then mode.IndexBits - 1 else mode.IndexBits)
            let weight = ColorModes.weights[mode.IndexBits][index]
            let at = ((second >>> texel) &&& 1) * 8

            for channel in 0..3 do
                texels[texel * 4 + channel] <-
                    if channel = 3 && not mode.HasAlpha then
                        255uy
                    else
                        byte (blend ends[at + channel] ends[at + 4 + channel] weight)

    let private readSeparate (bits: byref<BlockBits>) (texels: Span<byte>) =
        let rotation = bits.Take 2
        let ends = Array.zeroCreate<int> 8

        for channel in 0..2 do
            for index in 0..1 do
                ends[index * 4 + channel] <- ColorModes.expand (bits.Take 7) 7

        ends[3] <- bits.Take 8
        ends[7] <- bits.Take 8

        for pass in 0..1 do
            for texel in 0..15 do
                let weight = ColorModes.weights[2][bits.Take(if texel = 0 then 1 else 2)]

                for channel in (if pass = 0 then 0 else 3) .. (if pass = 0 then 2 else 3) do
                    texels[texel * 4 + channel] <- byte (blend ends[channel] ends[4 + channel] weight)

        if rotation > 0 then
            for texel in 0..15 do
                let at = texel * 4
                let held = texels[at + 3]
                texels[at + 3] <- texels[at + rotation - 1]
                texels[at + rotation - 1] <- held

    let decode (source: ReadOnlySpan<byte>) (texels: Span<byte>) =
        let mutable bits = BlockBits.Read source
        let mutable mode = 0

        while mode < 8 && bits.Take 1 = 0 do
            mode <- mode + 1

        match mode with
        | 1 -> readLines ColorModes.one &bits texels
        | 3 -> readLines ColorModes.three &bits texels
        | 5 -> readSeparate &bits texels
        | 6 -> readLines ColorModes.six &bits texels
        | 7 -> readLines ColorModes.seven &bits texels
        | _ -> invalidArg (nameof source) $"Mode {mode} of BC7 is not one that Fenix writes."
