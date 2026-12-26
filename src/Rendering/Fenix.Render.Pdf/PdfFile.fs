namespace Fenix.Render.Pdf

open System
open System.Globalization
open System.IO
open System.IO.Compression
open System.Text

module internal Pdf =
    /// A number as PDF writes it: no exponent, no locale.
    let number (value: float32) =
        if Single.IsFinite value then
            (Math.Round(float value, 4)).ToString("0.####", CultureInfo.InvariantCulture)
        else
            "0"

    let numbers (values: float32 list) =
        String.Join(' ', values |> List.map number)

    /// Text for titles: UTF-16 in hexadecimal, which needs no escapes.
    let text (value: string) =
        "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes value) + ">"

/// The numbered objects of a PDF file and the table that says where each one is.
[<Sealed>]
type internal PdfFile(output: Stream) =
    let places = ResizeArray<int64>()
    let mutable position = 0L

    let raw (bytes: byte[]) =
        output.Write(bytes, 0, bytes.Length)
        position <- position + int64 bytes.Length

    let line (text: string) =
        raw (Encoding.Latin1.GetBytes(text + "\n"))

    do
        line "%PDF-1.7"
        // Four bytes over 127 tell programs that move files that this one is not text.
        raw [| byte '%'; 0xE2uy; 0xE3uy; 0xCFuy; 0xD3uy; byte '\n' |]

    /// Takes a number for an object that others refer to before it is written.
    member _.Reserve() =
        places.Add 0L
        places.Count

    member _.Write(id: int, body: string) =
        places[id - 1] <- position
        line $"{id} 0 obj"
        line body
        line "endobj"

    member _.WriteStream(id: int, entries: string, bytes: byte[]) =
        use packed = new MemoryStream()

        (use zip = new ZLibStream(packed, CompressionLevel.Optimal, true)
         zip.Write(bytes, 0, bytes.Length))

        places[id - 1] <- position
        line $"{id} 0 obj"
        line $"<< {entries} /Filter /FlateDecode /Length {packed.Length} >>"
        line "stream"
        raw (packed.ToArray())
        line "\nendstream"
        line "endobj"

    member this.Add(body: string) =
        let id = this.Reserve()
        this.Write(id, body)
        id

    member this.AddStream(entries: string, bytes: byte[]) =
        let id = this.Reserve()
        this.WriteStream(id, entries, bytes)
        id

    member _.Finish(root: int, info: int) =
        let table = position
        line "xref"
        line $"0 {places.Count + 1}"
        line "0000000000 65535 f "

        for place in places do
            line $"{place:D10} 00000 n "

        line "trailer"
        line $"<< /Size {places.Count + 1} /Root {root} 0 R /Info {info} 0 R >>"
        line "startxref"
        line (string table)
        line "%%EOF"
        output.Flush()
