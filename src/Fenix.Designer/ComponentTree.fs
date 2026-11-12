namespace Fenix.Designer

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

module ComponentTree =

    let rec renderTreeNode
        (theme: ExtendedTheme)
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
                              theme.Accent.Primary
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
                                    theme.Text.OnAccent.Color
                                else
                                    theme.Text.Primary.Color
                              Bold = isSelected
                              Italic = false } ] ]

        let childrenRows =
            node.Children
            |> List.collect (renderTreeNode theme state onSelectNode (indent + 1))

        nodeRow :: childrenRows

    let createWithTheme
        (theme: ExtendedTheme)
        (state: DesignerState)
        (onSelectNode: string -> unit)
        (props: Prop list)
        : Element =
        let treeElements = renderTreeNode theme state onSelectNode 0 state.RootNode

        vstack
            ([ width 240f
               background { Color = theme.Surface }
               border
                   { Width = theme.BorderWidth
                     Color = theme.Border.Default }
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
                          Color = theme.Text.Primary.Color
                          Bold = true
                          Italic = false } ]

              vstack [ gap 2f ] treeElements ]

    let create (state: DesignerState) (onSelectNode: string -> unit) (props: Prop list) : Element =
        createWithTheme ExtendedTheme.Default state onSelectNode props
