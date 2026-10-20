namespace Fenix.Designer

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

module ComponentTree =

    let rec renderTreeNode
        (state: DesignerState)
        (onSelectNode: string -> unit)
        (indent: int)
        (node: DesignerNode)
        : Element list =
        let isSelected = state.Selection.SelectedId = Some node.Id
        let indentPadding = float32 (indent * 12 + 8)

        let nodeRow =
            hstack
                [ height 26f
                  align Align.Center
                  paddingHorizontal indentPadding
                  background
                      { Color =
                          if isSelected then
                              Color.rgb 37uy 99uy 235uy
                          else
                              Color.Transparent }
                  cornerRadius 3f
                  onClick (fun () -> onSelectNode node.Id) ]
                [ text
                      (sprintf "- %s (%s)" node.Name (ControlKind.name node.Kind))
                      [ textStyle
                            { FontFamily = "Arial"
                              Size = 12f
                              Color =
                                if isSelected then
                                    Color.White
                                else
                                    Color.rgb 209uy 213uy 219uy
                              Bold = isSelected
                              Italic = false } ] ]

        let childrenRows =
            node.Children |> List.collect (renderTreeNode state onSelectNode (indent + 1))

        nodeRow :: childrenRows

    let create (state: DesignerState) (onSelectNode: string -> unit) (props: Prop list) : Element =
        let treeElements = renderTreeNode state onSelectNode 0 state.RootNode

        vstack
            ([ width 240f
               background { Color = Color.rgb 24uy 24uy 27uy }
               border
                   { Width = 1f
                     Color = Color.rgb 45uy 45uy 50uy }
               cornerRadius 6f
               padding 12f
               gap 8f
               overflow Overflow.Scroll ]
             @ props)
            [ text
                  "Jerarquía de Componentes"
                  [ textStyle
                        { FontFamily = "Arial"
                          Size = 14f
                          Color = Color.White
                          Bold = true
                          Italic = false } ]

              vstack [ gap 2f ] treeElements ]
