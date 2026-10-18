namespace Fenix.Elmish

type Cmd<'msg> = (('msg -> unit) -> unit) list

module Cmd =
    let none : Cmd<'msg> = []
    let ofMsg (msg: 'msg) : Cmd<'msg> = [ fun dispatch -> dispatch msg ]
    let batch (cmds: Cmd<'msg> list) : Cmd<'msg> = List.concat cmds
