namespace Fenix.Dsl

open Fenix.Core
open Fenix.Render

[<AutoOpen>]
module ThemeUtils =
    let toTextStyle (t: ThemeTextStyle) : TextStyle =
        { FontFamily = t.FontFamily
          Size = t.Size
          Color = t.Color
          Bold = t.Bold
          Italic = t.Italic }

    /// Applies text props (`fontSize`, `bold`, `typography`, ...) against the
    /// element's theme and removes them, so applying twice is harmless.
    let applyTextAdjust (element: Element) : Element =
        match element.Extra.TryFind ElementKeys.TextAdjust with
        | Some(:? (Theme -> TextStyle -> TextStyle) as adjust) ->
            let theme = element.Theme |> Option.defaultValue ExtendedTheme.Default

            let baseStyle =
                element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

            { element with
                TextStyle = Some(adjust theme baseStyle)
                Extra = element.Extra.Remove ElementKeys.TextAdjust }
        | _ -> element

    /// Applies `themed` props, then text props, against the element's theme.
    /// Called once per element when the theme is injected.
    let applyThemeAdjustments (element: Element) : Element =
        let element =
            match element.Extra.TryFind ElementKeys.Themed with
            | Some(:? (Theme -> Element -> Element) as themed) ->
                let theme = element.Theme |> Option.defaultValue ExtendedTheme.Default

                themed
                    theme
                    { element with
                        Extra = element.Extra.Remove ElementKeys.Themed }
            | _ -> element

        applyTextAdjust element
