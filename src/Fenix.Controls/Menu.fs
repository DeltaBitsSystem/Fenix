namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module Menu =


    let menuItem (theme: ExtendedTheme) (label: string) (props: Prop list) (onClick: unit -> unit) : Element =
        let elem =
            { Element.Default with
                Kind = MenuItem
                Text = Some label
                Key = Some("menu." + label) }

        let elem = List.fold (fun e p -> p e) elem props

        { elem with
            Theme = Some theme
            OnClick = Some onClick }
        |> Accessibility.focusable true

    let menuBar (theme: ExtendedTheme) (items: Element list) (props: Prop list) : Element =
        let elem =
            { Element.Default with
                Kind = MenuBar
                Children = items
                Style =
                    { LayoutProps.Default with
                        Direction = Row
                        Gap = 0f } }

        let elem = List.fold (fun e p -> p e) elem props

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let itemWidth = result.Rect.Width / float32 (max 1 element.Children.Length)
            canvas.DrawRect(result.Rect, Some { Color = theme.Surface }, None)
            let mutable childElems = element.Children
            let mutable i = 0
            let childResults = result.Children

            while not (List.isEmpty childElems) do
                match childElems with
                | ce :: rest when i < childResults.Length ->
                    Paint.paint mt canvas ce childResults.[i]
                    childElems <- rest
                    i <- i + 1
                | _ -> ()

        { elem with
            Theme = Some theme
            RenderCallback = Some renderCallback }

    let menuDropdown (theme: ExtendedTheme) (items: Element list) (props: Prop list) : Element =
        let elem =
            { Element.Default with
                Kind = MenuBar
                Children = items
                Style =
                    { LayoutProps.Default with
                        Direction = Column
                        Gap = 0f } }

        let elem = List.fold (fun e p -> p e) elem props

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            canvas.DrawRoundedRect(
                result.Rect,
                theme.CornerRadius,
                Some { Color = theme.SurfaceRaised },
                Some
                    { Width = theme.BorderWidth
                      Color = theme.Border.Default }
            )

            let mutable childElems = element.Children
            let mutable i = 0
            let childResults = result.Children

            while not (List.isEmpty childElems) do
                match childElems with
                | ce :: rest when i < childResults.Length ->
                    Paint.paint mt canvas ce childResults.[i]
                    childElems <- rest
                    i <- i + 1
                | _ -> ()

        { elem with
            Theme = Some theme
            RenderCallback = Some renderCallback }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Menu }
