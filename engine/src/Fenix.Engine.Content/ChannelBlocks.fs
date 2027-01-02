namespace Fenix.Engine.Content

open System

/// BC4, and each half of BC5: sixteen values of one channel in eight bytes, as eight steps between two ends.
module ChannelBlocks =
    let private step high low code =
        match code with
        | 0 -> high
        | 1 -> low
        | code -> ((8 - code) * high + (code - 1) * low + 3) / 7

    let private sixth high low code =
        match code with
        | 0 -> high
        | 1 -> low
        | 6 -> 0
        | 7 -> 255
        | code -> ((6 - code) * high + (code - 1) * low + 2) / 5

    let private error (values: ReadOnlySpan<byte>) high low limit =
        let mutable sum = 0
        let mutable index = 0
        let range = high - low

        while index < 16 && sum < limit do
            let value = int values[index]
            let near = ((value - low) * 14 + range) / (2 * range)
            let mutable best = Int32.MaxValue

            for share in max 0 (near - 1) .. min 7 (near + 1) do
                let miss = value - (share * high + (7 - share) * low + 3) / 7
                best <- min best (miss * miss)

            sum <- sum + best
            index <- index + 1

        sum

    let encode (values: ReadOnlySpan<byte>) (target: Span<byte>) =
        let mutable top = 0
        let mutable bottom = 255

        for value in values do
            top <- max top (int value)
            bottom <- min bottom (int value)

        let mutable high = top
        let mutable low = bottom

        if top - bottom > 7 then
            // Ends a little inside or outside of the extremes often leave the steps closer to the values.
            let reach = max 2 (min 8 ((top - bottom) / 12))
            let mutable best = error values top bottom Int32.MaxValue

            for a in min 255 (top + 2) .. -1 .. top - reach do
                for b in max 0 (bottom - 2) .. bottom + reach do
                    if best > 0 && a > b then
                        let miss = error values a b best

                        if miss < best then
                            best <- miss
                            high <- a
                            low <- b
        elif top > bottom && top - bottom < 7 then
            // With seven steps of one, every value is there.
            high <- min 255 (bottom + 7)
            low <- high - 7

        target[0] <- byte high
        target[1] <- byte low
        let mutable bits = 0UL

        if high > low then
            for index in 0..15 do
                let value = int values[index]
                let mutable best = Int32.MaxValue
                let mutable chosen = 0

                for code in 0..7 do
                    let miss = abs (value - step high low code)

                    if miss < best then
                        best <- miss
                        chosen <- code

                bits <- bits ||| (uint64 chosen <<< (3 * index))

        for index in 0..5 do
            target[2 + index] <- byte (bits >>> (8 * index))

    let decode (source: ReadOnlySpan<byte>) (values: Span<byte>) =
        let high = int source[0]
        let low = int source[1]
        let mutable bits = 0UL

        for index in 0..5 do
            bits <- bits ||| (uint64 source[2 + index] <<< (8 * index))

        for index in 0..15 do
            let code = int (bits >>> (3 * index)) &&& 7

            values[index] <-
                byte (
                    if high > low then
                        step high low code
                    else
                        sixth high low code
                )
