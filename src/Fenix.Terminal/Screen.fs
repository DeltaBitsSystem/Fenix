namespace Fenix.Terminal

open System
open System.Collections.Generic
open System.Text

type TerminalPen =
    { Foreground: TerminalColor
      Background: TerminalColor
      Flags: byte }

type SavedTerminalCursor =
    { Cursor: TerminalCursor
      Pen: TerminalPen
      WrapPending: bool }

type Screen =
    { mutable Size: TerminalSize
      mutable PrimaryLines: TerminalLine[]
      mutable AlternateLines: TerminalLine[] option
      mutable Scrollback: TerminalLine[]
      mutable Cursor: TerminalCursor
      mutable SavedCursor: SavedTerminalCursor option
      mutable Pen: TerminalPen
      mutable Modes: TerminalModes
      mutable Selection: TerminalSelection option
      mutable Title: string option
      mutable WorkingDirectory: string option
      mutable Hyperlink: string option
      mutable ScrollTop: int
      mutable ScrollBottom: int
      mutable WrapPending: bool
      mutable TabStops: bool[]
      mutable Revision: int64
      mutable NextLineId: int64
      ScrollbackLimit: int }

type private LogicalGroup =
    { Cells: TerminalCell[]
      Sources: (int64 * int)[] }

type private ReflowChunk =
    { Line: TerminalLine
      Group: int
      StartOffset: int }

