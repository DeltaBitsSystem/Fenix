namespace Fenix.Elmish

open Fenix.Dsl

module ElementTree =
    let rec injectTheme (theme: Theme) (element: Element) : Element =
        let withTheme =
            match element.Theme with
            | Some _ -> element
            | None -> { element with Theme = Some theme }

        let element = applyThemeAdjustments withTheme

        { element with
            Children = element.Children |> List.map (injectTheme theme) }

    let rec markFocus (focusedKey: string option) (element: Element) =
        let focused =
            match element.Key, focusedKey with
            | Some key, Some target -> key = target
            | _ -> false

        { element with
            Extra =
                if focused then
                    element.Extra.Add(ElementKeys.IsFocused, box true)
                else
                    element.Extra.Remove ElementKeys.IsFocused
            Children = element.Children |> List.map (markFocus focusedKey) }

    let rec markInteraction
        (hoveredPaths: Set<int list>)
        (pressedPaths: Set<int list>)
        (path: int list)
        (element: Element)
        =
        let hovered = hoveredPaths.Contains path
        let pressed = pressedPaths.Contains path

        { element with
            Extra =
                element.Extra
                |> fun value ->
                    if hovered then
                        value.Add(ElementKeys.IsHovered, box true)
                    else
                        value.Remove ElementKeys.IsHovered
                |> fun value ->
                    if pressed then
                        value.Add(ElementKeys.IsPressed, box true)
                    else
                        value.Remove ElementKeys.IsPressed
            Children =
                element.Children
                |> List.mapi (fun index child -> markInteraction hoveredPaths pressedPaths (path @ [ index ]) child) }
