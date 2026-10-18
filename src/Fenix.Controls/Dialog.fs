namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module Dialog =


    let create
        (theme: ExtendedTheme)
        (title: string)
        (isOpen: bool)
        (props: Prop list)
        (onClose: unit -> unit)
        (content: Element)
        : Element =
        let elem =
            { Element.Default with
                Kind = Dialog
                Children = [ content ]
                Key = Some "dialog" }

        let elem = List.fold (fun e p -> p e) elem props
        let extra = elem.Extra.Add(Keys.dialogOpen, box isOpen)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            if not isOpen then
                ()
            else
                canvas.DrawRect(
                    { X = 0f
                      Y = 0f
                      Width = 2000f
                      Height = 2000f },
                    Some { Color = Color.rgba 0uy 0uy 0uy 128uy },
                    None
                )

                let dialogWidth = 400f
                let dialogHeight = 300f
                let dialogX = (result.Rect.Width - dialogWidth) / 2f
                let dialogY = (result.Rect.Height - dialogHeight) / 2f

                let dialogRect =
                    { X = dialogX
                      Y = dialogY
                      Width = dialogWidth
                      Height = dialogHeight }

                canvas.DrawRoundedRect(
                    dialogRect,
                    theme.CornerRadius,
                    Some { Color = theme.SurfaceRaised },
                    Some
                        { Width = theme.BorderWidth
                          Color = theme.Border.Default }
                )

                let titleBarRect =
                    { X = dialogX
                      Y = dialogY
                      Width = dialogWidth
                      Height = 40f }

                canvas.DrawRoundedRect(titleBarRect, theme.CornerRadius, Some { Color = theme.Surface }, None)

                let ts =
                    element.TextStyle
                    |> Option.defaultValue
                        { (toTextStyle theme.Text.Primary) with
                            Bold = true }

                let titleMetrics = mt title ts

                canvas.DrawText(
                    title,
                    { X = dialogX + 16f
                      Y = TextLayout.lineBaseline dialogY 40f titleMetrics },
                    ts
                )

                let closeBtnRect =
                    { X = dialogX + dialogWidth - 36f
                      Y = dialogY + 8f
                      Width = 24f
                      Height = 24f }

                canvas.DrawRoundedRect(closeBtnRect, 4f, Some { Color = theme.Danger }, None)
                let closeTs = { ts with Size = 14f }
                let closeMetrics = mt "x" closeTs

                canvas.DrawText(
                    "x",
                    { X = closeBtnRect.X + 6f
                      Y = TextLayout.centeredBaseline closeBtnRect closeMetrics },
                    closeTs
                )

                if element.Children.Length > 0 then
                    Paint.paint mt canvas element.Children.[0] result.Children.[0]

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick =
                Some(fun () ->
                    if isOpen then
                        onClose ()) }
