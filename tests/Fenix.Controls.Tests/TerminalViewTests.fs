module Fenix.Controls.Tests.TerminalViewTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Controls
open Fenix.Platform
open Fenix.Terminal

let private theme = ExtendedTheme.Default
let private terminal = theme.Terminal

let private noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let private ctrl = { noModifiers with Ctrl = true }

let private shift = { noModifiers with Shift = true }

let private meta = { noModifiers with Meta = true }

let private ctrlShift =
    { noModifiers with
        Ctrl = true
        Shift = true }

type private CanvasCall =
    | RectDrawn of Rect * Color option
    | RoundedRectDrawn of Rect * Color option
    | TextDrawn of string * Point * TextStyle
    | LineDrawn of Point * Point * Color
    | ClipPushed of Rect
    | ClipPopped

type private RecordingCanvas() =
    let calls = ResizeArray<CanvasCall>()

    member _.Calls = List.ofSeq calls

    interface ICanvas with
        member _.Clear _ = ()

        member _.DrawRect(rect, fill, _) =
            calls.Add(RectDrawn(rect, fill |> Option.map (fun value -> value.Color)))

        member _.DrawRoundedRect(rect, _, fill, _) =
            calls.Add(RoundedRectDrawn(rect, fill |> Option.map (fun value -> value.Color)))

        member _.DrawLine(start, finish, stroke) =
            calls.Add(LineDrawn(start, finish, stroke.Color))

        member _.DrawText(text, point, style) =
            calls.Add(TextDrawn(text, point, style))

        member _.MeasureText(text, _) =
            { Width = 8f * float32 text.Length
              Height = 16f
              Baseline = 12f }

        member _.DrawImage(_, _) = ()
        member _.DrawImage(_, _, _) = ()
        member _.PushClip rect = calls.Add(ClipPushed rect)
        member _.PopClip() = calls.Add ClipPopped
        member _.PushTransform _ = ()
        member _.PopTransform() = ()
        member _.Save() = 0
        member _.RestoreTo _ = ()
        member _.DrawRectGradient(_, _, _) = ()
        member _.DrawRoundedRectGradient(_, _, _, _) = ()
        member _.DrawRectShadow(_, _, _, _) = ()
        member _.DrawRoundedRectShadow(_, _, _, _, _) = ()
        member _.DrawPath(_, _, _) = ()
        member _.PushLayer _ = ()
        member _.PopLayer() = ()

let private emptyNode =
    { Layout = LayoutProps.Default
      Children = [||]
      MeasureContent = None
      TextBlockData = None
      Parent = None
      CachedConstraint = None
      CachedMeasure = None
      CachedArrange = None
      IsMeasureValid = true
      IsArrangeValid = true }

let private layoutResult (rect: Rect) =
    { Node = emptyNode
      Rect = rect
      Children = [||] }

let private render (element: Element) (rect: Rect) =
    let canvas = RecordingCanvas()

    match element.RenderCallback with
    | Some callback ->
        callback (canvas :> ICanvas) element (layoutResult rect) (fun text _ ->
            { Width = 8f * float32 text.Length
              Height = 16f
              Baseline = 12f })
    | None -> failtest "TerminalView must expose a render callback"

    canvas

let private lineWith (cells: TerminalCell[]) id =
    { Id = id
      Cells = cells
      Wrapped = false }

let private cell text foreground background flags =
    { Text = text
      Width = 1uy
      Foreground = foreground
      Background = background
      Flags = flags }

let private plainLine (text: string) id =
    lineWith
        (text
         |> Seq.map (fun character -> cell (string character) TerminalColor.Default TerminalColor.Default 0uy)
         |> Array.ofSeq)
        id

let private cursor row column =
    { Column = column
      Row = row
      Visible = true }

let private snapshot (lines: TerminalLine list) (position: TerminalCursor) selection scrollback =
    let lines = Array.ofList lines

    let columns =
        lines |> Array.fold (fun current item -> max current item.Cells.Length) 1

    { Revision = 1L
      Size =
        { Columns = columns
          Rows = max 1 lines.Length }
      Lines = lines
      Cursor = position
      Modes =
        { AutoWrap = true
          Origin = false
          Insert = false
          LineFeedNewLine = false
          CursorVisible = true
          AlternateScreen = false
          BracketedPaste = false
          ApplicationCursorKeys = false }
      Selection = selection
      Title = None
      WorkingDirectory = None
      ScrollbackCount = scrollback }

