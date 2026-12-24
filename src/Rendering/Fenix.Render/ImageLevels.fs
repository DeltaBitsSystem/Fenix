namespace Fenix.Render

open System
open Fenix.Core

/// Smaller copies of an image, each half the last, for drawing it smaller than it is without skipping pixels.
module ImageLevels =
    /// Four pixels make one. Colour counts by how opaque it is, so what a transparent pixel holds never shows at an edge.
    let halve (image: ImageData) : ImageData =
        let width, height = max 1 (image.Width / 2), max 1 (image.Height / 2)
        let pixels = Array.zeroCreate<byte> (width * height * 4)

        for y = 0 to height - 1 do
            let top = min (y * 2) (image.Height - 1) * image.Width
            let bottom = min (y * 2 + 1) (image.Height - 1) * image.Width

            for x = 0 to width - 1 do
                let left = min (x * 2) (image.Width - 1)
                let right = min (x * 2 + 1) (image.Width - 1)

                let a, b, c, d =
                    (top + left) * 4, (top + right) * 4, (bottom + left) * 4, (bottom + right) * 4

                let alpha offset = int image.Pixels[offset + 3]
                let opaque = alpha a + alpha b + alpha c + alpha d
                let into = (y * width + x) * 4
                pixels[into + 3] <- byte ((opaque + 2) / 4)

                if opaque > 0 then
                    for channel = 0 to 2 do
                        let weighted offset =
                            int image.Pixels[offset + channel] * alpha offset

                        pixels[into + channel] <-
                            byte ((weighted a + weighted b + weighted c + weighted d + opaque / 2) / opaque)

        { Width = width
          Height = height
          Pixels = pixels }

    /// How many levels lead from an image of this size down to one pixel, itself included.
    let count width height =
        1 + int (Math.Log2(float (max 1 (max width height))))

    /// The image, then every smaller copy down to one pixel.
    let build (image: ImageData) : ImageData[] =
        let levels = count image.Width image.Height
        let built = Array.create levels image

        for level = 1 to levels - 1 do
            built[level] <- halve built[level - 1]

        built
