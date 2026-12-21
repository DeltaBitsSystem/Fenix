namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Dsl

/// A vector glyph: SVG path data on a square view box, drawn as strokes so it
/// stays sharp at any size and scale. Build your own with `Icon.ofSvg`.
type IconGlyph private (iconName: string, viewBoxSize: float32, paths: Path list, filled: bool) =
    member _.IconName = iconName
    member _.ViewBoxSize = viewBoxSize
    member _.Paths = paths
    /// Filled glyphs are painted with the color instead of stroked.
    member _.Filled = filled

    /// Parses SVG path data authored on a `viewBoxSize` square. Fails fast on
    /// invalid data so broken icons surface at startup, not at paint time.
    static member OfSvg(name: string, viewBoxSize: float32, data: string list, ?filled: bool) =
        let paths =
            data
            |> List.map (fun d ->
                match SvgPath.parse d with
                | Ok path -> path
                | Error message -> invalidArg "data" (sprintf "Icon '%s': %s" name message))

        IconGlyph(name, viewBoxSize, paths, defaultArg filled false)

module Icon =
    /// Stroke width on the 24-unit grid; scales with the icon.
    [<Literal>]
    let StrokeWidth = 2f

    let ofSvg name (data: string list) = IconGlyph.OfSvg(name, 24f, data)

    let ofSvgFilled name (data: string list) = IconGlyph.OfSvg(name, 24f, data, true)

    /// Paints `glyph` centered in `bounds` with `color`.
    let draw (canvas: ICanvas) (bounds: Rect) (color: Color) (glyph: IconGlyph) =
        let viewBox =
            { X = 0f
              Y = 0f
              Width = glyph.ViewBoxSize
              Height = glyph.ViewBoxSize }

        let scale = min bounds.Width bounds.Height / glyph.ViewBoxSize

        for path in glyph.Paths do
            let fitted = SvgPath.fit viewBox bounds path

            if glyph.Filled then
                canvas.DrawPath(fitted, Some { Color = color }, None)
            else
                CanvasPaths.drawPathStroked
                    canvas
                    fitted
                    None
                    { Width = StrokeWidth * scale
                      Color = color }
                    PathStrokeOptions.Default

    /// An icon element. Default size 20; color follows the text color
    /// (`foreground`, `textColor`) or the theme's primary text.
    let view (glyph: IconGlyph) (props: Prop list) : Element =
        Drawing.create ([ Props.width 20f; Props.height 20f ] @ props) (fun context ->
            let color =
                match context.Element.TextStyle with
                | Some style -> style.Color
                | None -> context.Theme.Text.Primary.Color

            let color =
                if context.IsEnabled then
                    color
                else
                    context.Theme.Interactive.DisabledForeground

            draw context.Canvas context.Bounds color glyph)
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Image
                Name = Some glyph.IconName }

