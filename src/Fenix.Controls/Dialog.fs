namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Platform

module Dialog =

    [<Literal>]
    let ModalKey = "controls.modal"

    let private createWith
        (compact: bool)
        (theme: ExtendedTheme)
        (title: string)
        (isOpen: bool)
        (props: Prop list)
        (onClose: unit -> unit)
        (content: Element)
        : Element =
        let baseElem =
            { Element.Default with
                Kind = Dialog
                Key = Some "dialog"
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Row
                        Justify = Justify.Center
                        Align = Align.Center
                        Width = Some Dim.Fill
                        Height = Some Dim.Fill } }

        let configured = List.fold (fun e p -> p e) baseElem props
        let rootKey = configured.Key |> Option.defaultValue "dialog"
        let surfaceKey = rootKey + ".surface"

        let titleElement =
            text
                title
                [ key (surfaceKey + ".title")
                  textStyle
                      { (toTextStyle theme.Text.Primary) with
                          Color = theme.Dialog.TitleText
                          Bold = true }
                  grow 1f ]

        let closeButton =
            button
                "x"
                [ key (surfaceKey + ".close")
                  width 24f
                  height 24f
                  background { Color = theme.Danger }
                  textStyle
                      { (toTextStyle theme.Text.Primary) with
                          Size = 14f
                          Color = theme.Text.OnAccent.Color }
                  onFocus (fun () -> ())
                  onClick onClose ]

        let header =
            { Element.Default with
                Kind = Box
                Key = Some(surfaceKey + ".header")
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Row
                        Height = Some(Dim.Px 40f)
                        Align = Align.Center
                        Padding =
                            { Left = 16f
                              Top = 0f
                              Right = 8f
                              Bottom = 0f } }
                Background = Some { Color = theme.Dialog.TitleBackground }
                Children = [ titleElement; closeButton ] }

        let contentBox =
            { Element.Default with
                Kind = Box
                Key = Some(surfaceKey + ".content")
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Column
                        Grow = if compact then 0f else 1f
                        Padding = Edges.Uniform 16f }
                Children = [ content ] }

        let surface =
            { Element.Default with
                Kind = Box
                Key = Some surfaceKey
                Theme = Some theme
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Column
                        Width = if compact then Some(Dim.Px 520f) else Some Dim.Fill
                        Height = if compact then None else Some Dim.Fill
                        MaxWidth = Some(if compact then 520f else 720f)
                        MaxHeight = Some(if compact then 360f else 560f)
                        Margin = Edges.Uniform(if compact then 24f else 48f)
                        Overflow = Overflow.Hidden }
                Background = Some { Color = theme.Dialog.Surface }
                Border =
                    Some
                        { Width = theme.BorderWidth
                          Color = theme.Dialog.Border }
                CornerRadius = Some theme.Dialog.Radius
                Children = [ header; contentBox ] }

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (measureText: string -> TextStyle -> TextMetrics)
            =
            if isOpen then
                canvas.DrawRect(result.Rect, Some { Color = theme.Dialog.Scrim }, None)

                if element.Children.Length > 0 && result.Children.Length > 0 then
                    Paint.paint measureText canvas element.Children.[0] result.Children.[0]

        let style =
            if isOpen then
                configured.Style
            else
                { configured.Style with
                    Width = Some(Dim.Px 0f)
                    Height = Some(Dim.Px 0f) }

        let extra =
            let withOpen = configured.Extra.Add(Keys.dialogOpen, box isOpen)

            if isOpen then
                withOpen.Add(ModalKey, box true)
            else
                withOpen

        { configured with
            Style = style
            Extra = extra
            Theme = Some theme
            Children = [ surface ]
            RenderCallback = Some renderCallback
            OnClick = None
            OnKeyDown =
                Some(fun key _ ->
                    if isOpen && key = Escape then
                        onClose ()) }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Dialog
                Name = Some title
                Hidden = not isOpen }

    let create
        (theme: ExtendedTheme)
        (title: string)
        (isOpen: bool)
        (props: Prop list)
        (onClose: unit -> unit)
        (content: Element)
        : Element =
        createWith false theme title isOpen props onClose content

    let createCompact
        (theme: ExtendedTheme)
        (title: string)
        (isOpen: bool)
        (props: Prop list)
        (onClose: unit -> unit)
        (content: Element)
        : Element =
        createWith true theme title isOpen props onClose content
