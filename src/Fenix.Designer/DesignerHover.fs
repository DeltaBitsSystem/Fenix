namespace Fenix.Designer

open Fenix.Core
open Fenix.Dsl

type GeometryCache() =
    let mutable cachedRoot: DesignerNode option = None
    let mutable cachedTheme: ExtendedTheme option = None
    let mutable cachedSize: Size option = None
    let mutable cachedGeometry: Map<string, Rect> option = None
    let mutable revision = 0

    member _.Revision = revision

    member _.Get(root: DesignerNode, theme: ExtendedTheme, size: Size) =
        match cachedRoot, cachedTheme, cachedSize, cachedGeometry with
        | Some previousRoot, Some previousTheme, Some previousSize, Some geometry when
            obj.ReferenceEquals(previousRoot, root)
            && previousTheme = theme
            && previousSize = size
            ->
            geometry
        | _ ->
            let geometry = DesignerGeometry.compute theme size root

            cachedRoot <- Some root
            cachedTheme <- Some theme
            cachedSize <- Some size
            cachedGeometry <- Some geometry
            revision <- revision + 1
            geometry

module DesignerHover =
    let createCache () = GeometryCache()

    let private setHovered (hovered: string option) (state: DesignerState) =
        if state.Selection.HoveredId = hovered then
            state
        else
            { state with
                Selection =
                    { state.Selection with
                        HoveredId = hovered } }

    let hoverAt (cache: GeometryCache) (theme: ExtendedTheme) (size: Size) (state: DesignerState) (point: Point) =
        if
            SelectionState.isInteracting state.Selection
            || not (ToolboxDrag.isIdle state.Drag)
        then
            state
        else
            let geometry = cache.Get(state.RootNode, theme, size)
            setHovered (DesignerGeometry.nodeAt geometry point) state

    let clear (state: DesignerState) = setHovered None state
