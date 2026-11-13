namespace Fenix.Designer

open System
open System.Globalization
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls

module DesignTokens =
    let isToken (value: string) =
        not (isNull value) && value.Length > 1 && value.[0] = '$'

    let tryNumber (theme: Theme) (value: string) =
        if not (isToken value) then
            match Single.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture) with
            | true, number when Single.IsFinite number -> Some number
            | _ -> None
        else
            match value.Substring 1 with
            | "menuBarHeight" -> Some theme.Metrics.MenuBarHeight
            | "toolbarHeight" -> Some theme.Metrics.ToolbarHeight
            | "statusBarHeight" -> Some theme.Metrics.StatusBarHeight
            | "railWidth" -> Some theme.Metrics.RailWidth
            | "gap" -> Some theme.Gap
            | "cornerRadius" -> Some theme.CornerRadius
            | "borderWidth" -> Some theme.BorderWidth
            | "controlHeight" -> Some theme.Metrics.ButtonHeight
            | "inputHeight" -> Some theme.Metrics.InputHeight
            | "tabHeight" -> Some theme.Metrics.TabBarHeight
            | _ -> None

    let tryColor (theme: Theme) (value: string) =
        if not (isToken value) then
            ColorInput.tryColor value
        else
            match value.Substring 1 with
            | "background" -> Some theme.Background
            | "surface" -> Some theme.Surface
            | "surfaceRaised" -> Some theme.SurfaceRaised
            | "accent" -> Some theme.Accent.Primary
            | "accentHover" -> Some theme.Accent.Hover
            | "accentSubtle" -> Some theme.Accent.Subtle
            | "textPrimary" -> Some theme.Text.Primary.Color
            | "textSecondary" -> Some theme.Text.Secondary.Color
            | "textMuted" -> Some theme.Text.Muted.Color
            | "textDim" -> Some theme.Text.Dim.Color
            | "onAccent" -> Some theme.Text.OnAccent.Color
            | "border" -> Some theme.Border.Default
            | "danger" -> Some theme.Danger
            | "success" -> Some theme.Success
            | "warning" -> Some theme.Warning
            | "info" -> Some theme.Info
            | "canvas" -> Some theme.Chrome.Canvas
            | "chromeMenu" -> Some theme.Chrome.MenuBar
            | "chromeToolbar" -> Some theme.Chrome.Toolbar
            | "chromeSidebar" -> Some theme.Chrome.Sidebar
            | "chromeStatus" -> Some theme.Chrome.StatusBar
            | "chromeBorder" -> Some theme.Chrome.Border
            | "editor" -> Some theme.Editor.Background
            | "editorGutter" -> Some theme.Editor.Gutter
            | "input" -> Some theme.Input.Background
            | "overlay" -> Some theme.Overlay
            | "grid" -> Some theme.Grid
            | "transparent" -> Some { Color.rgb 0uy 0uy 0uy with A = 0uy }
            | _ -> None

    let number (theme: Theme) (value: string) fallback =
        tryNumber theme value |> Option.defaultValue fallback

    let color (theme: Theme) (value: string) fallback =
        tryColor theme value |> Option.defaultValue fallback

    let fsharpNumber (theme: Theme) (value: string) =
        match tryNumber theme value with
        | Some _ when isToken value ->
            value.Substring 1
            |> function
                | "menuBarHeight" -> "theme.Metrics.MenuBarHeight"
                | "toolbarHeight" -> "theme.Metrics.ToolbarHeight"
                | "statusBarHeight" -> "theme.Metrics.StatusBarHeight"
                | "railWidth" -> "theme.Metrics.RailWidth"
                | "gap" -> "theme.Gap"
                | "cornerRadius" -> "theme.CornerRadius"
                | "borderWidth" -> "theme.BorderWidth"
                | "controlHeight" -> "theme.Metrics.ButtonHeight"
                | "inputHeight" -> "theme.Metrics.InputHeight"
                | "tabHeight" -> "theme.Metrics.TabBarHeight"
                | _ -> "0f"
        | Some number -> number.ToString("R", CultureInfo.InvariantCulture) + "f"
        | None -> "0f"

    let fsharpColor (theme: Theme) (value: string) =
        match tryColor theme value with
        | Some _ when isToken value ->
            value.Substring 1
            |> function
                | "background" -> "theme.Background"
                | "surface" -> "theme.Surface"
                | "surfaceRaised" -> "theme.SurfaceRaised"
                | "accent" -> "theme.Accent.Primary"
                | "accentHover" -> "theme.Accent.Hover"
                | "accentSubtle" -> "theme.Accent.Subtle"
                | "textPrimary" -> "theme.Text.Primary.Color"
                | "textSecondary" -> "theme.Text.Secondary.Color"
                | "textMuted" -> "theme.Text.Muted.Color"
                | "textDim" -> "theme.Text.Dim.Color"
                | "onAccent" -> "theme.Text.OnAccent.Color"
                | "border" -> "theme.Border.Default"
                | "danger" -> "theme.Danger"
                | "success" -> "theme.Success"
                | "warning" -> "theme.Warning"
                | "info" -> "theme.Info"
                | "canvas" -> "theme.Chrome.Canvas"
                | "chromeMenu" -> "theme.Chrome.MenuBar"
                | "chromeToolbar" -> "theme.Chrome.Toolbar"
                | "chromeSidebar" -> "theme.Chrome.Sidebar"
                | "chromeStatus" -> "theme.Chrome.StatusBar"
                | "chromeBorder" -> "theme.Chrome.Border"
                | "editor" -> "theme.Editor.Background"
                | "input" -> "theme.Input.Background"
                | "overlay" -> "theme.Overlay"
                | "grid" -> "theme.Grid"
                | "transparent" -> "Color.Transparent"
                | _ -> "Color.Transparent"
        | _ ->
            ColorInput.tryColor value
            |> Option.map (fun color -> sprintf "Color.rgb %duy %duy %duy" color.R color.G color.B)
            |> Option.defaultValue "Color.Transparent"

