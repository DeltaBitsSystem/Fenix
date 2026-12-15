namespace Fenix.IDE

open System
open System.IO
open System.Text.Json
open System.Threading
open Fenix.Core
open Fenix.Dsl
open Fenix.Layout
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation
open Fenix.Presentation.WebGPU.Sdl
open Fenix.Render
open Fenix.Elmish
open Fenix.Controls
open Fenix.Controls.Editor
open Fenix.Designer

type private VerificationStep =
    { Name: string
      Start: unit -> unit
      Ready: IdeState -> bool
      Check: IdeState -> unit
      Capture: bool }

module StudioVerification =
    let private require condition message =
        if not condition then
            failwith message

    let run outputDirectory withNuget =
        let output = Path.GetFullPath outputDirectory

        require
            (not (Directory.Exists output))
            "El directorio de verificacion debe ser nuevo; no se modifica un fixture anterior."

        Directory.CreateDirectory output |> ignore
        Logger.setSink (StdErrSink(LogLevel.Information, []) :> ILogSink)

        let unwrap result =
            match result with
            | Ok value -> value
            | Result.Error message -> failwith message

        let desktop =
            DesktopWorkspace.create (Path.Combine(output, "desktop")) (Some "NativeFixture")
            |> unwrap

        let tests =
            ProjectSystem.createProjectAt (Path.Combine(output, "tests")) (Some "NativeTests")
            |> unwrap

        let testCode =
            "module Program\nopen Expecto\n[<EntryPoint>]\nlet main args = runTestsWithCLIArgs [] args (testCase \"native Studio fixture\" (fun () -> Expect.equal (2 + 2) 4 \"real test\"))\n"

        let runSetup request =
            let result = ProcessRunner.run ignore CancellationToken.None request
            require (result.ExitCode = 0) (result.Output |> List.map (fun line -> line.Text) |> String.concat "\n")

        let review = Path.Combine(output, "review")
        let repository = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "../.."))
        runSetup (LocalTools.request "git" [ "clone"; "--shared"; "--local"; repository; review ] output)
        let reviewProject = Path.Combine(review, "src/Fenix.IDE/Fenix.IDE.fsproj")
        File.AppendAllText(Path.Combine(review, "src/Fenix.IDE/Program.fs"), "\n")
        let previousRecent = Environment.GetEnvironmentVariable "FENIX_RECENT_PATH"
        Environment.SetEnvironmentVariable("FENIX_RECENT_PATH", Path.Combine(output, "recent.json"))
        use application = new SdlApplicationHost()

        let host =
            (application :> IApplicationHost)
                .CreateWindow("Fenix Studio — native verification fixture", { Width = 1440f; Height = 900f })

        use actualPresenter = new WebGpuSdlPresenter(host, None)
        IdeRuntime.setDispatcher host.Dispatcher
        let injected = Event<InputEvent>()
        let inputs = Observable.merge host.InputEvents injected.Publish

        let window =
            { new IWindow with
                member _.Id = host.Id

                member _.Title
                    with get () = host.Title
                    and set value = host.Title <- value

                member _.Metrics = host.Metrics
                member _.ApplicationEvents = host.ApplicationEvents
                member _.WindowEvents = host.WindowEvents
                member _.InputEvents = inputs
                member _.Clipboard = host.Clipboard
                member _.Cursor = host.Cursor
                member _.TextInput = host.TextInput
                member _.Dispatcher = host.Dispatcher
                member _.Scheduler = host.Scheduler
                member _.Show() = host.Show()
                member _.Hide() = host.Hide()
                member _.RequestFrame() = host.RequestFrame()
                member _.Resize size = host.Resize size
                member _.SetFullscreen value = host.SetFullscreen value
                member _.Close() = host.Close()
                member _.Dispose() = () }

        let mutable current: IdeState option = None
        let mutable viewTree = Element.Default
        let mutable canvas: ICanvas option = None
        let mutable send: IdeMsg -> unit = ignore
        let mutable failure: string option = None
        let records = ResizeArray<string>()

        let none =
            { Ctrl = false
              Shift = false
              Alt = false
              Meta = false }

        let key key modifiers =
            injected.Trigger(
                Key
                    { Key = key
                      NativeCode = 0
                      IsRepeat = false
                      Modifiers = modifiers
                      Timestamp = 0L }
            )

        let ctrl keyCode = key keyCode { none with Ctrl = true }

        let pointer point pressed =
            let buttons = if pressed then Set.singleton Primary else Set.empty
            let pressure = if pressed then 1f else 0f

            injected.Trigger(
                Pointer
                    { Id = 0L
                      Kind = Mouse
                      Position = point
                      ChangedButton = Some Primary
                      Buttons = buttons
                      Pressure = Some pressure
                      WheelDelta = { X = 0f; Y = 0f }
                      Modifiers = none
                      Timestamp = 0L }
            )

        let rec findRect predicate (element: Element) (layout: LayoutResult) =
            if predicate element then
                Some layout.Rect
            else
                List.zip element.Children (Array.toList layout.Children)
                |> List.tryPick (fun (child, childLayout) -> findRect predicate child childLayout)

        let controlRect predicate =
            let measurement =
                canvas
                |> Option.defaultWith (fun () -> failwith "No native frame has been painted.")

            let measure text style = measurement.MeasureText(text, style)

            let layout =
                ToLayout.toLayoutNode measure viewTree
                |> LayoutCompute.compute host.Metrics.LogicalSize

            findRect predicate viewTree layout
            |> Option.defaultWith (fun () -> failwith "Native control not found.")

        let click predicate =
            let rect = controlRect predicate

            let point =
                { X = rect.X + rect.Width / 2f
                  Y = rect.Y + rect.Height / 2f }

            pointer point true
            pointer point false

        let rec containsText text (element: Element) =
            element.Text = Some text || element.Children |> List.exists (containsText text)

        let clickLabel label =
            click (fun element -> element.Kind = ElementKind.Button && containsText label element)

        let clickKey value =
            click (fun element -> element.Key = Some value)

        let setField field value =
            clickKey field
            ctrl KeyA
            injected.Trigger(TextCommitted value)

        let ready _ = true

        let idle state =
            not (ProcessState.isActive state.Process)

        let succeeded state =
            require (state.Process.Status = ProcessFinished 0) state.StatusMessage

        let mutable originalText = ""
        let mutable sidebarBefore = 0f

        let step name start ready check capture =
            { Name = name
              Start = start
              Ready = ready
              Check = check
              Capture = capture }

        let steps =
            [ step
                  "01-open"
                  ignore
                  (fun state -> state.Documents.ContainsKey "Program.fs")
                  (fun state -> originalText <- CodeEditorState.text state.Documents.["Program.fs"])
                  true
              step
                  "02-edit-native-input"
                  (fun () ->
                      clickKey "codeEditor"
                      key End none
                      injected.Trigger(TextCommitted " "))
                  ready
                  (fun state -> require state.Project.Files.[1].IsDirty "Native text input did not dirty the buffer.")
                  true
              step
                  "02a-dirty-close"
                  (fun () -> ctrl KeyW)
                  ready
                  (fun state -> require state.PendingClose.IsSome "Dirty close did not prompt.")
                  true
              step
                  "02b-cancel-close"
                  (fun () -> clickLabel "Cancelar")
                  ready
                  (fun state ->
                      require
                          (state.PendingClose.IsNone && state.Documents.ContainsKey "Program.fs")
                          "Cancel did not preserve the buffer.")
                  false
              step
                  "03-save-shortcut"
                  (fun () -> ctrl KeyS)
                  ready
                  (fun state ->
                      require (not (state.Project.Files |> List.exists (fun file -> file.IsDirty))) state.StatusMessage)
                  false
              step
                  "03a-file-menu"
                  (fun () -> clickLabel "Archivo")
                  ready
                  (fun state -> require state.FileMenuOpen "File menu did not open.")
                  true
              step
                  "03b-new-project-dialog"
                  (fun () -> clickLabel "Nuevo proyecto")
                  ready
                  (fun state -> require state.ProjectDialog.IsSome "New project dialog did not open.")
                  true
              step
                  "03c-cancel-project-dialog"
                  (fun () -> clickLabel "Cancelar")
                  ready
                  (fun state -> require state.ProjectDialog.IsNone "Cancel project failed.")
                  false
              step
                  "03d-format"
                  (fun () -> key KeyF { none with Ctrl = true; Alt = true })
                  (fun state -> not (state.StatusMessage.StartsWith "Formateando"))
                  (fun state -> require (state.StatusMessage.StartsWith "Formato F# completado") state.StatusMessage)
                  true
              step
                  "03e-save-format"
                  (fun () -> key KeyS { none with Ctrl = true; Shift = true })
                  ready
                  (fun state ->
                      require (not (state.Project.Files |> List.exists (fun file -> file.IsDirty))) state.StatusMessage)
                  false
              step
                  "03f-search"
                  (fun () -> ctrl KeyF)
                  ready
                  (fun state ->
                      require (state.BottomPanelTab = SearchTab && state.SearchState.IsOpen) "Search is not visible.")
                  true
              step
                  "03g-search-query"
                  (fun () -> injected.Trigger(TextCommitted "let main _ ="))
                  ready
                  (fun state ->
                      require
                          (not state.SearchState.Matches.IsEmpty)
                          "Search did not focus the query or find the entrypoint.")
                  true
              step
                  "03h-replacement-input"
                  (fun () -> setField "search.replacement" "let start _ =")
                  ready
                  (fun state ->
                      require (state.SearchState.Replacement = "let start _ =") "Replacement field lost input.")
                  false
              step
                  "03i-replace"
                  (fun () -> clickLabel "Replace")
                  ready
                  (fun state ->
                      require
                          ((CodeEditorState.text state.Documents.["Program.fs"]).Contains "let start _ =")
                          "Replace did not edit the human source.")
                  true
              step
                  "03j-save-replacement"
                  (fun () -> key KeyS { none with Ctrl = true; Shift = true })
                  ready
                  (fun state ->
                      require (not (state.Project.Files |> List.exists (fun file -> file.IsDirty))) state.StatusMessage)
                  false
              step
                  "04-palette-shortcut"
                  (fun () -> key KeyP { none with Ctrl = true; Shift = true })
                  ready
                  (fun state -> require state.PaletteQuery.IsSome "Command palette shortcut failed.")
                  true
              step
                  "05-close-palette"
                  (fun () -> key Escape none)
                  ready
                  (fun state -> require state.PaletteQuery.IsNone "Escape did not close the palette.")
                  false
              step
                  "05a-layout-resize"
                  (fun () ->
                      sidebarBefore <- current.Value.SidebarWidth
                      let rect = controlRect (fun element -> element.Key = Some "studio.sidebar.divider")

                      let start =
                          { X = rect.X + rect.Width / 2f
                            Y = rect.Y + 100f }

                      let finish = { start with X = start.X + 48f }
                      pointer start true

                      injected.Trigger(
                          Pointer
                              { Id = 0L
                                Kind = Mouse
                                Position = finish
                                ChangedButton = None
                                Buttons = Set.singleton Primary
                                Pressure = Some 1f
                                WheelDelta = { X = 0f; Y = 0f }
                                Modifiers = none
                                Timestamp = 0L }
                      )

                      pointer finish false)
                  ready
                  (fun state ->
                      require (state.SidebarWidth > sidebarBefore) "Native splitter drag did not change layout."

                      require
                          ((StudioLayout.load state.Project.RootPath).SidebarWidth = state.SidebarWidth)
                          "Resized layout was not persisted.")
                  true
              step
                  "06-design"
                  (fun () -> key Digit2 { none with Alt = true })
                  ready
                  (fun state -> require (state.Mode = DesignerView) "Designer mode shortcut failed.")
                  true
              step
                  "07-add-control"
                  (fun () -> clickLabel "Botón · Button")
                  ready
                  (fun state ->
                      require (state.Designer.RootNode.Children.Length = 3) "Toolbox click did not insert a control.")
                  true
              step
                  "07a-inspector-text"
                  (fun () ->
                      setField ("property." + current.Value.Designer.Selection.SelectedId.Value + ".Text") "Aceptar")
                  ready
                  (fun state ->
                      let node =
                          DesignerNode.findById state.Designer.Selection.SelectedId.Value state.Designer.RootNode
                          |> Option.get

                      require (node.Properties.["Text"] = "Aceptar") "Inspector text was not applied.")
                  true
              step
                  "07b-inspector-number"
                  (fun () ->
                      setField ("property." + current.Value.Designer.Selection.SelectedId.Value + ".Height.text") "42")
                  ready
                  (fun state ->
                      let node =
                          DesignerNode.findById state.Designer.Selection.SelectedId.Value state.Designer.RootNode
                          |> Option.get

                      require (node.Properties.["Height"] = "42") "Inspector number was not applied.")
                  true
              step
                  "07c-native-resize"
                  (fun () ->
                      let id = current.Value.Designer.Selection.SelectedId.Value
                      let rect = DesignerSurface.tryNodeRect DesignerSurface.defaultKey id |> Option.get
                      let start = { X = rect.Right; Y = rect.Bottom }
                      let finish = { X = start.X + 24f; Y = start.Y + 24f }
                      pointer start true

                      injected.Trigger(
                          Pointer
                              { Id = 0L
                                Kind = Mouse
                                Position = finish
                                ChangedButton = None
                                Buttons = Set.singleton Primary
                                Pressure = Some 1f
                                WheelDelta = { X = 0f; Y = 0f }
                                Modifiers = none
                                Timestamp = 0L }
                      )

                      pointer finish false)
                  ready
                  (fun state ->
                      let node =
                          DesignerNode.findById state.Designer.Selection.SelectedId.Value state.Designer.RootNode
                          |> Option.get

                      require (node.Properties.["Height"] = "64") "Native resize did not snap and commit.")
                  true
              step
                  "07d-resize-undo"
                  (fun () -> ctrl KeyZ)
                  ready
                  (fun state ->
                      let node =
                          DesignerNode.findById state.Designer.Selection.SelectedId.Value state.Designer.RootNode
                          |> Option.get

                      require (node.Properties.["Height"] = "42") "One undo did not restore the gesture.")
                  true
              step
                  "07e-designer-copy-paste"
                  (fun () ->
                      let id = current.Value.Designer.Selection.SelectedId.Value
                      let rect = DesignerSurface.tryNodeRect DesignerSurface.defaultKey id |> Option.get

                      let point =
                          { X = rect.X + rect.Width / 2f
                            Y = rect.Y + rect.Height / 2f }

                      pointer point true
                      pointer point false
                      ctrl KeyC
                      ctrl KeyV)
                  ready
                  (fun state ->
                      require
                          (state.Designer.RootNode.Children.Length = 4)
                          "Native clipboard did not clone the control.")
                  true
              step
                  "07f-paste-undo"
                  (fun () -> ctrl KeyZ)
                  ready
                  (fun state ->
                      require (state.Designer.RootNode.Children.Length = 3) "Paste was not one undo transaction.")
                  false
              step
                  "08-save-all"
                  (fun () -> key KeyS { none with Ctrl = true; Shift = true })
                  ready
                  (fun state ->
                      require (not (state.Project.Files |> List.exists (fun file -> file.IsDirty))) state.StatusMessage)
                  false
              step
                  "08b-toolbox-drag"
                  (fun () ->
                      let source =
                          controlRect (fun element ->
                              element.Kind = ElementKind.Button && element.Text = Some "Casilla Checkbox")

                      let root =
                          DesignerSurface.tryNodeRect DesignerSurface.defaultKey current.Value.Designer.RootNode.Id
                          |> Option.get

                      let start =
                          { X = source.X + source.Width / 2f
                            Y = source.Y + source.Height / 2f }

                      let finish =
                          { X = root.X + 24f
                            Y = root.Bottom - 8f }

                      pointer start true

                      injected.Trigger(
                          Pointer
                              { Id = 0L
                                Kind = Mouse
                                Position = finish
                                ChangedButton = None
                                Buttons = Set.singleton Primary
                                Pressure = Some 1f
                                WheelDelta = { X = 0f; Y = 0f }
                                Modifiers = none
                                Timestamp = 0L }
                      )

                      pointer finish false)
                  ready
                  (fun state ->
                      require
                          (state.Designer.RootNode.Children.Length = 4)
                          "Toolbox drag did not insert at its target.")
                  true
              step
                  "08c-toolbox-undo"
                  (fun () -> ctrl KeyZ)
                  ready
                  (fun state ->
                      require (state.Designer.RootNode.Children.Length = 3) "Toolbox drop was not one transaction.")
                  false
              step
                  "08d-save-after-gestures"
                  (fun () -> key KeyS { none with Ctrl = true; Shift = true })
                  ready
                  (fun state ->
                      require (not (state.Project.Files |> List.exists (fun file -> file.IsDirty))) state.StatusMessage)
                  false
              step "09-build" (fun () -> clickLabel "Compilar") idle succeeded true
              step
                  "10-run"
                  (fun () ->
                      clickLabel "Ejecutar"

                      require
                          (ProcessState.isActive current.Value.Process)
                          ("Run click was not accepted: " + current.Value.StatusMessage))
                  (fun state ->
                      state.OutputMessages
                      |> List.exists (fun line -> line.Text.Contains "$ dotnet run"))
                  (fun state -> require (state.Process.Status = ProcessRunning) "Native app is not running.")
                  true
              step
                  "11-stop"
                  (fun () -> clickLabel "Stop")
                  idle
                  (fun state ->
                      require (state.Process.Status = ProcessStopped) "Stop did not cancel the real process tree.")
                  true
              step
                  "12-open-test-project"
                  (fun () -> send (OpenProjectPath tests.Snapshot.ProjectFilePath))
                  (fun state -> state.Project.Name = "NativeTests" && state.Documents.ContainsKey "Program.fs")
                  ignore
                  false ]
            @ (if not withNuget then
                   []
               else
                   [ step
                         "13-nuget-search"
                         (fun () ->
                             send (SelectStudioPanel PackagesPanel)
                             send (PackageQueryChanged "Expecto")
                             send (ExecuteLocalAction LocalPackagesSearch))
                         idle
                         succeeded
                         true
                     step
                         "14-nuget-confirmation"
                         (fun () ->
                             send (PackageVersionChanged "11.1.0")
                             send (ExecuteLocalAction(LocalPackageChange "add")))
                         ready
                         (fun state ->
                             require
                                 state.PendingLocalRequest.IsSome
                                 "Package changes must require explicit confirmation.")
                         true
                     step "15-nuget-install" (fun () -> clickLabel "Confirmar") idle succeeded true
                     step
                         "16-edit-tests"
                         (fun () ->
                             let state = current.Value
                             let editor = state.Documents.["Program.fs"]

                             send (
                                 EditorChanged(
                                     "Program.fs",
                                     { CodeEditorState.ofUnsavedText testCode with
                                         SavedText = editor.SavedText }
                                 )
                             )

                             send SaveDocument)
                         ready
                         (fun state -> require (not state.Project.Files.Head.IsDirty) state.StatusMessage)
                         false
                     step "17-tests" (fun () -> key KeyT { none with Ctrl = true; Alt = true }) idle succeeded true ])
            @ [ step
                    "18-open-review-fixture"
                    (fun () -> send (OpenProjectPath reviewProject))
                    (fun state ->
                        state.Project.ProjectFilePath = Some reviewProject
                        && state.ActiveDocumentId.IsSome)
                    ignore
                    false
                step
                    "19-git-review"
                    (fun () -> key Digit3 { none with Alt = true })
                    idle
                    (fun state ->
                        require
                            (state.Mode = ReviewView
                             && state.ReviewLines |> List.exists (fun line -> line.StartsWith "diff --git"))
                            state.StatusMessage)
                    true ]

        let steps = List.toArray steps
        let mutable index = 0
        let mutable started = false
        let mutable capturing = false

        let captureFile () =
            Path.Combine(output, steps.[index].Name + ".ppm")

        let finishStep () =
            records.Add steps.[index].Name
            printfn "NATIVE VERIFIED %s" steps.[index].Name
            index <- index + 1
            started <- false
            capturing <- false
            host.RequestFrame()

        let afterFrame () =
            host.Dispatcher.Post(fun () ->
                try
                    if index = steps.Length then
                        host.Close()
                    elif capturing then
                        require (File.Exists(captureFile ())) "The presented frame was not captured."
                        finishStep ()
                    elif not started then
                        started <- true
                        steps.[index].Start()
                        host.RequestFrame()
                    elif current |> Option.exists steps.[index].Ready then
                        steps.[index].Check current.Value

                        if steps.[index].Capture then
                            capturing <- true
                            actualPresenter.RequestCapture(captureFile ())
                        else
                            finishStep ()
                with ex ->
                    failure <- Some(sprintf "%s: %s" steps.[index].Name ex.Message)
                    host.Close())

        let presenter =
            { new IPresenter with
                member _.BeginFrame info =
                    let result = (actualPresenter :> IPresenter).BeginFrame info
                    canvas <- result
                    result

                member _.EndFrame() =
                    (actualPresenter :> IPresenter).EndFrame()
                    afterFrame ()

                member _.Dispose() = () }

        let init () =
            let initial, _ = Ide.init ()
            initial, [ fun dispatch -> dispatch (ProjectDialogCompleted(Ok desktop)) ]

        let update message state =
            let next, commands = Ide.update message state
            current <- Some next
            next, commands

        let view state dispatch =
            current <- Some state
            send <- dispatch
            viewTree <- IdeView.view state dispatch
            viewTree

        let program = Program.mkProgram init update view

        use timeout =
            new Timer(
                (fun _ ->
                    host.Dispatcher.Post(fun () ->
                        failure <- Some "Native verification exceeded 180 seconds."
                        IdeRuntime.cancelRun () |> ignore
                        host.Close())),
                null,
                TimeSpan.FromSeconds 180.0,
                Timeout.InfiniteTimeSpan
            )

        try
            Render.runWithTheme
                window
                presenter
                Themes.dark.Chrome.Canvas
                (fun (state: IdeState) -> state.Theme)
                (fun event -> StudioShortcuts.map current event)
                view
                program
        finally
            IdeRuntime.cancelRun () |> ignore
            IdeRuntime.cancelBackgroundWork ()
            DesignerSurface.reset DesignerSurface.defaultKey
            Environment.SetEnvironmentVariable("FENIX_RECENT_PATH", previousRecent)

        let report =
            {| passed = failure.IsNone && index = steps.Length
               nativeWindow = true
               input = "injected IWindow events through the real Elmish router"
               captures = "presented frame draw stream replayed in the same GPU submission"
               steps = records.ToArray()
               output =
                current
                |> Option.map (fun state -> state.OutputMessages |> List.map (fun line -> line.Text))
                |> Option.defaultValue []
               failure = failure |> Option.toObj |}

        File.WriteAllText(
            Path.Combine(output, "report.json"),
            JsonSerializer.Serialize(report, JsonSerializerOptions(WriteIndented = true))
        )

        match failure with
        | Some message ->
            eprintfn "%s" message
            1
        | None -> 0
