namespace FootballManager.Views

open System
open FootballManager
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Render
open FootballEngine.Domain

module Icons =

    let home =
        Icon.ofSvg "home" [ "M3 11 12 3l9 8v9a1 1 0 0 1-1 1h-5v-6H9v6H4a1 1 0 0 1-1-1z" ]

    let inbox = Icon.ofSvg "inbox" [ "M4 5h16v14H4zM3 12h5l2 3h4l2-3h5" ]
    let news = Icon.ofSvg "news" [ "M4 5h13v14H4zM17 8h3v9h-3M8 9h5M8 13h5" ]

    let squad =
        Icon.ofSvg
            "squad"
            [ "M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM2 21v-2a5 5 0 0 1 5-5h4a5 5 0 0 1 5 5v2M17 4a3 3 0 0 1 0 6M22 21v-2a4 4 0 0 0-3-3.9" ]

    let tactics = Icon.ofSvg "tactics" [ "M3 5h18v14H3zM3 12h18M12 5v14" ]
    let training = Icon.ofSvg "training" [ "M6 7v10M3 9v6M18 7v10M21 9v6M6 12h12" ]
    let calendar = Icon.ofSvg "calendar" [ "M3 5h18v16H3zM3 10h18M8 3v4M16 3v4" ]

    let ball =
        Icon.ofSvg "ball" [ "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM12 8l3 2-1 3h-4l-1-3z" ]

    let transfers = Icon.ofSvg "transfers" [ "M4 7h14l-3-3M20 17H6l3 3" ]

    let scouting =
        Icon.ofSvg "scouting" [ "M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12zM12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6z" ]

    let finances =
        Icon.ofSvg "finances" [ "M12 2v20M17 6H9a3 3 0 0 0 0 6h6a3 3 0 0 1 0 6H7" ]

    let board =
        Icon.ofSvg "board" [ "M8 4h8v4a4 4 0 0 1-8 0zM8 5H5a3 3 0 0 0 3 5M16 5h3a3 3 0 0 1-3 5M12 12v5M8 21h8M9 17h6" ]

    let settings =
        Icon.ofSvg "settings" [ "M4 7h16M4 12h16M4 17h16M8 5v4M16 10v4M6 15v4" ]

    let whistle = Icon.ofSvg "whistle" [ "M14 8h7l-2 4h-5a5 5 0 1 1 0-4zM9 12h5" ]

    let search =
        Icon.ofSvg "search" [ "M10 4a6 6 0 1 0 0 12 6 6 0 0 0 0-12zM15 15l6 6" ]

    let chevronRight = Icon.ofSvg "chevron-right" [ "M9 6l6 6-6 6" ]
    let chevronLeft = Icon.ofSvg "chevron-left" [ "M15 6l-6 6 6 6" ]
    let check = Icon.ofSvg "check" [ "M4 12l5 5L20 6" ]
    let play = Icon.ofSvg "play" [ "M7 4l13 8-13 8z" ]
    let save = Icon.ofSvg "save" [ "M5 3h11l4 4v14H5zM8 3v6h7V3M8 21v-8h8v8" ]

    let star =
        Icon.ofSvg "star" [ "M12 3l2.6 5.6 6.1.8-4.5 4.2 1.2 6-5.4-3-5.4 3 1.2-6L3.3 9.4l6.1-.8z" ]

    let draw (glyph: IconGlyph) (size: float32) (color: Color) : Element =
        Icon.view glyph [ width size; height size; shrink 0f; foreground color ]