module Screen =

    let defaultPen =
        { Foreground = TerminalColor.Default
          Background = TerminalColor.Default
          Flags = 0uy }

    let defaultModes =
        { AutoWrap = true
          Origin = false
          Insert = false
          LineFeedNewLine = false
          CursorVisible = true
          AlternateScreen = false
          BracketedPaste = false
          ApplicationCursorKeys = false }

    let private space = " "

    let private blankCell (pen: TerminalPen) : TerminalCell =
        { Text = space
          Width = 1uy
          Foreground = pen.Foreground
          Background = pen.Background
          Flags = pen.Flags }

    let private continuationCell (cell: TerminalCell) : TerminalCell =
        { Text = ""
          Width = 0uy
          Foreground = cell.Foreground
          Background = cell.Background
          Flags = cell.Flags }

    let private isContinuationCell (cell: TerminalCell) =
        cell.Width = 0uy && cell.Text.Length = 0

    let private touch (screen: Screen) = screen.Revision <- screen.Revision + 1L

    let private activeLines (screen: Screen) =
        if screen.Modes.AlternateScreen then
            match screen.AlternateLines with
            | Some lines -> lines
            | None -> screen.PrimaryLines
        else
            screen.PrimaryLines

    let private setActiveLines (screen: Screen) (lines: TerminalLine[]) =
        if screen.Modes.AlternateScreen then
            screen.AlternateLines <- Some lines
        else
            screen.PrimaryLines <- lines

    let private newLineWith (screen: Screen) (pen: TerminalPen) =
        let line =
            { Id = screen.NextLineId
              Cells = Array.create screen.Size.Columns (blankCell pen)
              Wrapped = false }

        screen.NextLineId <- screen.NextLineId + 1L
        line

    let private newLine (screen: Screen) = newLineWith screen defaultPen

    let private clamp (value: int) (lower: int) (upper: int) =
        if upper < lower then lower else max lower (min upper value)

    let private clampCursor (screen: Screen) =
        screen.Cursor <-
            { screen.Cursor with
                Column = clamp screen.Cursor.Column 0 (screen.Size.Columns - 1)
                Row = clamp screen.Cursor.Row 0 (screen.Size.Rows - 1) }

    let private defaultStops (columns: int) =
        Array.init columns (fun column -> column > 0 && column % 8 = 0)

    let create (size: TerminalSize) (scrollbackLines: int) : Screen =
        let columns = max 1 size.Columns
        let rows = max 1 size.Rows
        let size = { Columns = columns; Rows = rows }
        let nextId = ref 1L

        let makeLine () =
            let line =
                { Id = nextId.Value
                  Cells = Array.create columns (blankCell defaultPen)
                  Wrapped = false }

            nextId.Value <- nextId.Value + 1L
            line

        let screen =
            { Size = size
              PrimaryLines = Array.init rows (fun _ -> makeLine ())
              AlternateLines = None
              Scrollback = Array.empty
              Cursor = { Column = 0; Row = 0; Visible = true }
              SavedCursor = None
              Pen = defaultPen
              Modes = defaultModes
              Selection = None
              Title = None
              WorkingDirectory = None
              Hyperlink = None
              ScrollTop = 0
              ScrollBottom = rows - 1
              WrapPending = false
              TabStops = defaultStops columns
              Revision = 0L
              NextLineId = nextId.Value
              ScrollbackLimit = clamp scrollbackLines 0 TerminalLimits.MaxScrollbackLines }

        screen

    let size (screen: Screen) = screen.Size
    let cursor (screen: Screen) = screen.Cursor
    let modes (screen: Screen) = screen.Modes
    let title (screen: Screen) = screen.Title
    let workingDirectory (screen: Screen) = screen.WorkingDirectory
    let hyperlink (screen: Screen) = screen.Hyperlink
    let revision (screen: Screen) = screen.Revision
    let lines (screen: Screen) = activeLines screen
    let scrollback (screen: Screen) = screen.Scrollback
    let scrollbackLimit (screen: Screen) = screen.ScrollbackLimit
    let selection (screen: Screen) = screen.Selection
    let pen (screen: Screen) = screen.Pen

    let private pushScrollback (screen: Screen) (line: TerminalLine) =
        let limit = screen.ScrollbackLimit

        if limit > 0 then
            let current = screen.Scrollback

            if current.Length < limit then
                let next = Array.zeroCreate (current.Length + 1)
                Array.blit current 0 next 0 current.Length
                next[current.Length] <- line
                screen.Scrollback <- next
            else
                Array.blit current 1 current 0 (limit - 1)
                current[limit - 1] <- line

    let private capScrollback (screen: Screen) (lines: TerminalLine[]) =
        let limit = screen.ScrollbackLimit

        if limit <= 0 then Array.empty
        elif lines.Length <= limit then lines
        else lines[lines.Length - limit ..]

    let setCursorPosition (column: int) (row: int) (screen: Screen) =
        screen.Cursor <-
            { screen.Cursor with
                Column = clamp column 0 (screen.Size.Columns - 1)
                Row = clamp row 0 (screen.Size.Rows - 1) }

        screen.WrapPending <- false
        touch screen

    let setCursorColumn (column: int) (screen: Screen) =
        setCursorPosition column screen.Cursor.Row screen

    let setCursorRow (row: int) (screen: Screen) =
        setCursorPosition screen.Cursor.Column row screen

    let moveUp (count: int) (screen: Screen) =
        let count = max 0 count
        let row = screen.Cursor.Row

        let target =
            if row >= screen.ScrollTop && row <= screen.ScrollBottom then
                max screen.ScrollTop (row - count)
            else
                max 0 (row - count)

        screen.Cursor <- { screen.Cursor with Row = target }
        screen.WrapPending <- false
        touch screen

    let moveDown (count: int) (screen: Screen) =
        let count = max 0 count
        let row = screen.Cursor.Row

        let target =
            if row >= screen.ScrollTop && row <= screen.ScrollBottom then
                min screen.ScrollBottom (row + count)
            else
                min (screen.Size.Rows - 1) (row + count)

        screen.Cursor <- { screen.Cursor with Row = target }
        screen.WrapPending <- false
        touch screen

    let moveLeft (count: int) (screen: Screen) =
        let count = max 0 count

        screen.Cursor <-
            { screen.Cursor with
                Column = max 0 (screen.Cursor.Column - count) }

        screen.WrapPending <- false
        touch screen

    let moveRight (count: int) (screen: Screen) =
        let count = max 0 count

        screen.Cursor <-
            { screen.Cursor with
                Column = min (screen.Size.Columns - 1) (screen.Cursor.Column + count) }

        screen.WrapPending <- false
        touch screen

    let carriageReturn (screen: Screen) =
        screen.Cursor <- { screen.Cursor with Column = 0 }
        screen.WrapPending <- false
        touch screen

    let private normalizeLineIds (screen: Screen) =
        let mutable previous =
            if not screen.Modes.AlternateScreen && screen.Scrollback.Length > 0 then
                screen.Scrollback[screen.Scrollback.Length - 1].Id
            else
                0L

        let lines = activeLines screen

        for index in 0 .. lines.Length - 1 do
            if lines[index].Id <= previous then
                let id = screen.NextLineId
                screen.NextLineId <- id + 1L
                lines[index] <- { lines[index] with Id = id }

            previous <- lines[index].Id

    let private scrollUpRegion (count: int) (screen: Screen) =
        let count = max 0 count

        if count > 0 then
            let lines = activeLines screen
            let top = clamp screen.ScrollTop 0 (screen.Size.Rows - 1)
            let bottom = clamp screen.ScrollBottom top (screen.Size.Rows - 1)
            let amount = min count (bottom - top + 1)

            for _ in 1..amount do
                if not screen.Modes.AlternateScreen && top = 0 then
                    pushScrollback screen lines[0]

                Array.blit lines (top + 1) lines top (bottom - top)
                lines[bottom] <- newLine screen

            normalizeLineIds screen
            touch screen

    let private scrollDownRegion (count: int) (screen: Screen) =
        let count = max 0 count

        if count > 0 then
            let lines = activeLines screen
            let top = clamp screen.ScrollTop 0 (screen.Size.Rows - 1)
            let bottom = clamp screen.ScrollBottom top (screen.Size.Rows - 1)
            let amount = min count (bottom - top + 1)

            for _ in 1..amount do
                Array.blit lines top lines (top + 1) (bottom - top)
                lines[top] <- newLine screen

            normalizeLineIds screen
            touch screen

    let scrollUp (count: int) (screen: Screen) = scrollUpRegion count screen

    let scrollDown (count: int) (screen: Screen) = scrollDownRegion count screen

    let lineFeed (screen: Screen) =
        if screen.Modes.LineFeedNewLine then
            screen.Cursor <- { screen.Cursor with Column = 0 }

        screen.WrapPending <- false
        let row = screen.Cursor.Row

        if row >= screen.ScrollTop && row <= screen.ScrollBottom then
            if row = screen.ScrollBottom then
                scrollUpRegion 1 screen
            else
                screen.Cursor <- { screen.Cursor with Row = row + 1 }
                touch screen
        else
            screen.Cursor <-
                { screen.Cursor with
                    Row = min (screen.Size.Rows - 1) (row + 1) }

            touch screen

    let reverseIndex (screen: Screen) =
        screen.WrapPending <- false
        let row = screen.Cursor.Row

        if row >= screen.ScrollTop && row <= screen.ScrollBottom then
            if row = screen.ScrollTop then
                scrollDownRegion 1 screen
            else
                screen.Cursor <- { screen.Cursor with Row = row - 1 }
                touch screen
        else
            screen.Cursor <-
                { screen.Cursor with
                    Row = max 0 (row - 1) }

            touch screen

    let nextLine (screen: Screen) =
        screen.Cursor <- { screen.Cursor with Column = 0 }
        lineFeed screen

    let backspace (screen: Screen) =
        screen.Cursor <-
            { screen.Cursor with
                Column = max 0 (screen.Cursor.Column - 1) }

        screen.WrapPending <- false
        touch screen

    let tab (screen: Screen) =
        let columns = screen.Size.Columns
        let mutable column = min (columns - 1) (screen.Cursor.Column + 1)

        while column < columns - 1 && not screen.TabStops[column] do
            column <- column + 1

        screen.Cursor <- { screen.Cursor with Column = column }
        screen.WrapPending <- false
        touch screen

    let setTabStop (screen: Screen) =
        screen.TabStops[screen.Cursor.Column] <- true
        touch screen

    let clearTabStop (screen: Screen) =
        screen.TabStops[screen.Cursor.Column] <- false
        touch screen

    let clearAllTabStops (screen: Screen) =
        Array.fill screen.TabStops 0 screen.TabStops.Length false
        touch screen

    let setScrollRegion (top: int) (bottom: int) (screen: Screen) =
        let rows = screen.Size.Rows
        let top = max 0 (min (rows - 1) top)
        let bottom = max 0 (min (rows - 1) bottom)

        if top < bottom then
            screen.ScrollTop <- top
            screen.ScrollBottom <- bottom
        else
            screen.ScrollTop <- 0
            screen.ScrollBottom <- rows - 1

        screen.Cursor <-
            { screen.Cursor with
                Column = 0
                Row = if screen.Modes.Origin then screen.ScrollTop else 0 }

        screen.WrapPending <- false
        touch screen

    let resetScrollRegion (screen: Screen) =
        screen.ScrollTop <- 0
        screen.ScrollBottom <- screen.Size.Rows - 1
        touch screen

    let private wrapPendingLine (screen: Screen) =
        let lines = activeLines screen
        let line = lines[screen.Cursor.Row]
        lines[screen.Cursor.Row] <- { line with Wrapped = true }

        if screen.Cursor.Row = screen.ScrollBottom then
            scrollUpRegion 1 screen
            screen.Cursor <- { screen.Cursor with Column = 0 }
        else
            screen.Cursor <-
                { screen.Cursor with
                    Column = 0
                    Row = min (screen.Size.Rows - 1) (screen.Cursor.Row + 1) }

        screen.WrapPending <- false
        touch screen

    let private clearCellAt (line: TerminalLine) (column: int) (pen: TerminalPen) =
        if column >= 0 && column < line.Cells.Length then
            line.Cells[column] <- blankCell pen

    let private prepareWrite (screen: Screen) (line: TerminalLine) (column: int) =
        let columns = screen.Size.Columns

        if column > 0 && line.Cells[column - 1].Width = 2uy then
            clearCellAt line (column - 1) screen.Pen

        if isContinuationCell line.Cells[column] then
            clearCellAt line (column - 1) screen.Pen

        if line.Cells[column].Width = 2uy && column + 1 < columns then
            clearCellAt line (column + 1) screen.Pen

        if column + 1 < columns && isContinuationCell line.Cells[column + 1] then
            clearCellAt line (column + 1) screen.Pen

    let private attachRune (rune: Rune) (screen: Screen) =
        let columns = screen.Size.Columns
        let mutable row = screen.Cursor.Row

        let mutable column =
            if screen.WrapPending then
                columns - 1
            else
                screen.Cursor.Column - 1

        if column < 0 then
            if row > 0 && (activeLines screen).[row - 1].Wrapped then
                row <- row - 1
                column <- columns - 1
            elif
                row = 0
                && not screen.Modes.AlternateScreen
                && screen.Scrollback.Length > 0
                && screen.Scrollback[screen.Scrollback.Length - 1].Wrapped
            then
                let line = screen.Scrollback[screen.Scrollback.Length - 1]
                let mutable index = columns - 1

                while index > 0 && isContinuationCell line.Cells[index] do
                    index <- index - 1

                line.Cells[index] <-
                    { line.Cells[index] with
                        Text = Width.attach line.Cells[index].Text rune }

                touch screen
                column <- -1

        if column >= 0 && column < columns then
            let line = (activeLines screen).[row]
            let mutable index = column

            while index > 0 && isContinuationCell line.Cells[index] do
                index <- index - 1

            if line.Cells[index].Width > 0uy then
                line.Cells[index] <-
                    { line.Cells[index] with
                        Text = Width.attach line.Cells[index].Text rune }

                touch screen

    let writeRune (rune: Rune) (screen: Screen) =
        let value = rune.Value

        if value < 0x20 || value = 0x7F || (value >= 0x80 && value <= 0x9F) then
            ()
        else
            let width = Width.width rune

            if width = 0 then
                attachRune rune screen
            else
                if screen.WrapPending then
                    if screen.Modes.AutoWrap then
                        wrapPendingLine screen
                    else
                        screen.WrapPending <- false

                let columns = screen.Size.Columns

                if width = 2 && screen.Cursor.Column = columns - 1 then
                    if screen.Modes.AutoWrap then
                        wrapPendingLine screen

                let mutable skip = false

                if width = 2 && screen.Cursor.Column = columns - 1 then
                    skip <- true

                if not skip then
                    let line = (activeLines screen).[screen.Cursor.Row]
                    let column = screen.Cursor.Column

                    if screen.Modes.Insert then
                        let remaining = columns - column

                        if width < remaining then
                            Array.blit line.Cells column line.Cells (column + width) (remaining - width)

                        Array.fill line.Cells column (min width remaining) (blankCell screen.Pen)

                    prepareWrite screen line column

                    line.Cells[column] <-
                        { Text = rune.ToString()
                          Width = byte width
                          Foreground = screen.Pen.Foreground
                          Background = screen.Pen.Background
                          Flags = screen.Pen.Flags }

                    if width = 2 && column + 1 < columns then
                        line.Cells[column + 1] <- continuationCell line.Cells[column]

                    let next = column + width

                    if next >= columns then
                        if screen.Modes.AutoWrap then
                            screen.Cursor <-
                                { screen.Cursor with
                                    Column = columns - 1 }

                            screen.WrapPending <- true
                        else
                            screen.Cursor <-
                                { screen.Cursor with
                                    Column = columns - 1 }
                    else
                        screen.Cursor <- { screen.Cursor with Column = next }

                    touch screen

    let writeText (text: string) (screen: Screen) =
        if not (isNull text) then
            for rune in text.EnumerateRunes() do
                writeRune rune screen

    let private blankRange (line: TerminalLine) (start: int) (count: int) (pen: TerminalPen) =
        let columns = line.Cells.Length
        let start = max 0 (min columns start)
        let count = max 0 (min count (columns - start))

        if count > 0 then
            Array.fill line.Cells start count (blankCell pen)
            let finish = start + count

            if start > 0 && line.Cells[start - 1].Width = 2uy then
                clearCellAt line (start - 1) pen

            if finish < columns && isContinuationCell line.Cells[finish] then
                clearCellAt line finish pen

    let eraseCharacters (count: int) (screen: Screen) =
        let line = (activeLines screen).[screen.Cursor.Row]
        blankRange line screen.Cursor.Column count screen.Pen
        touch screen

    let eraseLine (mode: int) (screen: Screen) =
        let line = (activeLines screen).[screen.Cursor.Row]
        let columns = screen.Size.Columns

        match mode with
        | 0 -> blankRange line screen.Cursor.Column (columns - screen.Cursor.Column) screen.Pen
        | 1 -> blankRange line 0 (screen.Cursor.Column + 1) screen.Pen
        | 2 -> blankRange line 0 columns screen.Pen
        | _ -> ()

        touch screen

    let eraseDisplay (mode: int) (screen: Screen) =
        let lines = activeLines screen
        let columns = screen.Size.Columns
        let rows = screen.Size.Rows

        match mode with
        | 0 ->
            blankRange lines[screen.Cursor.Row] screen.Cursor.Column (columns - screen.Cursor.Column) screen.Pen

            for row in screen.Cursor.Row + 1 .. rows - 1 do
                Array.fill lines[row].Cells 0 columns (blankCell screen.Pen)
                lines[row] <- { lines[row] with Wrapped = false }
        | 1 ->
            for row in 0 .. screen.Cursor.Row - 1 do
                Array.fill lines[row].Cells 0 columns (blankCell screen.Pen)
                lines[row] <- { lines[row] with Wrapped = false }

            blankRange lines[screen.Cursor.Row] 0 (screen.Cursor.Column + 1) screen.Pen
        | 2 ->
            for row in 0 .. rows - 1 do
                Array.fill lines[row].Cells 0 columns (blankCell screen.Pen)
                lines[row] <- { lines[row] with Wrapped = false }
        | 3 -> screen.Scrollback <- Array.empty
        | _ -> ()

        setActiveLines screen lines
        touch screen

    let insertCharacters (count: int) (screen: Screen) =
        let line = (activeLines screen).[screen.Cursor.Row]
        let columns = screen.Size.Columns
        let column = screen.Cursor.Column
        let count = max 0 (min count (columns - column))

        if count > 0 then
            if count < columns - column then
                Array.blit line.Cells column line.Cells (column + count) (columns - column - count)

            Array.fill line.Cells column count (blankCell screen.Pen)
            touch screen

    let deleteCharacters (count: int) (screen: Screen) =
        let line = (activeLines screen).[screen.Cursor.Row]
        let columns = screen.Size.Columns
        let column = screen.Cursor.Column
        let count = max 0 (min count (columns - column))

        if count > 0 then
            if column + count < columns then
                Array.blit line.Cells (column + count) line.Cells column (columns - column - count)

            Array.fill line.Cells (columns - count) count (blankCell screen.Pen)
            touch screen

    let insertLines (count: int) (screen: Screen) =
        let row = screen.Cursor.Row
        let top = screen.ScrollTop
        let bottom = screen.ScrollBottom

        if row >= top && row <= bottom then
            let lines = activeLines screen
            let count = max 0 (min count (bottom - row + 1))
            let remaining = bottom - row + 1 - count

            if count > 0 then
                if remaining > 0 then
                    Array.blit lines row lines (row + count) remaining

                for index in row .. row + count - 1 do
                    lines[index] <- newLine screen

                setActiveLines screen lines
                normalizeLineIds screen
                touch screen

    let deleteLines (count: int) (screen: Screen) =
        let row = screen.Cursor.Row
        let top = screen.ScrollTop
        let bottom = screen.ScrollBottom

        if row >= top && row <= bottom then
            let lines = activeLines screen
            let count = max 0 (min count (bottom - row + 1))
            let remaining = bottom - row + 1 - count

            if count > 0 then
                if remaining > 0 then
                    Array.blit lines (row + count) lines row remaining

                for index in bottom - count + 1 .. bottom do
                    lines[index] <- newLine screen

                setActiveLines screen lines
                normalizeLineIds screen
                touch screen

    let resetAttributes (screen: Screen) =
        screen.Pen <- defaultPen
        touch screen

    let setForeground (color: TerminalColor) (screen: Screen) =
        screen.Pen <- { screen.Pen with Foreground = color }
        touch screen

    let setBackground (color: TerminalColor) (screen: Screen) =
        screen.Pen <- { screen.Pen with Background = color }
        touch screen

    let addFlag (flag: byte) (screen: Screen) =
        screen.Pen <-
            { screen.Pen with
                Flags = screen.Pen.Flags ||| flag }

        touch screen

    let clearFlag (flag: byte) (screen: Screen) =
        screen.Pen <-
            { screen.Pen with
                Flags = screen.Pen.Flags &&& ~~~flag }

        touch screen

    let saveCursor (screen: Screen) =
        screen.SavedCursor <-
            Some
                { Cursor = screen.Cursor
                  Pen = screen.Pen
                  WrapPending = screen.WrapPending }

        touch screen

    let restoreCursor (screen: Screen) =
        match screen.SavedCursor with
        | Some saved ->
            screen.Cursor <-
                { saved.Cursor with
                    Column = clamp saved.Cursor.Column 0 (screen.Size.Columns - 1)
                    Row = clamp saved.Cursor.Row 0 (screen.Size.Rows - 1)
                    Visible = screen.Modes.CursorVisible }

            screen.Pen <- saved.Pen
            screen.WrapPending <- saved.WrapPending
            touch screen
        | None -> ()

    let private enterAlternate (save: bool) (screen: Screen) =
        if not screen.Modes.AlternateScreen then
            if save then
                saveCursor screen

            screen.AlternateLines <- Some(Array.init screen.Size.Rows (fun _ -> newLine screen))

            screen.Modes <-
                { screen.Modes with
                    AlternateScreen = true }

            clampCursor screen
            screen.WrapPending <- false
            touch screen

    let private exitAlternate (restore: bool) (screen: Screen) =
        if screen.Modes.AlternateScreen then
            screen.Modes <-
                { screen.Modes with
                    AlternateScreen = false }

            screen.AlternateLines <- None

            if restore then
                match screen.SavedCursor with
                | Some saved ->
                    screen.Cursor <-
                        { saved.Cursor with
                            Column = clamp saved.Cursor.Column 0 (screen.Size.Columns - 1)
                            Row = clamp saved.Cursor.Row 0 (screen.Size.Rows - 1)
                            Visible = screen.Modes.CursorVisible }

                    screen.Pen <- saved.Pen
                    screen.WrapPending <- saved.WrapPending
                | None -> clampCursor screen
            else
                clampCursor screen

            touch screen

    let setPrivateMode (mode: int) (enabled: bool) (screen: Screen) =
        match mode with
        | 1 ->
            screen.Modes <-
                { screen.Modes with
                    ApplicationCursorKeys = enabled }

            touch screen
        | 6 ->
            screen.Modes <- { screen.Modes with Origin = enabled }

            screen.Cursor <-
                { screen.Cursor with
                    Column = 0
                    Row = if enabled then screen.ScrollTop else 0 }

            screen.WrapPending <- false
            touch screen
        | 7 ->
            screen.Modes <- { screen.Modes with AutoWrap = enabled }
            touch screen
        | 25 ->
            screen.Modes <-
                { screen.Modes with
                    CursorVisible = enabled }

            screen.Cursor <- { screen.Cursor with Visible = enabled }
            touch screen
        | 47
        | 1047 ->
            if enabled then
                enterAlternate false screen
            else
                exitAlternate false screen
        | 1049 ->
            if enabled then
                enterAlternate true screen
            else
                exitAlternate true screen
        | 2004 ->
            screen.Modes <-
                { screen.Modes with
                    BracketedPaste = enabled }

            touch screen
        | _ -> ()

    let setMode (mode: int) (enabled: bool) (screen: Screen) =
        match mode with
        | 4 ->
            screen.Modes <- { screen.Modes with Insert = enabled }
            touch screen
        | 20 ->
            screen.Modes <-
                { screen.Modes with
                    LineFeedNewLine = enabled }

            touch screen
        | _ -> ()

    let setTitle (value: string option) (screen: Screen) =
        screen.Title <- value
        touch screen

    let setWorkingDirectory (value: string option) (screen: Screen) =
        screen.WorkingDirectory <- value
        touch screen

    let setHyperlink (value: string option) (screen: Screen) =
        screen.Hyperlink <- value
        touch screen

    let clearScrollback (screen: Screen) =
        screen.Scrollback <- Array.empty
        touch screen

    let setSelection (selection: TerminalSelection option) (screen: Screen) =
        let normalized =
            match selection with
            | None -> None
            | Some value ->
                let start = value.Start
                let finish = value.End

                let startBeforeFinish =
                    start.LineId < finish.LineId
                    || (start.LineId = finish.LineId && start.Column <= finish.Column)

                if startBeforeFinish then
                    Some value
                else
                    Some { Start = finish; End = start }

        screen.Selection <- normalized
        touch screen

    let clearSelection (screen: Screen) = setSelection None screen

    let private comparePositions (left: TerminalPosition) (right: TerminalPosition) =
        if left.LineId < right.LineId then -1
        elif left.LineId > right.LineId then 1
        else compare left.Column right.Column

    let copySelection (screen: Screen) : string =
        match screen.Selection with
        | None -> ""
        | Some selection ->
            let scrollbackLines =
                if screen.Modes.AlternateScreen then
                    Array.empty
                else
                    screen.Scrollback

            let allLines = Array.append scrollbackLines (activeLines screen)
            let indexes = Dictionary<int64, int>()

            for index in 0 .. allLines.Length - 1 do
                indexes[allLines[index].Id] <- index

            let start = selection.Start
            let finish = selection.End

            match indexes.TryGetValue start.LineId, indexes.TryGetValue finish.LineId with
            | (true, startIndex), (true, finishIndex) ->
                let startPosition, finishPosition =
                    if comparePositions start finish <= 0 then
                        (startIndex, start.Column), (finishIndex, finish.Column)
                    else
                        (finishIndex, finish.Column), (startIndex, start.Column)

                let startIndex, startColumn = startPosition
                let finishIndex, finishColumn = finishPosition
                let builder = StringBuilder()

                for index in startIndex..finishIndex do
                    let line = allLines[index]
                    let columns = line.Cells.Length

                    let fromColumn =
                        if index = startIndex then
                            clamp startColumn 0 (columns - 1)
                        else
                            0

                    let toColumn =
                        if index = finishIndex then
                            clamp finishColumn 0 (columns - 1)
                        else
                            columns - 1

                    let lineBuilder = StringBuilder()

                    if toColumn >= fromColumn then
                        for column in fromColumn..toColumn do
                            let cell = line.Cells[column]

                            if not (isContinuationCell cell) then
                                lineBuilder.Append(cell.Text) |> ignore

                    builder.Append(lineBuilder.ToString().TrimEnd(' ')) |> ignore

                    if index < finishIndex && not line.Wrapped then
                        builder.Append('\n') |> ignore

                builder.ToString()
            | _ -> ""

    let private buildGroups (source: TerminalLine[]) =
        let groups = ResizeArray<LogicalGroup>()
        let cells = ResizeArray<TerminalCell>()
        let sources = ResizeArray<int64 * int>()

        let flush () =
            if sources.Count > 0 || cells.Count > 0 then
                let mutable last = cells.Count - 1

                while last >= 0 && (cells[last].Text = " " || isContinuationCell cells[last]) do
                    last <- last - 1

                let count = last + 1
                let trimmed = Array.zeroCreate count

                for index in 0 .. count - 1 do
                    trimmed[index] <- cells[index]

                groups.Add
                    { Cells = trimmed
                      Sources = sources.ToArray() }

                cells.Clear()
                sources.Clear()

        for line in source do
            sources.Add((line.Id, cells.Count))

            for cell in line.Cells do
                cells.Add(cell)

            if not line.Wrapped then
                flush ()

        if cells.Count > 0 || sources.Count > 0 then
            flush ()

        groups.ToArray()

    let private rewrapGroup (screen: Screen) (columns: int) (groupIndex: int) (group: LogicalGroup) =
        let chunks = ResizeArray<ReflowChunk>()
        let current = ResizeArray<TerminalCell>()
        let mutable startOffset = 0
        let mutable offset = 0

        let flush () =
            if current.Count > 0 || chunks.Count = 0 then
                while current.Count < columns do
                    current.Add(blankCell defaultPen)

                let cells = current.ToArray()

                let line =
                    { Id = screen.NextLineId
                      Cells = cells
                      Wrapped = true }

                screen.NextLineId <- screen.NextLineId + 1L

                chunks.Add
                    { Line = line
                      Group = groupIndex
                      StartOffset = startOffset }

                startOffset <- offset
                current.Clear()

        for cell in group.Cells do
            let originalWidth = int cell.Width

            if originalWidth > 0 then
                let width = min originalWidth (max 1 columns)

                if current.Count + width > columns then
                    flush ()

                let adjusted =
                    if width <> originalWidth then
                        { cell with Width = byte width }
                    else
                        cell

                current.Add adjusted

                if width = 2 && current.Count < columns then
                    current.Add(continuationCell cell)

                offset <- offset + width

        if current.Count > 0 || chunks.Count = 0 then
            flush ()

        for index in 0 .. chunks.Count - 1 do
            chunks[index] <-
                { chunks[index] with
                    Line =
                        { chunks[index].Line with
                            Wrapped = index < chunks.Count - 1 } }

        chunks.ToArray()

    let private rewrapAll (screen: Screen) (columns: int) (source: TerminalLine[]) =
        let groups = buildGroups source
        let chunks = ResizeArray<ReflowChunk>()

        for index in 0 .. groups.Length - 1 do
            for chunk in rewrapGroup screen columns index groups[index] do
                chunks.Add chunk

        chunks.ToArray()

    let private clampGrid (screen: Screen) (source: TerminalLine[]) (columns: int) (rows: int) =
        Array.init rows (fun row ->
            if row < source.Length then
                let line = source[row]
                let cells = Array.create columns (blankCell defaultPen)
                let count = min columns line.Cells.Length
                Array.blit line.Cells 0 cells 0 count

                if columns > 0 && isContinuationCell cells[columns - 1] then
                    cells[columns - 1] <- blankCell defaultPen

                { line with Cells = cells }
            else
                newLine screen)

    let resize (next: TerminalSize) (screen: Screen) =
        let columns = max 1 next.Columns
        let rows = max 1 next.Rows
        let previousColumns = screen.Size.Columns
        let previousRows = screen.Size.Rows

        if columns <> previousColumns || rows <> previousRows then
            let oldCursor = screen.Cursor
            let oldLines = activeLines screen

            let cursorLineId =
                if oldCursor.Row >= 0 && oldCursor.Row < oldLines.Length then
                    oldLines[oldCursor.Row].Id
                else
                    -1L

            if columns = previousColumns then
                screen.Size <- { Columns = columns; Rows = rows }

                let adjust (source: TerminalLine[]) =
                    if rows <= source.Length then
                        source[0 .. rows - 1]
                    else
                        Array.append source (Array.init (rows - source.Length) (fun _ -> newLine screen))

                if screen.Modes.AlternateScreen then
                    screen.PrimaryLines <- adjust screen.PrimaryLines
                    screen.AlternateLines <- Some(adjust oldLines)
                else
                    screen.PrimaryLines <- adjust oldLines
                    screen.AlternateLines <- screen.AlternateLines |> Option.map adjust

                screen.ScrollTop <- 0
                screen.ScrollBottom <- rows - 1
                screen.WrapPending <- false
                clampCursor screen
                touch screen
            else
                screen.Size <- { Columns = columns; Rows = rows }

                if screen.Modes.AlternateScreen then
                    screen.PrimaryLines <- clampGrid screen screen.PrimaryLines columns rows
                    screen.AlternateLines <- Some(clampGrid screen oldLines columns rows)
                else
                    let oldScrollback = screen.Scrollback

                    let lastContent =
                        let mutable last = -1

                        for row in 0 .. oldLines.Length - 1 do
                            let line = oldLines[row]

                            let hasText =
                                line.Wrapped
                                || line.Cells
                                   |> Array.exists (fun cell -> cell.Text <> " " && cell.Text.Length > 0)

                            if hasText then
                                last <- row

                        max (last + 1) (oldCursor.Row + 1)

                    let visibleSource = oldLines[0 .. min oldLines.Length lastContent - 1]
                    let combinedSource = Array.append oldScrollback visibleSource
                    let groups = buildGroups combinedSource
                    let chunkList = ResizeArray<ReflowChunk>()

                    for index in 0 .. groups.Length - 1 do
                        for chunk in rewrapGroup screen columns index groups[index] do
                            chunkList.Add chunk

                    let chunks = chunkList.ToArray()

                    let boundaryLineId =
                        if visibleSource.Length > 0 then
                            visibleSource[0].Id
                        else
                            -1L

                    let boundaryGroup, boundaryOffset =
                        let mutable groupIndex = -1
                        let mutable offset = 0

                        for index in 0 .. groups.Length - 1 do
                            if groupIndex < 0 then
                                for sourceId, start in groups[index].Sources do
                                    if sourceId = boundaryLineId then
                                        groupIndex <- index
                                        offset <- start

                        groupIndex, offset

                    let visibleStart =
                        if boundaryGroup < 0 then
                            0
                        else
                            let mutable start = chunks.Length

                            for index in 0 .. chunks.Length - 1 do
                                let chunk = chunks[index]

                                if start = chunks.Length then
                                    if chunk.Group > boundaryGroup then
                                        start <- index
                                    elif
                                        chunk.Group = boundaryGroup && chunk.StartOffset + columns > boundaryOffset
                                    then
                                        start <- index

                            start

                    let scrollLines =
                        if visibleStart <= 0 then
                            Array.empty
                        else
                            chunks[0 .. visibleStart - 1]
                            |> Array.map (fun chunk -> chunk.Line)
                            |> capScrollback screen

                    let visibleChunks =
                        if visibleStart >= chunks.Length then
                            Array.empty
                        else
                            chunks[visibleStart..]

                    let mutable cursorRow = clamp (oldCursor.Row - visibleStart) 0 (rows - 1)
                    let mutable cursorColumn = clamp oldCursor.Column 0 (columns - 1)

                    let mutable cursorGroup = -1

                    for index in 0 .. groups.Length - 1 do
                        if cursorGroup < 0 then
                            for sourceId, _ in groups[index].Sources do
                                if sourceId = cursorLineId then
                                    cursorGroup <- index

                    if cursorGroup >= 0 then
                        let group = groups[cursorGroup]
                        let mutable sourceStart = 0

                        for sourceId, start in group.Sources do
                            if sourceId = cursorLineId then
                                sourceStart <- start

                        let offset = sourceStart + oldCursor.Column
                        let mutable containing = -1
                        let mutable lastInGroup = -1

                        for index in 0 .. chunks.Length - 1 do
                            let chunk = chunks[index]

                            if chunk.Group = cursorGroup then
                                lastInGroup <- index

                                if
                                    containing < 0
                                    && offset >= chunk.StartOffset
                                    && offset < chunk.StartOffset + columns
                                then
                                    containing <- index

                        let chosen = if containing >= 0 then containing else lastInGroup

                        if chosen >= visibleStart then
                            cursorRow <- chosen - visibleStart
                            cursorColumn <- clamp (offset - chunks[chosen].StartOffset) 0 (columns - 1)

                    let mutable visibleLines = visibleChunks |> Array.map (fun chunk -> chunk.Line)
                    let mutable dropped = Array.empty<TerminalLine>

                    if visibleLines.Length > rows then
                        let excess = visibleLines.Length - rows
                        let start = clamp (cursorRow - rows + 1) 0 excess

                        if start > 0 then
                            dropped <- visibleLines[0 .. start - 1]

                        visibleLines <- visibleLines[start .. start + rows - 1]
                        cursorRow <- cursorRow - start

                    if visibleLines.Length < rows then
                        visibleLines <-
                            Array.append
                                visibleLines
                                (Array.init (rows - visibleLines.Length) (fun _ -> newLine screen))

                    cursorRow <- clamp cursorRow 0 (rows - 1)

                    let cursorLine = visibleLines[cursorRow]

                    if isContinuationCell cursorLine.Cells[cursorColumn] then
                        cursorColumn <- max 0 (cursorColumn - 1)

                    let droppedContent =
                        dropped
                        |> Array.filter (fun line ->
                            line.Wrapped
                            || line.Cells
                               |> Array.exists (fun cell -> cell.Text <> " " && cell.Text.Length > 0))

                    screen.Scrollback <- capScrollback screen (Array.append scrollLines droppedContent)
                    screen.PrimaryLines <- visibleLines

                    screen.Cursor <-
                        { oldCursor with
                            Column = cursorColumn
                            Row = cursorRow
                            Visible = screen.Modes.CursorVisible }

                    screen.AlternateLines <-
                        screen.AlternateLines
                        |> Option.map (fun alternate -> clampGrid screen alternate columns rows)

            screen.ScrollTop <- 0
            screen.ScrollBottom <- rows - 1

            let stops = Array.create columns false

            for column in 0 .. min (previousColumns - 1) (columns - 1) do
                stops[column] <- screen.TabStops[column]

            for column in previousColumns .. columns - 1 do
                stops[column] <- column > 0 && column % 8 = 0

            screen.TabStops <- stops

            if columns <> previousColumns then
                screen.Selection <- None

            screen.WrapPending <- false
            clampCursor screen
            touch screen

    let reset (screen: Screen) =
        screen.PrimaryLines <- Array.init screen.Size.Rows (fun _ -> newLine screen)
        screen.AlternateLines <- None
        screen.Scrollback <- Array.empty
        screen.Cursor <- { Column = 0; Row = 0; Visible = true }
        screen.SavedCursor <- None
        screen.Pen <- defaultPen
        screen.Modes <- defaultModes
        screen.Selection <- None
        screen.Title <- None
        screen.WorkingDirectory <- None
        screen.Hyperlink <- None
        screen.ScrollTop <- 0
        screen.ScrollBottom <- screen.Size.Rows - 1
        screen.WrapPending <- false
        screen.TabStops <- defaultStops screen.Size.Columns
        touch screen

    let snapshotAt (scrollOffset: int) (screen: Screen) : TerminalSnapshot =
        let copyLine (line: TerminalLine) =
            { line with
                Cells = Array.copy line.Cells }

        let visible = activeLines screen

        let scrollbackLines =
            if screen.Modes.AlternateScreen then
                Array.empty
            else
                screen.Scrollback

        let offset = clamp scrollOffset 0 scrollbackLines.Length
        let start = scrollbackLines.Length - offset
        let rows = screen.Size.Rows
        let lines = Array.zeroCreate rows

        for row in 0 .. rows - 1 do
            let index = start + row

            if index < scrollbackLines.Length then
                lines[row] <- copyLine scrollbackLines[index]
            else
                let activeIndex = index - scrollbackLines.Length

                if activeIndex >= 0 && activeIndex < visible.Length then
                    lines[row] <- copyLine visible[activeIndex]
                else
                    lines[row] <-
                        { Id = screen.NextLineId
                          Cells = Array.create screen.Size.Columns (blankCell defaultPen)
                          Wrapped = false }

        let cursorAbsolute = scrollbackLines.Length + screen.Cursor.Row
        let cursorRow = clamp (cursorAbsolute - start) 0 (rows - 1)

        { Revision = screen.Revision
          Size = screen.Size
          Lines = lines
          Cursor =
            { screen.Cursor with
                Column = clamp screen.Cursor.Column 0 (screen.Size.Columns - 1)
                Row = cursorRow
                Visible = screen.Cursor.Visible && offset = 0 }
          Modes = screen.Modes
          Selection = screen.Selection
          Title = screen.Title
          WorkingDirectory = screen.WorkingDirectory
          ScrollbackCount = scrollbackLines.Length }

    let snapshot (screen: Screen) : TerminalSnapshot = snapshotAt 0 screen