let private handlers
    (keys: ResizeArray<Key * KeyModifiers>)
    (texts: ResizeArray<string>)
    (scrolls: ResizeArray<int>)
    (selections: ResizeArray<TerminalSelection option>)
    (grids: ResizeArray<TerminalSize>)
    (counts: int ref * int ref)
    =
    let copies, pastes = counts

    { OnKey = fun key modifiers -> keys.Add(key, modifiers)
      OnText = fun text -> texts.Add text
      OnScroll = fun steps -> scrolls.Add steps
      OnSelectionChanged = fun selection -> selections.Add selection
      OnGridChanged = fun grid -> grids.Add grid
      OnCopy = fun () -> copies.Value <- copies.Value + 1
      OnPaste = fun () -> pastes.Value <- pastes.Value + 1 }

let private recorder () =
    let keys = ResizeArray<Key * KeyModifiers>()
    let texts = ResizeArray<string>()
    let scrolls = ResizeArray<int>()
    let selections = ResizeArray<TerminalSelection option>()
    let grids = ResizeArray<TerminalSize>()
    let counts = (ref 0, ref 0)

    keys, texts, scrolls, selections, grids, counts, handlers keys texts scrolls selections grids counts

let private createElement snapshot state focused fontSize handlers =
    TerminalView.create theme snapshot state focused fontSize handlers []

let private textsOf (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | TextDrawn(text, _, _) -> Some text
        | _ -> None)

let private textStyles (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | TextDrawn(text, _, style) -> Some(text, style)
        | _ -> None)

let private rectsOf (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | RectDrawn(rect, fill) -> Some(rect, fill)
        | _ -> None)

