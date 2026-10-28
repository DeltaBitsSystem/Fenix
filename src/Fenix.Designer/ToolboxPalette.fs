namespace Fenix.Designer

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

type ToolboxDragHandlers =
    { OnStart: ControlKind -> Point -> unit
      OnMove: Point -> unit
      OnFinish: Point -> unit }

module ToolboxPalette =

    let private renderToolItem
        (kind: ControlKind)
        (label: string)
        (iconText: string)
        (onClickHandler: (unit -> unit) option)
        (dragHandlers: ToolboxDragHandlers option)
        : Element =
        let props =
            [ height 32f
              cornerRadius 4f
              background { Color = Color.rgb 39uy 39uy 42uy }
              textStyle
                  { FontFamily = "Arial"
                    Size = 12f
                    Color = Color.rgb 224uy 224uy 224uy
                    Bold = false
                    Italic = false }
              paddingHorizontal 10f ]
            @ (match onClickHandler with
               | Some handler -> [ onClick handler ]
               | None -> [])
            @ (match dragHandlers with
               | Some handlers ->
                   [ key ("toolbox." + ControlKind.name kind)
                     onPointerDown (fun point -> handlers.OnStart kind point)
                     onPointerMove handlers.OnMove
                     onPointerUp handlers.OnFinish ]
               | None -> [])

        button (sprintf "[%s] %s" iconText label) props

    let private sectionHeader (label: string) : Element =
        text
            label
            [ textStyle
                  { FontFamily = "Arial"
                    Size = 12f
                    Color = Color.rgb 59uy 130uy 246uy
                    Bold = true
                    Italic = false } ]

    let private createLayout (renderItem: ControlKind -> string -> string -> Element) (props: Prop list) : Element =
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
                  [ renderItem Box "Contenedor Stack" "V"
                    renderItem ScrollContainer "Scroll Container" "S" ]

              sectionHeader "Controles Estándar:"
              vstack
                  [ gap 4f ]
                  [ renderItem Text "Etiqueta Text" "T"
                    renderItem Button "Botón Button" "B"
                    renderItem TextInput "Campo TextInput" "I"
                    renderItem Checkbox "Casilla Checkbox" "C"
                    renderItem RadioButton "Opción Radio" "R"
                    renderItem Slider "Deslizador Slider" "~"
                    renderItem ComboBox "Desplegable Combo" "v" ]

              sectionHeader "Vistas de Datos:"
              vstack
                  [ gap 4f ]
                  [ renderItem TreeView "Vista Árbol" "Y"
                    renderItem ListView "Lista ListView" "="
                    renderItem DataGrid "Tabla DataGrid" "#" ] ]

    let create (onAddControl: ControlKind -> unit) (props: Prop list) : Element =
        createLayout
            (fun kind label iconText -> renderToolItem kind label iconText (Some(fun () -> onAddControl kind)) None)
            props

    let createWithDrag (handlers: ToolboxDragHandlers) (props: Prop list) : Element =
        createLayout (fun kind label iconText -> renderToolItem kind label iconText None (Some handlers)) props
