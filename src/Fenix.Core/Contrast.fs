namespace Fenix.Core

module Contrast =
    let private linear (channel: byte) =
        let value = float channel / 255.0

        if value <= 0.04045 then
            value / 12.92
        else
            System.Math.Pow((value + 0.055) / 1.055, 2.4)

    let relativeLuminance (color: Color) =
        0.2126 * linear color.R + 0.7152 * linear color.G + 0.0722 * linear color.B

    let ratio (foreground: Color) (background: Color) =
        let a = relativeLuminance foreground
        let b = relativeLuminance background
        (max a b + 0.05) / (min a b + 0.05)

    let composite (over: Color) (under: Color) =
        let alpha = float over.A / 255.0

        let channel (top: byte) (bottom: byte) =
            byte (System.Math.Round(float top * alpha + float bottom * (1.0 - alpha)))

        { R = channel over.R under.R
          G = channel over.G under.G
          B = channel over.B under.B
          A = 255uy }

    [<Literal>]
    let NormalTextRatio = 4.5

    [<Literal>]
    let LargeTextRatio = 3.0

    let isLargeText (size: float32) (bold: bool) = size >= 24f || (bold && size >= 18.66f)

    let requiredRatio size bold =
        if isLargeText size bold then
            LargeTextRatio
        else
            NormalTextRatio
