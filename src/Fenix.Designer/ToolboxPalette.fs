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
        (theme: ExtendedTheme)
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

        let addable =
            match kind with
            | ElementKind.Custom _ -> true
            | _ -> exportable

        let props =
            [ height 32f
              cornerRadius 4f
              background { Color = theme.SurfaceRaised }
              textStyle
                  { FontFamily = theme.Typography.UiFamily
                    Size = 12f
                    Color = theme.Text.Primary.Color
                    Bold = false
                    Italic = false }
              paddingHorizontal 10f ]
            @ (match (if addable then onClickHandler else None) with
               | Some handler -> [ onClick handler ]
               | None -> [])
            @ (match (if addable then dragHandlers else None) with
               | Some handlers ->
                   [ key ("toolbox." + ControlKind.name kind)
                     onPointerDown (fun point -> handlers.OnStart kind point)
                     onPointerMove handlers.OnMove
                     onPointerUp handlers.OnFinish ]
               | None -> [])

        let label =
            if exportable then label
            elif addable then label + " (runtime)"
            else label + " (no exportable)"

        button label props

    let private sectionHeader (theme: ExtendedTheme) (label: string) : Element =
        text
            label
            [ textStyle
                  { FontFamily = theme.Typography.UiFamily
                    Size = 12f
                    Color = theme.Accent.Primary
                    Bold = true
                    Italic = false } ]

    let private createLayout
        (theme: ExtendedTheme)
        (renderItem: ControlKind -> string -> string -> Element)
        (props: Prop list)
        : Element =
        ScrollContainer.create
            theme
            ([ key "toolbox.palette"
               direction Direction.Column
               width 220f
               background { Color = theme.Surface }
               border
                   { Width = theme.BorderWidth
                     Color = theme.Border.Default }
               cornerRadius 6f
               padding 12f
               gap 12f
               overflow Overflow.Scroll ]
             @ props)
            [ text
                  "Cuadro de Herramientas"
                  [ textStyle
                        { FontFamily = theme.Typography.UiFamily
                          Size = 14f
                          Color = theme.Text.Primary.Color
                          Bold = true
                          Italic = false } ]

              sectionHeader theme "Contenedores & Layout:"
              vstack
                  [ gap 4f ]
                  [ renderItem Box "Contenedor Stack" "V"
                    renderItem ScrollContainer "Scroll Container" "S" ]

              sectionHeader theme "Controles Estándar:"
              vstack
                  [ gap 4f ]
                  [ renderItem ElementKind.Text "Etiqueta Text" "T"
                    renderItem Button "Botón Button" "B"
                    renderItem TextInput "Campo TextInput" "I"
                    renderItem Checkbox "Casilla Checkbox" "C"
                    renderItem RadioButton "Opción Radio" "R"
                    renderItem Slider "Deslizador Slider" "~"
                    renderItem ComboBox "Desplegable Combo" "v" ]

              sectionHeader theme "Vistas de Datos:"
              vstack
                  [ gap 4f ]
                  [ renderItem TreeView "Vista Árbol" "Y"
                    renderItem ListView "Lista ListView" "="
                    renderItem DataGrid "Tabla DataGrid" "#" ]

              sectionHeader theme "Componentes:"
              vstack [ gap 4f ] [ renderItem (ElementKind.Custom "slot") "Slot de contenido" "[]" ] ]

    let createWithTheme (theme: ExtendedTheme) (onAddControl: ControlKind -> unit) (props: Prop list) : Element =
        createLayout
            theme
            (fun kind label iconText ->
                renderToolItem theme kind label iconText (Some(fun () -> onAddControl kind)) None)
            props

    let create (onAddControl: ControlKind -> unit) (props: Prop list) : Element =
        createWithTheme ExtendedTheme.Default onAddControl props

    let createWithDragWithTheme (theme: ExtendedTheme) (handlers: ToolboxDragHandlers) (props: Prop list) : Element =
        createLayout
            theme
            (fun kind label iconText -> renderToolItem theme kind label iconText None (Some handlers))
            props

    let createWithDrag (handlers: ToolboxDragHandlers) (props: Prop list) : Element =
        createWithDragWithTheme ExtendedTheme.Default handlers props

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

    let createFilteredWithTheme theme query onAddControl props =
        createWithTheme theme onAddControl props |> filterQuery query

    let createFiltered query onAddControl props =
        createFilteredWithTheme ExtendedTheme.Default query onAddControl props

    let createInteractiveWithTheme theme query handlers onAddControl onCancel props =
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

        createWithDragWithTheme theme handlers props |> filterQuery query |> focusable

    let createInteractive query handlers onAddControl onCancel props =
        createInteractiveWithTheme ExtendedTheme.Default query handlers onAddControl onCancel props
