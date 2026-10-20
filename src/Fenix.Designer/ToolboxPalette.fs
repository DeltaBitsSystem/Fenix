namespace Fenix.Designer

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

module ToolboxPalette =

    let private renderToolItem
        (kind: ControlKind)
        (label: string)
        (iconText: string)
        (onAddControl: ControlKind -> unit)
        : Element =
        button
            (sprintf "[%s] %s" iconText label)
            [ height 32f
              cornerRadius 4f
              background { Color = Color.rgb 39uy 39uy 42uy }
              textStyle
                  { FontFamily = "Arial"
                    Size = 12f
                    Color = Color.rgb 224uy 224uy 224uy
                    Bold = false
                    Italic = false }
              paddingHorizontal 10f
              onClick (fun () -> onAddControl kind) ]

    let private sectionHeader (label: string) : Element =
        text
            label
            [ textStyle
                  { FontFamily = "Arial"
                    Size = 12f
                    Color = Color.rgb 59uy 130uy 246uy
                    Bold = true
                    Italic = false } ]

    let create (onAddControl: ControlKind -> unit) (props: Prop list) : Element =
        vstack
            ([ width 220f
               background { Color = Color.rgb 24uy 24uy 27uy }
               border
                   { Width = 1f
                     Color = Color.rgb 45uy 45uy 50uy }
               cornerRadius 6f
               padding 12f
               gap 12f
               overflow Overflow.Scroll ]
             @ props)
            [ text
                  "Cuadro de Herramientas"
                  [ textStyle
                        { FontFamily = "Arial"
                          Size = 14f
                          Color = Color.White
                          Bold = true
                          Italic = false } ]

              sectionHeader "Contenedores & Layout:"
              vstack
                  [ gap 4f ]
                  [ renderToolItem Box "Contenedor Stack" "V" onAddControl
                    renderToolItem ScrollContainer "Scroll Container" "S" onAddControl ]

              sectionHeader "Controles Estándar:"
              vstack
                  [ gap 4f ]
                  [ renderToolItem Text "Etiqueta Text" "T" onAddControl
                    renderToolItem Button "Botón Button" "B" onAddControl
                    renderToolItem TextInput "Campo TextInput" "I" onAddControl
                    renderToolItem Checkbox "Casilla Checkbox" "C" onAddControl
                    renderToolItem RadioButton "Opción Radio" "R" onAddControl
                    renderToolItem Slider "Deslizador Slider" "~" onAddControl
                    renderToolItem ComboBox "Desplegable Combo" "v" onAddControl ]

              sectionHeader "Vistas de Datos:"
              vstack
                  [ gap 4f ]
                  [ renderToolItem TreeView "Vista Árbol" "Y" onAddControl
                    renderToolItem ListView "Lista ListView" "=" onAddControl
                    renderToolItem DataGrid "Tabla DataGrid" "#" onAddControl ] ]
