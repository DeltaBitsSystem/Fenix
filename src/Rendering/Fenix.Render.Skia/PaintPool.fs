module Fenix.Render.Skia.PaintPool

open System.Collections.Generic
open SkiaSharp

let private pool = Stack<SKPaint>()

let rent () =
    if pool.Count > 0 then pool.Pop() else new SKPaint()

let giveBack (paint: SKPaint) =
    paint.Reset()
    pool.Push paint
