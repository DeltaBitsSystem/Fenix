namespace Fenix.Designer

open System
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls

module DesignerCanvas =
    [<Literal>]
    let nodeKeyPrefix = "designer."

    let nodeKey (nodeId: string) = nodeKeyPrefix + nodeId

    let tryNodeId (key: string) =
        if key.StartsWith(nodeKeyPrefix, StringComparison.Ordinal) then
            Some(key.Substring(nodeKeyPrefix.Length))
        else
            None

    let private selectionBorder (activeTheme: ExtendedTheme) =
        { Width = 2f
          Color = activeTheme.Accent.Primary }

    let private hoverBorder (activeTheme: ExtendedTheme) =
        { Width = 1f
          Color = activeTheme.Interactive.HoverBorder }

    let private previewFill (activeTheme: ExtendedTheme) =
        { Color =
            { activeTheme.Accent.Subtle with
                A = 96uy } }

    let private previewBorder (activeTheme: ExtendedTheme) =
        { Width = 2f
          Color = activeTheme.Accent.Hover }

    let startToolboxDrag kind point (state: DesignerState) =
        { state with
            Drag = ToolboxDrag.start kind point
            Selection =
                { state.Selection with
                    HoveredId = None } }

    let private decorate (activeTheme: ExtendedTheme) (state: DesignerState) (node: DesignerNode) (element: Element) =
        let previewing = ToolboxDrag.targetId state.Drag = Some node.Id

        let element =
            if previewing then
                element |> background (previewFill activeTheme)
            else
                element

        let outline =
            if previewing then
                Some(previewBorder activeTheme)
            elif state.Selection.SelectedId = Some node.Id then
                Some(selectionBorder activeTheme)
            elif state.Selection.HoveredId = Some node.Id then
                Some(hoverBorder activeTheme)
            else
                None

        match outline with
        | Some style -> element |> border style
        | None -> element

    let private context
        (activeTheme: ExtendedTheme)
        (state: DesignerState)
        (slots: Map<string, Element>)
        dispatch
        onHoverNode
        =
        let hoverEnabled =
            not (SelectionState.isInteracting state.Selection)
            && ToolboxDrag.isIdle state.Drag

        { DesignRuntime.context activeTheme with
            Slots = slots
            KeyPrefix = nodeKeyPrefix
            OnSelect = Some dispatch
            OnHover = if hoverEnabled then onHoverNode else None
            Decorate = decorate activeTheme state }

    let private renderNode
        (activeTheme: ExtendedTheme)
        (state: DesignerState)
        (slots: Map<string, Element>)
        dispatch
        onHoverNode
        (node: DesignerNode)
        =
        DesignRuntime.renderNode (context activeTheme state slots dispatch onHoverNode) node

    let renderDesignerNodeWith theme state dispatch node =
        renderNode theme state Map.empty dispatch None node

    let renderDesignerNodeWithHover theme state dispatch onHoverNode node =
        renderNode theme state Map.empty dispatch (Some onHoverNode) node

    let renderDesignerNode state dispatch node =
        renderDesignerNodeWith ExtendedTheme.Default state dispatch node

    let createWithHoverAndSlots theme state (slots: Map<string, Element>) onSelectNode onHoverNode props =
        let content =
            match DesignerDocument.validate state.RootNode with
            | Ok() -> renderNode theme state slots onSelectNode onHoverNode state.RootNode
            | Result.Error message -> text message []

        vstack
            ([ background { Color = theme.Background }
               padding 16f
               overflow Overflow.Scroll ]
             @ props)
            [ content ]

    let createWithHover theme state onSelectNode onHoverNode props =
        createWithHoverAndSlots theme state Map.empty onSelectNode onHoverNode props

    let createWithSlots theme state (slots: Map<string, Element>) onSelectNode props =
        createWithHoverAndSlots theme state slots onSelectNode None props

    let createWith theme state onSelectNode props =
        createWithHover theme state onSelectNode None props

    let createHover state onSelectNode onHoverNode props =
        createWithHover ExtendedTheme.Default state onSelectNode (Some onHoverNode) props

    let create state onSelectNode props =
        createWith ExtendedTheme.Default state onSelectNode props