type DesignRenderContext =
    { Theme: ExtendedTheme
      Values: Map<string, string>
      OnAction: string -> unit
      Slots: Map<string, Element>
      KeyPrefix: string
      OnSelect: (string -> unit) option
      OnHover: (string option -> unit) option
      Decorate: DesignerNode -> Element -> Element }

module DesignRuntime =
    let context theme =
        { Theme = theme
          Values = Map.empty
          OnAction = ignore
          Slots = Map.empty
          KeyPrefix = ""
          OnSelect = None
          OnHover = None
          Decorate = fun _ element -> element }

    let private property (node: DesignerNode) key fallback =
        Map.tryFind key node.Properties |> Option.defaultValue fallback

    let private number context node key fallback =
        DesignTokens.number context.Theme (property node key (string fallback)) fallback

    let private color context node key fallback =
        DesignTokens.color context.Theme (property node key "") fallback

    let private flag context node key fallback =
        String.Equals(
            property node key (if fallback then "true" else "false"),
            "true",
            StringComparison.OrdinalIgnoreCase
        )

    let private styleFor context (node: DesignerNode) =
        let primary = toTextStyle context.Theme.Text.Primary

        { primary with
            Size = number context node "FontSize" primary.Size
            Color = color context node "Color" primary.Color
            Bold = flag context node "Bold" primary.Bold }

    let private justifyValue value =
        match value with
        | "center" -> Justify.Center
        | "end" -> Justify.End
        | "spaceBetween" -> Justify.SpaceBetween
        | _ -> Justify.Start

    let private alignValue value =
        match value with
        | "center" -> Align.Center
        | "end" -> Align.End
        | "stretch" -> Align.Stretch
        | _ -> Align.Start

    let private textAlignValue value =
        match value with
        | "center" -> TextAlign.Center
        | "right" -> TextAlign.Right
        | _ -> TextAlign.Left

    let private visualProps (context: DesignRenderContext) (node: DesignerNode) =
        let theme = context.Theme

        let layout =
            [ if Map.containsKey "Width" node.Properties then
                  width (number context node "Width" 0f)
              if Map.containsKey "Height" node.Properties then
                  height (number context node "Height" 0f)
              if Map.containsKey "MinWidth" node.Properties then
                  minWidth (number context node "MinWidth" 0f)
              if Map.containsKey "MinHeight" node.Properties then
                  minHeight (number context node "MinHeight" 0f)
              if Map.containsKey "Gap" node.Properties then
                  gap (number context node "Gap" 0f)
              if Map.containsKey "Padding" node.Properties then
                  padding (number context node "Padding" 0f)
              if Map.containsKey "Grow" node.Properties then
                  grow (number context node "Grow" 0f)
              if Map.containsKey "Shrink" node.Properties then
                  shrink (number context node "Shrink" 1f)
              if flag context node "WidthFill" false then
                  widthFill
              if flag context node "HeightFill" false then
                  heightFill
              if Map.containsKey "Justify" node.Properties then
                  justify (justifyValue (property node "Justify" "start"))
              if Map.containsKey "Align" node.Properties then
                  align (alignValue (property node "Align" "stretch"))
              if Map.containsKey "BgColor" node.Properties then
                  background { Color = color context node "BgColor" theme.Surface }
              if
                  Map.containsKey "GradientFrom" node.Properties
                  && Map.containsKey "GradientTo" node.Properties
              then
                  gradient (
                      LinearGradient.Vertical(
                          color context node "GradientFrom" theme.Accent.Primary,
                          color context node "GradientTo" theme.Accent.Hover
                      )
                  )
              if Map.containsKey "Radius" node.Properties then
                  cornerRadius (number context node "Radius" 0f)
              if Map.containsKey "BorderColor" node.Properties then
                  border
                      { Width = number context node "BorderWidth" 1f
                        Color = color context node "BorderColor" theme.Border.Default }
              if Map.containsKey "ShadowColor" node.Properties then
                  shadow (
                      Shadow.Drop(
                          number context node "ShadowOffsetX" 0f,
                          number context node "ShadowOffsetY" 2f,
                          number context node "ShadowBlur" 6f,
                          color context node "ShadowColor" theme.Overlay
                      )
                  ) ]

        let typography =
            if
                Map.containsKey "FontSize" node.Properties
                || Map.containsKey "Color" node.Properties
                || Map.containsKey "Bold" node.Properties
            then
                [ textStyle (styleFor context node) ]
            else
                []

        let textLayout =
            [ if Map.containsKey "TextAlign" node.Properties then
                  textAlign (textAlignValue (property node "TextAlign" "left"))
              if Map.containsKey "Wrap" node.Properties then
                  textWrap (flag context node "Wrap" false) ]

        layout @ typography @ textLayout

    let private interact context (node: DesignerNode) =
        let props =
            [ key (context.KeyPrefix + node.Id); theme context.Theme ]
            @ visualProps context node

        let hover =
            match context.OnHover with
            | Some handler ->
                [ onMouseEnter (fun () -> handler (Some node.Id))
                  onMouseLeave (fun () -> handler None) ]
            | None -> []

        let click id =
            match context.OnSelect with
            | Some select -> select id
            | None -> context.OnAction id

        props @ hover, click

    let private slotElement (context: DesignRenderContext) (node: DesignerNode) slotName props =
        let placeholder =
            vstack
                [ minHeight 32f
                  padding 8f
                  cornerRadius 6f
                  background { Color = context.Theme.SurfaceRaised }
                  border
                      { Width = 1f
                        Color = context.Theme.Border.Default } ]
                [ text
                      ("Slot: " + slotName)
                      [ textStyle
                            { toTextStyle context.Theme.Text.Muted with
                                Size = 11f } ] ]

        let content =
            context.Slots |> Map.tryFind slotName |> Option.defaultValue placeholder

        vstack (props @ [ gap 0f; padding 0f; overflow Overflow.Hidden ]) [ content ]

    let rec renderNode (context: DesignRenderContext) (node: DesignerNode) : Element =
        let props, click = interact context node

        let label = property node "Text" node.Name

        let boundLabel =
            match Map.tryFind (property node "Bind" "") context.Values with
            | Some value -> value
            | None -> label

        let element =
            match node.Kind with
            | Box ->
                let children = node.Children |> List.map (renderNode context)

                let builder =
                    if String.Equals(property node "Direction" "column", "row", StringComparison.OrdinalIgnoreCase) then
                        hstack
                    else
                        vstack

                builder props children
            | ScrollContainer ->
                let children = node.Children |> List.map (renderNode context)

                let direction =
                    if String.Equals(property node "Direction" "column", "row", StringComparison.OrdinalIgnoreCase) then
                        direction Direction.Row
                    else
                        direction Direction.Column

                ScrollContainer.create context.Theme (props @ [ direction ]) children
            | Text -> text boundLabel props
            | Button -> button boundLabel (props @ [ onClick (fun () -> click (property node "Action" node.Id)) ])
            | TextInput ->
                let bind = property node "Bind" node.Id

                TextInput.create
                    context.Theme
                    (Map.tryFind bind context.Values |> Option.defaultValue (property node "Text" ""))
                    (property node "Placeholder" "")
                    props
                    (fun value ->
                        match context.OnSelect with
                        | Some select -> select node.Id
                        | None -> context.OnAction(node.Id + ":" + value))
            | Checkbox ->
                Checkbox.create
                    context.Theme
                    (Map.tryFind (property node "Bind" node.Id) context.Values
                     |> Option.map (fun value -> value = "true")
                     |> Option.defaultValue (flag context node "Checked" false))
                    label
                    props
                    (fun value ->
                        match context.OnSelect with
                        | Some select -> select node.Id
                        | None -> context.OnAction(node.Id + ":" + (if value then "true" else "false")))
            | RadioButton ->
                RadioButton.create context.Theme (flag context node "Selected" false) label props (fun value ->
                    match context.OnSelect with
                    | Some select -> select node.Id
                    | None -> context.OnAction(node.Id + ":" + (if value then "true" else "false")))
            | Slider ->
                Slider.create
                    context.Theme
                    (number context node "Value" 50f)
                    (number context node "Min" 0f)
                    (number context node "Max" 100f)
                    props
                    (fun value ->
                        match context.OnSelect with
                        | Some select -> select node.Id
                        | None -> context.OnAction(node.Id + ":" + string value))
            | ComboBox ->
                let items =
                    property node "Items" "Opcion 1|Opcion 2|Opcion 3"
                    |> fun value -> value.Split('|') |> Array.toList

                ComboBox.create context.Theme items 0 props (fun value ->
                    match context.OnSelect with
                    | Some select -> select node.Id
                    | None -> context.OnAction(node.Id + ":" + string value))
            | Custom name when name.StartsWith("slot:", StringComparison.Ordinal) ->
                let slotName =
                    match Map.tryFind "Slot" node.Properties with
                    | Some value when not (String.IsNullOrWhiteSpace value) -> value
                    | _ -> name.Substring 5

                slotElement context node slotName props
            | Custom "slot" ->
                let slotName =
                    Map.tryFind "Slot" node.Properties
                    |> Option.filter (fun value -> not (String.IsNullOrWhiteSpace value))
                    |> Option.defaultValue "content"

                slotElement context node slotName props
            | Custom name ->
                vstack
                    (props @ [ gap 0f; padding 8f ])
                    [ text
                          ("Custom: " + name)
                          [ textStyle
                                { toTextStyle context.Theme.Text.Secondary with
                                    Size = 11f } ] ]
            | _ -> text ("Preview no disponible: " + ControlKind.name node.Kind) props

        context.Decorate node element

    let renderWith (context: DesignRenderContext) (root: DesignerNode) = renderNode context root

    let render
        (theme: ExtendedTheme)
        (root: DesignerNode)
        (values: Map<string, string>)
        (onAction: string -> unit)
        (slots: Map<string, Element>)
        : Element =
        renderWith
            { context theme with
                Values = values
                OnAction = onAction
                Slots = slots }
            root
