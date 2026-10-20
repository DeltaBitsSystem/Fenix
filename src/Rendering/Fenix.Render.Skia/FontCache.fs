module Fenix.Render.Skia.FontCache

open System
open System.Collections.Concurrent
open SkiaSharp
open Fenix.Core

type TextStyleComparer() =
    interface System.Collections.Generic.IEqualityComparer<TextStyle> with
        member _.Equals(x, y) =
            x.FontFamily = y.FontFamily
            && x.Size = y.Size
            && x.Bold = y.Bold
            && x.Italic = y.Italic

        member _.GetHashCode(ts) =
            hash (ts.FontFamily, ts.Size, ts.Bold, ts.Italic)

let private comparer = TextStyleComparer()
let private cache = ConcurrentDictionary<TextStyle, SKFont>(comparer)
let private order = System.Collections.Generic.List<TextStyle>()
let private lockObj = obj ()
let private maxSize = 256

let getOrCreate (style: TextStyle) : SKFont =
    match cache.TryGetValue(style) with
    | true, font -> font
    | false, _ ->
        lock lockObj (fun () ->
            match cache.TryGetValue(style) with
            | true, font -> font
            | false, _ ->
                if cache.Count >= maxSize && order.Count > 0 then
                    let oldest = order.[0]
                    order.RemoveAt(0)

                    match cache.TryRemove(oldest) with
                    | true, oldFont -> oldFont.Dispose()
                    | _ -> ()

                let typeface =
                    SKTypeface.FromFamilyName(
                        style.FontFamily,
                        (if style.Bold then
                             SKFontStyleWeight.Bold
                         else
                             SKFontStyleWeight.Normal),
                        SKFontStyleWidth.Normal,
                        (if style.Italic then
                             SKFontStyleSlant.Italic
                         else
                             SKFontStyleSlant.Upright)
                    )

                let font = new SKFont(typeface, style.Size)
                cache.[style] <- font
                order.Add(style)
                font)

let clear () =
    lock lockObj (fun () ->
        for kv in cache do
            kv.Value.Dispose()

        cache.Clear()
        order.Clear())
