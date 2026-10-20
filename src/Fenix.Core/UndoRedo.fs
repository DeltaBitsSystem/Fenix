namespace Fenix.Core

type UndoRedo<'a> =
    { Past: 'a list
      Present: 'a
      Future: 'a list }

module UndoRedo =
    let create (initial: 'a) : UndoRedo<'a> =
        { Past = []
          Present = initial
          Future = [] }

    let push (state: 'a) (ur: UndoRedo<'a>) : UndoRedo<'a> =
        { Past = ur.Present :: ur.Past |> List.truncate 100
          Present = state
          Future = [] }

    let undo (ur: UndoRedo<'a>) : UndoRedo<'a> option =
        match ur.Past with
        | [] -> None
        | prev :: rest ->
            Some
                { Past = rest
                  Present = prev
                  Future = ur.Present :: ur.Future }

    let redo (ur: UndoRedo<'a>) : UndoRedo<'a> option =
        match ur.Future with
        | [] -> None
        | next :: rest ->
            Some
                { Past = ur.Present :: ur.Past
                  Present = next
                  Future = rest }

    let current (ur: UndoRedo<'a>) : 'a = ur.Present

    let canUndo (ur: UndoRedo<'a>) = not (List.isEmpty ur.Past)
    let canRedo (ur: UndoRedo<'a>) = not (List.isEmpty ur.Future)
