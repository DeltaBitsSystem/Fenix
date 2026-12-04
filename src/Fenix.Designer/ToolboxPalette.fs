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
        (translate: string -> string)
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
            [ widthFill
              height 28f
              shrink 0f
              ghost
              textAlign TextAlign.Left
              textStyle
                  { FontFamily = theme.Typography.UiFamily
                    Size = 12f
                    Color =
                      if addable then
                          theme.Text.Primary.Color
                      else
                          theme.Text.Muted.Color
                    Bold = false
                    Italic = false }
              paddingHorizontal 8f ]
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
            elif addable then label + " " + translate "(runtime only)"
            else label + " " + translate "(not exportable)"

        button label props

    let private sectionHeader (theme: ExtendedTheme) (label: string) : Element =
        text
            label
            [ widthFill
              shrink 0f
              paddingTop 16f
              paddingBottom 4f
              paddingHorizontal 8f
              textAlign TextAlign.Left
              textStyle
                  { FontFamily = theme.Typography.UiFamily
                    Size = 11f
                    Color = theme.Text.Secondary.Color
                    Bold = false
                    Italic = false } ]

    let private createLayout
        (theme: ExtendedTheme)
        (translate: string -> string)
        (renderItem: ControlKind -> string -> string -> Element)
        (props: Prop list)
        : Element =
        let group items =
            vstack [ widthFill; shrink 0f; gap 0f ] items

        vstack
            ([ key "toolbox.palette"; widthFill; shrink 0f; gap 0f ] @ props)
            [ sectionHeader theme (translate "Containers")
              group
                  [ renderItem Box (translate "Stack") "V"
                    renderItem ScrollContainer (translate "Scroll") "S" ]
              sectionHeader theme (translate "Controls")
              group
                  [ renderItem ElementKind.Text (translate "Text") "T"
                    renderItem Button (translate "Button") "B"
                    renderItem TextInput (translate "TextInput") "I"
                    renderItem Checkbox (translate "Checkbox") "C"
                    renderItem RadioButton (translate "Radio") "R"
                    renderItem Slider (translate "Slider") "~"
                    renderItem ComboBox (translate "Combo") "v" ]
              sectionHeader theme (translate "Data")
              group
                  [ renderItem TreeView (translate "TreeView") "Y"
                    renderItem ListView (translate "ListView") "="
                    renderItem DataGrid (translate "DataGrid") "#" ]
              sectionHeader theme (translate "Components")
              group [ renderItem (ElementKind.Custom "slot") (translate "Content slot") "[]" ] ]

    let createWithTheme (theme: ExtendedTheme) (onAddControl: ControlKind -> unit) (props: Prop list) : Element =
        createLayout
            theme
            id
            (fun kind label iconText ->
                renderToolItem theme id kind label iconText (Some(fun () -> onAddControl kind)) None)
            props

    let create (onAddControl: ControlKind -> unit) (props: Prop list) : Element =
        createWithTheme ExtendedTheme.Default onAddControl props

    let private createWithDragTranslated theme translate handlers props =
        createLayout
            theme
            translate
            (fun kind label iconText -> renderToolItem theme translate kind label iconText None (Some handlers))
            props

    let createWithDragWithTheme (theme: ExtendedTheme) (handlers: ToolboxDragHandlers) (props: Prop list) : Element =
        createWithDragTranslated theme id handlers props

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

    let createInteractiveTranslated theme translate query handlers onAddControl onCancel props =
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

        createWithDragTranslated theme translate handlers props
        |> filterQuery query
        |> focusable

    let createInteractiveWithTheme theme query handlers onAddControl onCancel props =
        createInteractiveTranslated theme id query handlers onAddControl onCancel props

    let createInteractive query handlers onAddControl onCancel props =
        createInteractiveWithTheme ExtendedTheme.Default query handlers onAddControl onCancel props
