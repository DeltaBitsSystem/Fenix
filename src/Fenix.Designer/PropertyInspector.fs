namespace Fenix.Designer

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls

module PropertyInspector =

    let private renderPropertyRow
        (theme: ExtendedTheme)
        (nodeId: string)
        (propKey: string)
        (propVal: string)
        (onPropertyChanged: string -> string -> string -> unit)
        : Element =
        hstack
            [ height 32f
              align Align.Center
              paddingHorizontal 8f
              border
                  { Width = 1f
                    Color = theme.Border.Default } ]
            [ text
                  propKey
                  [ width 100f
                    textStyle (
                        toTextStyle
                            { theme.Text.Secondary with
                                Size = 12f
                                Bold = true }
                    ) ]
              TextInput.create
                  theme
                  propVal
                  ""
                  [ key (sprintf "property.%s.%s" nodeId propKey); grow 1f; height 26f ]
                  (fun newVal -> onPropertyChanged nodeId propKey newVal) ]

    let private emptyState (theme: ExtendedTheme) (props: Prop list) : Element =
        vstack
            ([ width 280f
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

        vstack
            ([ width 280f
               background { Color = theme.Surface }
               border
                   { Width = theme.BorderWidth
                     Color = theme.Border.Default }
               cornerRadius theme.CornerRadius
               padding 12f
               gap 8f ]
             @ props)
            [ hstack
                  [ align Align.Center; justify Justify.SpaceBetween ]
                  [ vstack
                        [ gap 2f ]
                        [ text
                              node.Name
                              [ textStyle (
                                    toTextStyle
                                        { theme.Text.Primary with
                                            Size = 15f
                                            Bold = true }
                                ) ]
                          text
                              (sprintf "Tipo: %s (id: %s)" (ControlKind.name node.Kind) node.Id)
                              [ textStyle (toTextStyle { theme.Text.Secondary with Size = 11f }) ] ]
                    if node.Id <> "root" then
                        button
                            "Eliminar"
                            [ cornerRadius 4f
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
                  [ textStyle (
                        toTextStyle
                            { theme.Text.Secondary with
                                Size = 12f
                                Color = theme.Accent.Primary
                                Bold = true }
                    ) ]

              vstack
                  [ gap 4f; overflow Overflow.Scroll ]
                  (renderPropertyRow theme node.Id "Name" node.Name onPropertyChanged :: propRows) ]

    let create
        (state: DesignerState)
        (onPropertyChanged: string -> string -> string -> unit)
        (onDeleteNode: string -> unit)
        (props: Prop list)
        : Element =
        let theme = ExtendedTheme.Default

        let selectedNodeOpt =
            state.Selection.SelectedId
            |> Option.bind (fun id -> DesignerNode.findById id state.RootNode)

        match selectedNodeOpt with
        | None -> emptyState theme props
        | Some node -> nodeInspector theme node onPropertyChanged onDeleteNode props
