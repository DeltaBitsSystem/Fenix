namespace Fenix.Controls.Editor

type Position = { Line: int; Column: int }

type Selection = { Start: Position; End: Position }

module Position =
    let compare a b =
        if a.Line <> b.Line then
            compare a.Line b.Line
        else
            compare a.Column b.Column

    let min a b = if compare a b <= 0 then a else b
    let max a b = if compare a b > 0 then a else b

module Selection =
    let normalize (sel: Selection) =
        { Start = Position.min sel.Start sel.End
          End = Position.max sel.Start sel.End }

    let isEmpty (sel: Selection) = sel.Start = sel.End

    let contains (pos: Position) (sel: Selection) =
        let n = normalize sel
        Position.compare pos n.Start >= 0 && Position.compare pos n.End <= 0

    let ofTwo a b = { Start = a; End = b }
