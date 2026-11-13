namespace Fenix.Designer

open System
open System.Globalization
open Fenix.Dsl

type PropertyValue =
    | TextValue of string
    | NumberValue of float32
    | BooleanValue of bool
    | ColorValue of string
    | TokenValue of string

module DesignerProperties =
    let private isToken (value: string) =
        not (isNull value)
        && value.Length > 1
        && value.[0] = '$'
        && (value.Substring(1) |> Seq.forall (fun c -> Char.IsLetterOrDigit c || c = '.'))

    let keys =
        [ "Width"
          "Height"
          "MinWidth"
          "MinHeight"
          "Gap"
          "Padding"
          "Grow"
          "Shrink"
          "WidthFill"
          "HeightFill"
          "Direction"
          "Justify"
          "Align"
          "FontSize"
          "Color"
          "BgColor"
          "Radius"
          "BorderColor"
          "BorderWidth"
          "GradientFrom"
          "GradientTo"
          "ShadowColor"
          "ShadowBlur"
          "ShadowOffsetX"
          "ShadowOffsetY"
          "Text"
          "TextAlign"
          "Wrap"
          "Bold"
          "Placeholder"
          "Checked"
          "Selected"
          "Value"
          "Min"
          "Max"
          "Items"
          "Bind"
          "Action"
          "Slot" ]

    let defaultValue key =
        match key with
        | "Checked"
        | "Selected"
        | "WidthFill"
        | "HeightFill"
        | "Wrap"
        | "Bold" -> "false"
        | "Color" -> "$textPrimary"
        | "BgColor" -> "$surface"
        | "BorderColor" -> "$border"
        | "GradientFrom" -> "$accent"
        | "GradientTo" -> "$accentHover"
        | "ShadowColor" -> "$overlay"
        | "FontSize" -> "14"
        | "Width" -> "100"
        | "Height" -> "36"
        | "MinWidth"
        | "MinHeight" -> "0"
        | "Gap"
        | "Padding"
        | "Radius"
        | "ShadowBlur"
        | "ShadowOffsetX"
        | "ShadowOffsetY" -> "8"
        | "BorderWidth" -> "1"
        | "Grow" -> "0"
        | "Shrink" -> "1"
        | "Value" -> "50"
        | "Min" -> "0"
        | "Max" -> "100"
        | "Direction" -> "column"
        | "Justify" -> "start"
        | "Align" -> "stretch"
        | "TextAlign" -> "left"
        | "Items" -> ""
        | "Bind"
        | "Action" -> ""
        | "Slot" -> "content"
        | _ -> ""

    let supports kind key =
        match key, kind with
        | ("Width" | "Height" | "MinWidth" | "MinHeight" | "Gap" | "Padding" | "Grow" | "Shrink" | "WidthFill" | "HeightFill" | "FontSize" | "Color" | "BgColor" | "Radius" | "BorderColor" | "BorderWidth" | "GradientFrom" | "GradientTo" | "ShadowColor" | "ShadowBlur" | "ShadowOffsetX" | "ShadowOffsetY"),
          _ -> true
        | ("Direction" | "Justify" | "Align" | "Wrap"), (Box | ScrollContainer | Custom _) -> true
        | ("Direction" | "Justify" | "Align"), _ -> true
        | "Wrap", (Text | TextBlock) -> true
        | "Text", (Text | TextBlock | Button | TextInput | Checkbox | RadioButton) -> true
        | "TextAlign", (Text | TextBlock | Button) -> true
        | "Bold", (Text | TextBlock | Button | TextInput | Checkbox | RadioButton) -> true
        | "Placeholder", TextInput -> true
        | "Checked", Checkbox -> true
        | "Selected", RadioButton -> true
        | ("Value" | "Min" | "Max"), Slider -> true
        | "Items", ComboBox -> true
        | "Bind", (Text | TextBlock | Button | TextInput) -> true
        | "Action", Button -> true
        | "Slot", Custom _ -> true
        | _ -> false

    let parse key (value: string) =
        match key with
        | "Width"
        | "Height"
        | "MinWidth"
        | "MinHeight"
        | "Gap"
        | "Padding"
        | "Grow"
        | "Shrink"
        | "FontSize"
        | "Radius"
        | "BorderWidth"
        | "ShadowBlur"
        | "ShadowOffsetX"
        | "ShadowOffsetY"
        | "Value"
        | "Min"
        | "Max" when isToken value -> Ok(TokenValue value)
        | "Width"
        | "Height"
        | "MinWidth"
        | "MinHeight"
        | "Gap"
        | "Padding"
        | "Grow"
        | "Shrink"
        | "FontSize"
        | "Radius"
        | "BorderWidth"
        | "ShadowBlur"
        | "ShadowOffsetX"
        | "ShadowOffsetY"
        | "Value"
        | "Min"
        | "Max" ->
            match Single.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture) with
            | true, number when Single.IsFinite number && number >= 0f && (key <> "Value" || number <= 100f) ->
                Ok(NumberValue number)
            | _ ->
                Error(
                    sprintf
                        "%s requiere un numero finito no negativo%s."
                        key
                        (if key = "Value" then " entre 0 y 100" else "")
                )
        | "Checked"
        | "Selected"
        | "WidthFill"
        | "HeightFill"
        | "Wrap"
        | "Bold" ->
            match value with
            | "true" -> Ok(BooleanValue true)
            | "false" -> Ok(BooleanValue false)
            | _ -> Error(sprintf "%s requiere true o false." key)
        | "BgColor"
        | "Color"
        | "BorderColor"
        | "GradientFrom"
        | "GradientTo"
        | "ShadowColor" when isToken value -> Ok(TokenValue value)
        | "BgColor"
        | "Color"
        | "BorderColor"
        | "GradientFrom"
        | "GradientTo"
        | "ShadowColor" ->
            if
                not (isNull value)
                && value.Length = 7
                && value.[0] = '#'
                && (value.Substring(1) |> Seq.forall Uri.IsHexDigit)
            then
                Ok(ColorValue value)
            else
                Error(sprintf "%s requiere un color #RRGGBB o un token $nombre." key)
        | "Text"
        | "Placeholder"
        | "Direction"
        | "Justify"
        | "Align"
        | "TextAlign"
        | "Items"
        | "Bind"
        | "Action"
        | "Slot" ->
            if isNull value then
                Error(sprintf "%s no puede ser null." key)
            else
                Ok(TextValue value)
        | _ -> Error(sprintf "Propiedad desconocida: %s." key)

