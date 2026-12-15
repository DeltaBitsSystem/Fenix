namespace Fenix.Designer

open System.Globalization
open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls

module PropertyInspector =

    let sections =
        [ "Layout", [ "Direction"; "Justify"; "Align"; "Gap"; "Padding" ]
          "Size", [ "Width"; "Height"; "MinWidth"; "MinHeight"; "Grow"; "Shrink" ]
          "Typography", [ "Text"; "FontSize"; "Color"; "TextAlign"; "Bold"; "Wrap" ]
          "Appearance", [ "BgColor"; "Radius"; "BorderColor"; "BorderWidth" ]
          "Effects",
          [ "GradientFrom"
            "GradientTo"
            "ShadowColor"
            "ShadowBlur"
            "ShadowOffsetX"
            "ShadowOffsetY" ]
          "Behavior",
          [ "Bind"
            "Action"
            "Slot"
            "Placeholder"
            "Checked"
            "Selected"
            "Value"
            "Min"
            "Max"
            "Items" ] ]

    let private label key =
        match key with
        | "MinWidth" -> "Min width"
        | "MinHeight" -> "Min height"
        | "Text" -> "Label"
        | "FontSize" -> "Font size"
        | "TextAlign" -> "Text align"
        | "BgColor" -> "Background"
        | "BorderColor" -> "Border"
        | "BorderWidth" -> "Border width"
        | "GradientFrom" -> "Gradient from"
        | "GradientTo" -> "Gradient to"
        | "ShadowColor" -> "Shadow"
        | "ShadowBlur" -> "Shadow blur"
        | "ShadowOffsetX" -> "Shadow X"
        | "ShadowOffsetY" -> "Shadow Y"
        | other -> other

    let private option value =
        match value with
        | "column" -> "Column"
        | "row" -> "Row"
        | "start" -> "Start"
        | "center" -> "Center"
        | "end" -> "End"
        | "spaceBetween" -> "Between"
        | "stretch" -> "Stretch"
        | "left" -> "Left"
        | "right" -> "Right"
        | other -> other

    let private fillKey key =
        match key with
        | "Width" -> Some "WidthFill"
        | "Height" -> Some "HeightFill"
        | _ -> None

    let relevant (node: DesignerNode) key =
        DesignerProperties.supports node.Kind key
        && (node.Properties.ContainsKey key
            || match key with
               | "Direction"
               | "Justify"
               | "Align"
               | "Gap" -> ControlKind.isContainer node.Kind
               | "FontSize"
               | "Color"
               | "TextAlign"
               | "Bold"
               | "Wrap" -> DesignerProperties.supports node.Kind "Text"
               | _ -> true)

    let private small (theme: ExtendedTheme) =
        textStyle
            { toTextStyle theme.Text.Primary with
                Size = 12.5f }

    let private number (value: float32) =
        value.ToString(CultureInfo.InvariantCulture)

    let private editor
        (theme: ExtendedTheme)
        (translate: string -> string)
        (node: DesignerNode)
        (property: DesignProperty)
        (set: string -> unit)
        =
        let current = node.Properties |> Map.tryFind property.Key
        let shown = current |> Option.defaultValue property.Default
        let fieldKey = key (sprintf "property.%s.%s" node.Id property.Key)

        match property.Type with
        | BooleanProperty ->
            hstack
                [ grow 1f; height 28f; align Align.Center ]
                [ Checkbox.create theme (shown = "true") "" [ fieldKey; height 26f ] (fun value ->
                      set (if value then "true" else "false")) ]
        | NumberProperty(minimum, maximum) ->
            NumberInput.createFromText
                (current |> Option.defaultValue "")
                property.Default
                (minimum |> Option.defaultValue 0f)
                (maximum |> Option.defaultValue System.Single.MaxValue)
                1f
                [ fieldKey; grow 1f; shrink 1f; small theme ]
                (NumberInput.formatValue >> set)
        | ColorProperty ->
            ColorInput.createWith
                theme
                (DesignTokens.tryColor theme shown |> Option.defaultValue theme.Surface)
                (current |> Option.defaultValue "")
                property.Default
                (fun text -> DesignerProperties.parse property.Key text |> Result.isOk)
                [ fieldKey; grow 1f; shrink 1f; small theme ]
                set
        | EnumProperty values ->
            Segmented.create
                theme
                (values
                 |> List.map (fun value -> translate (option value), value = shown, (fun () -> set value)))
                [ fieldKey; grow 1f; shrink 1f ]
        | TextProperty ->
            TextInput.create
                theme
                (current |> Option.defaultValue "")
                property.Default
                [ fieldKey; grow 1f; height 26f ]
                set

    let private row
        (theme: ExtendedTheme)
        (translate: string -> string)
        (name: string)
        (changed: bool)
        (reset: unit -> unit)
        (content: Element)
        =
        hstack
            [ height 30f; shrink 0f; align Align.Center; gap 4f ]
            [ text
                  (translate name)
                  [ width 72f
                    shrink 0f
                    textAlign TextAlign.Left
                    textStyle (
                        toTextStyle
                            { theme.Text.Secondary with
                                Size = 12f
                                Color =
                                    if changed then
                                        theme.Text.Primary.Color
                                    else
                                        theme.Text.Secondary.Color }
                    ) ]
              content
              if changed then
                  StudioIcon.button theme UndoIcon (translate "Reset") theme.Text.Secondary.Color true reset
              else
                  vstack [ width 28f; height 28f; shrink 0f ] [] ]

    let private sizeRow
        (theme: ExtendedTheme)
        (translate: string -> string)
        (node: DesignerNode)
        (property: DesignProperty)
        (fill: string)
        (emit: DocumentOperation list -> unit)
        =
        let id = node.Id
        let filled = node.Properties |> Map.tryFind fill = Some "true"
        let fixedValue = node.Properties |> Map.tryFind property.Key

        let mode =
            if filled then "Fill"
            elif fixedValue.IsSome then "px"
            else "Auto"

        let choose next =
            match next with
            | "Fill" -> [ ClearProperty(id, property.Key); SetProperty(id, fill, "true") ]
            | "px" ->
                [ SetProperty(id, property.Key, fixedValue |> Option.defaultValue property.Default)
                  ClearProperty(id, fill) ]
            | _ -> [ ClearProperty(id, property.Key); ClearProperty(id, fill) ]

        let modes =
            Segmented.create
                theme
                ([ "Auto"; "Fill"; "px" ]
                 |> List.map (fun value ->
                     translate value,
                     value = mode,
                     (fun () ->
                         if value <> mode then
                             emit (choose value))))
                [ key (sprintf "property.%s.%s.mode" id property.Key) ]

        let content =
            hstack
                [ grow 1f; height 28f; align Align.Center; gap 4f ]
                [ modes
                  if mode = "px" then
                      editor theme translate node property (fun value -> emit [ SetProperty(id, property.Key, value) ]) ]

        row theme translate (label property.Key) (mode <> "Auto") (fun () -> emit (choose "Auto")) content

    let private propertyRow
        (theme: ExtendedTheme)
        (translate: string -> string)
        (node: DesignerNode)
        (emit: DocumentOperation list -> unit)
        (property: DesignProperty)
        =
        match fillKey property.Key with
        | Some fill -> sizeRow theme translate node property fill emit
        | None ->
            row
                theme
                translate
                (label property.Key)
                (node.Properties.ContainsKey property.Key)
                (fun () -> emit [ ClearProperty(node.Id, property.Key) ])
                (editor theme translate node property (fun value -> emit [ SetProperty(node.Id, property.Key, value) ]))

    let private section (theme: ExtendedTheme) (translate: string -> string) (title: string) (rows: Element list) =
        vstack
            [ shrink 0f; gap 0f; paddingTop 12f ]
            (text
                (translate title)
                [ height 22f
                  shrink 0f
                  textStyle (
                      toTextStyle
                          { theme.Text.Primary with
                              Size = 12f
                              Bold = true }
                  ) ]
             :: rows)

    let private caption (theme: ExtendedTheme) (value: string) =
        text
            value
            [ height 16f
              shrink 0f
              textStyle (toTextStyle { theme.Text.Muted with Size = 11f }) ]

    let private header
        (theme: ExtendedTheme)
        (translate: string -> string)
        (state: DesignerState)
        (node: DesignerNode)
        (emit: DocumentOperation list -> unit)
        (onDeleteNode: string -> unit)
        =
        let count = (DesignerEditing.selected state).Length

        vstack
            [ shrink 0f; gap 2f ]
            [ hstack
                  [ height 30f; shrink 0f; align Align.Center; gap 6f ]
                  [ TextInput.create
                        theme
                        node.Name
                        (translate "Name")
                        [ key ("property." + node.Id + ".Name"); grow 1f; height 28f; small theme ]
                        (fun name ->
                            if not (System.String.IsNullOrWhiteSpace name) then
                                emit [ RenameNode(node.Id, name) ])
                    if node.Id <> state.RootNode.Id then
                        StudioIcon.button
                            theme
                            TrashIcon
                            (translate "Delete")
                            theme.Text.Secondary.Color
                            true
                            (fun () -> onDeleteNode node.Id) ]
              caption theme (ControlKind.name node.Kind + " · " + node.Id)
              if count > 1 then
                  caption theme ((translate "%d selected").Replace("%d", string count)) ]

    let private nodeInspector
        (theme: ExtendedTheme)
        (translate: string -> string)
        (state: DesignerState)
        (node: DesignerNode)
        (onOperations: DocumentOperation list -> unit)
        (onDeleteNode: string -> unit)
        (props: Prop list)
        =
        let emit operations =
            onOperations (DesignerEditing.forSelection state operations)

        let groups =
            sections
            |> List.choose (fun (title, keys) ->
                match
                    keys
                    |> List.filter (relevant node)
                    |> List.choose DesignCatalog.tryFind
                    |> List.map (propertyRow theme translate node emit)
                with
                | [] -> None
                | rows -> Some(section theme translate title rows))

        vstack
            ([ widthFill; gap 4f ] @ props)
            [ header theme translate state node emit onDeleteNode
              ScrollContainer.create
                  theme
                  [ key ("inspector.properties." + node.Id)
                    direction Direction.Column
                    paddingRight 10f
                    grow 1f ]
                  groups ]

    let createWith
        (theme: ExtendedTheme)
        (translate: string -> string)
        (state: DesignerState)
        (onOperations: DocumentOperation list -> unit)
        (onDeleteNode: string -> unit)
        (props: Prop list)
        : Element =
        match
            state.Selection.SelectedId
            |> Option.bind (fun id -> DesignerNode.findById id state.RootNode)
        with
        | None ->
            vstack
                ([ widthFill; padding 8f ] @ props)
                [ text
                      (translate "Select a control to edit it.")
                      [ textStyle (toTextStyle { theme.Text.Muted with Size = 12f }) ] ]
        | Some node -> nodeInspector theme translate state node onOperations onDeleteNode props

    let create
        (state: DesignerState)
        (onOperations: DocumentOperation list -> unit)
        (onDeleteNode: string -> unit)
        (props: Prop list)
        : Element =
        createWith ExtendedTheme.Default id state onOperations onDeleteNode props
