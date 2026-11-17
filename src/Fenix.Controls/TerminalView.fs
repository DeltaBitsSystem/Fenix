namespace Fenix.Controls

open System
open System.Runtime.InteropServices
open System.Text
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Layout
open Fenix.Platform
open Fenix.Render
open Fenix.Terminal

type TerminalViewState =
    { mutable LastBounds: Rect
      mutable LastSize: TerminalSize
      mutable LastClick: (int64 * Point) option }

    static member Empty =
        { LastBounds =
            { X = 0f
              Y = 0f
              Width = 0f
              Height = 0f }
          LastSize = { Columns = 0; Rows = 0 }
          LastClick = None }

type TerminalViewHandlers =
    { OnKey: Key -> KeyModifiers -> unit
      OnText: string -> unit
      OnScroll: int -> unit
      OnSelectionChanged: TerminalSelection option -> unit
      OnGridChanged: TerminalSize -> unit
      OnCopy: unit -> unit
      OnPaste: unit -> unit }

[<RequireQualifiedAccess>]
type TerminalShortcut =
    | Copy
    | Paste

type private CellPaint =
    { Foreground: Color
      Background: Color option
      Bold: bool
      Italic: bool
      Underline: bool
      Strikethrough: bool
      Hidden: bool
      Selected: bool }

type private CellRun =
    { Text: string
      StartColumn: int
      Columns: int
      Paint: CellPaint }

