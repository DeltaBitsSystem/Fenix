namespace Fenix.Elmish

type Program<'model, 'msg, 'view> =
    { Init: unit -> 'model * Cmd<'msg>
      Update: 'msg -> 'model -> 'model * Cmd<'msg>
      View: 'model -> ('msg -> unit) -> 'view
      Subscribe: 'model -> Sub<'msg> }

module Program =
    let mkProgram init update view : Program<'model, 'msg, 'view> =
        { Init = init
          Update = update
          View = view
          Subscribe = fun _ -> Sub.none }

    let mkSimple init update view : Program<'model, 'msg, 'view> =
        mkProgram (fun () -> init (), Cmd.none) (fun msg model -> update msg model, Cmd.none) view

    let withSubscription subscribe (program: Program<'model, 'msg, 'view>) = { program with Subscribe = subscribe }

    let step (program: Program<'model, 'msg, 'view>) (model: 'model) (msg: 'msg) : 'model * Cmd<'msg> =
        program.Update msg model