/// A small base set of original line icons on a 24-unit grid.
module Icons =
    let mic =
        Icon.ofSvg
            "mic"
            [ "M9 5a3 3 0 0 1 6 0v6a3 3 0 0 1-6 0Z"
              "M5 10v1a7 7 0 0 0 14 0v-1"
              "M12 18v3"
              "M8 21h8" ]

    let micOff =
        Icon.ofSvg
            "mic-off"
            [ "M15 9.5V5a3 3 0 0 0-5.6-1.5"
              "M9 9v2a3 3 0 0 0 5 2.2"
              "M5 10v1a7 7 0 0 0 11.5 5.4"
              "M19 10v1a7 7 0 0 1-.6 2.8"
              "M12 18v3"
              "M3 3l18 18" ]

    let speaker =
        Icon.ofSvg
            "speaker"
            [ "M4 9h4l5-4v14l-5-4H4Z"
              "M16.5 8.5a5 5 0 0 1 0 7"
              "M19 6a8.5 8.5 0 0 1 0 12" ]

    let speakerMuted =
        Icon.ofSvg "speaker-muted" [ "M4 9h4l5-4v14l-5-4H4Z"; "M17 9l5 6"; "M22 9l-5 6" ]

    let home = Icon.ofSvg "home" [ "M3 11l9-7 9 7"; "M5 9.5V20h5v-6h4v6h5V9.5" ]

    let private gearOutline =
        let teeth = 8
        let outer, inner = 10f, 7.6f
        let toothHalf, rootHalf = 0.17f, 0.22f

        let at (radius: float32) (angle: float32) =
            sprintf "%.3f %.3f" (12f + radius * cos angle) (12f + radius * sin angle)

        let segments =
            [ for tooth in 0 .. teeth - 1 do
                  let center = float32 tooth * 2f * System.MathF.PI / float32 teeth
                  let step = System.MathF.PI / float32 teeth
                  yield at inner (center - step + rootHalf * step)
                  yield at outer (center - toothHalf)
                  yield at outer (center + toothHalf)
                  yield at inner (center + step - rootHalf * step) ]

        "M" + String.concat " L" segments + " Z"

    let settings =
        Icon.ofSvg "settings" [ gearOutline; "M12 8.8a3.2 3.2 0 1 0 0 6.4a3.2 3.2 0 1 0 0-6.4Z" ]

    let folder =
        Icon.ofSvg "folder" [ "M3 6a1 1 0 0 1 1-1h5l2 2h9a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1Z" ]

    let copy =
        Icon.ofSvg
            "copy"
            [ "M9 9h10a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1H9a1 1 0 0 1-1-1V10a1 1 0 0 1 1-1Z"
              "M5 15H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v1" ]

    let download = Icon.ofSvg "download" [ "M12 3v12"; "M7 10l5 5 5-5"; "M4 19h16" ]

    let upload = Icon.ofSvg "upload" [ "M12 21V9"; "M7 14l5-5 5 5"; "M4 5h16" ]

    let refresh = Icon.ofSvg "refresh" [ "M20 12a8 8 0 1 1-2.3-5.6"; "M20 4v5h-5" ]

    let check = Icon.ofSvg "check" [ "M5 12.5l4.5 4.5L19 7" ]

    let close = Icon.ofSvg "close" [ "M6 6l12 12"; "M18 6L6 18" ]

    let plus = Icon.ofSvg "plus" [ "M12 5v14"; "M5 12h14" ]

    let minus = Icon.ofSvg "minus" [ "M5 12h14" ]

    let chevronDown = Icon.ofSvg "chevron-down" [ "M6 9l6 6 6-6" ]

    let chevronUp = Icon.ofSvg "chevron-up" [ "M6 15l6-6 6 6" ]

    let chevronRight = Icon.ofSvg "chevron-right" [ "M9 6l6 6-6 6" ]

    let chevronLeft = Icon.ofSvg "chevron-left" [ "M15 6l-6 6 6 6" ]

    let info =
        Icon.ofSvg "info" [ "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18Z"; "M12 11v5"; "M12 7.5v.5" ]

    let warning =
        Icon.ofSvg "warning" [ "M12 3.5L2.5 20h19Z"; "M12 10v4.5"; "M12 17.5v.5" ]

    let play = Icon.ofSvg "play" [ "M7 4.5v15L19.5 12Z" ]

    let stop =
        Icon.ofSvg "stop" [ "M6 5h12a1 1 0 0 1 1 1v12a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1Z" ]

    let record = Icon.ofSvgFilled "record" [ "M12 5a7 7 0 1 0 0 14a7 7 0 1 0 0-14Z" ]

    let wifi =
        Icon.ofSvg
            "wifi"
            [ "M2.5 9a14 14 0 0 1 19 0"
              "M5.5 12.5a9.5 9.5 0 0 1 13 0"
              "M8.5 16a5 5 0 0 1 7 0"
              "M12 19.5v.5" ]

    let monitor =
        Icon.ofSvg
            "monitor"
            [ "M4 4h16a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1Z"
              "M9 20h6"
              "M12 16v4" ]

    let phone =
        Icon.ofSvg
            "phone"
            [ "M8 2h8a2 2 0 0 1 2 2v16a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2Z"
              "M11 18.5h2" ]

    let search =
        Icon.ofSvg "search" [ "M10.5 4a6.5 6.5 0 1 0 0 13a6.5 6.5 0 1 0 0-13Z"; "M15.5 15.5L20 20" ]

    let clock =
        Icon.ofSvg "clock" [ "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18Z"; "M12 7v5l3 2" ]

    let activity = Icon.ofSvg "activity" [ "M3 12h4l3-8 4 16 3-8h4" ]

    let all =
        [ mic
          micOff
          speaker
          speakerMuted
          home
          settings
          folder
          copy
          download
          upload
          refresh
          check
          close
          plus
          minus
          chevronDown
          chevronUp
          chevronRight
          chevronLeft
          info
          warning
          play
          stop
          record
          wifi
          monitor
          phone
          search
          clock
          activity ]

