namespace Fenix.Platform.Sdl

open System
open System.Runtime.InteropServices
open System.Text
open Fenix.Platform

/// The envelope in which Windows programs exchange HTML: a header with places counted in bytes, then the page.
module HtmlFormat =
    [<Literal>]
    let private Start = "<!--StartFragment-->"

    [<Literal>]
    let private End = "<!--EndFragment-->"

    let write (html: string) : byte[] =
        let header (html: int) (fragment: int) (fragmentEnd: int) (htmlEnd: int) =
            $"Version:0.9\r\nStartHTML:{html:D10}\r\nEndHTML:{htmlEnd:D10}\r\nStartFragment:{fragment:D10}\r\nEndFragment:{fragmentEnd:D10}\r\n"

        let before, after = "<html><body>\r\n" + Start, End + "\r\n</body></html>"
        let first = (header 0 0 0 0).Length
        let fragment = first + before.Length
        let fragmentEnd = fragment + Encoding.UTF8.GetByteCount html

        Encoding.UTF8.GetBytes(
            header first fragment fragmentEnd (fragmentEnd + after.Length)
            + before
            + html
            + after
        )

    let read (data: byte[]) : string =
        let head = Encoding.ASCII.GetString(data, 0, min data.Length 400)

        let number (name: string) =
            match head.IndexOf(name + ":", StringComparison.OrdinalIgnoreCase) with
            | -1 -> -1
            | at ->
                let digits =
                    head.Substring(at + name.Length + 1)
                    |> Seq.takeWhile Char.IsAsciiDigit
                    |> Seq.truncate 10

                match Int32.TryParse(String.Join("", digits)) with
                | true, value -> value
                | _ -> -1

        let first, last = number "StartFragment", number "EndFragment"

        if first >= 0 && last > first && last <= data.Length then
            Encoding.UTF8.GetString(data, first, last - first)
        else
            Encoding.UTF8.GetString(data).TrimEnd '\000'

/// Windows names the forms of what is copied its own way, and SDL only gives text and bitmaps there.
module internal WindowsClipboard =
    [<Literal>]
    let private UnicodeText = 13u

    [<DllImport("user32.dll", SetLastError = true)>]
    extern bool private OpenClipboard(nativeint window)

    [<DllImport("user32.dll")>]
    extern bool private CloseClipboard()

    [<DllImport("user32.dll")>]
    extern bool private EmptyClipboard()

    [<DllImport("user32.dll")>]
    extern bool private IsClipboardFormatAvailable(uint32 format)

    [<DllImport("user32.dll")>]
    extern nativeint private GetClipboardData(uint32 format)

    [<DllImport("user32.dll", SetLastError = true)>]
    extern nativeint private SetClipboardData(uint32 format, nativeint memory)

    [<DllImport("user32.dll", CharSet = CharSet.Unicode)>]
    extern uint32 private RegisterClipboardFormatW(string name)

    [<DllImport("kernel32.dll")>]
    extern nativeint private GlobalAlloc(uint32 flags, unativeint size)

    [<DllImport("kernel32.dll")>]
    extern nativeint private GlobalLock(nativeint memory)

    [<DllImport("kernel32.dll")>]
    extern bool private GlobalUnlock(nativeint memory)

    [<DllImport("kernel32.dll")>]
    extern nativeint private GlobalFree(nativeint memory)

    [<DllImport("kernel32.dll")>]
    extern unativeint private GlobalSize(nativeint memory)

    let private formatOf kind =
        match kind with
        | ClipboardKind.Text -> UnicodeText
        | ClipboardKind.Html -> RegisterClipboardFormatW "HTML Format"
        | ClipboardKind.Png -> RegisterClipboardFormatW "PNG"
        | ClipboardKind.Jpeg -> RegisterClipboardFormatW "JFIF"
        | kind -> RegisterClipboardFormatW kind

    /// Another program can have the clipboard open for a moment.
    let private opened window (work: unit -> 'T) (otherwise: 'T) =
        let mutable isOpen = OpenClipboard window
        let mutable tries = 1

        while not isOpen && tries < 10 do
            Threading.Thread.Sleep 10
            isOpen <- OpenClipboard window
            tries <- tries + 1

        if isOpen then
            try
                work ()
            finally
                CloseClipboard() |> ignore
        else
            otherwise

    let get window (kinds: string list) : ClipboardItem option =
        opened
            window
            (fun () ->
                kinds
                |> List.tryPick (fun kind ->
                    let format = formatOf kind

                    if format = 0u || not (IsClipboardFormatAvailable format) then
                        None
                    else
                        let memory = GetClipboardData format
                        let pointer = if memory = 0n then 0n else GlobalLock memory

                        if pointer = 0n then
                            None
                        else
                            try
                                let data = Array.zeroCreate<byte> (int (GlobalSize memory))
                                Marshal.Copy(pointer, data, 0, data.Length)

                                let data =
                                    match kind with
                                    | ClipboardKind.Text ->
                                        let text = Encoding.Unicode.GetString data
                                        let finish = text.IndexOf '\000'

                                        Encoding.UTF8.GetBytes(
                                            if finish >= 0 then text.Substring(0, finish) else text
                                        )
                                    | ClipboardKind.Html -> Encoding.UTF8.GetBytes(HtmlFormat.read data)
                                    | _ -> data

                                Some { Kind = kind; Data = data }
                            finally
                                GlobalUnlock memory |> ignore))
            None

    let set window (items: ClipboardItem list) : bool =
        opened
            window
            (fun () ->
                EmptyClipboard() |> ignore

                for item in items do
                    let data =
                        match item.Kind with
                        | ClipboardKind.Text ->
                            let text = (ClipboardItem.text item).Replace("\r\n", "\n").Replace("\n", "\r\n")
                            Encoding.Unicode.GetBytes(text + "\000")
                        | ClipboardKind.Html -> Array.append (HtmlFormat.write (ClipboardItem.text item)) [| 0uy |]
                        | _ -> item.Data

                    // Movable memory, which belongs to the system once it is accepted.
                    let memory = GlobalAlloc(0x0002u, unativeint (max 1 data.Length))
                    let pointer = if memory = 0n then 0n else GlobalLock memory

                    if pointer <> 0n then
                        Marshal.Copy(data, 0, pointer, data.Length)
                        GlobalUnlock memory |> ignore

                        if SetClipboardData(formatOf item.Kind, memory) = 0n then
                            GlobalFree memory |> ignore

                true)
            false
