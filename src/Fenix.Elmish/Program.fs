namespace Fenix.Elmish

type Program<'model, 'msg, 'view> =
    { Init: unit -> 'model * Cmd<'msg>
      Update: 'msg -> 'model -> 'model * Cmd<'msg>
      View: 'model -> ('msg -> unit) -> 'view }

module Program =
    let mkProgram init update view : Program<'model, 'msg, 'view> =
        { Init = init
          Update = update
          View = view }

    let step (program: Program<'model, 'msg, 'view>) (model: 'model) (msg: 'msg) : 'model * Cmd<'msg> =
        program.Update msg model
