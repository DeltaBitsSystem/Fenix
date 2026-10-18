namespace Fenix.Elmish

open Fenix.Core
open Fenix.Platform
open Fenix.Render
open Fenix.Presentation

type Program<'model, 'msg, 'view> =
    { Init: unit -> 'model * Cmd<'msg>
      Update: 'msg -> 'model -> 'model * Cmd<'msg>
      View: 'model -> ('msg -> unit) -> 'view }

module Program =
    let mkProgram init update view : Program<'model, 'msg, 'view> =
        { Init = init; Update = update; View = view }

    let step (program: Program<'model, 'msg, 'view>) (model: 'model) (msg: 'msg) : 'model * Cmd<'msg> =
        program.Update msg model

    type private MutableState<'model, 'msg, 'view> =
        { mutable Model: 'model
          mutable Cmds: Cmd<'msg>
          mutable View: 'view
          mutable PrevView: 'view
          mutable ViewDirty: bool }

    let runWithWindow
        (window: IWindow)
        (presenter: IPresenter)
        (mapInputToMsg: InputEvent -> 'msg option)
        (render: 'view -> Size -> ICanvas -> unit)
        (program: Program<'model, 'msg, 'view>) =



        let s: MutableState<'model, 'msg, 'view> =
            { Model = Unchecked.defaultof<'model>
              Cmds = []
              View = Unchecked.defaultof<'view>
              PrevView = Unchecked.defaultof<'view>
              ViewDirty = false }

        let rec dispatch (msg: 'msg) =
            let oldModel = s.Model
            let newModel, newCmd = program.Update msg s.Model
            s.Model <- newModel
            s.Cmds <- newCmd
            if not (Unchecked.equals oldModel newModel) then
                s.ViewDirty <- true
            for cmdF in newCmd do
                cmdF dispatch

        let initModel, initCmd = program.Init()
        s.Model <- initModel
        s.Cmds <- initCmd
        s.View <- program.View initModel dispatch
        s.PrevView <- s.View
        s.ViewDirty <- false

        for cmdF in initCmd do
            cmdF dispatch

        let handleEvent (evt: InputEvent) =
            match mapInputToMsg evt with
            | Some msg -> dispatch msg
            | None -> ()

        use inputSubscription = window.InputEvents.Subscribe(handleEvent)
        use frameSubscription =
            window.Scheduler.FrameRequested.Subscribe(fun (timestamp, elapsed) ->
                let info = { Timestamp = timestamp; Elapsed = elapsed; Metrics = window.Metrics }
                match presenter.BeginFrame info with
                | None -> ()
                | Some canvas ->
                    try
                        if s.ViewDirty then
                            s.View <- program.View s.Model dispatch
                            s.PrevView <- s.View
                            s.ViewDirty <- false
                        render s.View window.Metrics.LogicalSize canvas
                    finally presenter.EndFrame())
        window.RequestFrame()
        window.Scheduler.Run()
