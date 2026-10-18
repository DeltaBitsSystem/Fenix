module Sample.TodoApp.Program

open Fenix.Core
open Fenix.Render
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation.Skia.Sdl
open Fenix.Layout
open Fenix.Elmish
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

// -- Styles --
let headerTextStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 32f
      Color = Color.rgb 255uy 255uy 255uy
      Bold = true
      Italic = false }

let todoTextStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 20f
      Color = Color.rgb 255uy 255uy 255uy
      Bold = false
      Italic = false }

let todoTextDoneStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 20f
      Color = Color.rgb 128uy 128uy 128uy
      Bold = false
      Italic = true }

let inputPlaceholderStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 18f
      Color = Color.rgb 120uy 120uy 120uy
      Bold = false
      Italic = true }

let inputTextStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 18f
      Color = Color.rgb 230uy 230uy 230uy
      Bold = false
      Italic = false }

let addBtnTextStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 22f
      Color = Color.rgb 255uy 255uy 255uy
      Bold = true
      Italic = false }

let smallBtnTextStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 14f
      Color = Color.rgb 255uy 255uy 255uy
      Bold = false
      Italic = false }

let checkMarkStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 16f
      Color = Color.rgb 255uy 255uy 255uy
      Bold = true
      Italic = false }

let statusTextStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 14f
      Color = Color.rgb 160uy 160uy 160uy
      Bold = false
      Italic = false }

let surfaceColor = Color.rgb 30uy 41uy 59uy
let addBtnFill = { FillStyle.Color = Color.rgb 34uy 197uy 94uy }
let removeBtnFill = { FillStyle.Color = Color.rgb 239uy 68uy 68uy }
let todoItemBg = { FillStyle.Color = Color.rgb 51uy 65uy 85uy }
let inputBg = { FillStyle.Color = Color.rgb 51uy 65uy 85uy }

// -- Elmish --
type Todo = { Id: int; Text: string; Done: bool }

type Model =
    { Todos: Todo list
      InputText: string
      NextId: int }

type Msg =
    | AddTodo
    | RemoveTodo of int
    | ToggleTodo of int
    | AppendInput of char
    | BackspaceInput

let init () =
    { Todos =
        [ { Id = 1
            Text = "Learn Fenix framework"
            Done = true }
          { Id = 2
            Text = "Build a Todo app"
            Done = false }
          { Id = 3
            Text = "Write user report"
            Done = false } ]
      InputText = ""
      NextId = 4 },
    Cmd.none

let update msg model =
    match msg with
    | AddTodo ->
        if System.String.IsNullOrWhiteSpace(model.InputText) then
            model, Cmd.none
        else
            let todo =
                { Id = model.NextId
                  Text = model.InputText
                  Done = false }

            { model with
                Todos = model.Todos @ [ todo ]
                InputText = ""
                NextId = model.NextId + 1 },
            Cmd.none
    | RemoveTodo id ->
        { model with
            Todos = model.Todos |> List.filter (fun t -> t.Id <> id) },
        Cmd.none
    | ToggleTodo id ->
        { model with
            Todos =
                model.Todos
                |> List.map (fun t -> if t.Id = id then { t with Done = not t.Done } else t) },
        Cmd.none
    | AppendInput c ->
        { model with
            InputText = model.InputText + string c },
        Cmd.none
    | BackspaceInput ->
        if model.InputText.Length > 0 then
            { model with
                InputText = model.InputText.Substring(0, model.InputText.Length - 1) },
            Cmd.none
        else
            model, Cmd.none

