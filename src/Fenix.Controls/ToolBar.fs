namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

type ToolBarItem =
    { Id: string
      Label: string option
      Tooltip: string
      IsEnabled: bool
      IsChecked: bool option
      GroupId: string option }

module ToolBar =

    let private separatorElement () : Element =
        let elem =
            { Element.Default with
                Kind = Text
                Text = Some "|" }

        let elem =
            Props.themed
                (fun theme ->
                    [ fun (e: Element) ->
                          { e with
                              TextStyle =
                                  Some(
                                      toTextStyle
                                          { theme.Text.Secondary with
                                              Size = 12f
                                              Color = theme.Chrome.Border }
                                  ) } ])
                elem

        { elem with
            Style =
                { LayoutProps.Default with
                    Padding = Edges.Uniform 4f
                    Align = Align.Center }
            Semantics =
                { Semantics.Default with
                    Role = Some Role.Presentation } }

    let private itemElement (item: ToolBarItem) (onAction: string -> unit) : Element =
        let label = item.Label |> Option.defaultValue ""
        let key = "toolbar." + item.Id

        let elem =
            { Element.Default with
                Kind = Button
                Text = Some label
                Key = Some key }

        let isChecked = item.IsChecked |> Option.defaultValue false

        let elem =
            Props.themed
                (fun theme ->
                    let bgColor, textColor =
                        if not item.IsEnabled then
                            theme.Chrome.Toolbar, theme.Text.Secondary.Color
                        elif isChecked then
                            theme.Accent.Subtle, theme.Text.OnAccent.Color
                        else
                            theme.Chrome.Toolbar, theme.Text.Secondary.Color

                    [ fun (e: Element) ->
                          { e with
                              TextStyle =
                                  Some(
                                      toTextStyle
                                          { theme.Text.Secondary with
                                              Size = 12f
                                              Color = textColor }
                                  )
                              CornerRadius = Some theme.CornerRadius
                              Background = Some { Color = bgColor } } ])
                elem

        let elem =
            { elem with
                Style =
                    { LayoutProps.Default with
                        Padding =
                            { Left = 8f
                              Top = 4f
                              Right = 8f
                              Bottom = 4f }
                        Align = Align.Center }
                OnClick =
                    if item.IsEnabled then
                        Some(fun () -> onAction item.Id)
                    else
                        None }
            |> Accessibility.focusable item.IsEnabled
            |> Semantics.withDefaults
                { Semantics.Default with
                    Role = Some Role.Button
                    Name = Some label
                    Checked = item.IsChecked }

        elem

    let create (items: ToolBarItem list) (props: Prop list) (onAction: string -> unit) : Element =
        let childElements =
            items
            |> List.mapi (fun i item ->
                if item.Label.IsNone then
                    separatorElement (), i
                else
                    itemElement item onAction, i)
            |> List.map fst

        let elem =
            { Element.Default with
                Kind = MenuBar
                Children = childElements
                Style =
                    { LayoutProps.Default with
                        Direction = Row
                        Gap = 0f
                        Align = Align.Center
                        Height = Some(Dim.Px 36f) } }

        let elem = List.fold (fun e p -> p e) elem props

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let theme = element.Theme |> Option.defaultValue Theme.Default
            canvas.DrawRect(result.Rect, Some { Color = theme.Chrome.Toolbar }, None)

            canvas.DrawLine(
                { X = result.Rect.X
                  Y = result.Rect.Y + result.Rect.Height },
                { X = result.Rect.X + result.Rect.Width
                  Y = result.Rect.Y + result.Rect.Height },
                { Width = theme.BorderWidth
                  Color = theme.Chrome.Border }
            )

            let mutable currentX = result.Rect.X
            let mutable currentGroupId: string option = None

            let childResults = result.Children

            for i in 0 .. min items.Length childResults.Length - 1 do
                let item = items.[i]
                let childResult = childResults.[i]

                match item.GroupId with
                | Some gid when currentGroupId <> Some gid && i > 0 -> currentX <- currentX + 8f
                | _ -> ()

                currentGroupId <- item.GroupId

                let offsetRect =
                    { childResult.Rect with
                        X = currentX
                        Y = result.Rect.Y }

                Paint.paint mt canvas element.Children.[i] { childResult with Rect = offsetRect }
                currentX <- currentX + childResult.Rect.Width

        { elem with
            RenderCallback = Some renderCallback }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Toolbar }
