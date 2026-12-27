namespace Fenix.Platform

open System
open System.Text
open System.Threading
open System.Threading.Tasks

/// One of the forms of what is copied. `Kind` is a MIME type, one of `ClipboardKind` or one of the application's own.
type ClipboardItem = { Kind: string; Data: byte[] }

module ClipboardKind =
    [<Literal>]
    let Text = "text/plain;charset=utf-8"

    [<Literal>]
    let Html = "text/html"

    [<Literal>]
    let Png = "image/png"

    [<Literal>]
    let Jpeg = "image/jpeg"

module ClipboardItem =
    let ofText kind (text: string) =
        { Kind = kind
          Data = Encoding.UTF8.GetBytes text }

    /// The text of an item. Some programs write it in UTF-16, which they say with a mark at its start.
    let text (item: ClipboardItem) : string =
        let data = item.Data

        let text =
            if data.Length >= 2 && data[0] = 0xFFuy && data[1] = 0xFEuy then
                Encoding.Unicode.GetString(data, 2, data.Length - 2)
            elif data.Length >= 2 && data[0] = 0xFEuy && data[1] = 0xFFuy then
                Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2)
            elif data.Length >= 3 && data[0] = 0xEFuy && data[1] = 0xBBuy && data[2] = 0xBFuy then
                Encoding.UTF8.GetString(data, 3, data.Length - 3)
            else
                Encoding.UTF8.GetString data

        text.TrimEnd '\000'

type IClipboard =
    abstract member GetText: CancellationToken -> ValueTask<string option>
    abstract member SetText: string * CancellationToken -> ValueTask

    /// The first of the kinds that the clipboard has.
    abstract member GetData: kinds: string list * CancellationToken -> ValueTask<ClipboardItem option>

    /// Copies one thing in several forms at once, the richest first, so that each program takes the best one it
    /// understands. A system that cannot hold a form leaves it out; text always works.
    abstract member SetData: ClipboardItem list * CancellationToken -> ValueTask
