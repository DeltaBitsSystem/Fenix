namespace Fenix.Platform.Headless

open System
open System.Collections.Generic
open System.Threading
open System.Threading.Tasks
open Fenix.Core
open Fenix.Platform

type HeadlessDispatcher() =
    let queue = Queue<unit -> unit>()

    interface IDispatcher with
        member _.CheckAccess() = true
        member _.Post action = queue.Enqueue action

    member _.Drain() =
        while queue.Count > 0 do
            queue.Dequeue () ()

type HeadlessScheduler() =
    let subject = new Event<int64 * TimeSpan>()
    let mutable pending = false
    let mutable stopped = false
    let mutable timestamp = 0L
    member _.Pending = pending
    member _.RequestFrame() = pending <- true
    member _.Stop() = stopped <- true

    member _.Fire() =
        if pending && not stopped then
            pending <- false
            timestamp <- timestamp + 16666667L
            subject.Trigger(timestamp, TimeSpan.FromMilliseconds 16.667)

    interface IFrameScheduler with
        member _.FrameRequested = subject.Publish
        member _.RequestFrame() = pending <- true

        member this.Run() =
            let mutable frames = 0

            while pending && not stopped do
                frames <- frames + 1

                if frames > 10000 then
                    failwith "Headless scheduler exceeded 10000 consecutive frames without becoming idle."

                this.Fire()

        member _.Stop() = stopped <- true

type private Clipboard() =
    let mutable items: ClipboardItem list = []

    let find kinds =
        kinds
        |> List.tryPick (fun kind -> items |> List.tryFind (fun item -> item.Kind = kind))

    interface IClipboard with
        member _.GetText _ =
            ValueTask<string option>(find [ ClipboardKind.Text ] |> Option.map ClipboardItem.text)

        member _.SetText(text, _) =
            items <- [ ClipboardItem.ofText ClipboardKind.Text text ]
            ValueTask()

        member _.GetData(kinds, _) =
            ValueTask<ClipboardItem option>(find kinds)

        member _.SetData(value, _) =
            items <- value
            ValueTask()

type HeadlessCursorService() =
    let mutable cursor = Cursor.Default

    member _.Cursor = cursor

    interface ICursorService with
        member _.SetCursor value = cursor <- value

type HeadlessTextInputService() =
    let mutable started = false
    let mutable startHint: string option = None
    let mutable updates: TextComposition list = []
    let mutable place: Rect option = None

    member _.IsStarted = started
    member _.StartHint = startHint
    member _.Updates = updates |> List.rev
    member _.CaretPlace = place

    interface ITextInputService with
        member _.Start hint =
            started <- true
            startHint <- Some hint

        member _.Update composition = updates <- composition :: updates
        member _.Place area = place <- Some area

        member _.Stop() = started <- false

/// Dialogs a test answers in advance; without an answer the user cancels.
type HeadlessFileDialogs() =
    let answers = Queue<FileDialogResult>()
    let requests = List<FileDialogRequest>()

    member _.Answer result = answers.Enqueue result

    /// What was asked, oldest first.
    member _.Requests = List.ofSeq requests

    interface IFileDialogs with
        member _.Show request =
            requests.Add request

            Task.FromResult(
                match answers.TryDequeue() with
                | true, answer -> answer
                | _ -> Cancelled
            )

type HeadlessWindow(id, title, size) =
    let dispatcher = HeadlessDispatcher()

    let mutable metrics =
        { LogicalSize = size
          PixelSize =
            { Width = int size.Width
              Height = int size.Height }
          ScaleFactor = 1f
          SafeArea = Edges.Zero }

    let appEvents = new Event<ApplicationEvent>()
    let windowEvents = new Event<WindowEvent>()
    let inputEvents = new Event<InputEvent>()
    let scheduler = HeadlessScheduler()
    let clipboard = Clipboard() :> IClipboard
    let fileDialogs = HeadlessFileDialogs()
    let cursorService = HeadlessCursorService()
    let textInputService = HeadlessTextInputService()
    let mutable disposed = false
    let mutable closed = false
    let mutable icon: (int * int * byte[]) option = None

    member _.SetMetrics value =
        metrics <- value
        windowEvents.Trigger(MetricsChanged value)
        scheduler.RequestFrame()

    member _.PublishInput value = inputEvents.Trigger value
    member _.PublishWindow value = windowEvents.Trigger value
    member _.Scheduler = scheduler
    member _.IsClosed = closed
    member _.CursorService = cursorService
    member _.FileDialogs = fileDialogs
    member _.TextInputService = textInputService

    /// The last picture given to the window, as width, height and RGBA8 rows.
    member _.Icon = icon

    interface IWindow with
        member _.Id = id

        member _.Title
            with get () = title
            and set _ = ()

        member this.Resize(size: Size) =
            let scale = metrics.ScaleFactor

            this.SetMetrics
                { metrics with
                    LogicalSize = size
                    PixelSize =
                        { Width = int (round (size.Width * scale))
                          Height = int (round (size.Height * scale)) } }

        member _.SetIcon(width, height, rgba) = icon <- Some(width, height, rgba)
        member _.SetFullscreen _ = ()

        member _.Metrics = metrics
        member _.ApplicationEvents = appEvents.Publish
        member _.WindowEvents = windowEvents.Publish
        member _.InputEvents = inputEvents.Publish
        member _.Clipboard = clipboard
        member _.FileDialogs = fileDialogs :> IFileDialogs
        member _.Cursor = cursorService :> ICursorService
        member _.TextInput = textInputService :> ITextInputService
        member _.Dispatcher = dispatcher
        member _.Scheduler = scheduler

        member _.Show() =
            windowEvents.Trigger(VisibilityChanged true)

        member _.Hide() =
            windowEvents.Trigger(VisibilityChanged false)

        member _.RequestFrame() = scheduler.RequestFrame()

        member _.Close() =
            if not closed then
                let mutable cancelled = false

                windowEvents.Trigger(CloseRequested { Cancel = fun () -> cancelled <- true })

                if not cancelled then
                    closed <- true

        member _.Dispose() =
            if not disposed then
                disposed <- true
                scheduler.Stop()

type HeadlessApplicationHost() =
    let dispatcher = HeadlessDispatcher()
    let mutable windows: IWindow list = []
    let mutable disposed = false

    member _.Drain() =
        dispatcher.Drain()
        windows |> List.iter (fun w -> w.Scheduler.Run())

    member _.Windows = windows

    interface IApplicationHost with
        member _.Dispatcher = dispatcher
        member _.Windows = windows

        member _.CreateWindow(title, size) =
            let window =
                new HeadlessWindow(Guid.NewGuid().ToString("N"), title, size) :> IWindow

            windows <- window :: windows
            window

        member this.Run() = this.Drain()

        member _.Shutdown() =
            windows |> List.iter (fun w -> w.Close())

        member _.Dispose() =
            if not disposed then
                disposed <- true
                windows |> List.iter (fun w -> w.Dispose())
                windows <- []
