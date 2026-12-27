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

    /// An element ready to measure and paint outside of a running window. Deferred parts are built
    /// first, as the window does, so that they get the theme too.
    let prepare (theme: Theme) (element: Element) : Element =
        element |> ControlState.resolve (ControlStateStore()) |> injectTheme theme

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

    let rec markDrag
        (dragOverPath: int list option)
        (dragSourceKey: string option)
        (dragSourcePath: int list option)
        (path: int list)
        (element: Element)
        =
        let dragOver =
            match dragOverPath with
            | Some target -> target = path
            | None -> false

        let dragging =
            match dragSourceKey, element.Key with
            | Some key, Some elementKey -> key = elementKey
            | _ ->
                match dragSourcePath with
                | Some target -> target = path
                | None -> false

        { element with
            Extra =
                element.Extra
                |> fun value ->
                    if dragOver then
                        value.Add(ElementKeys.IsDragOver, box true)
                    else
                        value.Remove ElementKeys.IsDragOver
                |> fun value ->
                    if dragging then
                        value.Add(ElementKeys.IsDragging, box true)
                    else
                        value.Remove ElementKeys.IsDragging
            Children =
                element.Children
                |> List.mapi (fun index child ->
                    markDrag dragOverPath dragSourceKey dragSourcePath (path @ [ index ]) child) }