/// A button painted in a theme button variant, with an optional icon before its label. The label
/// takes text props (`fontSize`, `bold`, ...); colours come from the variant. Identity follows the
/// position in the tree unless the caller passes `key`.
module Button =
    let private isEnabled (element: Element) =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private inheritText (parent: Element) (child: Element) =
        let child =
            match parent.TextStyle with
            | Some style when child.TextStyle.IsNone -> { child with TextStyle = Some style }
            | _ -> child

        let child =
            match parent.Extra.TryFind ElementKeys.TextAdjust with
            | Some adjust ->
                { child with
                    Extra = child.Extra.Add(ElementKeys.TextAdjust, adjust) }
            | None -> child

        let variant = ButtonVariant.ofElement parent
        let enabled = isEnabled parent

        child
        |> Props.themed (fun theme ->
            [ fun element ->
                  let control = theme.Buttons.For variant

                  let foreground =
                      if enabled then
                          control.Normal.Foreground
                      else
                          control.Disabled.Foreground

                  let style =
                      element.TextStyle
                      |> Option.defaultValue
                          { toTextStyle theme.Text.Primary with
                              Size = 13f
                              Bold = true }

                  let style =
                      if parent.TextStyle.IsSome && enabled then
                          style
                      else
                          { style with Color = foreground }

                  { element with TextStyle = Some style } ])

    /// `glyph` before `label`; either may be omitted (`None`, `""`).
    let create (variant: ButtonVariant) (glyph: IconGlyph option) (label: string) (props: Prop list) : Element =
        let element =
            Leaves.button label ([ Props.variant variant; Props.shrink 0f ] @ props)

        let iconSize =
            match element.TextStyle with
            | Some style -> style.Size + 2f
            | None -> 16f

        let children =
            [ match glyph with
              | Some glyph -> Icon.view glyph [ Props.width iconSize; Props.height iconSize; Props.shrink 0f ]
              | None -> ()
              if label <> "" then
                  Leaves.text label [ Props.textMaxLines 1 ] ]
            |> List.map (inheritText element)

        { element with
            Text = None
            Children = children
            Style =
                { element.Style with
                    Direction = Direction.Row
                    Gap = (if element.Style.Gap = 0f then 8f else element.Style.Gap) } }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Button
                Name =
                    Some(
                        if label <> "" then
                            label
                        else
                            glyph |> Option.map _.IconName |> Option.defaultValue ""
                    ) }

    let primary (label: string) (props: Prop list) =
        create ButtonVariant.Primary None label props

    let secondary (label: string) (props: Prop list) =
        create ButtonVariant.Secondary None label props

    let ghost (label: string) (props: Prop list) =
        create ButtonVariant.Ghost None label props

    let danger (label: string) (props: Prop list) =
        create ButtonVariant.Danger None label props

    /// One option of a filter or mode row: primary while active, secondary otherwise.
    let toggle (active: bool) (label: string) (props: Prop list) : Element =
        create
            (if active then
                 ButtonVariant.Primary
             else
                 ButtonVariant.Secondary)
            None
            label
            props
        |> fun element ->
            { element with
                Semantics =
                    { element.Semantics with
                        Selected = Some active } }

    /// An icon-only ghost button. The tooltip is required (and becomes the accessible name),
    /// so an icon never ships without a discoverable meaning.
    let icon (tooltip: string) (glyph: IconGlyph) (props: Prop list) : Element =
        if tooltip.Trim() = "" then
            invalidArg "tooltip" "An icon-only button needs a tooltip."

        create
            ButtonVariant.Ghost
            (Some glyph)
            ""
            ([ Props.tooltip tooltip; Props.accessibleName tooltip; Props.padding 0f ]
             @ props)
