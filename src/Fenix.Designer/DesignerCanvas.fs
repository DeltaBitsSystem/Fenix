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
    let private number (value: string) =
        Single.Parse(value, CultureInfo.InvariantCulture)

    let private color (value: string) =
        let channel offset =
            Byte.Parse(value.Substring(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)

        Color.rgb (channel 1) (channel 3) (channel 5)

    let private visualProps (node: DesignerNode) =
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
                let primary = ExtendedTheme.Default.Text.Primary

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

    let rec renderDesignerNode (state: DesignerState) dispatch (node: DesignerNode) =
        let theme = ExtendedTheme.Default

        let property name fallback =
            Map.tryFind name node.Properties |> Option.defaultValue fallback

        let props =
            [ key ("designer." + node.Id); onClick (fun () -> dispatch node.Id) ]
            @ visualProps node

        let label = property "Text" node.Name

        let element =
            match node.Kind with
            | Box -> vstack props (node.Children |> List.map (renderDesignerNode state dispatch))
            | ScrollContainer ->
                ScrollContainer.create theme props (node.Children |> List.map (renderDesignerNode state dispatch))
            | Text -> text label props
            | Button -> button label props
            | TextInput ->
                TextInput.create theme (property "Text" "") (property "Placeholder" "") props (fun _ ->
                    dispatch node.Id)
            | Checkbox ->
                Checkbox.create theme (property "Checked" "false" = "true") label props (fun _ -> dispatch node.Id)
            | RadioButton ->
                RadioButton.create theme (property "Selected" "false" = "true") label props (fun _ -> dispatch node.Id)
            | Slider -> Slider.create theme (property "Value" "50" |> number) 0f 100f props (fun _ -> dispatch node.Id)
            | ComboBox ->
                ComboBox.create theme [ "Opcion 1"; "Opcion 2"; "Opcion 3" ] 0 props (fun _ -> dispatch node.Id)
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

    let create state onSelectNode props =
        let content =
            match DesignerDocument.validate state.RootNode with
            | Ok() -> renderDesignerNode state onSelectNode state.RootNode
            | Result.Error message -> text message []

        vstack
            ([ background { Color = Color.rgb 24uy 24uy 27uy }
               padding 16f
               overflow Overflow.Scroll ]
             @ props)
            [ content ]
