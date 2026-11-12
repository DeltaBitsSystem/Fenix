namespace Fenix.Designer

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls
open System.Globalization

module PropertyInspector =

    let private renderPropertyRow
        (theme: ExtendedTheme)
        (nodeId: string)
        (propKey: string)
        (propVal: string)
        (onPropertyChanged: string -> string -> string -> unit)
        : Element =
        let changed value = onPropertyChanged nodeId propKey value

        let input =
            match DesignerProperties.parse propKey propVal with
            | Ok(BooleanValue value) ->
                Checkbox.create
                    theme
                    value
                    ""
                    [ key (sprintf "property.%s.%s" nodeId propKey); grow 1f; height 26f ]
                    (fun value -> changed (if value then "true" else "false"))
            | Ok(NumberValue value) ->
                NumberInput.create
                    theme
                    value
                    0f
                    (if propKey = "Value" then 100f else System.Single.MaxValue)
                    [ key (sprintf "property.%s.%s" nodeId propKey); grow 1f ]
                    (fun number -> changed (number.ToString(CultureInfo.InvariantCulture)))
            | Ok(ColorValue _) ->
                ColorInput.create theme propVal [ key (sprintf "property.%s.%s" nodeId propKey); grow 1f ] changed
            | _ ->
                TextInput.create
                    theme
                    propVal
                    ""
                    [ key (sprintf "property.%s.%s" nodeId propKey); grow 1f; height 26f ]
                    changed

        hstack
            [ height 32f
              shrink 0f
              align Align.Center
              paddingHorizontal 8f
              border
                  { Width = 1f
                    Color = theme.Border.Default } ]
            [ text
                  propKey
                  [ width 80f
                    shrink 0f
                    textStyle (
                        toTextStyle
                            { theme.Text.Secondary with
                                Size = 12f
                                Bold = true }
                    ) ]
              input ]

    let private emptyState (theme: ExtendedTheme) (props: Prop list) : Element =
        vstack
            ([ widthFill
               background { Color = theme.Surface }
               border
                   { Width = theme.BorderWidth
                     Color = theme.Border.Default }
               cornerRadius theme.CornerRadius
               padding 16f ]
             @ props)
            [ text
                  "Inspector de Propiedades"
                  [ textStyle (
                        toTextStyle
                            { theme.Text.Primary with
                                Size = 14f
                                Bold = true }
                    ) ]
              text
                  "Selecciona un control en el diseñador para editar sus propiedades."
                  [ textStyle (
                        toTextStyle
                            { theme.Text.Secondary with
                                Size = 12f
                                Italic = true }
                    ) ] ]

    let private nodeInspector
        (theme: ExtendedTheme)
        (node: DesignerNode)
        (onPropertyChanged: string -> string -> string -> unit)
        (onDeleteNode: string -> unit)
        (props: Prop list)
        : Element =
        let propRows =
            node.Properties
            |> Map.toList
            |> List.map (fun (k, v) -> renderPropertyRow theme node.Id k v onPropertyChanged)

        let missing =
            DesignerProperties.keys
            |> List.filter (fun key ->
                DesignerProperties.supports node.Kind key
                && not (node.Properties.ContainsKey key))

        vstack
            ([ widthFill
               background { Color = theme.Surface }
               border
                   { Width = theme.BorderWidth
                     Color = theme.Border.Default }
               cornerRadius theme.CornerRadius
               padding 12f
               gap 8f ]
             @ props)
            [ hstack
                  [ height 44f; shrink 0f; align Align.Center; justify Justify.SpaceBetween ]
                  [ vstack
                        [ gap 2f; grow 1f; overflow Overflow.Hidden ]
                        [ text
                              node.Name
                              [ height 20f
                                shrink 0f
                                textStyle (
                                    toTextStyle
                                        { theme.Text.Primary with
                                            Size = 15f
                                            Bold = true }
                                ) ]
                          text
                              (sprintf "Tipo: %s (id: %s)" (ControlKind.name node.Kind) node.Id)
                              [ height 16f
                                shrink 0f
                                textStyle (toTextStyle { theme.Text.Secondary with Size = 11f }) ] ]
                    if node.Id <> "root" then
                        button
                            "Eliminar"
                            [ height 26f
                              shrink 0f
                              cornerRadius 4f
                              background { Color = theme.Danger }
                              textStyle (
                                  toTextStyle
                                      { theme.Text.OnAccent with
                                          Size = 11f
                                          Bold = true }
                              )
                              paddingHorizontal 8f
                              paddingVertical 4f
                              onClick (fun () -> onDeleteNode node.Id) ] ]

              text
                  "Propiedades Visuales & Layout:"
                  [ height 18f
                    shrink 0f
                    textStyle (
                        toTextStyle
                            { theme.Text.Secondary with
                                Size = 12f
                                Color = theme.Accent.Primary
                                Bold = true }
                    ) ]

              ComboBox.create
                  theme
                  ("Agregar propiedad..." :: missing)
                  0
                  [ key ("property.add." + node.Id); height 30f; shrink 0f ]
                  (fun index ->
                      if index > 0 && index <= missing.Length then
                          let property = missing.[index - 1]
                          onPropertyChanged node.Id property (DesignerProperties.defaultValue property))
              text
                  "Numeros: finitos y no negativos. Color: #RRGGBB."
                  [ shrink 0f; textStyle (toTextStyle { theme.Text.Secondary with Size = 10f }) ]
              ScrollContainer.create
                  theme
                  [ key ("inspector.properties." + node.Id)
                    direction Direction.Column
                    gap 4f
                    grow 1f ]
                  (renderPropertyRow theme node.Id "Name" node.Name onPropertyChanged :: propRows) ]

    let createWithTheme
        (theme: ExtendedTheme)
        (state: DesignerState)
        (onPropertyChanged: string -> string -> string -> unit)
        (onDeleteNode: string -> unit)
        (props: Prop list)
        : Element =
        let selectedNodeOpt =
            state.Selection.SelectedId
            |> Option.bind (fun id -> DesignerNode.findById id state.RootNode)

        match selectedNodeOpt with
        | None -> emptyState theme props
        | Some node -> nodeInspector theme node onPropertyChanged onDeleteNode props

    let create
        (state: DesignerState)
        (onPropertyChanged: string -> string -> string -> unit)
        (onDeleteNode: string -> unit)
        (props: Prop list)
        : Element =
        createWithTheme ExtendedTheme.Default state onPropertyChanged onDeleteNode props
