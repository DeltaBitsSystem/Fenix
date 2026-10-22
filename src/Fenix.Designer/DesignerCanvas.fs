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

    let rec renderDesignerNodeWith (activeTheme: ExtendedTheme) (state: DesignerState) dispatch (node: DesignerNode) =
        let property name fallback =
            Map.tryFind name node.Properties |> Option.defaultValue fallback

        let props =
            [ key (nodeKey node.Id)
              theme activeTheme
              onClick (fun () -> dispatch node.Id) ]
            @ visualProps activeTheme node

        let label = property "Text" node.Name

        let element =
            match node.Kind with
            | Box -> vstack props (node.Children |> List.map (renderDesignerNodeWith activeTheme state dispatch))
            | ScrollContainer ->
                ScrollContainer.create
                    activeTheme
                    props
                    (node.Children |> List.map (renderDesignerNodeWith activeTheme state dispatch))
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

        let selection =
            if state.Selection.SelectedId = Some node.Id then
                Some(Color.rgb 59uy 130uy 246uy)
            elif state.Selection.HoveredId = Some node.Id then
                Some(Color.rgb 96uy 165uy 250uy)
            else
                None

        match selection with
        | Some color -> element |> border { Width = 1f; Color = color }
        | None -> element

    let renderDesignerNode state dispatch node =
        renderDesignerNodeWith ExtendedTheme.Default state dispatch node

    let createWith theme state onSelectNode props =
        let content =
            match DesignerDocument.validate state.RootNode with
            | Ok() -> renderDesignerNodeWith theme state onSelectNode state.RootNode
            | Result.Error message -> text message []

        vstack
            ([ background { Color = Color.rgb 24uy 24uy 27uy }
               padding 16f
               overflow Overflow.Scroll ]
             @ props)
            [ content ]

    let create state onSelectNode props =
        createWith ExtendedTheme.Default state onSelectNode props
