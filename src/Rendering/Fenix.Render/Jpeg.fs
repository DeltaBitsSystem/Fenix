namespace Fenix.Render

open System
open System.Buffers.Binary
open System.IO
open Fenix.Core

/// Managed JPEG decoder: baseline and progressive, in gray, colour or CMYK, with any subsampling. Photos that a camera
/// marked as turned come out upright. The result is tightly packed RGBA8, like the one of `Png`.
module Jpeg =
    let private zigzag =
        [| 0
           1
           8
           16
           9
           2
           3
           10
           17
           24
           32
           25
           18
           11
           4
           5
           12
           19
           26
           33
           40
           48
           41
           34
           27
           20
           13
           6
           7
           14
           21
           28
           35
           42
           49
           56
           57
           50
           43
           36
           29
           22
           15
           23
           30
           37
           44
           51
           58
           59
           52
           45
           38
           31
           39
           46
           53
           60
           61
           54
           47
           55
           62
           63 |]

    /// Codes of up to 16 bits. The table answers for the short ones, which are nearly all.
    type private Huffman(counts: byte[], symbols: byte[]) =
        let quick = Array.create 512 0us
        let maxCode = Array.create 18 -1
        let offsets = Array.zeroCreate<int> 18

        do
            let mutable code, index = 0, 0

            for length in 1..16 do
                offsets[length] <- index - code

                for _ in 1 .. int counts[length - 1] do
                    if length <= 9 then
                        let first = code <<< (9 - length)

                        for entry in first .. min 511 (first + (1 <<< (9 - length)) - 1) do
                            quick[entry] <- uint16 ((length <<< 8) ||| int symbols[index])

                    code <- code + 1
                    index <- index + 1

                maxCode[length] <- if counts[length - 1] > 0uy then code - 1 else -1
                code <- code <<< 1

        member _.Quick(bits: int) = quick[bits]

        member _.TrySlow(code: int, length: int) =
            if
                maxCode[length] >= code
                && code + offsets[length] >= 0
                && code + offsets[length] < symbols.Length
            then
                int symbols[code + offsets[length]]
            else
                -1

    type private Component =
        {
            Id: int
            Across: int
            Down: int
            Quantization: int
            /// Blocks that have picture in them.
            BlocksWide: int
            BlocksHigh: int
            /// Blocks in a row, with the ones that fill the last unit.
            Stride: int
            Coefficients: int16[]
            mutable Previous: int
        }

    type private Bits(data: byte[], start: int) =
        let mutable at = start
        let mutable held = 0u
        let mutable count = 0

        /// Where the marker that ended the data is.
        member _.Position = at

        member _.Fill() =
            while count <= 24 do
                let next =
                    if at >= data.Length then
                        0uy
                    elif data[at] = 0xFFuy then
                        if at + 1 < data.Length && data[at + 1] = 0uy then
                            at <- at + 2
                            0xFFuy
                        else
                            // A marker: what is missing reads as zeros.
                            0uy
                    else
                        at <- at + 1
                        data[at - 1]

                held <- held ||| (uint32 next <<< (24 - count))
                count <- count + 8

        member _.Take(length: int) =
            let value = held >>> (32 - length)
            held <- held <<< length
            count <- count - length
            int value

        member this.Read(length: int) =
            if length = 0 then
                0
            else
                if count < length then
                    this.Fill()

                this.Take length

        /// A number of so many bits whose first one says the sign.
        member this.Signed(length: int) =
            if length = 0 then
                0
            else
                let value = this.Read length

                if value < (1 <<< (length - 1)) then
                    value - (1 <<< length) + 1
                else
                    value

        member this.Symbol(table: Huffman) =
            if count < 16 then
                this.Fill()

            let entry = int (table.Quick(int (held >>> 23)))

            if entry <> 0 then
                this.Take(entry >>> 8) |> ignore
                entry &&& 0xFF
            else
                let mutable length, symbol = 1, -1

                while symbol < 0 && length <= 16 do
                    symbol <- table.TrySlow(int (held >>> (32 - length)), length)
                    length <- length + 1

                if symbol < 0 then
                    raise (InvalidDataException "JPEG data has a code that does not exist.")

                this.Take(length - 1) |> ignore
                symbol

        /// Leaves the rest of the byte and goes over a restart marker.
        member _.Restart() =
            held <- 0u
            count <- 0

            while at + 1 < data.Length
                  && not (data[at] = 0xFFuy && data[at + 1] >= 0xD0uy && data[at + 1] <= 0xD7uy)
                  && not (data[at] = 0xFFuy && data[at + 1] <> 0uy && data[at + 1] <> 0xFFuy) do
                at <- at + 1

            if at + 1 < data.Length && data[at + 1] >= 0xD0uy && data[at + 1] <= 0xD7uy then
                at <- at + 2

    /// Eight values of the inverse cosine transform, in place.
    let private transform (block: float32[]) offset step =
        let s0, s1, s2, s3 =
            block[offset], block[offset + step], block[offset + 2 * step], block[offset + 3 * step]

        let s4, s5, s6, s7 =
            block[offset + 4 * step], block[offset + 5 * step], block[offset + 6 * step], block[offset + 7 * step]

        let p1 = (s2 + s6) * 0.5411961f
        let t2 = p1 - s6 * 1.847759065f
        let t3 = p1 + s2 * 0.765366865f
        let t0, t1 = s0 + s4, s0 - s4
        let x0, x3, x1, x2 = t0 + t3, t0 - t3, t1 + t2, t1 - t2
        let p3, p4, p1, p2 = s7 + s3, s5 + s1, s7 + s1, s5 + s3
        let p5 = (p3 + p4) * 1.175875602f
        let p1 = p5 - p1 * 0.899976223f
        let p2 = p5 - p2 * 2.562915447f
        let p3 = -p3 * 1.961570560f
        let p4 = -p4 * 0.390180644f
        let t3 = s1 * 1.501321110f + p1 + p4
        let t2 = s3 * 3.072711026f + p2 + p3
        let t1 = s5 * 2.053119869f + p2 + p4
        let t0 = s7 * 0.298631336f + p1 + p3
        block[offset] <- x0 + t3
        block[offset + 7 * step] <- x0 - t3
        block[offset + step] <- x1 + t2
        block[offset + 6 * step] <- x1 - t2
        block[offset + 2 * step] <- x2 + t1
        block[offset + 5 * step] <- x2 - t1
        block[offset + 3 * step] <- x3 + t0
        block[offset + 4 * step] <- x3 - t0

    let private clamp (value: float32) =
        if value <= 0f then 0uy
        elif value >= 255f then 255uy
        else byte (value + 0.5f)

    /// The samples of a component, `Stride * 8` to a row.
    let private samples (part: Component) (quantization: int[]) =
        let stride = part.Stride * 8
        let rows = part.Coefficients.Length / 64 / part.Stride
        let result = Array.zeroCreate<byte> (stride * rows * 8)
        let block = Array.zeroCreate<float32> 64

        for row in 0 .. rows - 1 do
            for column in 0 .. part.Stride - 1 do
                let source = (row * part.Stride + column) * 64
                let target = row * 8 * stride + column * 8
                let mutable isFlat = true

                for index in 0..63 do
                    let value = int part.Coefficients[source + index]

                    if index > 0 && value <> 0 then
                        isFlat <- false

                    block[index] <- float32 (value * quantization[index])

                if isFlat then
                    let value = clamp (block[0] / 8f + 128f)

                    for y in 0..7 do
                        Array.Fill(result, value, target + y * stride, 8)
                else
                    for index in 0..7 do
                        transform block index 8

                    for index in 0..7 do
                        transform block (index * 8) 1

                    for y in 0..7 do
                        for x in 0..7 do
                            result[target + y * stride + x] <- clamp (block[y * 8 + x] / 8f + 128f)

        result

    /// How a camera says it was held, from 1 to 8.
    let private orientation (data: byte[]) offset length =
        let finish = offset + length

        if length < 14 || Text.Encoding.ASCII.GetString(data, offset, 4) <> "Exif" then
            1
        else
            let start = offset + 6
            let isLittle = data[start] = byte 'I'

            let read size at =
                let mutable value = 0

                if at >= 0 && at + size <= finish then
                    for index in 0 .. size - 1 do
                        let digit = if isLittle then size - 1 - index else index
                        value <- (value <<< 8) ||| int data[at + digit]

                value

            let directory = start + read 4 (start + 4)

            seq { 0 .. min 200 (read 2 directory) - 1 }
            |> Seq.tryPick (fun index ->
                let entry = directory + 2 + index * 12

                if read 2 entry = 0x0112 then
                    Some(read 2 (entry + 8))
                else
                    None)
            |> Option.filter (fun value -> value >= 1 && value <= 8)
            |> Option.defaultValue 1

    let private upright turned (image: ImageData) : ImageData =
        if turned = 1 then
            image
        else
            let isSideways = turned >= 5

            let width, height =
                if isSideways then
                    image.Height, image.Width
                else
                    image.Width, image.Height

            let pixels = Array.zeroCreate<byte> image.Pixels.Length
            let right, bottom = image.Width - 1, image.Height - 1

            for y in 0 .. height - 1 do
                for x in 0 .. width - 1 do
                    let struct (fromX, fromY) =
                        match turned with
                        | 2 -> struct (right - x, y)
                        | 3 -> struct (right - x, bottom - y)
                        | 4 -> struct (x, bottom - y)
                        | 5 -> struct (y, x)
                        | 6 -> struct (y, bottom - x)
                        | 7 -> struct (right - y, bottom - x)
                        | _ -> struct (right - y, x)

                    Buffer.BlockCopy(image.Pixels, (fromY * image.Width + fromX) * 4, pixels, (y * width + x) * 4, 4)

            { Width = width
              Height = height
              Pixels = pixels }

    let private word (data: byte[]) at =
        (int data[at] <<< 8) ||| int data[at + 1]

    /// Where each segment starts: its marker, its data and how long that is.
    let private segments (data: byte[]) =
        seq {
            let mutable at = 2

            while at + 4 <= data.Length do
                if data[at] <> 0xFFuy then
                    at <- at + 1
                elif
                    data[at + 1] = 0xFFuy
                    || data[at + 1] = 0uy
                    || data[at + 1] = 1uy
                    || data[at + 1] >= 0xD0uy && data[at + 1] <= 0xD8uy
                then
                    at <- at + (if data[at + 1] = 0xFFuy then 1 else 2)
                elif data[at + 1] = 0xD9uy then
                    at <- data.Length
                else
                    let length = word data (at + 2)

                    if length < 2 || at + 2 + length > data.Length then
                        at <- data.Length
                    else
                        yield struct (int data[at + 1], at + 4, length - 2)
                        at <- at + 2 + length
        }

    let private isFrame marker =
        marker >= 0xC0
        && marker <= 0xCF
        && marker <> 0xC4
        && marker <> 0xC8
        && marker <> 0xCC

    let private isJpeg (data: byte[]) =
        not (isNull data) && data.Length > 4 && data[0] = 0xFFuy && data[1] = 0xD8uy

    /// The size of the picture, without decoding it.
    let size (data: byte[]) : struct (int * int) option =
        if not (isJpeg data) then
            None
        else
            let mutable turned = 1

            segments data
            |> Seq.tryPick (fun struct (marker, at, length) ->
                if marker = 0xE1 && turned = 1 then
                    turned <- orientation data at length

                if isFrame marker && length >= 6 then
                    let height, width = word data (at + 1), word data (at + 3)

                    Some(
                        if turned >= 5 then
                            struct (height, width)
                        else
                            struct (width, height)
                    )
                else
                    None)

    let private read (data: byte[]) : ImageData =
        let fail text = raise (InvalidDataException text)
        let quantization = Array.init 4 (fun _ -> Array.create 64 1)
        let dcTables = Array.create<Huffman option> 4 None
        let acTables = Array.create<Huffman option> 4 None
        let mutable parts: Component[] = [||]
        let mutable width, height = 0, 0
        let mutable maxAcross, maxDown = 1, 1
        let mutable isProgressive = false
        let mutable restart = 0
        let mutable turned = 1
        let mutable adobe = -1

        let frame at length =
            if parts.Length > 0 then
                fail "JPEG has more than one picture."

            if data[at] <> 8uy then
                fail "JPEG with samples that are not of 8 bits is not supported."

            height <- word data (at + 1)
            width <- word data (at + 3)
            let count = int data[at + 5]

            if
                width = 0
                || height = 0
                || int64 width * int64 height > 268_435_456L
                || length < 6 + count * 3
            then
                fail "JPEG dimensions are invalid."

            if count <> 1 && count <> 3 && count <> 4 then
                fail "JPEG has an unknown number of colours."

            let shapes =
                [| for index in 0 .. count - 1 ->
                       let entry = at + 6 + index * 3

                       struct (int data[entry],
                               int data[entry + 1] >>> 4,
                               int data[entry + 1] &&& 15,
                               int data[entry + 2] &&& 3) |]

            for struct (_, across, down, _) in shapes do
                if across < 1 || across > 4 || down < 1 || down > 4 then
                    fail "JPEG subsampling is invalid."

            maxAcross <- shapes |> Array.map (fun struct (_, across, _, _) -> across) |> Array.max
            maxDown <- shapes |> Array.map (fun struct (_, _, down, _) -> down) |> Array.max
            let unitsWide = (width + 8 * maxAcross - 1) / (8 * maxAcross)
            let unitsHigh = (height + 8 * maxDown - 1) / (8 * maxDown)

            parts <-
                shapes
                |> Array.map (fun struct (id, across, down, quantization) ->
                    let samplesWide = (width * across + maxAcross - 1) / maxAcross
                    let samplesHigh = (height * down + maxDown - 1) / maxDown

                    { Id = id
                      Across = across
                      Down = down
                      Quantization = quantization
                      BlocksWide = (samplesWide + 7) / 8
                      BlocksHigh = (samplesHigh + 7) / 8
                      Stride = unitsWide * across
                      Coefficients = Array.zeroCreate (unitsWide * across * unitsHigh * down * 64)
                      Previous = 0 })

        let scan at length =
            let count = int data[at]

            if parts.Length = 0 || count < 1 || count > 4 || length < 4 + count * 2 then
                fail "JPEG scan is invalid."

            let chosen =
                [| for index in 0 .. count - 1 ->
                       let id, tables = int data[at + 1 + index * 2], int data[at + 2 + index * 2]

                       match parts |> Array.tryFind (fun part -> part.Id = id) with
                       | Some part -> struct (part, (tables >>> 4) &&& 3, tables &&& 3)
                       | None -> fail "JPEG scan names a colour that does not exist." |]

            let first = int data[at + 1 + count * 2]
            let last = min 63 (int data[at + 2 + count * 2])

            let high, low =
                int data[at + 3 + count * 2] >>> 4, int data[at + 3 + count * 2] &&& 15

            let bits = Bits(data, at + length)
            let mutable endOfBand = 0

            let table (tables: Huffman option[]) index =
                match tables[index] with
                | Some table -> table
                | None -> fail "JPEG lacks a table that it uses."

            let baseline (part: Component) dc ac block =
                let target = part.Coefficients
                part.Previous <- part.Previous + bits.Signed(bits.Symbol(table dcTables dc))
                target[block] <- int16 part.Previous
                let codes = table acTables ac
                let mutable index = 1

                while index < 64 do
                    let symbol = bits.Symbol codes
                    let run, size = symbol >>> 4, symbol &&& 15

                    if size = 0 then
                        index <- if run = 15 then index + 16 else 64
                    else
                        index <- index + run

                        if index < 64 then
                            target[block + zigzag[index]] <- int16 (bits.Signed size)

                        index <- index + 1

            let progressiveDc (part: Component) dc block =
                if high = 0 then
                    part.Previous <- part.Previous + bits.Signed(bits.Symbol(table dcTables dc))
                    part.Coefficients[block] <- int16 (part.Previous <<< low)
                elif bits.Read 1 = 1 then
                    part.Coefficients[block] <- part.Coefficients[block] ||| int16 (1 <<< low)

            let progressiveAc (part: Component) ac block =
                let target = part.Coefficients

                if endOfBand > 0 then
                    endOfBand <- endOfBand - 1
                else
                    let codes = table acTables ac
                    let mutable index = first

                    while index <= last do
                        let symbol = bits.Symbol codes
                        let run, size = symbol >>> 4, symbol &&& 15

                        if size = 0 then
                            if run < 15 then
                                endOfBand <- (1 <<< run) - 1 + bits.Read run
                                index <- 64
                            else
                                index <- index + 16
                        else
                            index <- index + run

                            if index < 64 then
                                target[block + zigzag[index]] <- int16 (bits.Signed size <<< low)

                            index <- index + 1

            /// One more bit of what is already known, and the values that only show now.
            let refineAc (part: Component) ac block =
                let target = part.Coefficients
                let one = int16 (1 <<< low)

                let refine place =
                    if bits.Read 1 = 1 && target[place] &&& one = 0s then
                        target[place] <-
                            if target[place] > 0s then
                                target[place] + one
                            else
                                target[place] - one

                let mutable index = first

                if endOfBand = 0 then
                    let codes = table acTables ac

                    while index <= last && endOfBand = 0 do
                        let symbol = bits.Symbol codes
                        let run, size = symbol >>> 4, symbol &&& 15
                        let mutable zeros = run
                        let mutable value = 0s
                        let mutable isBand = false

                        if size = 0 then
                            if run < 15 then
                                endOfBand <- (1 <<< run) + bits.Read run
                                isBand <- true
                        else
                            value <- if bits.Read 1 = 1 then one else -one

                        if not isBand then
                            let mutable isPlaced = false

                            while not isPlaced && index <= last do
                                let place = block + zigzag[index]

                                if target[place] <> 0s then
                                    refine place
                                elif zeros = 0 then
                                    target[place] <- value
                                    isPlaced <- true
                                else
                                    zeros <- zeros - 1

                                index <- index + 1

                if endOfBand > 0 then
                    while index <= last do
                        let place = block + zigzag[index]

                        if target[place] <> 0s then
                            refine place

                        index <- index + 1

                    endOfBand <- endOfBand - 1

            let decodeBlock (part: Component) dc ac block =
                if not isProgressive then baseline part dc ac block
                elif first = 0 then progressiveDc part dc block
                elif high = 0 then progressiveAc part ac block
                else refineAc part ac block

            let mutable units = 0

            let next () =
                units <- units + 1

                if restart > 0 && units % restart = 0 then
                    bits.Restart()
                    endOfBand <- 0

                    for part in parts do
                        part.Previous <- 0

            for part in parts do
                part.Previous <- 0

            if count = 1 then
                let struct (part, dc, ac) = chosen[0]

                for row in 0 .. part.BlocksHigh - 1 do
                    for column in 0 .. part.BlocksWide - 1 do
                        decodeBlock part dc ac ((row * part.Stride + column) * 64)
                        next ()
            else
                let unitsWide = (width + 8 * maxAcross - 1) / (8 * maxAcross)
                let unitsHigh = (height + 8 * maxDown - 1) / (8 * maxDown)

                for row in 0 .. unitsHigh - 1 do
                    for column in 0 .. unitsWide - 1 do
                        for struct (part, dc, ac) in chosen do
                            for down in 0 .. part.Down - 1 do
                                for across in 0 .. part.Across - 1 do
                                    let block = (row * part.Down + down) * part.Stride + column * part.Across + across

                                    decodeBlock part dc ac (block * 64)

                        next ()

        for struct (marker, at, length) in segments data do
            match marker with
            | 0xDB ->
                let mutable place = at

                while place < at + length do
                    let is16, index = data[place] >>> 4 > 0uy, int data[place] &&& 3
                    place <- place + 1

                    if place + (if is16 then 128 else 64) > at + length then
                        fail "JPEG quantization table is truncated."

                    for item in 0..63 do
                        quantization[index][zigzag[item]] <-
                            if is16 then
                                word data (place + item * 2)
                            else
                                int data[place + item]

                    place <- place + (if is16 then 128 else 64)
            | 0xC4 ->
                let mutable place = at

                while place + 17 <= at + length do
                    let kind, index = data[place] >>> 4, int data[place] &&& 3
                    let counts = Array.sub data (place + 1) 16
                    let total = counts |> Array.sumBy int

                    if place + 17 + total > at + length then
                        fail "JPEG code table is truncated."

                    let table = Some(Huffman(counts, Array.sub data (place + 17) total))

                    if kind = 0uy then
                        dcTables[index] <- table
                    else
                        acTables[index] <- table

                    place <- place + 17 + total
            | 0xDD -> restart <- word data at
            | 0xE1 when turned = 1 -> turned <- orientation data at length
            | 0xEE when length >= 12 && Text.Encoding.ASCII.GetString(data, at, 5) = "Adobe" ->
                adobe <- int data[at + 11]
            | 0xDA -> scan at length
            | marker when isFrame marker ->
                if marker > 0xC2 then
                    fail "This kind of JPEG (lossless or arithmetic) is not supported."

                isProgressive <- marker = 0xC2
                frame at length
            | _ -> ()

        if parts.Length = 0 then
            fail "JPEG has no picture."

        let planes =
            parts |> Array.map (fun part -> samples part quantization[part.Quantization])

        let pixels = Array.zeroCreate<byte> (width * height * 4)

        /// A sample of a component at a pixel. Smaller colour planes are smoothed, so edges have no steps.
        let rowOf (index: int) (y: int) (target: float32[]) =
            let part, plane = parts[index], planes[index]
            let stride = part.Stride * 8

            if part.Across = maxAcross && part.Down = maxDown then
                for x in 0 .. width - 1 do
                    target[x] <- float32 plane[y * stride + x]
            else
                let wide = (width * part.Across + maxAcross - 1) / maxAcross
                let high = (height * part.Down + maxDown - 1) / maxDown
                let sy = (float32 y + 0.5f) * float32 part.Down / float32 maxDown - 0.5f |> max 0f
                let y0 = min (high - 1) (int sy)
                let y1 = min (high - 1) (y0 + 1)
                let fy = sy - float32 (int sy)
                let ratio = float32 part.Across / float32 maxAcross

                for x in 0 .. width - 1 do
                    let sx = (float32 x + 0.5f) * ratio - 0.5f |> max 0f
                    let x0 = min (wide - 1) (int sx)
                    let x1 = min (wide - 1) (x0 + 1)
                    let fx = sx - float32 (int sx)

                    let top =
                        float32 plane[y0 * stride + x0] * (1f - fx)
                        + float32 plane[y0 * stride + x1] * fx

                    let bottom =
                        float32 plane[y1 * stride + x0] * (1f - fx)
                        + float32 plane[y1 * stride + x1] * fx

                    target[x] <- top * (1f - fy) + bottom * fy

        let rows = parts |> Array.map (fun _ -> Array.zeroCreate<float32> width)

        let isRgb =
            parts.Length = 3
            && (adobe = 0
                || adobe < 0
                   && parts[0].Id = int 'R'
                   && parts[1].Id = int 'G'
                   && parts[2].Id = int 'B')

        for y in 0 .. height - 1 do
            for index in 0 .. parts.Length - 1 do
                rowOf index y rows[index]

            for x in 0 .. width - 1 do
                let at = (y * width + x) * 4
                let first = rows[0][x]

                let struct (r, g, b) =
                    if parts.Length = 1 then
                        struct (first, first, first)
                    else
                        let second, third = rows[1][x], rows[2][x]

                        if isRgb || parts.Length = 4 && adobe <> 2 then
                            struct (first, second, third)
                        else
                            let cb, cr = second - 128f, third - 128f
                            struct (first + 1.402f * cr, first - 0.344136f * cb - 0.714136f * cr, first + 1.772f * cb)

                let struct (r, g, b) =
                    if parts.Length = 4 then
                        // Programs that write CMYK write it inverted.
                        let k = rows[3][x] / 255f

                        if adobe >= 0 then
                            struct (r * k, g * k, b * k)
                        else
                            struct ((255f - r) * (1f - k), (255f - g) * (1f - k), (255f - b) * (1f - k))
                    else
                        struct (r, g, b)

                pixels[at] <- clamp r
                pixels[at + 1] <- clamp g
                pixels[at + 2] <- clamp b
                pixels[at + 3] <- 255uy

        upright
            turned
            { Width = width
              Height = height
              Pixels = pixels }

    let decode (bytes: byte[]) : Result<ImageData, string> =
        if not (isJpeg bytes) then
            Error "The data does not start with a JPEG signature."
        else
            try
                Ok(read bytes)
            with
            | :? InvalidDataException as problem -> Error problem.Message
            | :? IndexOutOfRangeException
            | :? ArgumentException -> Error "JPEG data is damaged."

/// Pictures of any kind Fenix reads.
module ImageFile =
    /// Reads a PNG or a JPEG, told apart by how it starts.
    let decode (bytes: byte[]) : Result<ImageData, string> =
        if not (isNull bytes) && bytes.Length > 1 && bytes[0] = 0xFFuy && bytes[1] = 0xD8uy then
            Jpeg.decode bytes
        else
            Png.decode bytes

    /// The width and height of a PNG or a JPEG as it is seen, without reading its pixels.
    let size (bytes: byte[]) : struct (int * int) option =
        if isNull bytes || bytes.Length < 24 then
            None
        elif bytes[0] = 0xFFuy && bytes[1] = 0xD8uy then
            Jpeg.size bytes
        elif bytes.AsSpan(0, 8).SequenceEqual(ReadOnlySpan [| 137uy; 80uy; 78uy; 71uy; 13uy; 10uy; 26uy; 10uy |]) then
            let read at =
                BinaryPrimitives.ReadInt32BigEndian(ReadOnlySpan(bytes, at, 4))

            match read 16, read 20 with
            | width, height when width > 0 && height > 0 -> Some(struct (width, height))
            | _ -> None
        else
            None
