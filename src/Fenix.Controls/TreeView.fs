namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

type TreeNode =
    { Label: string
      Children: TreeNode list }

module TreeView =


    let rec private renderNode
        (canvas: ICanvas)
        (mt: string -> TextStyle -> TextMetrics)
        (ts: TextStyle)
        (node: TreeNode)
        (x: float32)
        (y: float32)
        (indent: float32)
        (expanded: Set<string>)
        =
        let hasChildren = node.Children.Length > 0
        let isExpanded = expanded.Contains(node.Label)

        let bullet =
            if hasChildren then
                (if isExpanded then "v " else "> ")
            else
                "  "

        let ts2 = { ts with Size = ts.Size - 2f }
        let bulletSize = mt bullet ts2
        let baseline = TextLayout.lineBaseline y 22f (mt node.Label ts2)
        canvas.DrawText(bullet, { X = x; Y = baseline }, ts2)

        canvas.DrawText(
            node.Label,
            { X = x + bulletSize.Width
              Y = baseline },
            ts2
        )

        if isExpanded then
            let mutable childY = y + 22f

            for child in node.Children do
                childY <- renderNode canvas mt ts child (x + indent) childY indent expanded

        y + 22f

    let create
        (theme: ExtendedTheme)
        (nodes: TreeNode list)
        (expanded: Set<string>)
        (props: Prop list)
        (onToggle: string -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = TreeView
                Key = Some "treeview" }

        let elem = List.fold (fun e p -> p e) elem props
        let extra = elem.Extra.Add(Keys.expandedNodes, box expanded)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
            canvas.DrawRect(result.Rect, Some { Color = theme.Surface }, None)
            let mutable y = result.Rect.Y + 8f

            for node in nodes do
                y <- renderNode canvas mt ts node (result.Rect.X + 8f) y 20f expanded

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = Some(fun () -> ()) }