// -- View helpers --
let todoItem (todo: Todo) (dispatch: Msg -> unit) : Element =
    let itemTextStyle = if todo.Done then todoTextDoneStyle else todoTextStyle
    let checkMark = if todo.Done then "[x]" else "[ ]"

    let checkBg =
        if todo.Done then
            { FillStyle.Color = Color.rgb 22uy 101uy 52uy }
        else
            { FillStyle.Color = Color.rgb 51uy 65uy 85uy }

    let checkColor =
        if todo.Done then
            { checkMarkStyle with
                Color = Color.rgb 34uy 197uy 94uy }
        else
            { checkMarkStyle with
                Color = Color.rgb 100uy 116uy 139uy }

    hstack
        [ gap 8f
          padding 8f
          width 420f
          height 40f
          background todoItemBg
          cornerRadius 6f ]
        [ button
              checkMark
              [ textStyle checkColor
                background checkBg
                cornerRadius 4f
                width 36f
                height 28f
                onClick (fun () -> dispatch (ToggleTodo todo.Id)) ]
          text todo.Text [ textStyle itemTextStyle; width 300f; height 28f; align Align.Center ]
          button
              "X"
              [ textStyle smallBtnTextStyle
                background removeBtnFill
                cornerRadius 4f
                width 28f
                height 28f
                onClick (fun () -> dispatch (RemoveTodo todo.Id)) ] ]

// -- View --
let view (model: Model) (dispatch: Msg -> unit) : Element =
    let activeCount = model.Todos |> List.filter (fun t -> not t.Done) |> List.length
    let totalCount = model.Todos.Length

    let statusTextContent =
        sprintf "%d of %d tasks completed" (totalCount - activeCount) totalCount

    let inputDisplayText, inputStyle =
        if System.String.IsNullOrEmpty(model.InputText) then
            "<type a task and press Enter>", inputPlaceholderStyle
        else
            model.InputText, inputTextStyle

    let todoItems = model.Todos |> List.map (fun t -> todoItem t dispatch)

    vstack
        [ gap 12f; padding 24f; width 500f; height 500f ]
        [ text "Todo List" [ textStyle headerTextStyle; justify Justify.Center; padding 8f ]
          hstack
              [ gap 8f; padding 8f; width 460f; height 48f; align Align.Center ]
              [ text
                    inputDisplayText
                    [ textStyle inputStyle
                      background inputBg
                      cornerRadius 6f
                      width 360f
                      height 40f
                      padding 8f ]
                button
                    "+"
                    [ textStyle addBtnTextStyle
                      background addBtnFill
                      cornerRadius 8f
                      width 48f
                      height 40f
                      onClick (fun () -> dispatch AddTodo) ] ]
          vstack [ gap 6f; width 460f ] todoItems
          hstack
              [ gap 8f; padding 8f; width 460f; height 32f; justify Justify.SpaceBetween ]
              [ text statusTextContent [ textStyle statusTextStyle; width 300f; height 24f ]
                button
                    "Clear done"
                    [ textStyle smallBtnTextStyle
                      background removeBtnFill
                      cornerRadius 4f
                      width 100f
                      height 24f
                      onClick (fun () ->
                          let doneIds =
                              model.Todos |> List.filter (fun t -> t.Done) |> List.map (fun t -> t.Id)

                          for id in doneIds do
                              dispatch (RemoveTodo id)) ] ] ]

// -- Input --
let mapInputToMsg (evt: InputEvent) : Msg option =
    match evt with
    | TextCommitted text ->
        match text with
        | "\b" -> Some BackspaceInput
        | "\r"
        | "\n" -> Some AddTodo
        | s when s.Length > 0 && s.[0] >= ' ' -> Some(AppendInput s.[0])
        | _ -> None
    | Key keyEvent ->
        match keyEvent.Key with
        | Key.Backspace -> Some BackspaceInput
        | Key.Enter -> Some AddTodo
        | _ -> None
    | _ -> None

// -- Entry point --
[<EntryPoint>]
let main _ =
    Logger.setSink (StdErrSink(LogLevel.Debug, []) :> ILogSink)
    Logger.info LogArea.Platform (obj ()) "Todo sample starting"
    let program = Program.mkProgram init update view
    use application = new SdlApplicationHost()

    let host =
        (application :> IApplicationHost)
            .CreateWindow("Fenix Todo App", { Width = 600f; Height = 600f })

    use presenter = new SkiaSdlPresenter(host)
    Render.run host presenter surfaceColor ExtendedTheme.Default mapInputToMsg view program
    0
