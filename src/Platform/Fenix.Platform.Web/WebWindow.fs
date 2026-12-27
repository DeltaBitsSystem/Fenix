namespace Fenix.Platform.Web

open System
open System.Collections.Generic
open System.IO
open System.Threading.Tasks
open Fenix.Core
open Fenix.Platform
open Fenix.Presentation
open Fenix.Render

/// A page of the browser as a Fenix window, for programs published for WebAssembly.
///
/// A page has no disk. Files that a person opens or drops arrive as copies with a real path in memory; what a program
/// writes where a save dialog answered is downloaded, and again every time it changes. `Keep` makes a folder last between
/// visits, for settings and unfinished work.
[<Sealed>]
type WebWindow private (initialTitle: string) =
    let frames = Event<int64 * TimeSpan>()
    let appEvents = Event<ApplicationEvent>()
    let windowEvents = Event<WindowEvent>()
    let inputEvents = Event<InputEvent>()
    let work = Queue<unit -> unit>()
    let answers = Dictionary<int, string[] -> unit>()
    let saved = HashSet<string>(StringComparer.Ordinal)
    let watches = ResizeArray<FileWatch>()
    let mutable title = initialTitle
    let mutable stopped = false
    let mutable isFrameAsked = false
    let mutable lastFrame = 0.0
    let mutable nextAnswer = 1
    let mutable stored: (string[] -> unit) option = None

    let mutable metrics: WindowMetrics =
        { LogicalSize = { Width = 1f; Height = 1f }
          PixelSize = { Width = 1; Height = 1 }
          ScaleFactor = 1f
          SafeArea = Edges.Zero }

    let requestFrame () =
        if not isFrameAsked && not stopped then
            isFrameAsked <- true
            Page.RequestFrame()

    let ask (question: int -> unit) (answer: string[] -> unit) =
        let id = nextAnswer
        nextAnswer <- nextAnswer + 1
        answers[id] <- answer
        question id

    let reply (fields: string[]) =
        match answers.TryGetValue(int fields[1]) with
        | true, answer ->
            answers.Remove(int fields[1]) |> ignore
            answer fields[2..]
        | _ -> ()

    /// Names and bytes the page holds, as files in a folder of their own, so two with one name do not meet.
    let receive (fields: string[]) =
        [ for pair in Array.chunkBySize 2 fields do
              let folder = Directory.CreateTempSubdirectory "opened"
              let path = Path.Combine(folder.FullName, Path.GetFileName pair[0])
              File.WriteAllBytes(path, Page.Take(int pair[1]))
              path ]

    let addWatch watch =
        if watches.Count = 0 then
            Page.Watch 400

        watches.Add watch

    let downloads =
        lazy
            (let watch =
                FileWatch(
                    (fun () -> saved),
                    (fun path -> Page.Download(Path.GetFileName path, File.ReadAllBytes path)),
                    ignore
                )

             addWatch watch)

    let resize (fields: string[]) =
        let number index = WebInput.number fields[index]

        metrics <-
            { LogicalSize =
                { Width = float32 (number 1)
                  Height = float32 (number 2) }
              PixelSize =
                { Width = int (number 3)
                  Height = int (number 4) }
              ScaleFactor = float32 (number 5)
              SafeArea =
                { Edges.Zero with
                    Bottom = float32 (number 6) } }

        windowEvents.Trigger(MetricsChanged metrics)
        requestFrame ()

    let frame (time: float) =
        isFrameAsked <- false

        if not stopped then
            let elapsed =
                if lastFrame = 0.0 then
                    16.667
                else
                    max 0.001 (time - lastFrame)

            lastFrame <- time
            frames.Trigger(int64 (time * 1.0e6), TimeSpan.FromMilliseconds elapsed)

    let receiveEvent (message: string) =
        let fields = message.Split '\u0001'

        match fields[0] with
        | "frame" -> frame (WebInput.number fields[1])
        | "post" ->
            // What the work adds waits for the next turn, so the page can breathe.
            for _ in 1 .. work.Count do
                work.Dequeue () ()
        | "size" -> resize fields
        | "font" -> requestFrame ()
        | "answer"
        | "picked" -> reply fields
        | "stored" -> stored |> Option.iter (fun receive -> receive fields[1..])
        | "watch" ->
            for watch in watches do
                watch.Look()
        | "composed" ->
            inputEvents.Trigger CompositionEnded

            if fields[1] <> "" then
                inputEvents.Trigger(TextCommitted fields[1])
        | "focus" ->
            windowEvents.Trigger(FocusChanged(fields[1] = "1"))
            appEvents.Trigger(if fields[1] = "1" then Activated else Deactivated)
        | "visible" ->
            windowEvents.Trigger(VisibilityChanged(fields[1] = "1"))
            appEvents.Trigger(if fields[1] = "1" then Resumed else Suspended)
        | "close" -> windowEvents.Trigger(CloseRequested { Cancel = Page.Hold })
        | "dropped" ->
            for path in receive fields[1..] do
                windowEvents.Trigger(FileDropped path)
        | _ -> WebInput.read fields |> Option.iter inputEvents.Trigger

    let safely (message: string) =
        try
            receiveEvent message
        with error ->
            // An exception that reaches the page would stop the program.
            Logger.error LogArea.Platform (obj ()) (string error)

    let clipboard =
        { new IClipboard with
            member _.GetText _ =
                let source = TaskCompletionSource<string option>()

                ask Page.ReadClipboard (fun fields ->
                    source.SetResult(
                        if fields[0] = "1" && fields[1] <> "" then
                            Some fields[1]
                        else
                            None
                    ))

                ValueTask<string option> source.Task

            member _.SetText(text, _) =
                let source = TaskCompletionSource()

                ask (fun id -> Page.WriteClipboard(id, text)) (fun fields ->
                    if fields[0] = "1" then
                        source.SetResult()
                    else
                        source.SetException(InvalidOperationException fields[1]))

                ValueTask source.Task

            member _.GetData(kinds, _) =
                let source = TaskCompletionSource<ClipboardItem option>()

                ask (fun id -> Page.ReadClipboardData(id, String.Join("\n", kinds))) (fun fields ->
                    source.SetResult(
                        if fields[0] = "1" && fields[1] <> "" then
                            Some
                                { Kind = fields[1]
                                  Data = Page.Take(int fields[2]) }
                        else
                            None
                    ))

                ValueTask<ClipboardItem option> source.Task

            member _.SetData(items, _) =
                let source = TaskCompletionSource()

                for item in items do
                    Page.HoldClipboardData(item.Kind, item.Data)

                ask Page.WriteClipboardData (fun fields ->
                    if fields[0] = "1" then
                        source.SetResult()
                    else
                        source.SetException(InvalidOperationException fields[1]))

                ValueTask source.Task }

    let dialogs =
        { new IFileDialogs with
            member _.Show request =
                match request.Kind with
                | OpenFile
                | OpenFiles ->
                    let source = TaskCompletionSource<FileDialogResult>()

                    ask
                        (fun id -> Page.Pick(id, WebInput.accept request.Filters, (request.Kind = OpenFiles)))
                        (fun fields ->
                            source.SetResult(
                                match receive fields with
                                | [] -> Cancelled
                                | paths -> Chosen paths
                            ))

                    source.Task
                | SaveFile ->
                    downloads.Force()

                    let name =
                        request.Location
                        |> Option.map Path.GetFileName
                        |> Option.filter (String.IsNullOrWhiteSpace >> not)
                        |> Option.defaultValue "document"

                    // The filter that would complete the name in other systems has to do it here.
                    let name =
                        match request.Filters with
                        | { Extensions = extension :: _ } :: _ when not (Path.HasExtension name) ->
                            $"{name}.{extension}"
                        | _ -> name

                    let folder = Directory.CreateTempSubdirectory "saved"
                    let path = Path.Combine(folder.FullName, name)
                    saved.Add path |> ignore
                    Task.FromResult(Chosen [ path ])
                | OpenFolder -> Task.FromResult(Unavailable "A page cannot open folders.") }

    let scheduler =
        { new IFrameScheduler with
            member _.FrameRequested = frames.Publish
            member _.RequestFrame() = requestFrame ()
            member _.Run() = ()
            member _.Stop() = stopped <- true }

    let dispatcher =
        { new IDispatcher with
            member _.CheckAccess() = true

            member _.Post action =
                work.Enqueue action

                if work.Count = 1 then
                    Page.Post() }

    let cursor =
        { new ICursorService with
            member _.SetCursor value = Page.SetCursor(WebInput.cursor value) }

    let textInput =
        { new ITextInputService with
            member _.Start _ = Page.Write true
            member _.Update _ = ()

            member _.Place area =
                Page.PlaceWriter(float area.X, float area.Y, float area.Height)

            member _.Stop() = Page.Write false }

    member private _.Open() =
        task {
            do! Page.Load()
            Page.Start(title, safely)
        }

    /// Takes over the page. Call it once, before anything else.
    static member Create(title: string) : Task<WebWindow> =
        task {
            let window = new WebWindow(title)
            do! window.Open()
            return window
        }

    /// Makes a folder last between visits: brings back what it had and keeps what changes in it.
    member _.Keep(folder: string) : Task =
        let source = TaskCompletionSource()
        let folder = Path.GetFullPath folder
        Directory.CreateDirectory folder |> ignore

        let watch =
            FileWatch(
                (fun () -> Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)),
                (fun path -> Page.PutStored(path, File.ReadAllBytes path)),
                Page.RemoveStored
            )

        stored <-
            Some(fun fields ->
                for pair in Array.chunkBySize 2 fields do
                    Directory.CreateDirectory(Path.GetDirectoryName pair[0]) |> ignore
                    File.WriteAllBytes(pair[0], Page.Take(int pair[1]))
                    watch.Know pair[0]

                addWatch watch
                source.SetResult())

        Page.OpenStore folder
        source.Task

    interface IWindow with
        member _.Id = "page"

        member _.Title
            with get () = title
            and set value =
                title <- value
                Page.SetTitle value

        member _.Metrics = metrics
        member _.ApplicationEvents = appEvents.Publish
        member _.WindowEvents = windowEvents.Publish
        member _.InputEvents = inputEvents.Publish
        member _.Clipboard = clipboard
        member _.FileDialogs = dialogs
        member _.Cursor = cursor
        member _.TextInput = textInput
        member _.Dispatcher = dispatcher
        member _.Scheduler = scheduler
        member _.Show() = requestFrame ()
        member _.Hide() = ()
        member _.RequestFrame() = requestFrame ()
        // The browser owns the size and the icon of its windows, and closes them.
        member _.Resize _ = ()
        member _.SetFullscreen on = Page.SetFullscreen on
        member _.SetIcon(_, _, _) = ()
        member _.Close() = ()

    interface IDisposable with
        member _.Dispose() = stopped <- true

/// Draws a `WebWindow` on the page's canvas.
[<Sealed>]
type WebPresenter() =
    let canvas =
        WebCanvas(
            (fun index bytes -> Page.LoadFont(index, bytes)),
            (fun id path -> Page.LoadGlyph(id, path)),
            (fun id image -> Page.LoadImage(id, image.Width, image.Height, image.Pixels)),
            (fun font size text -> float32 (Page.Measure(font, float size, text)))
        )

    interface IPresenter with
        member _.BeginFrame info =
            canvas.Begin(info.Metrics.ScaleFactor, info.Metrics.LogicalSize)
            Some canvas

        member _.EndFrame() = Page.Draw(canvas.Numbers, canvas.Texts)

    interface IDisposable with
        member _.Dispose() = ()
