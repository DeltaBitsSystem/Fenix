module Sample.TaskTracker.Program

open Fenix.Core
open Fenix.Render
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation.Skia.Sdl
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

let counterStyle =
    { toTextStyle theme.Text.Secondary with
        Size = 14f }

let accentBtnTextStyle =
    { toTextStyle theme.Text.OnAccent with
        Size = 16f
        Bold = true }

let surfaceBg = { Color = theme.Surface }
let cardBg = { Color = theme.SurfaceRaised }
let dangerFill = { Color = theme.Danger }

type Task = { Id: int; Text: string; Done: bool }

type Model =
    { Tasks: Task list
      InputText: string
      NextId: int }

type Msg =
    | AddTask
    | ToggleTask of int
    | SetInputText of string

let init () =
    { Tasks =
        [ { Id = 1
            Text = "Read Fenix documentation"
            Done = true }
          { Id = 2
            Text = "Build a task tracker sample"
            Done = false }
          { Id = 3
            Text = "Write the user experience report"
            Done = false } ]
      InputText = ""
      NextId = 4 },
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
                  Done = false }

            { model with
                Tasks = model.Tasks @ [ task ]
                InputText = ""
                NextId = model.NextId + 1 },
            Cmd.none
    | ToggleTask id ->
        { model with
            Tasks =
                model.Tasks
                |> List.map (fun t -> if t.Id = id then { t with Done = not t.Done } else t) },
        Cmd.none
    | SetInputText text -> { model with InputText = text }, Cmd.none

let taskRow (task: Task) (dispatch: Msg -> unit) : Element =
    hstack
        [ gap 12f
          padding 12f
          background cardBg
          cornerRadius theme.CornerRadius
          shadow (Shadow.Drop(0f, 2f, 8f, Color.rgba 0uy 0uy 0uy 50uy))
          align Align.Center
          width 420f
          height 44f ]
        [ Checkbox.create theme task.Done task.Text [ width 340f; height 36f; textStyle bodyStyle ] (fun _ ->
              dispatch (ToggleTask task.Id))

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
                shadow (Shadow.Drop(0f, 1f, 3f, Color.rgba 239uy 68uy 68uy 60uy))
                onClick (fun () -> dispatch (ToggleTask task.Id)) ] ]

let view (model: Model) (dispatch: Msg -> unit) : Element =
    let pendingCount = model.Tasks |> List.filter (fun t -> not t.Done) |> List.length
    let completedCount = model.Tasks |> List.filter (fun t -> t.Done) |> List.length

    vstack
        [ gap theme.Gap; padding 32f; background { Color = theme.Background } ]
        [ text "Task Tracker" [ textStyle titleStyle; justify Justify.Center; paddingVertical 16f ]

          hstack
              [ gap 10f; padding 8f; align Align.Center; width 440f; height 48f ]
              [ TextInput.create
                    theme
                    model.InputText
                    "Add a new task..."
                    [ width 320f; height 40f; cornerRadius theme.CornerRadius; textStyle bodyStyle ]
                    (fun t -> dispatch (SetInputText t))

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

          vstack [ gap 6f; paddingVertical 8f ] (model.Tasks |> List.map (fun t -> taskRow t dispatch))

          hstack
              [ gap 16f
                paddingVertical 16f
                paddingHorizontal 8f
                justify Justify.Center
                background surfaceBg
                cornerRadius theme.CornerRadius
                width 420f
                height 40f
                shadow (Shadow.Drop(0f, 8f, 16f, Color.rgba 0uy 0uy 0uy 30uy)) ]
              [ text (sprintf "Pending: %d" pendingCount) [ textStyle counterStyle ]
                text
                    "|"
                    [ textStyle
                          { counterStyle with
                              Color = theme.Border.Default } ]
                text (sprintf "Completed: %d" completedCount) [ textStyle counterStyle ]
                text
                    "|"
                    [ textStyle
                          { counterStyle with
                              Color = theme.Border.Default } ]
                text (sprintf "Total: %d" model.Tasks.Length) [ textStyle counterStyle ] ] ]

let mapInputToMsg (_evt: InputEvent) : Msg option = None

[<EntryPoint>]
let main _ =
    Logger.setSink (StdErrSink(LogLevel.Debug, []) :> ILogSink)
    Logger.info LogArea.Platform (obj ()) "TaskTracker sample starting"
    let program = Program.mkProgram init update view
    use application = new SdlApplicationHost()

    let host =
        (application :> IApplicationHost)
            .CreateWindow("Fenix Task Tracker", { Width = 520f; Height = 600f })

    use presenter = new SkiaSdlPresenter(host)
    Render.run host presenter (Color.rgb 15uy 23uy 42uy) theme mapInputToMsg view program
    0
