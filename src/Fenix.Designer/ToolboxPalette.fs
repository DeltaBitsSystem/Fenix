namespace Fenix.Designer

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Platform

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
        let exportable =
            DesignerNode.createDefault "catalog-check" "CatalogCheck" kind
            |> CodeGenerator.generateViewModule "CatalogCheck"
            |> Result.isOk

        let props =
            [ height 32f
              cornerRadius 4f
              background { Color = ExtendedTheme.Default.SurfaceRaised }
              textStyle
                  { FontFamily = "Inter"
                    Size = 12f
                    Color = Color.rgb 224uy 224uy 224uy
                    Bold = false
                    Italic = false }
              paddingHorizontal 10f ]
            @ (match (if exportable then onClickHandler else None) with
               | Some handler -> [ onClick handler ]
               | None -> [])
            @ (match (if exportable then dragHandlers else None) with
               | Some handlers ->
                   [ key ("toolbox." + ControlKind.name kind)
                     onPointerDown (fun point -> handlers.OnStart kind point)
                     onPointerMove handlers.OnMove
                     onPointerUp handlers.OnFinish ]
               | None -> [])

        let label = if exportable then label else label + " (no exportable)"
        button label props

    let private sectionHeader (label: string) : Element =
        text
            label
            [ textStyle
                  { FontFamily = "Inter"
                    Size = 12f
                    Color = Color.rgb 59uy 130uy 246uy
                    Bold = true
                    Italic = false } ]

    let private createLayout (renderItem: ControlKind -> string -> string -> Element) (props: Prop list) : Element =
        ScrollContainer.create
            ExtendedTheme.Default
            ([ key "toolbox.palette"
               direction Direction.Column
               width 220f
               background { Color = ExtendedTheme.Default.Surface }
               border
                   { Width = 1f
                     Color = ExtendedTheme.Default.Border.Default }
               cornerRadius 6f
               padding 12f
               gap 12f
               overflow Overflow.Scroll ]
             @ props)
            [ text
                  "Cuadro de Herramientas"
                  [ textStyle
                        { FontFamily = "Inter"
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
                  [ renderItem ElementKind.Text "Etiqueta Text" "T"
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

    let private filterQuery (query: string) element =
        let rec filter (element: Element) =
            { element with
                Children =
                    element.Children
                    |> List.choose (fun child ->
                        if
                            child.Kind = ElementKind.Button
                            && not (
                                child.Text
                                |> Option.exists (fun label ->
                                    label.Contains(query, System.StringComparison.OrdinalIgnoreCase))
                            )
                        then
                            None
                        else
                            Some(filter child)) }

        filter element

    let createFiltered query onAddControl props =
        create onAddControl props |> filterQuery query

    let createInteractive query handlers onAddControl onCancel props =
        let rec focusable (element: Element) =
            let element =
                { element with
                    Children = element.Children |> List.map focusable }

            if element.OnPointerDown.IsNone then
                element
            else
                { element with
                    OnFocus = Some ignore
                    OnKeyDown =
                        Some(fun key _ ->
                            match key, element.Key with
                            | Escape, _ -> onCancel ()
                            | (Enter | Space), Some key when key.StartsWith "toolbox." ->
                                ControlKind.parseName (key.Substring(8)) |> Result.iter onAddControl
                            | _ -> ()) }

        createWithDrag handlers props |> filterQuery query |> focusable
