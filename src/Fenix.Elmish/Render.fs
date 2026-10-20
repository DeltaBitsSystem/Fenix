namespace Fenix.Elmish

open System.Diagnostics
open System.Threading
open Fenix.Core
open Fenix.Platform
open Fenix.Render
open Fenix.Presentation
open Fenix.Layout
open Fenix.Dsl

module Render =
    let rec injectTheme (theme: ExtendedTheme) (element: Element) : Element =
        let elem = { element with Theme = Some theme }

        { elem with
            Children = elem.Children |> List.map (injectTheme theme) }

    let rec markFocus (focusedKey: string option) (element: Element) : Element =
        let focused =
            match element.Key, focusedKey with
            | Some key, Some target -> key = target
            | _ -> false

        { element with
            Extra =
                if focused then
                    element.Extra.Add(ElementKeys.IsFocused, box true)
                else
                    element.Extra.Remove ElementKeys.IsFocused
            Children = element.Children |> List.map (markFocus focusedKey) }

    let run
        (window: IWindow)
        (presenter: IPresenter)
        (clearColor: Color)
        (theme: ExtendedTheme)
        (mapInputToMsg: InputEvent -> 'msg option)
        (view: 'model -> ('msg -> unit) -> Element)
        (program: Program<'model, 'msg, Element>)
        =

        Logger.info LogArea.Render (obj ()) "Render loop starting"

        let mutable currentElement = Element.Default
        let mutable currentResult: LayoutResult option = None
        let mutable cachedElement: Element option = None
        let mutable cachedLayoutNode: LayoutNode option = None
        let mutable cachedResult: LayoutResult option = None
        let mutable cachedMetrics: WindowMetrics option = None
        let mutable focusState = Focus.initial

        let mutable stateModel = Unchecked.defaultof<'model>
        let mutable stateView = Unchecked.defaultof<Element>
        let mutable viewDirty = false

        let overlayState = DebugOverlayState.create ()
        let mutable overlayConfig = DebugOverlayConfig.defaults

        let rec dispatch (msg: 'msg) =
            let oldModel = stateModel
            let newModel, newCmd = program.Update msg stateModel
            stateModel <- newModel

            if not (Unchecked.equals oldModel newModel) then
                viewDirty <- true
                window.RequestFrame()

            for cmdF in newCmd do
                cmdF dispatch

        let rec findElementByKey (element: Element) (key: string) : Element option =
            if element.Key = Some key then
                Some element
            else
                element.Children |> List.tryPick (fun child -> findElementByKey child key)

        let initialize () =
            let initModel, initCmd = program.Init()
            stateModel <- initModel
            stateView <- program.View initModel dispatch
            viewDirty <- false

            Logger.info LogArea.Elmish (obj ()) (sprintf "Model initialized, %d commands" initCmd.Length)

            for cmdF in initCmd do
                cmdF dispatch

        let focusedElement () =
            focusState.FocusedKey
            |> Option.bind (fun key -> findElementByKey currentElement key)

        let writeClipboard (text: string) =
            window.Clipboard
                .SetText(text, CancellationToken.None)
                .AsTask()
                .ContinueWith(fun (completed: System.Threading.Tasks.Task) ->
                    if completed.IsFaulted then
                        Logger.warn
                            LogArea.Platform
                            (obj ())
                            (sprintf "Clipboard write failed: %O" completed.Exception))
            |> ignore

        let pasteFromClipboard (key: string) =
            let apply (value: string) =
                if focusState.FocusedKey = Some key then
                    findElementByKey currentElement key
                    |> Option.iter (fun el -> el.OnPaste |> Option.iter (fun handler -> handler value))

                    window.RequestFrame()

            let operation = window.Clipboard.GetText(CancellationToken.None)

            if operation.IsCompletedSuccessfully then
                match operation.Result with
                | Some value -> apply value
                | None -> ()
            else
                task {
                    let! text = operation.AsTask()

                    match text with
                    | Some value -> window.Dispatcher.Post(fun () -> apply value)
                    | None -> ()
                }
                |> ignore

        let applyFocus (next: Focus.State, actions: Focus.Action list) =
            let changed = next <> focusState
            focusState <- next
            List.iter Focus.apply actions

            if changed then
                window.RequestFrame()

        let clearFocus () =
            Focus.blur (fun key -> findElementByKey currentElement key) focusState
            |> applyFocus

        let focusTarget (target: Element) =
            Focus.focus (fun key -> findElementByKey currentElement key) target focusState
            |> applyFocus

        let mutable capturedPointer: string option = None

        let pointerChain (point: Point) =
            match currentResult with
            | Some result -> HitTest.findChain currentElement result point
            | None -> []

        let routePointerPress (pointer: PointerEvent) =
            let chain = pointerChain pointer.Position

            match chain |> List.tryFind (fun element -> element.OnPointerDown.IsSome) with
            | Some target ->
                capturedPointer <- target.Key
                target.OnPointerDown |> Option.iter (fun handler -> handler pointer.Position)
            | None -> capturedPointer <- None

            match chain |> List.tryFind (fun element -> element.OnClick.IsSome) with
            | Some target ->
                Logger.verbose LogArea.HitTest (obj ()) (sprintf "Hit: %s" (target.Key |> Option.defaultValue "no-key"))

                match pointer.ChangedButton with
                | Some Primary -> target.OnClick |> Option.iter (fun handler -> handler ())
                | _ -> ()

                focusTarget target
            | None -> clearFocus ()

        let routePointerRelease (pointer: PointerEvent) =
            capturedPointer
            |> Option.iter (fun key ->
                findElementByKey currentElement key
                |> Option.iter (fun element ->
                    element.OnPointerUp |> Option.iter (fun handler -> handler pointer.Position)))

            capturedPointer <- None

        let mutable hoveredTarget: (string option * Element) option = None
        let mutable hoveredCursor: Cursor option = None

        let sameHoverTarget (previous: Element) (next: Element) =
            match previous.Key, next.Key with
            | Some left, Some right -> left = right
            | _ -> obj.ReferenceEquals(previous, next)

        let updateHover (point: Point) =
            let candidate =
                match currentResult with
                | Some result ->
                    HitTest.findChain currentElement result point
                    |> List.tryFind (fun element -> element.OnMouseEnter.IsSome || element.OnMouseLeave.IsSome)
                | None -> None

            let changed =
                match hoveredTarget, candidate with
                | None, None -> false
                | Some(_, previous), Some next -> not (sameHoverTarget previous next)
                | _ -> true

            if changed then
                hoveredTarget
                |> Option.iter (fun (_, previous) -> previous.OnMouseLeave |> Option.iter (fun f -> f ()))

                hoveredTarget <- candidate |> Option.map (fun element -> element.Key, element)

                candidate
                |> Option.iter (fun element -> element.OnMouseEnter |> Option.iter (fun f -> f ()))

            let cursor =
                pointerChain point
                |> List.tryPick (fun element ->
                    match element.Extra.TryFind ElementKeys.Cursor with
                    | Some(:? Cursor as value) -> Some value
                    | _ -> None)

            if cursor <> hoveredCursor then
                hoveredCursor <- cursor
                window.Cursor.SetCursor(cursor |> Option.defaultValue Cursor.Default)

        let routePointerMove (pointer: PointerEvent) =
            updateHover pointer.Position

            capturedPointer
            |> Option.iter (fun key ->
                findElementByKey currentElement key
                |> Option.iter (fun element ->
                    element.OnPointerMove |> Option.iter (fun handler -> handler pointer.Position)))

        let scrollAt (pointer: PointerEvent) =
            let delta =
                if abs pointer.WheelDelta.Y >= abs pointer.WheelDelta.X then
                    pointer.WheelDelta.Y
                else
                    pointer.WheelDelta.X

            match currentResult with
            | Some result ->
                HitTest.findChain currentElement result pointer.Position
                |> List.tryFind (fun element -> element.OnScroll.IsSome)
                |> Option.iter (fun element -> element.OnScroll |> Option.iter (fun f -> f delta))
            | None -> ()

        let handleEvent (evt: InputEvent) =
            Logger.verbose LogArea.Input (obj ()) (sprintf "Input: %A" (evt.GetType().Name))
            let mutable consumed = false

            match evt with
            | Key keyEvent ->
                let key, modifiers = keyEvent.Key, keyEvent.Modifiers
                let clipboardModifier = (modifiers.Ctrl || modifiers.Meta) && not modifiers.Alt

                if clipboardModifier then
                    match focusedElement (), key with
                    | Some element, KeyC when element.OnCopy.IsSome ->
                        element.OnCopy |> Option.iter (fun f -> writeClipboard (f ()))
                        consumed <- true
                    | Some element, KeyX when element.OnCut.IsSome ->
                        element.OnCut |> Option.iter (fun f -> writeClipboard (f ()))
                        consumed <- true
                    | Some element, KeyV when element.OnPaste.IsSome ->
                        element.Key
                        |> Option.iter (fun focusedKey ->
                            pasteFromClipboard focusedKey
                            consumed <- true)
                    | _ -> ()

                if not consumed then
                    match key with
                    | F3 ->
                        overlayConfig <-
                            { overlayConfig with
                                Enabled = not overlayConfig.Enabled }

                        Logger.info
                            LogArea.Platform
                            (obj ())
                            (sprintf "Debug overlay: %s" (if overlayConfig.Enabled then "ON" else "OFF"))
                    | Tab ->
                        let focusable = KeyboardNavigation.collectFocusable currentElement

                        let next =
                            KeyboardNavigation.findNextFocusable focusable focusState.FocusedKey (not modifiers.Shift)

                        next |> Option.iter focusTarget
                    | Enter
                    | Space ->
                        focusedElement ()
                        |> Option.iter (fun element -> element.OnClick |> Option.iter (fun f -> f ()))
                    | _ -> ()

                    focusedElement ()
                    |> Option.iter (fun element -> element.OnKeyDown |> Option.iter (fun f -> f key modifiers))
            | Pointer pointer when pointer.WheelDelta.X <> 0f || pointer.WheelDelta.Y <> 0f -> scrollAt pointer
            | Pointer pointer when pointer.ChangedButton.IsSome ->
                let pressed =
                    match pointer.ChangedButton with
                    | Some button -> pointer.Buttons.Contains button
                    | None -> false

                if pressed then
                    routePointerPress pointer
                else
                    routePointerRelease pointer
            | Pointer pointer -> routePointerMove pointer
            | TextCommitted text ->
                focusedElement ()
                |> Option.iter (fun element -> element.OnTextChanged |> Option.iter (fun f -> f text))
            | CompositionChanged composition ->
                focusedElement ()
                |> Option.iter (fun element -> element.OnCompositionChanged |> Option.iter (fun f -> f composition))
            | CompositionEnded ->
                focusedElement ()
                |> Option.iter (fun element -> element.OnCompositionEnded |> Option.iter (fun f -> f ()))

            if not consumed then
                match mapInputToMsg evt with
                | Some msg -> dispatch msg
                | None -> ()

        if window.Dispatcher.CheckAccess() then
            initialize ()
        else
            window.Dispatcher.Post initialize

        use inputSubscription = window.InputEvents.Subscribe(handleEvent)

        let mutable frameCount = 0

        use frameSubscription =
            window.Scheduler.FrameRequested.Subscribe(fun (timestamp, elapsed) ->
                let metrics = window.Metrics

                let frameInfo =
                    { Timestamp = timestamp
                      Elapsed = elapsed
                      Metrics = metrics }

                match presenter.BeginFrame frameInfo with
                | None -> ()
                | Some canvas ->
                    try
                        try
                            frameCount <- frameCount + 1

                            Logger.debug
                                LogArea.Render
                                (obj ())
                                (sprintf "Render callback entry (frame %d)" frameCount)

                            let size = metrics.LogicalSize

                            if viewDirty then
                                Logger.debug LogArea.Elmish (obj ()) (sprintf "View recomputed (frame %d)" frameCount)
                                stateView <- program.View stateModel dispatch
                                viewDirty <- false

                            let themedView = injectTheme theme stateView

                            canvas.Clear clearColor
                            Logger.debug LogArea.Render (obj ()) (sprintf "Canvas cleared (frame %d)" frameCount)

                            let elementChanged =
                                match cachedElement with
                                | Some prev -> not (obj.ReferenceEquals(prev, stateView))
                                | None -> true

                            let metricsChanged =
                                match cachedMetrics with
                                | Some prev -> prev.LogicalSize <> size || prev.ScaleFactor <> metrics.ScaleFactor
                                | None -> true

                            if elementChanged then
                                Measure.resetStats ()
                                let mt txt ts = canvas.MeasureText(txt, ts)
                                cachedLayoutNode <- Some(ToLayout.toLayoutNode mt themedView)
                                cachedElement <- Some stateView

                            let layoutMs =
                                if metricsChanged || elementChanged then
                                    Logger.debug
                                        LogArea.Layout
                                        (obj ())
                                        (sprintf
                                            "Starting layout (frame %d, metricsChanged=%b, elementChanged=%b)"
                                            frameCount
                                            metricsChanged
                                            elementChanged)

                                    let sw = Stopwatch.StartNew()
                                    let r = LayoutCompute.compute size cachedLayoutNode.Value
                                    sw.Stop()
                                    cachedResult <- Some r
                                    cachedMetrics <- Some metrics

                                    Logger.debug
                                        LogArea.Layout
                                        (obj ())
                                        (sprintf "Layout total: %dms (frame %d)" sw.ElapsedMilliseconds frameCount)

                                    float sw.ElapsedMilliseconds
                                else
                                    0.0

                            let result = cachedResult.Value
                            currentElement <- stateView
                            currentResult <- Some result
                            let mt txt ts = canvas.MeasureText(txt, ts)

                            Paint.paint mt canvas (markFocus focusState.FocusedKey themedView) result

                            DebugOverlay.update overlayState layoutMs result
                            DebugOverlay.render canvas overlayConfig overlayState size

                            if frameCount = 1 then
                                Logger.info LogArea.Render (obj ()) (sprintf "First frame rendered successfully")
                        with ex ->
                            Logger.error LogArea.Render (obj ()) (sprintf "Frame %d failed: %O" frameCount ex)

                            reraise ()
                    finally
                        presenter.EndFrame())

        window.RequestFrame()
        window.Scheduler.Run()
