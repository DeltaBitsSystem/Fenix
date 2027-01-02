namespace Fenix.Elmish

open System
open System.Diagnostics
open System.Threading
open Fenix.Core
open Fenix.Platform
open Fenix.Render
open Fenix.Presentation
open Fenix.Layout
open Fenix.Dsl
open Fenix.Elmish.Diagnostics

type ElementRectLookup =
    { TryFind: string -> Rect option
      FindSceneViewports: unit -> (string * Rect) list }

module Render =
    let injectTheme = ElementTree.injectTheme
    let markFocus = ElementTree.markFocus
    let markInteraction = ElementTree.markInteraction
    let markDrag = ElementTree.markDrag

    let rec private findRectWithScroll
        (element: Element)
        (result: LayoutResult)
        (scrollAcc: Point)
        (key: string)
        : Rect option =
        if element.Key = Some key then
            Some
                { result.Rect with
                    X = result.Rect.X - scrollAcc.X
                    Y = result.Rect.Y - scrollAcc.Y }
        else
            let offset = HitTest.scrollOffsetOf element

            let nextScroll =
                { X = scrollAcc.X + offset.X
                  Y = scrollAcc.Y + offset.Y }

            let children = List.toArray element.Children
            let count = min children.Length result.Children.Length
            let mutable found = None
            let mutable index = 0

            while found.IsNone && index < count do
                found <- findRectWithScroll children.[index] result.Children.[index] nextScroll key
                index <- index + 1

            found

    let findRectInLayout (element: Element) (result: LayoutResult) (key: string) : Rect option =
        findRectWithScroll element result { X = 0f; Y = 0f } key

    let findSceneViewports (element: Element) (result: LayoutResult) : (string * Rect) list =
        let acc = ResizeArray<string * Rect>()

        let rec walk (node: Element) (nodeResult: LayoutResult) (scrollAcc: Point) =
            match node.Extra.TryFind ElementKeys.SceneViewport with
            | Some(:? string as sceneKey) ->
                acc.Add(
                    sceneKey,
                    { nodeResult.Rect with
                        X = nodeResult.Rect.X - scrollAcc.X
                        Y = nodeResult.Rect.Y - scrollAcc.Y }
                )
            | _ -> ()

            let offset = HitTest.scrollOffsetOf node

            let nextScroll =
                { X = scrollAcc.X + offset.X
                  Y = scrollAcc.Y + offset.Y }

            let children = List.toArray node.Children
            let count = min children.Length nodeResult.Children.Length

            for index in 0 .. count - 1 do
                walk children.[index] nodeResult.Children.[index] nextScroll

        walk element result { X = 0f; Y = 0f }
        acc |> Seq.toList

    type private DragInfo =
        { Payload: obj
          Preview: Element option
          Origin: Point
          SourceKey: string option
          SourcePath: int list option
          OnStart: (unit -> unit) option
          OnEnd: (bool -> unit) option }

    let private applySafeArea (safeArea: Edges) (element: Element) : Element =
        if safeArea = Edges.Zero then
            element
        else
            { Element.Default with
                Kind = Box
                Style =
                    { Element.Default.Style with
                        Width = Some Dim.Fill
                        Height = Some Dim.Fill
                        Padding = safeArea }
                Children = [ element ] }

    let private frameSource = obj ()

    let private sameElement (left: Element) (right: Element) =
        match left.Key, right.Key with
        | Some a, Some b -> a = b
        | _ -> obj.ReferenceEquals(left, right)

    let private attachInteractive
        (window: IWindow)
        (presenter: IPresenter)
        (clearColor: Color)
        (theme: 'model -> Theme)
        (mapInputToMsg: InputEvent -> 'msg option)
        (onLookupReady: ElementRectLookup -> unit)
        (program: Program<'model, 'msg, Element>)
        =

        Logger.info LogArea.Render (obj ()) "Render loop starting"
        Clipboard.attach window.Clipboard
        FileDialog.attach window.FileDialogs

        let layoutLock = obj ()
        let mutable layoutSnapshot: (Element * LayoutResult) option = None
        let mutable currentElement = Element.Default
        let mutable currentResult: LayoutResult option = None
        let mutable cachedElement: Element option = None
        let mutable cachedLayoutNode: LayoutNode option = None
        let mutable cachedResult: LayoutResult option = None
        let mutable cachedMetrics: WindowMetrics option = None
        let mutable cachedTheme: Theme option = None
        let mutable initialized = false
        let mutable focusState = Focus.initial
        let controlState = ControlStateStore()

        let mutable stateModel = Unchecked.defaultof<'model>
        let mutable stateView = Unchecked.defaultof<Element>
        let mutable viewDirty = false
        let mutable modelVersion = 0L
        let mutable inputView: (int64 * Element) option = None
        let mutable appliedFocusRequest: FocusRequest option = None

        let overlayState = DebugOverlayState.create ()
        let mutable overlayConfig = DebugOverlayConfig.defaults

        let profiler, profilePath = FrameProfiler.FromEnvironment()
        let dispatchRef = ref (fun (_: 'msg) -> ())
        let subscriptions = new SubscriptionManager<'msg>(fun msg -> dispatchRef.Value msg)

        let syncSubscriptions () =
            try
                subscriptions.Update(program.Subscribe stateModel)
            with error ->
                Logger.warn LogArea.Elmish (obj ()) (sprintf "Subscribe failed: %O" error)

        let rec dispatchOnUi (msg: 'msg) =
            let oldModel = stateModel

            let newModel, newCmd =
                if profiler.Enabled then
                    profiler.Measure(profiler.MessageName(box msg), "update", (fun () -> program.Update msg stateModel))
                else
                    program.Update msg stateModel

            stateModel <- newModel

            if not (Unchecked.equals oldModel newModel) then
                modelVersion <- modelVersion + 1L
                viewDirty <- true
                syncSubscriptions ()
                window.RequestFrame()

            for cmdF in newCmd do
                cmdF dispatch

        and dispatch (msg: 'msg) =
            if window.Dispatcher.CheckAccess() then
                dispatchOnUi msg
            else
                window.Dispatcher.Post(fun () -> dispatchOnUi msg)

        dispatchRef.Value <- dispatch

        // State the view keeps for itself is not in the model, so its changes ask for a new view here.
        controlState.Changed <-
            fun () ->
                let rebuild () =
                    modelVersion <- modelVersion + 1L
                    viewDirty <- true
                    window.RequestFrame()

                if window.Dispatcher.CheckAccess() then
                    rebuild ()
                else
                    window.Dispatcher.Post rebuild

        let rec findElementByKey (element: Element) (key: string) : Element option =
            if element.Key = Some key then
                Some element
            else
                element.Children |> List.tryPick (fun child -> findElementByKey child key)

        let rec findPathByKey (element: Element) (key: string) (path: int list) : int list option =
            if element.Key = Some key then
                Some path
            else
                element.Children
                |> List.mapi (fun index child -> findPathByKey child key (path @ [ index ]))
                |> List.tryPick id

        let mutable lastSceneViewports: (string * Rect) list = []

        onLookupReady
            { TryFind =
                fun key ->
                    match lock layoutLock (fun () -> layoutSnapshot) with
                    | Some(element, result) -> findRectInLayout element result key
                    | None -> None
              FindSceneViewports =
                fun () ->
                    match lock layoutLock (fun () -> layoutSnapshot) with
                    | Some(element, result) -> findSceneViewports element result
                    | None -> [] }

        let initialize () =
            let initModel, initCmd = program.Init()
            stateModel <- initModel
            initialized <- true
            stateView <- program.View initModel dispatch |> KeyboardNavigation.withKeysIn controlState
            viewDirty <- false

            Logger.info LogArea.Elmish (obj ()) (sprintf "Model initialized, %d commands" initCmd.Length)
            syncSubscriptions ()

            for cmdF in initCmd do
                cmdF dispatch

        let inputTree () =
            if not viewDirty then
                currentElement
            else
                match inputView with
                | Some(version, tree) when version = modelVersion -> tree
                | _ ->
                    let tree =
                        program.View stateModel dispatch |> KeyboardNavigation.withKeysIn controlState

                    inputView <- Some(modelVersion, tree)
                    tree

        let focusedElement () =
            focusState.FocusedKey
            |> Option.bind (fun key -> findElementByKey (inputTree ()) key)
            |> Option.filter KeyboardNavigation.isEnabled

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
                    findElementByKey (inputTree ()) key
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

        let rawKeyRouting () =
            focusedElement () |> Option.exists (fun element -> element.KeyRouting = Raw)

        let mutable caretPlace: Rect option = None

        let syncTextInput () =
            match focusedElement () with
            | Some element when element.OnTextChanged.IsSome || element.OnTextCommitted.IsSome ->
                window.TextInput.Start(element.Text |> Option.defaultValue "")
            | _ -> window.TextInput.Stop()

        /// Tells the input method where the caret was painted, when it moved.
        let placeTextInput () =
            match
                focusedElement ()
                |> Option.bind (fun element -> element.Extra.TryFind ElementKeys.CaretPlace)
            with
            | Some(:? (unit -> Rect option) as place) ->
                let found = place ()

                if found.IsSome && found <> caretPlace then
                    caretPlace <- found
                    window.TextInput.Place found.Value
            | _ -> caretPlace <- None

        let applyFocus (next: Focus.State, actions: Focus.Action list) =
            let changed = next <> focusState
            focusState <- next
            List.iter Focus.apply actions

            if changed then
                syncTextInput ()
                window.RequestFrame()

        let clearFocus () =
            Focus.blur (fun key -> findElementByKey (inputTree ()) key) focusState
            |> applyFocus

        let focusTarget (target: Element) =
            let tree = inputTree ()

            let target =
                target.Key |> Option.bind (findElementByKey tree) |> Option.defaultValue target

            Focus.focus (findElementByKey tree) target focusState |> applyFocus

        let mutable capturedPointer: string option = None
        let mutable pressedPath: int list option = None
        // A press on a draggable element arms a drag; it starts only once the pointer
        // travels past dragThreshold, so a plain click never turns into a drag.
        let mutable pendingDrag: DragInfo option = None
        let mutable activeDrag: DragInfo option = None
        let mutable dragOverPath: int list option = None
        let mutable dragPosition = ({ X = 0f; Y = 0f }: Point)
        let dragThreshold = 4f
        let mutable activeModalKey: string option = None
        let mutable surfaceAvailable = true
        let mutable activeTouch: TouchScroll.ActiveTouch option = None
        let mutable pendingTouchClick: Element option = None
        let mutable flingState: TouchScroll.FlingState option = None

        let rec findModalRoot (element: Element) =
            match element.Extra.TryFind Fenix.Controls.Dialog.ModalKey with
            | Some _ -> Some element
            | None -> element.Children |> List.tryPick findModalRoot

        let pointerChain (point: Point) =
            match currentResult with
            | Some result -> HitTest.findChain currentElement result point
            | None -> []

        let pointerPathChain (point: Point) =
            match currentResult with
            | None -> []
            | Some result -> HitTest.findPathChain currentElement result point

        let buildDragInfo (element: Element) (payload: obj) (origin: Point) (sourcePath: int list option) : DragInfo =
            let preview =
                match element.Extra.TryFind ElementKeys.DragPreview with
                | Some(:? Element as preview) -> Some preview
                | _ -> None

            let onStart =
                match element.Extra.TryFind ElementKeys.OnDragStart with
                | Some(:? (unit -> unit) as handler) -> Some handler
                | _ -> None

            let onEnd =
                match element.Extra.TryFind ElementKeys.OnDragEnd with
                | Some(:? (bool -> unit) as handler) -> Some handler
                | _ -> None

            { Payload = payload
              Preview = preview
              Origin = origin
              SourceKey = element.Key
              SourcePath = sourcePath
              OnStart = onStart
              OnEnd = onEnd }

        let acceptsDragPayload (payload: obj) (element: Element) =
            match element.Extra.TryFind ElementKeys.DropAccepts with
            | Some(:? (obj -> bool) as check) -> check payload
            | _ -> element.Extra.ContainsKey ElementKeys.DropTarget

        let computeDragOverPath (payload: obj) (position: Point) : int list option =
            match currentResult with
            | None -> None
            | Some result ->
                let chain = HitTest.findChain currentElement result position
                let paths = HitTest.findPathChain currentElement result position

                chain
                |> List.mapi (fun index element -> index, element)
                |> List.tryPick (fun (index, element) ->
                    if acceptsDragPayload payload element then
                        List.tryItem index paths
                    else
                        None)

        let autoScrollAt (position: Point) =
            match currentResult with
            | None -> false
            | Some result ->
                let rec walk (element: Element) (res: LayoutResult) (point: Point) (scrollAcc: Point) =
                    if not (res.Rect.Contains point) then
                        []
                    else
                        let offset = HitTest.scrollOffsetOf element

                        let childPoint =
                            { X = point.X + offset.X
                              Y = point.Y + offset.Y }

                        let nextScroll =
                            { X = scrollAcc.X + offset.X
                              Y = scrollAcc.Y + offset.Y }

                        let screenRect =
                            { res.Rect with
                                X = res.Rect.X - scrollAcc.X
                                Y = res.Rect.Y - scrollAcc.Y }

                        let children = List.toArray element.Children
                        let count = min children.Length res.Children.Length

                        let childChain =
                            [| for index in count - 1 .. -1 .. 0 -> index |]
                            |> Array.tryPick (fun index ->
                                let found = walk children.[index] res.Children.[index] childPoint nextScroll
                                if List.isEmpty found then None else Some found)
                            |> Option.defaultValue []

                        childChain @ [ element, screenRect ]

                walk currentElement result position { X = 0f; Y = 0f }
                |> List.tryPick (fun (element, rect) -> element.OnScroll |> Option.map (fun onScroll -> onScroll, rect))
                |> Option.map (fun (onScroll, rect) ->
                    let edgeMargin = 32f
                    let scrollStep = 12f

                    if rect.Height > edgeMargin * 2f then
                        if position.Y - rect.Y < edgeMargin then
                            onScroll scrollStep
                            true
                        elif rect.Y + rect.Height - position.Y < edgeMargin then
                            onScroll -scrollStep
                            true
                        else
                            false
                    else
                        false)
                |> Option.defaultValue false

        let armDrag (pointer: PointerEvent) (chain: Element list) (paths: int list list) =
            pendingDrag <-
                if pointer.ChangedButton = Some Primary then
                    chain
                    |> List.mapi (fun index element -> index, element)
                    |> List.tryPick (fun (index, element) ->
                        element.Extra.TryFind ElementKeys.DragPayload
                        |> Option.map (fun payload ->
                            buildDragInfo element payload pointer.Position (List.tryItem index paths)))
                else
                    None

        let moveDrag (position: Point) =
            match activeDrag, pendingDrag with
            | Some info, _ ->
                dragPosition <- position
                dragOverPath <- computeDragOverPath info.Payload position
                autoScrollAt position |> ignore
                true
            | None, Some info when
                abs (position.X - info.Origin.X) > dragThreshold
                || abs (position.Y - info.Origin.Y) > dragThreshold
                ->
                activeDrag <- Some info
                pendingDrag <- None
                pressedPath <- None
                dragPosition <- position
                info.OnStart |> Option.iter (fun handler -> handler ())
                dragOverPath <- computeDragOverPath info.Payload position
                true
            | _ -> false

        let dropDrag (position: Point) =
            pendingDrag <- None

            match activeDrag with
            | None -> false
            | Some info ->
                activeDrag <- None
                dragOverPath <- None

                let accepted =
                    pointerChain position
                    |> List.exists (fun element ->
                        match element.Extra.TryFind ElementKeys.DropTarget with
                        | Some(:? (obj -> bool) as accept) -> accept info.Payload
                        | _ -> false)

                info.OnEnd |> Option.iter (fun handler -> handler accepted)
                true

        let cancelDrag () =
            pendingDrag <- None

            match activeDrag with
            | None -> false
            | Some info ->
                activeDrag <- None
                dragOverPath <- None
                info.OnEnd |> Option.iter (fun handler -> handler false)
                true

        let routePointerPress (pointer: PointerEvent) =
            let chain = pointerChain pointer.Position
            let paths = pointerPathChain pointer.Position
            armDrag pointer chain paths

            let chain =
                if List.forall KeyboardNavigation.isEnabled chain then
                    chain
                else
                    []

            let scrollbarTarget =
                if pointer.ChangedButton = Some Primary then
                    chain
                    |> List.tryFind (fun element ->
                        match element.Extra.TryFind ElementKeys.ScrollbarHit with
                        | Some(:? (Point -> bool) as over) -> over pointer.Position
                        | _ -> false)
                else
                    None

            match scrollbarTarget with
            | Some target ->
                capturedPointer <- target.Key
                pressedPath <- None
                target.OnPointerDown |> Option.iter (fun handler -> handler pointer.Position)
                true
            | None ->
                let pathOf (target: Element) =
                    chain
                    |> List.tryFindIndex (fun element -> obj.ReferenceEquals(element, target))
                    |> Option.bind (fun index -> List.tryItem index paths)

                let pointerTarget =
                    chain
                    |> List.tryFind (fun element -> element.OnPointerDown.IsSome || element.OnPointerPressed.IsSome)

                let pointerHandled =
                    match pointerTarget with
                    | Some target ->
                        capturedPointer <- target.Key
                        target.OnPointerPressed |> Option.iter (fun handler -> handler pointer)
                        target.OnPointerDown |> Option.iter (fun handler -> handler pointer.Position)
                        true
                    | None ->
                        capturedPointer <- None
                        false

                let clickTarget = chain |> List.tryFind (fun element -> element.OnClick.IsSome)

                let clickHandled =
                    match clickTarget with
                    | Some target ->
                        Logger.verbose
                            LogArea.HitTest
                            (obj ())
                            (sprintf "Hit: %s" (target.Key |> Option.defaultValue "no-key"))

                        match pointer.ChangedButton with
                        | Some Primary -> target.OnClick |> Option.iter (fun handler -> handler ())
                        | _ -> ()

                        focusTarget target
                        true
                    | None ->
                        match pointerTarget with
                        | Some target when target.OnFocus.IsSome -> focusTarget target
                        | _ -> clearFocus ()

                        false

                pressedPath <- clickTarget |> Option.orElse pointerTarget |> Option.bind pathOf

                pointerHandled || clickHandled

        let routePointerRelease (pointer: PointerEvent) =
            let dropped = dropDrag pointer.Position

            let handled =
                match capturedPointer |> Option.bind (fun key -> findElementByKey currentElement key) with
                | Some element when KeyboardNavigation.isEnabled element ->
                    element.OnPointerUp |> Option.iter (fun handler -> handler pointer.Position)
                    element.OnPointerUp.IsSome
                | _ -> false

            capturedPointer <- None
            pressedPath <- None
            handled || dropped

        let tooltipClock = Stopwatch.StartNew()
        let mutable tooltip = Tooltip.initial
        let mutable tooltipTimer: Timer option = None

        let scheduleTooltip () =
            tooltipTimer |> Option.iter (fun timer -> timer.Dispose())

            tooltipTimer <-
                Some(
                    new Timer(
                        (fun _ -> window.Dispatcher.Post(fun () -> window.RequestFrame())),
                        null,
                        Tooltip.delay + System.TimeSpan.FromMilliseconds 20.0,
                        Timeout.InfiniteTimeSpan
                    )
                )

        let updateTooltip (point: Point) chain =
            let now = tooltipClock.Elapsed
            let wasVisible = Tooltip.visible now tooltip
            let previousText = tooltip.Text
            tooltip <- Tooltip.hover now point (Tooltip.textOf chain) tooltip

            if tooltip.Text.IsSome && tooltip.Text <> previousText then
                scheduleTooltip ()

            wasVisible <> Tooltip.visible now tooltip

        let dismissTooltip () =
            let wasVisible = Tooltip.visible tooltipClock.Elapsed tooltip
            tooltip <- Tooltip.dismiss tooltip
            wasVisible

        let mutable hoveredTarget: (string option * Element) option = None
        let mutable hoveredPaths: Set<int list> = Set.empty
        let mutable hoveredCursor: Cursor option = None

        let sameHoverTarget (previous: Element) (next: Element) =
            match previous.Key, next.Key with
            | Some left, Some right -> left = right
            | _ -> obj.ReferenceEquals(previous, next)

        let updateHover (point: Point) =
            let previousPaths = hoveredPaths

            hoveredPaths <- pointerPathChain point |> Set.ofList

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

            let cursorElements =
                match capturedPointer |> Option.bind (findElementByKey currentElement) with
                | Some element -> [ element ]
                | None -> pointerChain point

            let cursor =
                cursorElements
                |> List.tryPick (fun element ->
                    match element.Extra.TryFind ElementKeys.CursorAt with
                    | Some(:? (Point -> Cursor) as resolve) -> Some(resolve point)
                    | _ ->
                        match element.Extra.TryFind ElementKeys.Cursor with
                        | Some(:? Cursor as value) -> Some value
                        | _ -> None)

            let cursorChanged = cursor <> hoveredCursor

            if cursorChanged then
                hoveredCursor <- cursor
                window.Cursor.SetCursor(cursor |> Option.defaultValue Cursor.Default)

            let tooltipChanged = updateTooltip point (pointerChain point)

            changed || cursorChanged || tooltipChanged || previousPaths <> hoveredPaths

        let routePointerMove (pointer: PointerEvent) =
            let hoverChanged = updateHover pointer.Position
            let dragMoved = moveDrag pointer.Position

            let moveHandled =
                match capturedPointer |> Option.bind (fun key -> findElementByKey currentElement key) with
                | Some element ->
                    element.OnPointerMove |> Option.iter (fun handler -> handler pointer.Position)
                    element.OnPointerMove.IsSome
                | None -> false

            hoverChanged || moveHandled || dragMoved

        let scrollAtPosition (position: Point) (delta: float32) =
            match currentResult with
            | Some result ->
                HitTest.findChain currentElement result position
                |> List.tryFind (fun element -> element.OnScroll.IsSome)
                |> Option.map (fun element ->
                    element.OnScroll |> Option.iter (fun f -> f delta)
                    true)
                |> Option.defaultValue false
            | None -> false

        /// A wheel reports notches on every platform, several at once when it turns fast, and
        /// `OnScroll` takes pixels, as it gets them from a finger.
        let wheelPixels (pointer: PointerEvent) =
            let notches =
                if abs pointer.WheelDelta.Y >= abs pointer.WheelDelta.X then
                    pointer.WheelDelta.Y
                else
                    pointer.WheelDelta.X

            notches * Fenix.Controls.ScrollContainer.wheelStep

        let scrollAt (pointer: PointerEvent) =

            let target =
                pointerChain pointer.Position
                |> List.tryFind (fun element -> element.OnWheel.IsSome || element.OnScroll.IsSome)

            match target with
            | Some { OnWheel = Some handler } ->
                handler pointer
                true
            | Some { OnScroll = Some handler } ->
                handler (wheelPixels pointer)
                true
            | _ -> false

        /// The open popup, where it is and where its control is. Only the focused control has one.
        let openPopup () =
            match focusState.FocusedKey, currentResult with
            | Some key, Some result ->
                findElementByKey currentElement key
                |> Option.bind Popup.openOf
                |> Option.bind (fun popup ->
                    findRectInLayout currentElement result key
                    |> Option.map (fun control -> popup, popup.Area window.Metrics.LogicalSize control, control))
            | _ -> None

        /// Gives the pointer to the open popup. True when the page must not get the event.
        let routePopup (pointer: PointerEvent) =
            match openPopup () with
            | None -> false
            | Some(popup, area, control) ->
                let inside = area.Contains pointer.Position

                match pointer.ChangedButton with
                | _ when pointer.WheelDelta.X <> 0f || pointer.WheelDelta.Y <> 0f ->
                    if inside then
                        popup.Scroll area (wheelPixels pointer)

                    inside
                | Some button when pointer.Buttons.Contains button ->
                    if inside then
                        if button = Primary then
                            popup.Choose area pointer.Position
                    elif not (control.Contains pointer.Position) then
                        popup.Close()

                    inside
                | Some button ->
                    // The page still gets the release, to let go of the control that was pressed.
                    if inside && button = Primary then
                        popup.Choose area pointer.Position

                    false
                | None when inside ->
                    popup.Hover area pointer.Position

                    if not hoveredPaths.IsEmpty then
                        updateHover { X = -1f; Y = -1f } |> ignore

                    if hoveredCursor <> Some Cursor.Hand then
                        hoveredCursor <- Some Cursor.Hand
                        window.Cursor.SetCursor Cursor.Hand

                    true
                | None -> false

        let routeTouch (pointer: PointerEvent) =
            let mutable handled = false
            let mutable needsRepaint = false

            if pointer.ChangedButton = Some Primary && pointer.Buttons.Contains Primary then
                let wasFlinging = flingState.IsSome
                flingState <- None
                hoveredPaths <- Set.empty

                let chain = pointerChain pointer.Position

                let chain =
                    if List.forall KeyboardNavigation.isEnabled chain then
                        chain
                    else
                        []

                let paths = pointerPathChain pointer.Position

                let pathOf (target: Element) =
                    chain
                    |> List.tryFindIndex (fun element -> obj.ReferenceEquals(element, target))
                    |> Option.bind (fun index -> List.tryItem index paths)

                let overScrollbar =
                    chain
                    |> List.exists (fun element ->
                        match element.Extra.TryFind ElementKeys.ScrollbarHit with
                        | Some(:? (Point -> bool) as over) -> over pointer.Position
                        | _ -> false)

                let pointerTarget =
                    chain
                    |> List.tryFind (fun element ->
                        (element.OnPointerDown.IsSome || element.OnPointerPressed.IsSome)
                        && not (element.Extra.ContainsKey ElementKeys.ScrollbarHit))

                let clickTarget = chain |> List.tryFind (fun element -> element.OnClick.IsSome)
                let hasScrollTarget = chain |> List.exists (fun element -> element.OnScroll.IsSome)

                if wasFlinging && hasScrollTarget then
                    capturedPointer <- None
                    pressedPath <- None
                    pendingTouchClick <- None

                    activeTouch <-
                        Some(TouchScroll.beginTouch pointer.Id pointer.Position pointer.Timestamp hasScrollTarget)

                    handled <- true
                    needsRepaint <- true
                else
                    pressedPath <- clickTarget |> Option.orElse pointerTarget |> Option.bind pathOf

                    match pointerTarget with
                    | Some target ->
                        capturedPointer <- target.Key
                        target.OnPointerPressed |> Option.iter (fun handler -> handler pointer)
                        target.OnPointerDown |> Option.iter (fun handler -> handler pointer.Position)

                        if target.OnFocus.IsSome then
                            focusTarget target
                        else
                            match clickTarget with
                            | Some clickable -> focusTarget clickable
                            | None -> ()

                        activeTouch <- None
                        pendingTouchClick <- None
                        handled <- true
                        needsRepaint <- true
                    | None ->
                        capturedPointer <- None
                        pendingTouchClick <- (if overScrollbar then None else clickTarget)

                        activeTouch <-
                            Some(TouchScroll.beginTouch pointer.Id pointer.Position pointer.Timestamp hasScrollTarget)

                        handled <- clickTarget.IsSome || hasScrollTarget
                        needsRepaint <- pressedPath.IsSome
            elif pointer.ChangedButton.IsNone && pointer.Buttons.Contains Primary then
                hoveredPaths <- Set.empty

                match capturedPointer |> Option.bind (fun key -> findElementByKey currentElement key) with
                | Some element ->
                    element.OnPointerMove |> Option.iter (fun handler -> handler pointer.Position)
                    handled <- element.OnPointerMove.IsSome
                    needsRepaint <- element.OnPointerMove.IsSome
                | None ->
                    match activeTouch with
                    | Some touch when touch.Id = pointer.Id ->
                        let updated, delta = TouchScroll.moveTouch touch pointer.Position pointer.Timestamp

                        activeTouch <- Some updated

                        if updated.IsScrolling then
                            pressedPath <- None
                            pendingTouchClick <- None

                        match delta with
                        | Some scrollDelta ->
                            let scrolled = scrollAtPosition pointer.Position scrollDelta
                            handled <- scrolled || updated.IsScrolling
                            needsRepaint <- scrolled || updated.IsScrolling
                        | None ->
                            handled <- updated.IsScrolling
                            needsRepaint <- updated.IsScrolling
                    | _ -> ()
            elif pointer.ChangedButton = Some Primary && not (pointer.Buttons.Contains Primary) then
                let wasActive = pressedPath.IsSome || activeTouch.IsSome || capturedPointer.IsSome

                pressedPath <- None
                hoveredPaths <- Set.empty

                if capturedPointer.IsSome then
                    let released = routePointerRelease pointer
                    activeTouch <- None
                    pendingTouchClick <- None
                    handled <- released || wasActive
                    needsRepaint <- released || wasActive
                else
                    match activeTouch with
                    | Some touch when touch.Id = pointer.Id ->
                        if touch.IsScrolling then
                            flingState <- TouchScroll.endTouch touch
                            activeTouch <- None
                            pendingTouchClick <- None
                            handled <- true
                            needsRepaint <- true
                        else
                            let chain = pointerChain pointer.Position

                            let target =
                                pendingTouchClick
                                |> Option.bind (fun pending ->
                                    chain |> List.tryFind (fun candidate -> sameElement pending candidate))

                            match target with
                            | Some element when KeyboardNavigation.isEnabled element ->
                                element.OnClick |> Option.iter (fun handler -> handler ())
                                focusTarget element
                                handled <- true
                            | _ -> clearFocus ()

                            activeTouch <- None
                            pendingTouchClick <- None
                            needsRepaint <- wasActive
                    | _ ->
                        activeTouch <- None
                        pendingTouchClick <- None
                        needsRepaint <- wasActive
            else
                let hadState =
                    pressedPath.IsSome
                    || activeTouch.IsSome
                    || capturedPointer.IsSome
                    || flingState.IsSome

                activeTouch <- None
                pendingTouchClick <- None
                pressedPath <- None
                capturedPointer <- None
                flingState <- None
                hoveredPaths <- Set.empty
                handled <- hadState
                needsRepaint <- hadState

            handled, needsRepaint

        let handleEvent (evt: InputEvent) =
            Logger.verboseLazy LogArea.Input frameSource (fun () -> sprintf "Input: %A" (evt.GetType().Name))
            let mutable consumed = false
            let mutable repaint = false

            let tooltipRepaint =
                match evt with
                | Key _ -> dismissTooltip ()
                | Pointer pointer when
                    pointer.ChangedButton.IsSome
                    || pointer.WheelDelta.X <> 0f
                    || pointer.WheelDelta.Y <> 0f
                    ->
                    dismissTooltip ()
                | _ -> false

            match evt with
            | Key { Key = Escape } when (openPopup ()).IsSome ->
                openPopup () |> Option.iter (fun (popup, _, _) -> popup.Close())
                consumed <- true
                repaint <- true
            | Pointer pointer when routePopup pointer ->
                consumed <- true
                repaint <- true
            | Key keyEvent ->
                let key, modifiers = keyEvent.Key, keyEvent.Modifiers
                let raw = rawKeyRouting ()
                let clipboardModifier = (modifiers.Ctrl || modifiers.Meta) && not modifiers.Alt

                if clipboardModifier && not raw then
                    match focusedElement (), key with
                    | Some element, KeyC when element.OnCopy.IsSome ->
                        element.OnCopy |> Option.iter (fun f -> writeClipboard (f ()))
                        consumed <- true
                        repaint <- true
                    | Some element, KeyX when element.OnCut.IsSome ->
                        element.OnCut |> Option.iter (fun f -> writeClipboard (f ()))
                        consumed <- true
                        repaint <- true
                    | Some element, KeyV when element.OnPaste.IsSome ->
                        element.Key
                        |> Option.iter (fun focusedKey ->
                            pasteFromClipboard focusedKey
                            consumed <- true
                            repaint <- true)
                    | _ -> ()

                if not consumed then
                    let keyboardTree =
                        if focusState.FocusedKey.IsSome || key = Escape || key = Tab then
                            inputTree ()
                        else
                            currentElement

                    if not raw && key = Escape && cancelDrag () then
                        consumed <- true
                        repaint <- true

                    let typing = focusedElement () |> Option.exists KeyboardNavigation.isTextField

                    // A held key repeats, and an action asked for once must not run ten times.
                    if
                        not raw
                        && not consumed
                        && not keyEvent.IsRepeat
                        && (modifiers.Ctrl || modifiers.Meta || modifiers.Alt || not typing)
                    then
                        let ownerIn tree =
                            findModalRoot tree
                            |> Option.defaultValue tree
                            |> KeyboardNavigation.findShortcut (KeyChord.ofEvent key modifiers)

                        // The painted tree answers whether the key is a shortcut at all; only then is a fresh tree worth
                        // building, so the click runs on the current model.
                        ownerIn currentElement
                        |> Option.bind (fun _ -> ownerIn (inputTree ()))
                        |> Option.iter (fun element ->
                            if KeyboardNavigation.isTextField element then
                                focusTarget element
                            else
                                element.OnClick |> Option.iter (fun click -> click ())

                            consumed <- true
                            repaint <- true)

                    if not raw && not consumed then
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
                            let scope = findModalRoot keyboardTree |> Option.defaultValue keyboardTree

                            let focusable = KeyboardNavigation.collectFocusable scope

                            let next =
                                KeyboardNavigation.findNextFocusable
                                    focusable
                                    focusState.FocusedKey
                                    (not modifiers.Shift)

                            next |> Option.iter focusTarget

                            match activeDrag, next with
                            | Some info, Some target ->
                                dragOverPath <-
                                    if acceptsDragPayload info.Payload target then
                                        target.Key |> Option.bind (fun k -> findPathByKey keyboardTree k [])
                                    else
                                        None

                                repaint <- true
                            | _ -> ()
                        | Enter ->
                            focusedElement ()
                            |> Option.iter (fun element ->
                                element.OnClick |> Option.iter (fun f -> f ())
                                repaint <- element.OnClick.IsSome)
                        | Space ->
                            match focusedElement () with
                            | Some element when element.OnTextChanged.IsNone && element.OnTextCommitted.IsNone ->
                                match activeDrag with
                                | None ->
                                    match element.Extra.TryFind ElementKeys.DragPayload with
                                    | Some payload ->
                                        let sourcePath =
                                            element.Key |> Option.bind (fun k -> findPathByKey keyboardTree k [])

                                        let info = buildDragInfo element payload { X = 0f; Y = 0f } sourcePath
                                        activeDrag <- Some info
                                        info.OnStart |> Option.iter (fun handler -> handler ())
                                        repaint <- true
                                    | None ->
                                        element.OnClick |> Option.iter (fun f -> f ())
                                        repaint <- element.OnClick.IsSome
                                | Some info ->
                                    match element.Extra.TryFind ElementKeys.DropTarget with
                                    | Some(:? (obj -> bool) as accept) ->
                                        let accepted = accept info.Payload
                                        activeDrag <- None
                                        dragOverPath <- None
                                        info.OnEnd |> Option.iter (fun handler -> handler accepted)
                                        repaint <- true
                                    | _ ->
                                        element.OnClick |> Option.iter (fun f -> f ())
                                        repaint <- element.OnClick.IsSome
                            | _ -> ()
                        | _ -> ()

                    if not consumed then
                        match findModalRoot keyboardTree, key with
                        | Some modal, Escape ->
                            modal.OnKeyDown |> Option.iter (fun handler -> handler key modifiers)
                            consumed <- modal.OnKeyDown.IsSome
                            repaint <- repaint || modal.OnKeyDown.IsSome
                        | _ ->
                            match focusedElement () with
                            | Some element ->
                                element.OnKeyDown |> Option.iter (fun f -> f key modifiers)
                                repaint <- repaint || element.OnKeyDown.IsSome
                            | None -> ()
            | Pointer pointer when pointer.Kind = Touch ->
                let touchConsumed, touchRepaint = routeTouch pointer
                consumed <- touchConsumed
                repaint <- touchRepaint
            | Pointer pointer when pointer.WheelDelta.X <> 0f || pointer.WheelDelta.Y <> 0f ->
                repaint <- scrollAt pointer
            | Pointer pointer when pointer.ChangedButton.IsSome ->
                let pressed =
                    match pointer.ChangedButton with
                    | Some button -> pointer.Buttons.Contains button
                    | None -> false

                let wasUiPress = pressedPath.IsSome

                let routed =
                    if pressed then
                        routePointerPress pointer
                    else
                        routePointerRelease pointer

                if routed || (not pressed && wasUiPress) then
                    consumed <- true

                repaint <- routed
            | Pointer pointer -> repaint <- routePointerMove pointer
            | TextCommitted text ->
                match focusedElement () with
                | Some element ->
                    match element.OnTextCommitted with
                    | Some commit ->
                        commit text
                        repaint <- true
                    | None ->
                        element.OnTextChanged |> Option.iter (fun f -> f text)
                        repaint <- element.OnTextChanged.IsSome
                | None -> ()
            | CompositionChanged composition ->
                window.TextInput.Update composition

                match focusedElement () with
                | Some element ->
                    element.OnCompositionChanged |> Option.iter (fun f -> f composition)
                    repaint <- element.OnCompositionChanged.IsSome
                | None -> ()
            | CompositionEnded ->
                match focusedElement () with
                | Some element ->
                    element.OnCompositionEnded |> Option.iter (fun f -> f ())
                    repaint <- element.OnCompositionEnded.IsSome
                | None -> ()

            if not consumed then
                match mapInputToMsg evt with
                | Some msg -> dispatch msg
                | None -> ()

            if repaint || tooltipRepaint then
                window.RequestFrame()

        if window.Dispatcher.CheckAccess() then
            initialize ()
        else
            window.Dispatcher.Post initialize

        let inputSubscription = window.InputEvents.Subscribe(handleEvent)

        let windowSubscription =
            window.WindowEvents.Subscribe(fun evt ->
                match evt with
                | MetricsChanged _ -> window.RequestFrame()
                | SurfaceChanged SurfaceAvailable ->
                    surfaceAvailable <- true
                    window.RequestFrame()
                | SurfaceChanged SurfaceUnavailable -> surfaceAvailable <- false
                | VisibilityChanged true -> window.RequestFrame()
                | _ -> ())

        let appSubscription =
            window.ApplicationEvents.Subscribe(fun evt ->
                match evt with
                | Resumed
                | Activated -> window.RequestFrame()
                | _ -> ())

        let mutable frameCount = 0

        let retainedPresenter =
            match presenter with
            | :? IRetainedPresenter as retained -> Some retained
            | _ -> None

        let frameSubscription =
            window.Scheduler.FrameRequested.Subscribe(fun (timestamp, elapsed) ->
                if surfaceAvailable then
                    let mutable flingContinues = false

                    match flingState with
                    | Some fling ->
                        let dt = float32 (max 0.001 (min 0.05 elapsed.TotalSeconds))
                        let deltaY, nextFling = TouchScroll.stepFling dt fling
                        flingState <- nextFling

                        if deltaY <> 0f then
                            if scrollAtPosition fling.Position deltaY then
                                flingContinues <- nextFling.IsSome
                            else
                                flingState <- None
                        else
                            flingContinues <- nextFling.IsSome
                    | None -> ()

                    let metrics = window.Metrics

                    let frameInfo =
                        { Timestamp = timestamp
                          Elapsed = elapsed
                          Metrics = metrics }

                    let frameStart = System.Diagnostics.Stopwatch.GetTimestamp()

                    let uiUnchanged =
                        not viewDirty
                        && cachedResult.IsSome
                        && flingState.IsNone
                        && not overlayConfig.Enabled

                    let canvas =
                        match retainedPresenter with
                        | Some retained when uiUnchanged && retained.TryPresentRetained frameInfo -> None
                        | _ -> presenter.BeginFrame frameInfo

                    match canvas with
                    | None -> ()
                    | Some canvas ->
                        try
                            try
                                frameCount <- frameCount + 1
                                let frame = frameCount

                                Logger.debugLazy LogArea.Render frameSource (fun () ->
                                    sprintf "Render callback entry (frame %d)" frame)

                                let size = metrics.LogicalSize

                                if viewDirty then
                                    Logger.debugLazy LogArea.Elmish frameSource (fun () ->
                                        sprintf "View recomputed (frame %d)" frame)

                                    stateView <-
                                        match inputView with
                                        | Some(version, tree) when version = modelVersion -> tree
                                        | _ ->
                                            profiler.Measure(
                                                "view",
                                                "frame",
                                                fun () ->
                                                    program.View stateModel dispatch
                                                    |> KeyboardNavigation.withKeysIn controlState
                                            )

                                    inputView <- None
                                    viewDirty <- false

                                let activeTheme = if initialized then theme stateModel else Theme.Default

                                let themeChanged =
                                    match cachedTheme with
                                    | Some previous -> previous <> activeTheme
                                    | None -> true

                                let effectiveView = applySafeArea metrics.SafeArea stateView
                                let themedView = injectTheme activeTheme effectiveView

                                canvas.Clear clearColor

                                Logger.debugLazy LogArea.Render frameSource (fun () ->
                                    sprintf "Canvas cleared (frame %d)" frame)

                                let elementChanged =
                                    match cachedElement with
                                    | Some prev -> not (obj.ReferenceEquals(prev, stateView))
                                    | None -> true

                                let safeAreaChanged =
                                    match cachedMetrics with
                                    | Some prev -> prev.SafeArea <> metrics.SafeArea
                                    | None -> metrics.SafeArea <> Edges.Zero

                                let metricsChanged =
                                    match cachedMetrics with
                                    | Some prev ->
                                        prev.LogicalSize <> size
                                        || prev.ScaleFactor <> metrics.ScaleFactor
                                        || prev.SafeArea <> metrics.SafeArea
                                    | None -> true

                                match cachedMetrics with
                                | Some previous when previous.ScaleFactor <> metrics.ScaleFactor ->
                                    controlState.MeasureGeneration <- controlState.MeasureGeneration + 1
                                | _ -> ()

                                if elementChanged || themeChanged || safeAreaChanged then
                                    Measure.resetStats ()
                                    let mt txt ts = canvas.MeasureText(txt, ts)

                                    cachedLayoutNode <-
                                        Some(
                                            profiler.Measure(
                                                "toLayout",
                                                "frame",
                                                fun () -> ToLayout.toLayoutNode mt themedView
                                            )
                                        )

                                    cachedElement <- Some stateView
                                    cachedTheme <- Some activeTheme

                                let layoutMs =
                                    if metricsChanged || elementChanged || themeChanged then
                                        Logger.debugLazy LogArea.Layout frameSource (fun () ->
                                            sprintf
                                                "Starting layout (frame %d, metricsChanged=%b, elementChanged=%b, themeChanged=%b)"
                                                frame
                                                metricsChanged
                                                elementChanged
                                                themeChanged)

                                        let sw = Stopwatch.StartNew()

                                        let r =
                                            profiler.Measure(
                                                "layout",
                                                "frame",
                                                fun () -> LayoutCompute.compute size cachedLayoutNode.Value
                                            )

                                        sw.Stop()
                                        cachedResult <- Some r
                                        cachedMetrics <- Some metrics

                                        Logger.debugLazy LogArea.Layout frameSource (fun () ->
                                            sprintf "Layout total: %dms (frame %d)" sw.ElapsedMilliseconds frame)

                                        float sw.ElapsedMilliseconds
                                    else
                                        0.0

                                let result = cachedResult.Value
                                currentElement <- effectiveView
                                currentResult <- Some result
                                lock layoutLock (fun () -> layoutSnapshot <- Some(effectiveView, result))
                                let viewports = findSceneViewports effectiveView result

                                if viewports <> lastSceneViewports then
                                    lastSceneViewports <- viewports
                                    window.RequestFrame()

                                let modalRoot = findModalRoot currentElement

                                let modalKey =
                                    modalRoot
                                    |> Option.map (fun element -> element.Key |> Option.defaultValue "modal")

                                if modalKey <> activeModalKey then
                                    activeModalKey <- modalKey

                                    match modalRoot with
                                    | Some root ->
                                        KeyboardNavigation.collectFocusable root
                                        |> List.tryHead
                                        |> Option.iter focusTarget
                                    | None -> ()

                                match stateView.Extra.TryFind ElementKeys.FocusRequest with
                                | Some(:? FocusRequest as request) when appliedFocusRequest <> Some request ->
                                    let scope = modalRoot |> Option.defaultValue currentElement

                                    KeyboardNavigation.collectFocusable scope
                                    |> List.tryFind (fun element -> element.Key = Some request.Key)
                                    |> Option.iter (fun element ->
                                        appliedFocusRequest <- Some request
                                        focusTarget element)
                                | _ -> ()

                                let mt txt ts = canvas.MeasureText(txt, ts)

                                let pressedPaths =
                                    pressedPath |> Option.map Set.singleton |> Option.defaultValue Set.empty

                                let dragSourceKey = activeDrag |> Option.bind (fun info -> info.SourceKey)
                                let dragSourcePath = activeDrag |> Option.bind (fun info -> info.SourcePath)

                                let painted =
                                    themedView
                                    |> markInteraction hoveredPaths pressedPaths []
                                    |> markDrag dragOverPath dragSourceKey dragSourcePath []
                                    |> markFocus focusState.FocusedKey

                                profiler.Measure("paint", "frame", (fun () -> Paint.paint mt canvas painted result))
                                placeTextInput ()

                                openPopup ()
                                |> Option.iter (fun (popup, area, _) -> popup.Paint activeTheme canvas area)

                                match activeDrag |> Option.bind (fun info -> info.Preview) with
                                | Some preview ->
                                    // Laid out on its own and centred on the pointer, so the
                                    // preview never shifts the page under it.
                                    let node = ToLayout.toLayoutNode mt preview
                                    let previewResult = LayoutCompute.compute size node
                                    let rect = previewResult.Rect

                                    canvas.PushTransform(
                                        System.Numerics.Matrix3x2.CreateTranslation(
                                            dragPosition.X - rect.Width / 2f - rect.X,
                                            dragPosition.Y - rect.Height / 2f - rect.Y
                                        )
                                    )

                                    Paint.paint mt canvas preview previewResult
                                    canvas.PopTransform()
                                | _ -> ()

                                if Tooltip.visible tooltipClock.Elapsed tooltip then
                                    Tooltip.paint (theme stateModel) canvas size tooltip

                                DebugOverlay.update overlayState layoutMs result
                                DebugOverlay.render canvas overlayConfig overlayState size

                                if frameCount = 1 then
                                    Logger.info LogArea.Render (obj ()) (sprintf "First frame rendered successfully")
                            with ex ->
                                Logger.error LogArea.Render (obj ()) (sprintf "Frame %d failed: %O" frameCount ex)

                                reraise ()
                        finally
                            profiler.Measure("present", "frame", presenter.EndFrame)

                            profiler.Record(
                                "frame",
                                "frame",
                                frameStart,
                                System.Diagnostics.Stopwatch.GetTimestamp() - frameStart
                            )

                    if flingContinues then
                        window.RequestFrame())

        window.RequestFrame()

        let mutable profileFlushed = false

        let flushProfile () =
            match profilePath with
            | Some path when profiler.Enabled && not profileFlushed ->
                profileFlushed <- true

                try
                    profiler.WriteTrace path
                    eprintfn "%s" (profiler.SummaryText())
                    eprintfn "Trace: %s (open in https://ui.perfetto.dev)" path
                with error ->
                    Logger.warn LogArea.Render (obj ()) (sprintf "Writing profile failed: %O" error)
            | _ -> ()

        let onProcessExit = EventHandler(fun _ _ -> flushProfile ())
        AppDomain.CurrentDomain.ProcessExit.AddHandler onProcessExit

        let quitTimer =
            match Double.TryParse(Environment.GetEnvironmentVariable "FENIX_QUIT_AFTER") with
            | true, seconds when seconds > 0.0 ->
                new Timer(
                    (fun _ -> window.Dispatcher.Post(fun () -> window.Close())),
                    null,
                    TimeSpan.FromSeconds seconds,
                    Timeout.InfiniteTimeSpan
                )
                :> IDisposable
            | _ ->
                { new IDisposable with
                    member _.Dispose() = () }

        let mutable disposed = false

        { new IDisposable with
            member _.Dispose() =
                if not disposed then
                    disposed <- true
                    frameSubscription.Dispose()
                    appSubscription.Dispose()
                    windowSubscription.Dispose()
                    inputSubscription.Dispose()
                    tooltipTimer |> Option.iter (fun timer -> timer.Dispose())
                    quitTimer.Dispose()
                    subscriptions.Dispose()
                    flushProfile ()
                    AppDomain.CurrentDomain.ProcessExit.RemoveHandler onProcessExit }

    let attachWithTheme
        (window: IWindow)
        (presenter: IPresenter)
        (clearColor: Color)
        (theme: 'model -> Theme)
        (mapInputToMsg: InputEvent -> 'msg option)
        (program: Program<'model, 'msg, Element>)
        : IDisposable =
        attachInteractive window presenter clearColor theme mapInputToMsg ignore program

    let attach
        (window: IWindow)
        (presenter: IPresenter)
        (clearColor: Color)
        (theme: Theme)
        (mapInputToMsg: InputEvent -> 'msg option)
        (program: Program<'model, 'msg, Element>)
        : IDisposable =
        attachWithTheme window presenter clearColor (fun _ -> theme) mapInputToMsg program

    let runWithLookup
        (window: IWindow)
        (presenter: IPresenter)
        (clearColor: Color)
        (theme: 'model -> Theme)
        (mapInputToMsg: InputEvent -> 'msg option)
        (view: 'model -> ('msg -> unit) -> Element)
        (onLookupReady: ElementRectLookup -> unit)
        (program: Program<'model, 'msg, Element>)
        =
        match Inspection.tryRequest () with
        | Some request ->
            match Inspection.write window presenter request theme view program with
            | Ok(report: InspectionReport) ->
                Logger.info
                    LogArea.Render
                    (obj ())
                    (sprintf "Inspection written: %s (%d nodes)" report.Output report.Nodes)
            | Error message -> Logger.error LogArea.Render (obj ()) ("Inspection failed: " + message)
        | None ->
            use _session =
                attachInteractive window presenter clearColor theme mapInputToMsg onLookupReady program

            window.Scheduler.Run()

    let runWithTheme
        (window: IWindow)
        (presenter: IPresenter)
        (clearColor: Color)
        (theme: 'model -> Theme)
        (mapInputToMsg: InputEvent -> 'msg option)
        (view: 'model -> ('msg -> unit) -> Element)
        (program: Program<'model, 'msg, Element>)
        =
        runWithLookup window presenter clearColor theme mapInputToMsg view ignore program

    let run
        (window: IWindow)
        (presenter: IPresenter)
        (clearColor: Color)
        (theme: Theme)
        (mapInputToMsg: InputEvent -> 'msg option)
        (view: 'model -> ('msg -> unit) -> Element)
        (program: Program<'model, 'msg, Element>)
        =
        runWithTheme window presenter clearColor (fun _ -> theme) mapInputToMsg view program