module Components =

    let fill = Palette.fill
    let stroke = Palette.stroke

    let label (style: TextStyle) (content: string) (props: Prop list) : Element =
        text content ([ textStyle style; textAlign TextAlign.Left ] @ props)

    let body size color content props =
        label (Palette.body size color) content props

    let bold size color content props =
        label (Palette.bodyBold size color) content props

    let display size color content props =
        label (Palette.display size color) content props

    let eyebrow (content: string) props =
        label (Palette.bodyBold 10.5f Palette.textMuted) (content.ToUpperInvariant()) props

    let card (props: Prop list) (children: Element list) : Element =
        vstack
            ([ background (fill Palette.bgCard)
               border (stroke Palette.border)
               cornerRadius 10f ]
             @ props)
            children

    let chip (labelText: string) (foregroundColor: Color) (backgroundColor: Color) (borderColor: Color) : Element =
        hstack
            [ background (fill backgroundColor)
              border (stroke borderColor)
              cornerRadius 999f
              paddingHorizontal 11f
              paddingVertical 5f
              align Align.Center
              alignSelf Align.Start ]
            [ label (Palette.bodyBold 10.5f foregroundColor) (labelText.ToUpperInvariant()) [ height 14f ] ]

    let primaryButton (labelText: string) (props: Prop list) : Element =
        button
            labelText
            ([ textStyle (Palette.bodyBold 13f Palette.onAccent)
               background (fill Palette.accent)
               cornerRadius 8f
               paddingHorizontal 18f
               height 40f
               shrink 0f ]
             @ props)

    let secondaryButton (labelText: string) (props: Prop list) : Element =
        button
            labelText
            ([ textStyle (Palette.bodyBold 13f Palette.textMain)
               background (fill Palette.bgElevated)
               border (stroke Palette.borderStrong)
               cornerRadius 8f
               paddingHorizontal 18f
               height 40f
               shrink 0f ]
             @ props)

    let ghostButton (labelText: string) (props: Prop list) : Element =
        button
            labelText
            ([ textStyle (Palette.bodyBold 12f Palette.textSub)
               ghost
               cornerRadius 8f
               paddingHorizontal 12f
               height 34f
               shrink 0f ]
             @ props)

    let crest (kit: ClubKit) (size: float32) : Element =
        let primary = Color.hex kit.Primary
        let secondary = Color.hex kit.Secondary
        let trim = Color.hex kit.Trim

        Drawing.create [ width size; height size ] (fun context ->
            let bounds = context.Bounds
            let radius = size * 0.24f
            context.Canvas.DrawRoundedRect(bounds, radius, Some(fill primary), Some(stroke trim))

            context.Canvas.PushClip(
                { X = bounds.X + 1.5f
                  Y = bounds.Y + 1.5f
                  Width = bounds.Width - 3f
                  Height = bounds.Height - 3f }
            )

            match kit.Pattern with
            | Plain -> ()
            | Stripes ->
                for index in 1..3 do
                    let stripeWidth = bounds.Width / 7f

                    context.Canvas.DrawRect(
                        { X = bounds.X + float32 index * stripeWidth * 2f - stripeWidth / 2f
                          Y = bounds.Y
                          Width = stripeWidth
                          Height = bounds.Height },
                        Some(fill secondary),
                        None
                    )
            | Hoops ->
                for index in 1..3 do
                    let hoopHeight = bounds.Height / 7f

                    context.Canvas.DrawRect(
                        { X = bounds.X
                          Y = bounds.Y + float32 index * hoopHeight * 2f - hoopHeight / 2f
                          Width = bounds.Width
                          Height = hoopHeight },
                        Some(fill secondary),
                        None
                    )
            | Band ->
                context.Canvas.DrawRect(
                    { X = bounds.X
                      Y = bounds.Y + bounds.Height * 0.38f
                      Width = bounds.Width
                      Height = bounds.Height * 0.24f },
                    Some(fill secondary),
                    None
                )
            | Halves ->
                context.Canvas.DrawRect(
                    { X = bounds.X + bounds.Width / 2f
                      Y = bounds.Y
                      Width = bounds.Width / 2f
                      Height = bounds.Height },
                    Some(fill secondary),
                    None
                )
            | Sash ->
                let band = bounds.Width * 0.34f
                let mutable offset = -band

                while offset < bounds.Width do
                    context.Canvas.DrawRect(
                        { X = bounds.X + offset
                          Y = bounds.Y
                          Width = band * 0.55f
                          Height = bounds.Height },
                        Some(fill secondary),
                        None
                    )

                    offset <- offset + band

            context.Canvas.PopClip())

    let stars (count: int) : Element =
        hstack
            [ gap 3f; align Align.Center ]
            [ for index in 1..5 ->
                  Drawing.create [ width 8f; height 8f ] (fun context ->
                      let bounds = context.Bounds
                      let inset = 1f

                      context.Canvas.DrawRoundedRect(
                          { X = bounds.X + inset
                            Y = bounds.Y + inset
                            Width = bounds.Width - inset * 2f
                            Height = bounds.Height - inset * 2f },
                          999f,
                          Some(
                              fill (
                                  if index <= count then
                                      Palette.warning
                                  else
                                      Palette.borderStrong
                              )
                          ),
                          None
                      )) ]

    let divider: Element =
        hstack [ widthFill; height 1f; background (fill Palette.border) ] []

    let stat (title: string) (value: string) (color: Color) : Element =
        vstack [ gap 3f ] [ eyebrow title []; label (Palette.display 22f color) value [] ]

    let navItem
        (glyph: IconGlyph)
        (labelText: string)
        (active: bool)
        (badge: int option)
        (action: unit -> unit)
        : Element =
        let badgeElements =
            match badge with
            | Some count when count > 0 ->
                [ hstack
                      [ background (fill Palette.hot)
                        cornerRadius 5f
                        paddingHorizontal 7f
                        height 20f
                        align Align.Center ]
                      [ label (Palette.bodyBold 11f Palette.onAccent) (string count) [ height 14f ] ] ]
            | _ -> []

        hstack
            [ widthFill
              height 38f
              paddingLeft 10f
              paddingRight 10f
              gap 10f
              cornerRadius 7f
              align Align.Center
              background (fill (if active then Palette.bgCardHover else Color.Transparent))
              cursor Fenix.Platform.Cursor.Hand
              onClick action ]
            ([ hstack
                   [ width 3f
                     height 20f
                     cornerRadius 2f
                     background (fill (if active then Palette.accent else Color.Transparent)) ]
                   []
               Icons.draw glyph 17f (if active then Palette.accent else Palette.textMuted)
               label (Palette.body 13f (if active then Palette.textMain else Palette.textSub)) labelText [ grow 1f ] ]
             @ badgeElements)