module TerminalView =

    let scrollLines (delta: float32) =
        if delta > 0f then 3
        elif delta < 0f then -3
        else 0

    let gridSize (contentWidth: float32) (contentHeight: float32) (cellWidth: float32) (lineHeight: float32) =
        let columns =
            if cellWidth <= 0f then
                1
            else
                max 1 (int (MathF.Floor(max 0f contentWidth / cellWidth)))

        let rows =
            if lineHeight <= 0f then
                1
            else
                max 1 (int (MathF.Floor(max 0f contentHeight / lineHeight)))

        { Columns = columns; Rows = rows }

    let resolveColor (terminal: ThemeTerminal) (fallback: Color) (color: TerminalColor) =
        let cubeLevel value =
            match value with
            | 0 -> 0uy
            | 1 -> 95uy
            | 2 -> 135uy
            | 3 -> 175uy
            | 4 -> 215uy
            | _ -> 255uy

        match color with
        | TerminalColor.Default -> fallback
        | TerminalColor.Rgb(red, green, blue) -> Color.rgb red green blue
        | TerminalColor.Indexed index ->
            match index with
            | 0 -> terminal.Black
            | 1 -> terminal.Red
            | 2 -> terminal.Green
            | 3 -> terminal.Yellow
            | 4 -> terminal.Blue
            | 5 -> terminal.Magenta
            | 6 -> terminal.Cyan
            | 7 -> terminal.White
            | 8 -> terminal.BrightBlack
            | 9 -> terminal.BrightRed
            | 10 -> terminal.BrightGreen
            | 11 -> terminal.BrightYellow
            | 12 -> terminal.BrightBlue
            | 13 -> terminal.BrightMagenta
            | 14 -> terminal.BrightCyan
            | 15 -> terminal.BrightWhite
            | value when value >= 16 && value <= 231 ->
                let offset = value - 16
                let red = cubeLevel (offset / 36)
                let green = cubeLevel ((offset % 36) / 6)
                let blue = cubeLevel (offset % 6)
                Color.rgb red green blue
            | value when value >= 232 && value <= 255 ->
                let level = byte (8 + (value - 232) * 10)
                Color.rgb level level level
            | _ -> fallback

    let scrollbarThumb (track: Rect) (totalLines: int) (visibleLines: int) =
        if
            totalLines <= 0
            || visibleLines <= 0
            || totalLines <= visibleLines
            || track.Height <= 0f
        then
            None
        else
            let visible = min visibleLines totalLines

            let thumbHeight =
                min track.Height (max 24f (track.Height * float32 visible / float32 totalLines))

            Some
                { X = track.X
                  Y = track.Y + track.Height - thumbHeight
                  Width = track.Width
                  Height = thumbHeight }

    let shortcut (isMac: bool) (isWindows: bool) (hasSelection: bool) (key: Key) (modifiers: KeyModifiers) =
        let copy =
            (isMac
             && modifiers.Meta
             && not modifiers.Ctrl
             && not modifiers.Alt
             && key = Key.KeyC)
            || (modifiers.Ctrl && modifiers.Shift && key = Key.KeyC)
            || (isWindows
                && modifiers.Ctrl
                && not modifiers.Shift
                && not modifiers.Alt
                && key = Key.KeyC
                && hasSelection)
            || (modifiers.Ctrl && key = Key.Insert)

        let paste =
            (isMac
             && modifiers.Meta
             && not modifiers.Ctrl
             && not modifiers.Alt
             && key = Key.KeyV)
            || (modifiers.Ctrl && modifiers.Shift && key = Key.KeyV)
            || (isWindows
                && modifiers.Ctrl
                && not modifiers.Shift
                && not modifiers.Alt
                && key = Key.KeyV)
            || (modifiers.Shift && key = Key.Insert)

        if copy then Some TerminalShortcut.Copy
        elif paste then Some TerminalShortcut.Paste
        else None

    let private blend (amount: float32) (from: Color) (target: Color) =
        let channel (a: byte) (b: byte) =
            byte (MathF.Round(float32 a + (float32 b - float32 a) * amount))

        { R = channel from.R target.R
          G = channel from.G target.G
          B = channel from.B target.B
          A = from.A }

    let private clampInt (value: int) (lower: int) (upper: int) =
        if upper < lower then lower else max lower (min upper value)

    let private normalizeSelection (selection: TerminalSelection) =
        let start = selection.Start
        let finish = selection.End

        let ordered =
            start.LineId < finish.LineId
            || (start.LineId = finish.LineId && start.Column <= finish.Column)

        if ordered then
            selection
        else
            { Start = finish; End = start }

    let private lineText (line: TerminalLine) =
        let builder = StringBuilder()

        for cell in line.Cells do
            let continuation = cell.Width = 0uy && String.IsNullOrEmpty cell.Text

            if not continuation then
                builder.Append(cell.Text) |> ignore

        builder.ToString().TrimEnd(' ')

    let private truncateUtf8 (maximum: int) (text: string) =
        if Encoding.UTF8.GetByteCount text <= maximum then
            text
        else
            let builder = StringBuilder()
            let mutable count = 0
            let mutable stopped = false

            for rune in text.EnumerateRunes() do
                if not stopped then
                    let size = rune.Utf8SequenceLength

                    if count + size <= maximum then
                        builder.Append(rune.ToString()) |> ignore
                        count <- count + size
                    else
                        stopped <- true

            builder.ToString()

    let private semanticText (snapshot: TerminalSnapshot) =
        let maximum = 4096
        let builder = StringBuilder()
        let mutable bytes = 0
        let mutable stopped = false

        for line in snapshot.Lines do
            if not stopped then
                let text = lineText line
                let separator = if bytes = 0 then "" else "\n"
                let piece = separator + text
                let pieceBytes = Encoding.UTF8.GetByteCount piece

                if bytes + pieceBytes <= maximum then
                    builder.Append(piece) |> ignore
                    bytes <- bytes + pieceBytes
                else
                    let remaining = maximum - bytes

                    if remaining > 0 then
                        builder.Append(truncateUtf8 remaining piece) |> ignore
                        bytes <- maximum

                    stopped <- true

        builder.ToString()

    let private cellPaint (terminal: ThemeTerminal) (selected: bool) (cell: TerminalCell) =
        let flags = cell.Flags
        let bold = flags &&& TerminalFlags.Bold <> 0uy
        let dim = flags &&& TerminalFlags.Dim <> 0uy
        let italic = flags &&& TerminalFlags.Italic <> 0uy
        let underline = flags &&& TerminalFlags.Underline <> 0uy
        let inverse = flags &&& TerminalFlags.Inverse <> 0uy
        let hidden = flags &&& TerminalFlags.Hidden <> 0uy
        let strikethrough = flags &&& TerminalFlags.Strikethrough <> 0uy

        let foreground = resolveColor terminal terminal.Foreground cell.Foreground
        let background = resolveColor terminal terminal.Background cell.Background

        let foreground, background =
            if inverse then
                background, foreground
            else
                foreground, background

        let foreground = if dim then blend 0.5f foreground background else foreground

        let foreground = if selected then terminal.SelectionText else foreground

        let background =
            if selected || background = terminal.Background then
                None
            else
                Some background

        { Foreground = foreground
          Background = background
          Bold = bold
          Italic = italic
          Underline = underline
          Strikethrough = strikethrough
          Hidden = hidden
          Selected = selected }

    let create
        (theme: ExtendedTheme)
        (snapshot: TerminalSnapshot)
        (state: TerminalViewState)
        (focused: bool)
        (fontSize: float32 option)
        (handlers: TerminalViewHandlers)
        (props: Prop list)
        : Element =
        let terminal = theme.Terminal
        let padding = max 0f terminal.Padding
        let size = fontSize |> Option.defaultValue terminal.FontSize |> max 1f
        let lineHeight = max 1f (size * max 1f terminal.LineHeight)
        let scrollbarWidth = max 0f theme.Scrollbar.Width
        let isMac = RuntimeInformation.IsOSPlatform OSPlatform.OSX
        let isWindows = RuntimeInformation.IsOSPlatform OSPlatform.Windows
        let mutable cellWidth = max 1f (size * 0.6f)
        let mutable currentSelection = snapshot.Selection
        let mutable selectionAnchor: TerminalPosition option = None
        let mutable pressed = false

        let baseTextStyle: TextStyle =
            { FontFamily = terminal.FontFamily
              Size = size
              Color = terminal.Foreground
              Bold = false
              Italic = false }

        let textStyle (paint: CellPaint) : TextStyle =
            { baseTextStyle with
                Color = paint.Foreground
                Bold = paint.Bold
                Italic = paint.Italic }

        let emitSelection (selection: TerminalSelection option) =
            if selection <> currentSelection then
                currentSelection <- selection
                handlers.OnSelectionChanged selection

        let normalizePoint (line: TerminalLine) (column: int) =
            { LineId = line.Id
              Column = clampInt column 0 (max 0 (line.Cells.Length - 1)) }

        let positionAt (point: Point) =
            let rect = state.LastBounds
            let originX = rect.X + padding
            let originY = rect.Y + padding
            let contentRight = rect.X + rect.Width - padding - scrollbarWidth
            let contentBottom = rect.Y + rect.Height - padding

            if
                snapshot.Lines.Length = 0
                || rect.Width <= 0f
                || rect.Height <= 0f
                || cellWidth <= 0f
                || lineHeight <= 0f
                || point.X < originX
                || point.X >= contentRight
                || point.Y < originY
                || point.Y >= contentBottom
            then
                None
            else
                let row =
                    clampInt (int (MathF.Floor((point.Y - originY) / lineHeight))) 0 (snapshot.Lines.Length - 1)

                let line = snapshot.Lines[row]
                let column = int (MathF.Floor((point.X - originX) / cellWidth))
                Some(normalizePoint line column)

        let handlePointerPressed (pointer: PointerEvent) =
            match pointer.ChangedButton with
            | Some PointerButton.Primary ->
                match positionAt pointer.Position with
                | Some position ->
                    state.LastClick <- Some(DateTime.UtcNow.Ticks, pointer.Position)
                    selectionAnchor <- Some position
                    pressed <- true
                    emitSelection None
                | None -> ()
            | _ -> ()

        let extendSelection (point: Point) =
            match selectionAnchor, positionAt point with
            | Some anchor, Some position ->
                if position = anchor then
                    emitSelection None
                else
                    emitSelection (Some(normalizeSelection { Start = anchor; End = position }))
            | _ -> ()

        let handlePointerMove (point: Point) =
            if pressed then
                extendSelection point

        let handlePointerUp (point: Point) =
            if pressed then
                extendSelection point
                pressed <- false
                selectionAnchor <- None

        let handleScroll (delta: float32) =
            let steps = scrollLines delta

            if steps <> 0 then
                handlers.OnScroll steps

        let handleKey (key: Key) (modifiers: KeyModifiers) =
            match shortcut isMac isWindows currentSelection.IsSome key modifiers with
            | Some TerminalShortcut.Copy -> handlers.OnCopy()
            | Some TerminalShortcut.Paste -> handlers.OnPaste()
            | None -> handlers.OnKey key modifiers

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (measureText: string -> TextStyle -> TextMetrics)
            =
            let rect = result.Rect
            state.LastBounds <- rect

            let contentX = rect.X + padding
            let contentY = rect.Y + padding
            let contentWidth = max 0f (rect.Width - padding * 2f - scrollbarWidth)
            let contentHeight = max 0f (rect.Height - padding * 2f)

            let contentRect =
                { X = contentX
                  Y = contentY
                  Width = contentWidth
                  Height = contentHeight }

            let measured = measureText "M" baseTextStyle

            cellWidth <-
                if measured.Width > 0f then
                    measured.Width
                else
                    max 1f (size * 0.6f)

            if contentWidth > 0f && contentHeight > 0f then
                let grid = gridSize contentWidth contentHeight cellWidth lineHeight

                if grid <> state.LastSize then
                    state.LastSize <- grid
                    handlers.OnGridChanged grid

            let rows = max 1 state.LastSize.Rows

            canvas.DrawRect(rect, Some { Color = terminal.Background }, None)
            canvas.PushClip(rect)

            let selection = snapshot.Selection |> Option.map normalizeSelection

            let isSelected (lineId: int64) (column: int) =
                match selection with
                | None -> false
                | Some selected ->
                    let afterStart =
                        lineId > selected.Start.LineId
                        || (lineId = selected.Start.LineId && column >= selected.Start.Column)

                    let beforeEnd =
                        lineId < selected.End.LineId
                        || (lineId = selected.End.LineId && column <= selected.End.Column)

                    afterStart && beforeEnd

            let selectionRange (line: TerminalLine) =
                match selection with
                | None -> None
                | Some selected when line.Id >= selected.Start.LineId && line.Id <= selected.End.LineId ->
                    let columns = line.Cells.Length

                    if columns <= 0 then
                        None
                    else
                        let startColumn =
                            if line.Id = selected.Start.LineId then
                                clampInt selected.Start.Column 0 (columns - 1)
                            else
                                0

                        let endColumn =
                            if line.Id = selected.End.LineId then
                                clampInt selected.End.Column 0 (columns - 1)
                            else
                                columns - 1

                        if endColumn >= startColumn then
                            Some(startColumn, endColumn)
                        else
                            None
                | Some _ -> None

            let drawLine (line: TerminalLine) (row: int) =
                let top = contentY + float32 row * lineHeight
                let runs = ResizeArray<CellRun>()
                let text = StringBuilder()
                let mutable startColumn = 0
                let mutable columnCount = 0
                let mutable paint = Unchecked.defaultof<CellPaint>
                let mutable hasPaint = false

                let flush () =
                    if columnCount > 0 then
                        runs.Add
                            { Text = text.ToString()
                              StartColumn = startColumn
                              Columns = columnCount
                              Paint = paint }

                        text.Clear() |> ignore
                        columnCount <- 0
                        hasPaint <- false

                for index in 0 .. line.Cells.Length - 1 do
                    let cell = line.Cells[index]
                    let continuation = cell.Width = 0uy && String.IsNullOrEmpty cell.Text

                    if not continuation then
                        let nextPaint = cellPaint terminal (isSelected line.Id index) cell

                        if not hasPaint || nextPaint <> paint then
                            flush ()
                            paint <- nextPaint
                            startColumn <- index
                            hasPaint <- true

                        if not nextPaint.Hidden then
                            if String.IsNullOrEmpty cell.Text then
                                text.Append(' ') |> ignore
                            else
                                text.Append(cell.Text) |> ignore

                        columnCount <- columnCount + max 1 (int cell.Width)

                flush ()

                for run in runs do
                    match run.Paint.Background with
                    | Some background ->
                        canvas.DrawRect(
                            { X = contentX + float32 run.StartColumn * cellWidth
                              Y = top
                              Width = float32 run.Columns * cellWidth
                              Height = lineHeight },
                            Some { Color = background },
                            None
                        )
                    | None -> ()

                match selectionRange line with
                | Some(startColumn, endColumn) ->
                    canvas.DrawRect(
                        { X = contentX + float32 startColumn * cellWidth
                          Y = top
                          Width = float32 (endColumn - startColumn + 1) * cellWidth
                          Height = lineHeight },
                        Some { Color = terminal.Selection },
                        None
                    )
                | None -> ()

                for run in runs do
                    if not run.Paint.Hidden && run.Text.Length > 0 then
                        let style = textStyle run.Paint
                        let metrics = measureText run.Text style

                        let baseline = TextLayout.lineBaseline top lineHeight metrics

                        canvas.DrawText(
                            run.Text,
                            { X = contentX + float32 run.StartColumn * cellWidth
                              Y = baseline },
                            style
                        )

                        let ruleWidth = float32 run.Columns * cellWidth
                        let ruleStart = contentX + float32 run.StartColumn * cellWidth

                        if run.Paint.Underline then
                            let y = min (top + lineHeight - 1f) (baseline + 1f)

                            canvas.DrawLine(
                                { X = ruleStart; Y = y },
                                { X = ruleStart + ruleWidth; Y = y },
                                { Width = theme.BorderWidth
                                  Color = run.Paint.Foreground }
                            )

                        if run.Paint.Strikethrough then
                            let y = max top (min (top + lineHeight) (baseline - metrics.Height * 0.3f))

                            canvas.DrawLine(
                                { X = ruleStart; Y = y },
                                { X = ruleStart + ruleWidth; Y = y },
                                { Width = theme.BorderWidth
                                  Color = run.Paint.Foreground }
                            )

            canvas.PushClip(contentRect)

            let visibleRows = min rows snapshot.Lines.Length

            for row in 0 .. visibleRows - 1 do
                drawLine snapshot.Lines[row] row

            if focused && snapshot.Cursor.Visible then
                let row = snapshot.Cursor.Row
                let column = snapshot.Cursor.Column

                if
                    row >= 0
                    && row < visibleRows
                    && column >= 0
                    && column < snapshot.Lines[row].Cells.Length
                then
                    let cell = snapshot.Lines[row].Cells[column]
                    let columns = if cell.Width = 2uy then 2 else 1

                    let cursorRect =
                        { X = contentX + float32 column * cellWidth
                          Y = contentY + float32 row * lineHeight
                          Width = float32 columns * cellWidth
                          Height = lineHeight }

                    canvas.DrawRect(cursorRect, Some { Color = terminal.Cursor }, None)

                    if
                        not (String.IsNullOrEmpty cell.Text)
                        && (cell.Flags &&& TerminalFlags.Hidden = 0uy)
                    then
                        let cursorStyle =
                            { baseTextStyle with
                                Color = terminal.CursorText
                                Bold = (cell.Flags &&& TerminalFlags.Bold <> 0uy)
                                Italic = (cell.Flags &&& TerminalFlags.Italic <> 0uy) }

                        let metrics = measureText cell.Text cursorStyle

                        canvas.DrawText(
                            cell.Text,
                            { X = cursorRect.X
                              Y = TextLayout.lineBaseline cursorRect.Y lineHeight metrics },
                            cursorStyle
                        )

            canvas.PopClip()

            if scrollbarWidth > 0f && contentHeight > 0f then
                let track =
                    { X = contentX + contentWidth
                      Y = contentY
                      Width = scrollbarWidth
                      Height = contentHeight }

                let totalLines = snapshot.ScrollbackCount + snapshot.Lines.Length

                match scrollbarThumb track totalLines rows with
                | Some thumb ->
                    canvas.DrawRect(track, Some { Color = theme.Scrollbar.Track }, None)
                    canvas.DrawRect(thumb, Some { Color = theme.Scrollbar.Thumb }, None)
                | None -> ()

            canvas.PopClip()

        let configured =
            List.fold
                (fun element prop -> prop element)
                Element.Default
                ([ key "terminal.view"
                   widthFill
                   heightFill
                   grow 1f
                   overflow Overflow.Hidden ]
                 @ props)

        let focusHandler = configured.OnFocus |> Option.defaultValue ignore
        let blurHandler = configured.OnBlur |> Option.defaultValue ignore

        { configured with
            Kind = Custom "Terminal"
            KeyRouting = Raw
            Theme = Some theme
            OnFocus = Some focusHandler
            OnBlur = Some blurHandler
            OnKeyDown = Some handleKey
            OnTextCommitted = Some handlers.OnText
            OnPointerPressed = Some handlePointerPressed
            OnPointerMove = Some handlePointerMove
            OnPointerUp = Some handlePointerUp
            OnScroll = Some handleScroll
            RenderCallback = Some renderCallback }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.TextBox
                Name = Some "Terminal"
                Value = Some(semanticText snapshot) }