type DocumentOperation =
    | SetProperty of nodeId: string * key: string * value: string
    | RenameNode of nodeId: string * name: string
    | InsertNode of parentId: string * index: int * node: DesignerNode
    | MoveNode of nodeId: string * parentId: string * index: int
    | RemoveNode of nodeId: string

module DesignerDocument =
    let validate root =
        let rec walk seen (node: DesignerNode) =
            if String.IsNullOrWhiteSpace node.Id || String.IsNullOrWhiteSpace node.Name then
                Error "Los nodos requieren identificador y nombre."
            elif Set.contains node.Id seen then
                Error(sprintf "Identificador duplicado: %s." node.Id)
            elif not (ControlKind.isContainer node.Kind) && not node.Children.IsEmpty then
                Error(sprintf "%s no admite hijos." node.Id)
            else
                let properties =
                    node.Properties
                    |> Map.toList
                    |> List.fold
                        (fun result (key, value) ->
                            result
                            |> Result.bind (fun () ->
                                if DesignerProperties.supports node.Kind key then
                                    DesignerProperties.parse key value |> Result.map ignore
                                else
                                    Error(sprintf "La propiedad %s no corresponde a %s." key node.Id)))
                        (Ok())

                properties
                |> Result.bind (fun () ->
                    node.Children
                    |> List.fold
                        (fun result child -> result |> Result.bind (fun ids -> walk ids child))
                        (Ok(Set.add node.Id seen)))

        walk Set.empty root |> Result.map ignore

    let private requireNode id root =
        match DesignerNode.findById id root with
        | Some node -> Ok node
        | None -> Error(sprintf "Nodo inexistente: %s." id)

    let private requireParent parentId index root =
        requireNode parentId root
        |> Result.bind (fun parent ->
            if not (ControlKind.isContainer parent.Kind) then
                Error(sprintf "%s no admite hijos." parentId)
            elif index < 0 || index > parent.Children.Length then
                Error "Indice de insercion fuera de rango."
            else
                Ok parent)

    let private apply operation root =
        match operation with
        | SetProperty(id, key, value) ->
            requireNode id root
            |> Result.bind (fun _ -> DesignerProperties.parse key value)
            |> Result.map (fun _ ->
                DesignerNode.updateNode
                    id
                    (fun node ->
                        { node with
                            Properties = Map.add key value node.Properties })
                    root)
        | RenameNode(id, name) ->
            requireNode id root
            |> Result.bind (fun _ ->
                if String.IsNullOrWhiteSpace name then
                    Error "El nombre no puede estar vacio."
                else
                    Ok(DesignerNode.updateNode id (fun node -> { node with Name = name }) root))
        | InsertNode(parentId, index, node) ->
            requireParent parentId index root
            |> Result.map (fun _ -> DesignerNode.addChildAt parentId index node root)
        | RemoveNode id ->
            requireNode id root
            |> Result.bind (fun _ ->
                if id = root.Id then
                    Error "No se puede eliminar la raiz."
                else
                    Ok(DesignerNode.removeNode id root))
        | MoveNode(id, parentId, index) ->
            requireNode id root
            |> Result.bind (fun node ->
                if id = root.Id then
                    Error "No se puede mover la raiz."
                elif DesignerNode.findById parentId node |> Option.isSome then
                    Error "No se puede mover un nodo dentro de si mismo."
                else
                    let remaining = DesignerNode.removeNode id root

                    requireParent parentId index remaining
                    |> Result.map (fun _ -> DesignerNode.addChildAt parentId index node remaining))

    let transact operations root =
        validate root
        |> Result.bind (fun () ->
            operations
            |> List.fold
                (fun result operation ->
                    result
                    |> Result.bind (fun current ->
                        apply operation current
                        |> Result.bind (fun next -> validate next |> Result.map (fun () -> next))))
                (Ok root))

type DocumentHistory =
    private
        { Past: DesignerNode list
          Present: DesignerNode
          Future: DesignerNode list }

module DocumentHistory =
    let create root =
        DesignerDocument.validate root
        |> Result.map (fun () ->
            { Past = []
              Present = root
              Future = [] })

    let current history = history.Present
    let canUndo history = not history.Past.IsEmpty
    let canRedo history = not history.Future.IsEmpty

    let transact operations history =
        DesignerDocument.transact operations history.Present
        |> Result.map (fun next ->
            if next = history.Present then
                history
            else
                { Past = history.Present :: history.Past |> List.truncate 100
                  Present = next
                  Future = [] })

    let undo history =
        match history.Past with
        | [] -> history
        | previous :: past ->
            { Past = past
              Present = previous
              Future = history.Present :: history.Future }

    let redo history =
        match history.Future with
        | [] -> history
        | next :: future ->
            { Past = history.Present :: history.Past
              Present = next
              Future = future }
