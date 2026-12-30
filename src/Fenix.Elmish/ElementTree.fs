namespace Fenix.Elmish

open Fenix.Dsl

/// Passes over the finished tree. A pass that changes nothing returns the tree it was given.
module ElementTree =
    let rec injectTheme (theme: Theme) (element: Element) : Element =
        match MemoizedTree.TryOf element with
        | ValueSome memoized -> memoized.Themed(theme, element, applyTheme)
        | ValueNone -> applyTheme theme element

    and private applyTheme (theme: Theme) (element: Element) : Element =
        let adjusted =
            if
                element.Extra.IsEmpty
                || not (
                    element.Extra.ContainsKey ElementKeys.Themed
                    || element.Extra.ContainsKey ElementKeys.TextAdjust
                )
            then
                element
            else
                applyThemeAdjustments (
                    match element.Theme with
                    | Some _ -> element
                    | None -> { element with Theme = Some theme }
                )

        let children = adjusted.Children |> ElementChildren.map (injectTheme theme)

        if adjusted.Theme.IsSome && obj.ReferenceEquals(children, adjusted.Children) then
            adjusted
        else
            { adjusted with
                Theme =
                    match adjusted.Theme with
                    | None -> Some theme
                    | own -> own
                Children = children }

    /// An element ready to measure and paint outside of a running window. Deferred parts are built
    /// first, as the window does, so that they get the theme too.
    let prepare (theme: Theme) (element: Element) : Element =
        element |> ControlState.resolve (ControlStateStore()) |> injectTheme theme

    let private isMarked key (element: Element) =
        not element.Extra.IsEmpty && element.Extra.ContainsKey key

    /// Sets or clears one mark and its children, copying the element only if either changed.
    let private withMarks key marked other otherMarked (children: Element list) (element: Element) =
        let apply key marked (extra: Map<string, obj>) =
            if marked then extra.Add(key, box true)
            elif extra.IsEmpty then extra
            else extra.Remove key

        if
            isMarked key element = marked
            && isMarked other element = otherMarked
            && obj.ReferenceEquals(children, element.Children)
        then
            element
        else
            { element with
                Extra = element.Extra |> apply key marked |> apply other otherMarked
                Children = children }

    let private clearMarks key other (element: Element) =
        let rec clear (element: Element) =
            let children = element.Children |> ElementChildren.map clear
            withMarks key false other false children element

        clear element

    let markFocus (focusedKey: string option) (element: Element) =
        match focusedKey with
        | None -> clearMarks ElementKeys.IsFocused ElementKeys.IsFocused element
        | Some _ ->
            let rec mark (element: Element) =
                let focused = element.Key.IsSome && element.Key = focusedKey
                let children = element.Children |> ElementChildren.map mark
                withMarks ElementKeys.IsFocused focused ElementKeys.IsFocused focused children element

            mark element

    let rec markInteraction
        (hoveredPaths: Set<int list>)
        (pressedPaths: Set<int list>)
        (path: int list)
        (element: Element)
        =
        if hoveredPaths.IsEmpty && pressedPaths.IsEmpty then
            clearMarks ElementKeys.IsHovered ElementKeys.IsPressed element
        else
            let children =
                element.Children
                |> ElementChildren.mapi (fun index child ->
                    markInteraction hoveredPaths pressedPaths (path @ [ index ]) child)

            withMarks
                ElementKeys.IsHovered
                (hoveredPaths.Contains path)
                ElementKeys.IsPressed
                (pressedPaths.Contains path)
                children
                element

    let rec markDrag
        (dragOverPath: int list option)
        (dragSourceKey: string option)
        (dragSourcePath: int list option)
        (path: int list)
        (element: Element)
        =
        if dragOverPath.IsNone && dragSourceKey.IsNone && dragSourcePath.IsNone then
            clearMarks ElementKeys.IsDragOver ElementKeys.IsDragging element
        else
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

            let children =
                element.Children
                |> ElementChildren.mapi (fun index child ->
                    markDrag dragOverPath dragSourceKey dragSourcePath (path @ [ index ]) child)

            withMarks ElementKeys.IsDragOver dragOver ElementKeys.IsDragging dragging children element
