module Sample.TaskTracker.Program

open Fenix.Core
open Fenix.Render
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation.WebGPU.Sdl
open Fenix.Layout
open Fenix.Elmish
open Fenix.Controls
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

let theme = ExtendedTheme.Default

let titleStyle =
    { toTextStyle theme.Text.Primary with
        Size = 28f
        Bold = true }

let headingStyle =
    { toTextStyle theme.Text.Primary with
        Size = 18f
        Bold = true }

let bodyStyle = toTextStyle theme.Text.Primary

let mutedStyle =
    { toTextStyle theme.Text.Secondary with
        Size = 14f }

let accentBtnTextStyle =
    { toTextStyle theme.Text.OnAccent with
        Size = 16f
        Bold = true }

let surfaceBg = { Color = theme.Surface }
let cardBg = { Color = theme.SurfaceRaised }
let dangerFill = { Color = theme.Danger }

let priorityLabels = [ "Low"; "Medium"; "High" ]

let priorityLabel index =
    if index >= 0 && index < priorityLabels.Length then
        priorityLabels.[index]
    else
        "Medium"

type Task =
    { Id: int
      Text: string
      Done: bool
      Priority: int
      Effort: float32 }

type Model =
    { Tasks: Task list
      InputText: string
      NextId: int
      Priority: int
      Effort: float32
      ActiveTab: int
      SelectedTask: int option }

type Msg =
    | AddTask
    | ToggleTask of int
    | RemoveTask of int
    | SetInputText of string
    | SetPriority of int
    | SetEffort of float32
    | SetTab of int
    | SelectTask of int

let init () =
    { Tasks =
        [ { Id = 1
            Text = "Read Fenix documentation"
            Done = true
            Priority = 1
            Effort = 2f }
          { Id = 2
            Text = "Build a task tracker sample"
            Done = false
            Priority = 2
            Effort = 5f }
          { Id = 3
            Text = "Write the user experience report"
            Done = false
            Priority = 0
            Effort = 3f } ]
      InputText = ""
      NextId = 4
      Priority = 1
      Effort = 3f
      ActiveTab = 0
      SelectedTask = None },
    Cmd.none

let update msg model =
    match msg with
    | AddTask ->
        if System.String.IsNullOrWhiteSpace(model.InputText) then
            model, Cmd.none
        else
            let task =
                { Id = model.NextId
                  Text = model.InputText
                  Done = false
                  Priority = model.Priority
                  Effort = model.Effort }

            { model with
                Tasks = model.Tasks @ [ task ]
                InputText = ""
                NextId = model.NextId + 1 },
            Cmd.none
    | ToggleTask id ->
        { model with
            Tasks =
                model.Tasks
                |> List.map (fun task ->
                    if task.Id = id then
                        { task with Done = not task.Done }
                    else
                        task) },
        Cmd.none
    | RemoveTask id ->
        let remaining = model.Tasks |> List.filter (fun task -> task.Id <> id)

        { model with
            Tasks = remaining
            SelectedTask = model.SelectedTask |> Option.filter (fun index -> index < remaining.Length) },
        Cmd.none
    | SetInputText text -> { model with InputText = text }, Cmd.none
    | SetPriority index -> { model with Priority = index }, Cmd.none
    | SetEffort value -> { model with Effort = value }, Cmd.none
    | SetTab index -> { model with ActiveTab = index }, Cmd.none
    | SelectTask index -> { model with SelectedTask = Some index }, Cmd.none

let taskRow (task: Task) (dispatch: Msg -> unit) : Element =
    hstack
        [ gap 8f
          padding 10f
          background cardBg
          cornerRadius theme.CornerRadius
          shadow (Shadow.Drop(0f, 2f, 8f, Color.rgba 0uy 0uy 0uy 50uy))
          align Align.Center
          width 540f
          height 48f ]
        [ Checkbox.create
              theme
              task.Done
              (sprintf "%s  ·  %s  ·  %.0fh" task.Text (priorityLabel task.Priority) task.Effort)
              [ key (sprintf "task-%d" task.Id); width 470f; height 40f; textStyle bodyStyle ]
              (fun _ -> dispatch (ToggleTask task.Id))

          button
              "X"
              [ textStyle
                    { accentBtnTextStyle with
                        Size = 12f
                        Color = theme.Text.OnAccent.Color }
                background dangerFill
                cornerRadius 4f
                width 28f
                height 28f
                onClick (fun () -> dispatch (RemoveTask task.Id)) ] ]

let taskPage (model: Model) (dispatch: Msg -> unit) : Element =
    vstack [ gap 6f; width 540f; height 290f ] (model.Tasks |> List.map (fun task -> taskRow task dispatch))

let overviewPage (model: Model) (dispatch: Msg -> unit) : Element =
    ListView.create
        theme
        (model.Tasks
         |> List.map (fun task -> sprintf "%s  ·  %s  ·  %.0fh" task.Text (priorityLabel task.Priority) task.Effort))
        (model.SelectedTask |> Option.defaultValue -1)
        [ key "task-overview"; width 540f; height 290f ]
        (fun index -> dispatch (SelectTask index))

