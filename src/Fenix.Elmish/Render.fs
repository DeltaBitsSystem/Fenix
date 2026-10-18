namespace Fenix.Elmish

open System.Diagnostics
open System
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
        let mutable cachedWindowSize: Size = Unchecked.defaultof<Size>
        let mutable focusedElementKey: string option = None

        let mutable stateModel = Unchecked.defaultof<'model>
        let mutable stateCmds: Cmd<'msg> = []
        let mutable stateView = Unchecked.defaultof<Element>
        let mutable prevView = Unchecked.defaultof<Element>
        let mutable viewDirty = false

        let sw = Stopwatch.StartNew()

        let overlayState = DebugOverlayState.create ()
        let mutable overlayConfig = DebugOverlayConfig.defaults

        let rec dispatch (msg: 'msg) =
            let oldModel = stateModel
            let newModel, newCmd = program.Update msg stateModel
            stateModel <- newModel
            stateCmds <- newCmd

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

        let focusElement (el: Element) =
            let newKey = el.Key

            if newKey <> focusedElementKey then
                focusedElementKey
                |> Option.iter (fun oldKey ->
                    findElementByKey currentElement oldKey
                    |> Option.iter (fun old -> old.OnBlur |> Option.iter (fun f -> f ())))

                focusedElementKey <- newKey
                el.OnFocus |> Option.iter (fun f -> f ())

        let initModel, initCmd = program.Init()
        stateModel <- initModel
        stateCmds <- initCmd
        stateView <- program.View initModel dispatch
        prevView <- stateView
        viewDirty <- false

        Logger.info LogArea.Elmish (obj ()) (sprintf "Model initialized, %d commands" initCmd.Length)

        for cmdF in initCmd do
            cmdF dispatch

        let handleEvent (evt: InputEvent) =
            Logger.verbose LogArea.Input (obj ()) (sprintf "Input: %A" (evt.GetType().Name))

            match evt with
            | Key keyEvent ->
                let key, modifiers = keyEvent.Key, keyEvent.Modifiers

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
                        KeyboardNavigation.findNextFocusable focusable focusedElementKey (not modifiers.Shift)

                    next |> Option.iter focusElement
                | Enter
                | Space ->
                    focusedElementKey
                    |> Option.iter (fun key ->
                        findElementByKey currentElement key
                        |> Option.iter (fun el -> el.OnClick |> Option.iter (fun f -> f ())))
                | _ -> ()

                focusedElementKey
                |> Option.iter (fun k ->
                    findElementByKey currentElement k
                    |> Option.iter (fun el -> el.OnKeyDown |> Option.iter (fun f -> f key modifiers)))
            | Pointer pointer when pointer.ChangedButton.IsSome ->
                let point = pointer.Position

                match currentResult with
                | Some result ->
                    match HitTest.findTarget currentElement result point with
                    | Some target ->
                        Logger.verbose
                            LogArea.HitTest
                            (obj ())
                            (sprintf "Hit: %s" (target.Key |> Option.defaultValue "no-key"))

                        target.OnClick |> Option.iter (fun f -> f ())
                        let newKey = target.Key

                        if newKey <> focusedElementKey then
                            focusedElementKey
                            |> Option.iter (fun oldKey ->
                                findElementByKey currentElement oldKey
                                |> Option.iter (fun old -> old.OnBlur |> Option.iter (fun f -> f ())))

                            focusedElementKey <- newKey
                            target.OnFocus |> Option.iter (fun f -> f ())
                    | None ->
                        focusedElementKey
                        |> Option.iter (fun oldKey ->
                            findElementByKey currentElement oldKey
                            |> Option.iter (fun old -> old.OnBlur |> Option.iter (fun f -> f ())))

                        focusedElementKey <- None
                | None -> ()
            | TextCommitted text ->
                focusedElementKey
                |> Option.iter (fun key ->
                    findElementByKey currentElement key
                    |> Option.iter (fun el -> el.OnTextChanged |> Option.iter (fun f -> f text)))
            | _ -> ()

            match mapInputToMsg evt with
            | Some msg -> dispatch msg
            | None -> ()

        use inputSubscription = window.InputEvents.Subscribe(handleEvent)

        let mutable frameCount = 0

        use frameSubscription =
            window.Scheduler.FrameRequested.Subscribe(fun (timestamp, elapsed) ->
                let frameInfo =
                    { Timestamp = timestamp
                      Elapsed = elapsed
                      Metrics = window.Metrics }

                match presenter.BeginFrame frameInfo with
                | None -> ()
                | Some canvas ->
                    try
                        frameCount <- frameCount + 1
                        Logger.debug LogArea.Render (obj ()) (sprintf "Render callback entry (frame %d)" frameCount)
                        let size = window.Metrics.LogicalSize

                        if viewDirty then
                            Logger.debug LogArea.Elmish (obj ()) (sprintf "View recomputed (frame %d)" frameCount)
                            stateView <- program.View stateModel dispatch
                            prevView <- stateView
                            viewDirty <- false

                        canvas.Clear clearColor
                        Logger.debug LogArea.Render (obj ()) (sprintf "Canvas cleared (frame %d)" frameCount)
                        let windowChanged = size <> cachedWindowSize

                        let elementChanged =
                            match cachedElement with
                            | Some prev -> not (obj.ReferenceEquals(prev, stateView))
                            | None -> true

                        let layoutMs =
                            if elementChanged then
                                Measure.resetStats ()
                                let mt txt ts = canvas.MeasureText(txt, ts)
                                let layoutNode = ToLayout.toLayoutNode mt stateView
                                cachedLayoutNode <- Some layoutNode
                                cachedElement <- Some stateView

                            if windowChanged || elementChanged then
                                Logger.debug
                                    LogArea.Layout
                                    (obj ())
                                    (sprintf
                                        "Starting layout (frame %d, windowChanged=%b, elementChanged=%b)"
                                        frameCount
                                        windowChanged
                                        elementChanged)

                                let sw2 = Stopwatch.StartNew()
                                let layoutNode = cachedLayoutNode.Value
                                let r = LayoutCompute.compute size layoutNode
                                sw2.Stop()
                                let ms = float sw2.ElapsedMilliseconds

                                Logger.debug
                                    LogArea.Layout
                                    (obj ())
                                    (sprintf "Layout total: %dms (frame %d)" sw2.ElapsedMilliseconds frameCount)

                                cachedResult <- Some r
                                cachedWindowSize <- size
                                ms
                            else
                                0.0

                        let result = cachedResult.Value
                        currentElement <- stateView
                        currentResult <- Some result
                        let mt txt ts = canvas.MeasureText(txt, ts)
                        let rootWithTheme = injectTheme theme stateView
                        Paint.paint mt canvas rootWithTheme result
                        DebugOverlay.update overlayState layoutMs result
                        DebugOverlay.render canvas overlayConfig overlayState size

                        if frameCount = 1 then
                            Logger.info LogArea.Render (obj ()) (sprintf "First frame rendered successfully")
                    finally
                        presenter.EndFrame())

        window.RequestFrame()
        window.Scheduler.Run()
