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

    /// `fitted` is the largest size of a dialog as big as its content; without it the dialog fills the window up to its
    /// usual size.
    let private createWith
        (fitted: Size option)
        (title: string)
        (isOpen: bool)
        (props: Prop list)
        (onClose: unit -> unit)
        (content: Element)
        : Element =
        let baseElem =
            { Element.Default with
                Kind = Dialog
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Row
                        Justify = Justify.Center
                        Align = Align.Center
                        Width = Some Dim.Fill
                        Height = Some Dim.Fill } }

        let configured = List.fold (fun e p -> p e) baseElem props

        let titleElement =
            text
                title
                [ themed (fun theme ->
                      [ textStyle
                            { (toTextStyle theme.Text.Primary) with
                                Color = theme.Dialog.TitleText
                                Bold = true } ])
                  grow 1f ]

        let closeButton =
            Button.icon "Close" Icons.close [ width 28f; height 28f; onFocus (fun () -> ()); onClick onClose ]

        let header =
            { Element.Default with
                Kind = Box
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
                Children = [ titleElement; closeButton ] }
            |> themed (fun theme -> [ background { Color = theme.Dialog.TitleBackground } ])

        let contentBox =
            { Element.Default with
                Kind = Box
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Column
                        Grow = if fitted.IsSome then 0f else 1f
                        Padding = Edges.Uniform 16f }
                Children = [ content ] }

        let surface =
            { Element.Default with
                Kind = Box
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Column
                        Width =
                            Some(
                                fitted
                                |> Option.map (fun size -> Dim.Px size.Width)
                                |> Option.defaultValue Dim.Fill
                            )
                        Height = if fitted.IsSome then None else Some Dim.Fill
                        MaxWidth = Some(fitted |> Option.map _.Width |> Option.defaultValue 720f)
                        MaxHeight = Some(fitted |> Option.map _.Height |> Option.defaultValue 560f)
                        Margin = Edges.Uniform(if fitted.IsSome then 24f else 48f)
                        Overflow = Overflow.Hidden }
                Children = [ header; contentBox ] }
            |> themed (fun theme ->
                [ background { Color = theme.Dialog.Surface }
                  border
                      { Width = theme.BorderWidth
                        Color = theme.Dialog.Border }
                  cornerRadius theme.Dialog.Radius ])

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (measureText: string -> TextStyle -> TextMetrics)
            =
            let theme = element.Theme |> Option.defaultValue Theme.Default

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

    let create (title: string) (isOpen: bool) (props: Prop list) (onClose: unit -> unit) (content: Element) : Element =
        createWith None title isOpen props onClose content

    let createCompact
        (title: string)
        (isOpen: bool)
        (props: Prop list)
        (onClose: unit -> unit)
        (content: Element)
        : Element =
        createWith (Some { Width = 520f; Height = 360f }) title isOpen props onClose content

    /// A dialog `width` wide and as tall as its content, up to `maxHeight`. Content that may be taller scrolls on its own.
    let createFitted
        (width: float32)
        (maxHeight: float32)
        (title: string)
        (isOpen: bool)
        (props: Prop list)
        (onClose: unit -> unit)
        (content: Element)
        : Element =
        createWith (Some { Width = width; Height = maxHeight }) title isOpen props onClose content