let detailsPage (model: Model) (dispatch: Msg -> unit) : Element =
    match
        model.SelectedTask
        |> Option.bind (fun index -> model.Tasks |> List.tryItem index)
    with
    | Some task ->
        vstack
            [ gap 12f
              padding 16f
              width 540f
              height 290f
              background cardBg
              cornerRadius theme.CornerRadius ]
            [ text task.Text [ textStyle headingStyle ]
              text
                  (sprintf
                      "Priority: %s    Effort: %.1f h    Status: %s"
                      (priorityLabel task.Priority)
                      task.Effort
                      (if task.Done then "Done" else "Pending"))
                  [ textStyle mutedStyle ]
              hstack
                  [ gap 10f ]
                  [ button
                        (if task.Done then "Mark pending" else "Mark done")
                        [ textStyle accentBtnTextStyle
                          background { Color = theme.Accent.Primary }
                          cornerRadius theme.CornerRadius
                          width 140f
                          height 36f
                          onClick (fun () -> dispatch (ToggleTask task.Id)) ]
                    button
                        "Remove"
                        [ textStyle accentBtnTextStyle
                          background dangerFill
                          cornerRadius theme.CornerRadius
                          width 100f
                          height 36f
                          onClick (fun () -> dispatch (RemoveTask task.Id)) ] ] ]
    | None ->
        vstack
            [ padding 16f
              width 540f
              height 290f
              justify Justify.Center
              align Align.Center ]
            [ text "Select a task in the Overview tab" [ textStyle mutedStyle ] ]

let view (model: Model) (dispatch: Msg -> unit) : Element =
    let pendingCount =
        model.Tasks |> List.filter (fun task -> not task.Done) |> List.length

    let completedCount =
        model.Tasks |> List.filter (fun task -> task.Done) |> List.length

    vstack
        [ gap theme.Gap; padding 24f; background { Color = theme.Background } ]
        [ text "Task Tracker" [ textStyle titleStyle; justify Justify.Center; paddingVertical 12f ]

          hstack
              [ gap 10f; padding 8f; align Align.Center; width 560f; height 56f ]
              [ TextInput.create
                    theme
                    model.InputText
                    "Add a new task..."
                    [ key "task-input"
                      width 300f
                      height 40f
                      cornerRadius theme.CornerRadius
                      textStyle bodyStyle ]
                    (fun text -> dispatch (SetInputText text))

                ComboBox.create
                    theme
                    priorityLabels
                    model.Priority
                    [ key "task-priority"; width 130f; height 40f ]
                    (fun index -> dispatch (SetPriority index))

                button
                    "Add"
                    [ gradient (LinearGradient.Vertical(theme.Accent.Primary, theme.Accent.Hover))
                      shadow (Shadow.Drop(0f, 3f, 8f, Color.rgba 59uy 130uy 246uy 80uy))
                      cornerRadius theme.CornerRadius
                      textStyle accentBtnTextStyle
                      width 80f
                      height 40f
                      paddingVertical 8f
                      paddingHorizontal 16f
                      onClick (fun () -> dispatch AddTask) ] ]

          hstack
              [ gap 12f; padding 8f; align Align.Center; width 560f; height 48f ]
              [ text "Effort" [ textStyle mutedStyle; width 60f; height 28f; align Align.Center ]
                Slider.create theme model.Effort 1f 8f [ key "task-effort"; width 380f; height 32f ] (fun value ->
                    dispatch (SetEffort value))
                text (sprintf "%.1f h" model.Effort) [ textStyle bodyStyle; width 80f; height 28f; align Align.Center ] ]

          TabControl.create
              theme
              [ "Tasks", taskPage model dispatch
                "Overview", overviewPage model dispatch
                "Details", detailsPage model dispatch ]
              model.ActiveTab
              [ key "task-tabs"; width 560f; height 340f ]
              (fun index -> dispatch (SetTab index))

          hstack
              [ gap 16f
                paddingVertical 12f
                paddingHorizontal 8f
                justify Justify.Center
                background surfaceBg
                cornerRadius theme.CornerRadius
                width 560f
                height 40f
                shadow (Shadow.Drop(0f, 8f, 16f, Color.rgba 0uy 0uy 0uy 30uy)) ]
              [ text (sprintf "Pending: %d" pendingCount) [ textStyle mutedStyle ]
                text
                    "|"
                    [ textStyle
                          { mutedStyle with
                              Color = theme.Border.Default } ]
                text (sprintf "Completed: %d" completedCount) [ textStyle mutedStyle ]
                text
                    "|"
                    [ textStyle
                          { mutedStyle with
                              Color = theme.Border.Default } ]
                text (sprintf "Total: %d" model.Tasks.Length) [ textStyle mutedStyle ] ] ]

let mapInputToMsg (_evt: InputEvent) : Msg option = None

[<EntryPoint>]
let main _ =
    Logger.setSink (StdErrSink(LogLevel.Debug, []) :> ILogSink)
    Logger.info LogArea.Platform (obj ()) "TaskTracker sample starting"
    let program = Program.mkProgram init update view
    use application = new SdlApplicationHost()

    let host =
        (application :> IApplicationHost)
            .CreateWindow("Fenix Task Tracker", { Width = 640f; Height = 780f })

    use presenter = new WebGpuSdlPresenter(host, None)
    Render.run host presenter (Color.rgb 15uy 23uy 42uy) theme mapInputToMsg view program
    0
