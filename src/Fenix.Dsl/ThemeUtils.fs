namespace Fenix.Dsl

open Fenix.Core
open Fenix.Render

[<AutoOpen>]
module ThemeUtils =
    let toTextStyle (t: ThemeTextStyle) : TextStyle =
        { FontFamily = t.FontFamily
          Size = t.Size
          Color = t.Color
          Bold = t.Bold
          Italic = t.Italic }