let tests =
    testList
        "TerminalView"
        [ test "TerminalView resolves the 16 ANSI colors from the theme" {
              let cases =
                  [ 0, terminal.Black
                    1, terminal.Red
                    2, terminal.Green
                    3, terminal.Yellow
                    4, terminal.Blue
                    5, terminal.Magenta
                    6, terminal.Cyan
                    7, terminal.White
                    8, terminal.BrightBlack
                    9, terminal.BrightRed
                    10, terminal.BrightGreen
                    11, terminal.BrightYellow
                    12, terminal.BrightBlue
                    13, terminal.BrightMagenta
                    14, terminal.BrightCyan
                    15, terminal.BrightWhite ]

              for index, expected in cases do
                  Expect.equal
                      (TerminalView.resolveColor terminal terminal.Foreground (TerminalColor.Indexed index))
                      expected
                      $"ANSI slot {index} should map to the terminal theme"
          }

          test "TerminalView resolves the 256 color cube and grayscale ramps" {
              Expect.equal
                  (TerminalView.resolveColor terminal terminal.Foreground (TerminalColor.Indexed 16))
                  (Color.rgb 0uy 0uy 0uy)
                  "Cube origin should be black"

              Expect.equal
                  (TerminalView.resolveColor terminal terminal.Foreground (TerminalColor.Indexed 21))
                  (Color.rgb 0uy 0uy 255uy)
                  "Cube value 21 should be pure blue"

              Expect.equal
                  (TerminalView.resolveColor terminal terminal.Foreground (TerminalColor.Indexed 196))
                  (Color.rgb 255uy 0uy 0uy)
                  "Cube value 196 should be pure red"

              Expect.equal
                  (TerminalView.resolveColor terminal terminal.Foreground (TerminalColor.Indexed 231))
                  (Color.rgb 255uy 255uy 255uy)
                  "Cube value 231 should be white"

              Expect.equal
                  (TerminalView.resolveColor terminal terminal.Foreground (TerminalColor.Indexed 232))
                  (Color.rgb 8uy 8uy 8uy)
                  "Grayscale should start at 8"

              Expect.equal
                  (TerminalView.resolveColor terminal terminal.Foreground (TerminalColor.Indexed 255))
                  (Color.rgb 238uy 238uy 238uy)
                  "Grayscale should end at 238"
          }

          test "TerminalView resolves truecolor and rejects out of range indexes" {
              Expect.equal
                  (TerminalView.resolveColor terminal terminal.Foreground (TerminalColor.Rgb(1uy, 2uy, 3uy)))
                  (Color.rgb 1uy 2uy 3uy)
                  "Truecolor should pass through unchanged"

              Expect.equal
                  (TerminalView.resolveColor terminal terminal.Foreground (TerminalColor.Indexed 300))
                  terminal.Foreground
                  "Indexes above 255 should fall back"

              Expect.equal
                  (TerminalView.resolveColor terminal terminal.Foreground (TerminalColor.Indexed(-1)))
                  terminal.Foreground
                  "Negative indexes should fall back"

              Expect.equal
                  (TerminalView.resolveColor terminal terminal.Foreground TerminalColor.Default)
                  terminal.Foreground
                  "Default should use the supplied fallback"
          }

          test "TerminalView paints one text run for a uniform line" {
              let state = TerminalViewState.Empty
              let current = snapshot [ plainLine "abc" 1L ] (cursor 0 0) None 0

              let element =
                  createElement current state false None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              let canvas =
                  render
                      element
                      { X = 0f
                        Y = 0f
                        Width = 120f
                        Height = 100f }

              Expect.equal (textsOf canvas) [ "abc" ] "Cells with one style should produce one DrawText call"
          }

          test "TerminalView splits text runs when the style changes" {
              let state = TerminalViewState.Empty

              let cells =
                  [| cell "a" (TerminalColor.Indexed 1) TerminalColor.Default 0uy
                     cell "b" (TerminalColor.Indexed 1) TerminalColor.Default 0uy
                     cell "c" TerminalColor.Default TerminalColor.Default 0uy
                     cell "d" TerminalColor.Default TerminalColor.Default 0uy |]

              let current = snapshot [ lineWith cells 1L ] (cursor 0 0) None 0

              let element =
                  createElement current state false None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              let canvas =
                  render
                      element
                      { X = 0f
                        Y = 0f
                        Width = 120f
                        Height = 100f }

              Expect.equal (textsOf canvas) [ "ab"; "cd" ] "Red cells and default cells should be separate runs"
          }

          test "TerminalView paints ANSI backgrounds as run rectangles" {
              let state = TerminalViewState.Empty

              let cells =
                  [| cell "a" TerminalColor.Default (TerminalColor.Indexed 4) 0uy
                     cell "b" TerminalColor.Default (TerminalColor.Indexed 4) 0uy
                     cell "c" TerminalColor.Default TerminalColor.Default 0uy |]

              let current = snapshot [ lineWith cells 1L ] (cursor 0 0) None 0

              let element =
                  createElement current state false None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              let canvas =
                  render
                      element
                      { X = 0f
                        Y = 0f
                        Width = 120f
                        Height = 100f }

              let background =
                  rectsOf canvas |> List.filter (fun (_, fill) -> fill = Some terminal.Blue)

              Expect.hasLength background 1 "The two blue cells should share one background rectangle"

              let rect, _ = background.Head
              Expect.equal rect.X 8f "Background should start at the left padding"
              Expect.equal rect.Y 8f "Background should start at the top padding"
              Expect.equal rect.Width 16f "Background should span two cells"
              Expect.equal rect.Height (13f * 1.3f) "Background should span the line height"
          }

          test "TerminalView paints bold, inverse, hidden and strikethrough attributes" {
              let state = TerminalViewState.Empty

              let cells =
                  [| cell
                         "A"
                         (TerminalColor.Rgb(1uy, 2uy, 3uy))
                         TerminalColor.Default
                         (TerminalFlags.Bold ||| TerminalFlags.Underline)
                     cell "B" TerminalColor.Default (TerminalColor.Indexed 4) TerminalFlags.Inverse
                     cell "H" TerminalColor.Default TerminalColor.Default TerminalFlags.Hidden
                     cell "S" TerminalColor.Default TerminalColor.Default TerminalFlags.Strikethrough |]

              let current = snapshot [ lineWith cells 1L ] (cursor 0 0) None 0

              let element =
                  createElement current state false None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              let canvas =
                  render
                      element
                      { X = 0f
                        Y = 0f
                        Width = 120f
                        Height = 100f }

              let styles = textStyles canvas

              let boldText, boldStyle = styles |> List.find (fun (text, _) -> text = "A")

              Expect.isTrue boldStyle.Bold "Bold should reach the text style"
              Expect.equal boldStyle.Color (Color.rgb 1uy 2uy 3uy) "Truecolor should reach the text style"

              let inverseText, inverseStyle = styles |> List.find (fun (text, _) -> text = "B")

              Expect.equal inverseText "B" "Inverse text should still be painted"
              Expect.equal inverseStyle.Color terminal.Blue "Inverse should swap the foreground"

              Expect.isFalse
                  (styles |> List.exists (fun (text, _) -> text.Contains "H"))
                  "Hidden text should not be painted"

              let strikes =
                  canvas.Calls
                  |> List.choose (function
                      | LineDrawn(_, _, color) when color = terminal.Foreground -> Some color
                      | _ -> None)

              Expect.isTrue (strikes.Length >= 1) "Underline and strikethrough should emit rules"
          }

          test "TerminalView dims the foreground toward the background" {
              let state = TerminalViewState.Empty

              let cells =
                  [| cell "D" TerminalColor.Default TerminalColor.Default TerminalFlags.Dim |]

              let current = snapshot [ lineWith cells 1L ] (cursor 0 0) None 0

              let element =
                  createElement current state false None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              let canvas =
                  render
                      element
                      { X = 0f
                        Y = 0f
                        Width = 120f
                        Height = 100f }

              match textStyles canvas with
              | [ _, style ] -> Expect.notEqual style.Color terminal.Foreground "Dim text should be blended"
              | _ -> failtest "Dim text should produce one text run"
          }

          test "TerminalView paints the cursor over the current cell" {
              let state = TerminalViewState.Empty
              let current = snapshot [ plainLine "abc" 1L ] (cursor 0 1) None 0

              let element =
                  createElement current state true None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              let canvas =
                  render
                      element
                      { X = 0f
                        Y = 0f
                        Width = 120f
                        Height = 100f }

              let cursorRects =
                  rectsOf canvas |> List.filter (fun (_, fill) -> fill = Some terminal.Cursor)

              Expect.hasLength cursorRects 1 "The cursor should paint one block"

              let rect, _ = cursorRects.Head
              Expect.equal rect.X 16f "The cursor should align with column one"
              Expect.equal rect.Y 8f "The cursor should align with the top padding"
              Expect.equal rect.Width 8f "The cursor should be one cell wide"
              Expect.equal rect.Height (13f * 1.3f) "The cursor should be one line tall"

              let cursorText =
                  textStyles canvas
                  |> List.filter (fun (text, style) -> text = "b" && style.Color = terminal.CursorText)

              Expect.hasLength cursorText 1 "The cursor glyph should be repainted with the cursor text color"
          }

          test "TerminalView paints selection rectangles and selection text" {
              let state = TerminalViewState.Empty

              let selection =
                  Some
                      { Start = { LineId = 1L; Column = 1 }
                        End = { LineId = 1L; Column = 2 } }

              let current = snapshot [ plainLine "abcd" 1L ] (cursor 0 0) selection 0

              let element =
                  createElement current state false None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              let canvas =
                  render
                      element
                      { X = 0f
                        Y = 0f
                        Width = 120f
                        Height = 100f }

              let selectionRects =
                  rectsOf canvas |> List.filter (fun (_, fill) -> fill = Some terminal.Selection)

              Expect.hasLength selectionRects 1 "The selection should paint one rectangle"

              let rect, _ = selectionRects.Head
              Expect.equal rect.X 16f "The selection should start at column one"
              Expect.equal rect.Width 16f "The selection end column is inclusive"
              Expect.equal rect.Height (13f * 1.3f) "The selection should cover the line"

              Expect.equal (textsOf canvas) [ "a"; "bc"; "d" ] "Selected cells should form their own run"

              let selectedText = textStyles canvas |> List.find (fun (text, _) -> text = "bc")

              Expect.equal
                  (snd selectedText).Color
                  terminal.SelectionText
                  "Selected text should use the selection text color"
          }

          test "TerminalView computes scrollbar thumb geometry" {
              let track =
                  { X = 100f
                    Y = 10f
                    Width = 8f
                    Height = 100f }

              match TerminalView.scrollbarThumb track 100 10 with
              | Some thumb ->
                  Expect.equal thumb.X 100f "The thumb should sit on the track"
                  Expect.equal thumb.Width 8f "The thumb should fill the track"
                  Expect.equal thumb.Height 24f "The thumb should keep a minimum size"
                  Expect.equal thumb.Y 86f "The thumb should sit at the bottom of the track"
              | None -> failtest "A scrollbar should exist when the content overflows"

              match TerminalView.scrollbarThumb track 20 10 with
              | Some thumb ->
                  Expect.equal thumb.Height 50f "Half the content visible should be half the track"
                  Expect.equal thumb.Y 60f "The thumb should remain anchored at the bottom"
              | None -> failtest "A scrollbar should exist when the content overflows"

              Expect.isNone (TerminalView.scrollbarThumb track 10 10) "Content that fits should not have a thumb"
              Expect.isNone (TerminalView.scrollbarThumb track 0 0) "An empty terminal should not have a thumb"
          }

          test "TerminalView paints the terminal scrollbar" {
              let state = TerminalViewState.Empty

              let lines =
                  [ plainLine "one" 1L
                    plainLine "two" 2L
                    plainLine "three" 3L
                    plainLine "four" 4L ]

              let current = snapshot lines (cursor 0 0) None 50

              let element =
                  createElement current state false None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              let canvas =
                  render
                      element
                      { X = 0f
                        Y = 0f
                        Width = 120f
                        Height = 100f }

              let track =
                  rectsOf canvas
                  |> List.filter (fun (_, fill) -> fill = Some theme.Scrollbar.Track)

              let thumb =
                  rectsOf canvas
                  |> List.filter (fun (_, fill) -> fill = Some theme.Scrollbar.Thumb)

              Expect.hasLength track 1 "The scrollbar track should paint"
              Expect.hasLength thumb 1 "The scrollbar thumb should paint"

              let trackRect, _ = track.Head
              Expect.equal trackRect.X 104f "The track should sit at the right edge inside the padding"
              Expect.equal trackRect.Y 8f "The track should start at the top padding"
              Expect.equal trackRect.Width 8f "The track should use the theme scrollbar width"
              Expect.equal trackRect.Height 84f "The track should fill the content height"

              let thumbRect, _ = thumb.Head
              Expect.equal thumbRect.Height 24f "The thumb should keep the minimum size"
              Expect.equal thumbRect.Y 68f "The thumb should sit at the bottom of the track"
          }

          test "TerminalView reports grid changes only when the size changes" {
              let state = TerminalViewState.Empty
              let keys, texts, scrolls, selections, grids, counts, handlers = recorder ()
              let current = snapshot [ plainLine "abc" 1L ] (cursor 0 0) None 0

              let element = createElement current state false None handlers

              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 120f
                    Height = 100f }

              render element rect |> ignore

              Expect.equal (List.ofSeq grids) [ { Columns = 12; Rows = 4 } ] "The first paint should report the grid"
              Expect.equal state.LastBounds rect "The view should remember its bounds"

              render element rect |> ignore
              Expect.hasLength grids 1 "A second paint at the same size should not report the grid"

              let larger =
                  { X = 0f
                    Y = 0f
                    Width = 200f
                    Height = 200f }

              render element larger |> ignore

              Expect.equal
                  (List.ofSeq grids)
                  [ { Columns = 12; Rows = 4 }; { Columns = 22; Rows = 10 } ]
                  "A resize should report the new grid"

              Expect.equal state.LastSize { Columns = 22; Rows = 10 } "The view should remember the last grid"

              Expect.equal
                  (TerminalView.gridSize 0f 0f 8f 16f)
                  { Columns = 1; Rows = 1 }
                  "The grid should never be smaller than one by one"

              Expect.hasLength keys 0 "Painting should not emit keys"
              Expect.hasLength texts 0 "Painting should not emit text"
              Expect.hasLength scrolls 0 "Painting should not emit scroll"
              Expect.hasLength selections 0 "Painting should not emit selection"
              Expect.equal (!(fst counts), !(snd counts)) (0, 0) "Painting should not touch the clipboard"
          }

          test "TerminalView exposes raw key routing handlers" {
              let state = TerminalViewState.Empty
              let current = snapshot [ plainLine "abc" 1L ] (cursor 0 0) None 0

              let element =
                  createElement current state true None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              Expect.equal element.KeyRouting KeyRouting.Raw "The terminal should receive raw keys"
              Expect.equal element.Key (Some "terminal.view") "The terminal should have a stable key"
              Expect.equal element.Kind (Custom "Terminal") "The terminal should identify its custom kind"
              Expect.isSome element.OnFocus "The terminal should handle focus"
              Expect.isSome element.OnBlur "The terminal should handle blur"
              Expect.isSome element.OnKeyDown "The terminal should handle keys"
              Expect.isSome element.OnTextCommitted "The terminal should handle committed text"
              Expect.isSome element.OnPointerPressed "The terminal should handle pointer presses"
              Expect.isSome element.OnPointerMove "The terminal should handle pointer moves"
              Expect.isSome element.OnPointerUp "The terminal should handle pointer releases"
              Expect.isSome element.OnScroll "The terminal should handle scrolling"
          }

          test "TerminalView selects copy and paste shortcuts per platform" {
              Expect.equal
                  (TerminalView.shortcut true false true Key.KeyC meta)
                  (Some TerminalShortcut.Copy)
                  "Cmd+C should copy on macOS"

              Expect.equal
                  (TerminalView.shortcut false false true Key.KeyC ctrlShift)
                  (Some TerminalShortcut.Copy)
                  "Ctrl+Shift+C should copy everywhere"

              Expect.equal
                  (TerminalView.shortcut false true true Key.KeyC ctrl)
                  (Some TerminalShortcut.Copy)
                  "Ctrl+C should copy on Windows when a selection exists"

              Expect.equal
                  (TerminalView.shortcut false true false Key.KeyC ctrl)
                  None
                  "Ctrl+C should interrupt on Windows without a selection"

              Expect.equal
                  (TerminalView.shortcut false false true Key.KeyC ctrl)
                  None
                  "Ctrl+C should interrupt on Linux and macOS"

              Expect.equal
                  (TerminalView.shortcut false false true Key.KeyC meta)
                  None
                  "Cmd+C should not copy outside macOS"

              Expect.equal
                  (TerminalView.shortcut false false true Key.Insert ctrl)
                  (Some TerminalShortcut.Copy)
                  "Ctrl+Insert should copy"

              Expect.equal
                  (TerminalView.shortcut true false true Key.KeyV meta)
                  (Some TerminalShortcut.Paste)
                  "Cmd+V should paste on macOS"

              Expect.equal
                  (TerminalView.shortcut false false true Key.KeyV ctrlShift)
                  (Some TerminalShortcut.Paste)
                  "Ctrl+Shift+V should paste everywhere"

              Expect.equal
                  (TerminalView.shortcut false true true Key.KeyV ctrl)
                  (Some TerminalShortcut.Paste)
                  "Ctrl+V should paste on Windows"

              Expect.equal
                  (TerminalView.shortcut false false true Key.KeyV ctrl)
                  None
                  "Ctrl+V should reach the shell on Linux and macOS"

              Expect.equal
                  (TerminalView.shortcut false false true Key.Insert shift)
                  (Some TerminalShortcut.Paste)
                  "Shift+Insert should paste"
          }

          test "TerminalView routes shortcuts to copy and paste handlers" {
              let state = TerminalViewState.Empty
              let keys, texts, scrolls, selections, grids, counts, handlers = recorder ()
              let current = snapshot [ plainLine "abc" 1L ] (cursor 0 0) None 0
              let element = createElement current state true None handlers

              element.OnKeyDown.Value Key.KeyC ctrlShift
              Expect.equal (!(fst counts), !(snd counts)) (1, 0) "Ctrl+Shift+C should request a copy"
              Expect.hasLength keys 0 "A copy shortcut should not reach the shell"

              element.OnKeyDown.Value Key.KeyV ctrlShift
              Expect.equal (!(fst counts), !(snd counts)) (1, 1) "Ctrl+Shift+V should request a paste"
              Expect.hasLength keys 0 "A paste shortcut should not reach the shell"

              element.OnKeyDown.Value Key.KeyC ctrl
              Expect.equal keys.Count 1 "Ctrl+C on Linux should reach the shell"
              Expect.equal keys.[0] (Key.KeyC, ctrl) "Ctrl+C should keep its modifiers"

              element.OnKeyDown.Value Key.KeyD noModifiers
              Expect.equal keys.Count 2 "Other keys should reach the shell"

              element.OnTextCommitted.Value "\u00f1"
              Expect.equal (List.ofSeq texts) [ "\u00f1" ] "Committed text should reach the text handler"

              element.OnScroll.Value 1f
              element.OnScroll.Value -1f
              element.OnScroll.Value 0f

              Expect.equal (List.ofSeq scrolls) [ 3; -3 ] "Wheel notches should map to three lines"

              Expect.hasLength selections 0 "Key handling should not change the selection"
              Expect.hasLength grids 0 "Key handling should not change the grid"
          }

          test "TerminalView maps pointer drags to absolute selection positions" {
              let state = TerminalViewState.Empty
              let keys, texts, scrolls, selections, grids, counts, handlers = recorder ()

              let lines = [ plainLine "abcde" 10L; plainLine "fghij" 11L ]

              let current = snapshot lines (cursor 0 0) None 0
              let element = createElement current state true None handlers

              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 120f
                    Height = 100f }

              render element rect |> ignore
              grids.Clear()

              let pointer (point: Point) =
                  { Id = 1L
                    Kind = PointerKind.Mouse
                    Position = point
                    ChangedButton = Some PointerButton.Primary
                    Buttons = Set.ofList [ PointerButton.Primary ]
                    Pressure = None
                    WheelDelta = { X = 0f; Y = 0f }
                    Modifiers = noModifiers
                    Timestamp = 0L }

              let first = pointer { X = 25f; Y = 25f }
              element.OnPointerPressed.Value first
              element.OnPointerMove.Value { X = 41f; Y = 25f }
              element.OnPointerUp.Value { X = 41f; Y = 25f }

              Expect.equal
                  (List.ofSeq selections)
                  [ Some
                        { Start = { LineId = 11L; Column = 2 }
                          End = { LineId = 11L; Column = 4 } } ]
                  "The drag should select columns two through four on absolute line 11"

              Expect.hasLength keys 0 "Pointer drags should not emit keys"
              Expect.hasLength texts 0 "Pointer drags should not emit text"
              Expect.hasLength scrolls 0 "Pointer drags should not emit scroll"
              Expect.hasLength grids 0 "Pointer drags should not change the grid"
              Expect.equal (!(fst counts), !(snd counts)) (0, 0) "Pointer drags should not touch the clipboard"
          }

          test "TerminalView keeps a bounded accessible value" {
              let state = TerminalViewState.Empty

              let short =
                  snapshot [ plainLine "hello" 1L; plainLine "world" 2L ] (cursor 0 0) None 0

              let shortElement =
                  createElement short state false None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              Expect.equal shortElement.Semantics.Name (Some "Terminal") "The terminal should have an accessible name"

              Expect.equal
                  shortElement.Semantics.Value
                  (Some "hello\nworld")
                  "The visible lines should back the accessible value"

              let longText = String.replicate 5000 "x"
              let long = snapshot [ plainLine longText 1L ] (cursor 0 0) None 0

              let longElement =
                  createElement long state false None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              let value = longElement.Semantics.Value |> Option.defaultValue ""

              Expect.isTrue
                  (System.Text.Encoding.UTF8.GetByteCount value <= 4096)
                  "The accessible value should stay within four kilobytes"
          }

          test "TerminalView clips to its bounds" {
              let state = TerminalViewState.Empty
              let current = snapshot [ plainLine "abc" 1L ] (cursor 0 0) None 0

              let element =
                  createElement current state false None (recorder () |> fun (_, _, _, _, _, _, handlers) -> handlers)

              let rect =
                  { X = 5f
                    Y = 7f
                    Width = 120f
                    Height = 100f }

              let canvas = render element rect

              let pushed =
                  canvas.Calls
                  |> List.filter (function
                      | ClipPushed _ -> true
                      | _ -> false)

              let popped =
                  canvas.Calls
                  |> List.filter (function
                      | ClipPopped -> true
                      | _ -> false)

              Expect.isTrue (pushed.Length >= 1) "The terminal should clip its painting"
              Expect.equal pushed.Length popped.Length "Every clip push should be balanced by a pop"

              match pushed with
              | ClipPushed bounds :: _ -> Expect.equal bounds rect "The outer clip should match the element bounds"
              | _ -> failtest "The first clip should be the element bounds"
          } ]
