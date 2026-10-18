module Fenix.Render.Skia.Converters

open SkiaSharp
open Fenix.Core

let toSkColor (c: Color) = SKColor(c.R, c.G, c.B, c.A)
let toSkRect (r: Rect) = SKRect(r.X, r.Y, r.Right, r.Bottom)
let toSkPoint (p: Point) = SKPoint(p.X, p.Y)
