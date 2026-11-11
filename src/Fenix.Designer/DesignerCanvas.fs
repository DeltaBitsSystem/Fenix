namespace Fenix.Designer

open System
open System.Globalization
open Fenix.Core
open Fenix.Layout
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

    let private number (value: string) =
        Single.Parse(value, CultureInfo.InvariantCulture)

    let private color (value: string) =
        let channel offset =
            Byte.Parse(value.Substring(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)

        Color.rgb (channel 1) (channel 3) (channel 5)

    let private visualProps (theme: ExtendedTheme) (node: DesignerNode) =
        let layout =
            node.Properties
            |> Map.toList
            |> List.choose (fun (name, value) ->
                match name with
                | "Width" -> Some(width (number value))
                | "Height" -> Some(height (number value))
                | "Gap" -> Some(gap (number value))
                | "Padding" -> Some(padding (number value))
                | "BgColor" -> Some(background { Color = color value })
                | _ -> None)

        let style =
            if
                Map.containsKey "FontSize" node.Properties
                || Map.containsKey "Color" node.Properties
            then
                let primary = theme.Text.Primary

                [ textStyle (
                      toTextStyle
                          { primary with
                              Size =
                                  Map.tryFind "FontSize" node.Properties
                                  |> Option.map number
                                  |> Option.defaultValue primary.Size
                              Color =
                                  Map.tryFind "Color" node.Properties
                                  |> Option.map color
                                  |> Option.defaultValue primary.Color }
                  ) ]
            else
                []

        layout @ style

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

    let private hoverProps enabled onHoverNode (node: DesignerNode) =
        match onHoverNode with
        | Some handler when enabled ->
            [ onMouseEnter (fun () -> handler (Some node.Id))
              onMouseLeave (fun () -> handler None) ]
        | _ -> []

    let rec private renderNode
        (activeTheme: ExtendedTheme)
        (state: DesignerState)
        dispatch
        onHoverNode
        (node: DesignerNode)
        =
        let property name fallback =
            Map.tryFind name node.Properties |> Option.defaultValue fallback

        let props =
            [ key (nodeKey node.Id)
              theme activeTheme
              onClick (fun () -> dispatch node.Id) ]
            @ hoverProps
                (not (SelectionState.isInteracting state.Selection)
                 && ToolboxDrag.isIdle state.Drag)
                onHoverNode
                node
            @ visualProps activeTheme node

        let label = property "Text" node.Name

        let element =
            match node.Kind with
            | Box -> vstack props (node.Children |> List.map (renderNode activeTheme state dispatch onHoverNode))
            | ScrollContainer ->
                ScrollContainer.create
                    activeTheme
                    props
                    (node.Children |> List.map (renderNode activeTheme state dispatch onHoverNode))
            | Text -> text label props
            | Button -> button label props
            | TextInput ->
                TextInput.create activeTheme (property "Text" "") (property "Placeholder" "") props (fun _ ->
                    dispatch node.Id)
            | Checkbox ->
                Checkbox.create activeTheme (property "Checked" "false" = "true") label props (fun _ ->
                    dispatch node.Id)
            | RadioButton ->
                RadioButton.create activeTheme (property "Selected" "false" = "true") label props (fun _ ->
                    dispatch node.Id)
            | Slider ->
                Slider.create activeTheme (property "Value" "50" |> number) 0f 100f props (fun _ -> dispatch node.Id)
            | ComboBox ->
                ComboBox.create activeTheme [ "Opcion 1"; "Opcion 2"; "Opcion 3" ] 0 props (fun _ -> dispatch node.Id)
            | _ ->
                vstack
                    props
                    [ text (sprintf "Vista previa no implementada: %s (%s)" node.Name (ControlKind.name node.Kind)) [] ]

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

    let renderDesignerNodeWith theme state dispatch node =
        renderNode theme state dispatch None node

    let renderDesignerNodeWithHover theme state dispatch onHoverNode node =
        renderNode theme state dispatch (Some onHoverNode) node

    let renderDesignerNode state dispatch node =
        renderDesignerNodeWith ExtendedTheme.Default state dispatch node

    let createWithHover theme state onSelectNode onHoverNode props =
        let content =
            match DesignerDocument.validate state.RootNode with
            | Ok() -> renderNode theme state onSelectNode onHoverNode state.RootNode
            | Result.Error message -> text message []

        vstack
            ([ background { Color = ExtendedTheme.Default.Background }
               padding 16f
               overflow Overflow.Scroll ]
             @ props)
            [ content ]

    let createWith theme state onSelectNode props =
        createWithHover theme state onSelectNode None props

    let createHover state onSelectNode onHoverNode props =
        createWithHover ExtendedTheme.Default state onSelectNode (Some onHoverNode) props

    let create state onSelectNode props =
        createWith ExtendedTheme.Default state onSelectNode props
