namespace Fenix.Designer

open System
open System.Globalization
open System.Text.Json
open System.Text.Json.Nodes
open Fenix.Dsl

type PropertyValue =
    | TextValue of string
    | NumberValue of float32
    | BooleanValue of bool
    | ColorValue of string
    | TokenValue of string

type DesignPropertyType =
    | NumberProperty of minimum: float32 option * maximum: float32 option
    | BooleanProperty
    | TextProperty
    | ColorProperty
    | EnumProperty of values: string list

type DesignProperty =
    { Key: string
      Type: DesignPropertyType
      Default: string
      Description: string
      Supports: ControlKind -> bool }

type DesignControl =
    { Kind: ControlKind
      Label: string
      Container: bool
      Properties: string list }

module DesignCatalog =
    let isToken (value: string) =
        not (isNull value)
        && value.Length > 1
        && value.[0] = '$'
        && (value.Substring(1) |> Seq.forall (fun c -> Char.IsLetterOrDigit c || c = '.'))

    let private anyKind (_: ControlKind) = true

    let private kinds values kind =
        values |> List.exists (fun value -> value = kind)

    let private textKinds =
        [ Text; TextBlock; Button; TextInput; Checkbox; RadioButton ]

    let properties =
        [ { Key = "Width"
            Type = NumberProperty(Some 0f, None)
            Default = "100"
            Description = "Ancho fijo en píxeles."
            Supports = anyKind }
          { Key = "Height"
            Type = NumberProperty(Some 0f, None)
            Default = "36"
            Description = "Alto fijo en píxeles."
            Supports = anyKind }
          { Key = "MinWidth"
            Type = NumberProperty(Some 0f, None)
            Default = "0"
            Description = "Ancho mínimo en píxeles."
            Supports = anyKind }
          { Key = "MinHeight"
            Type = NumberProperty(Some 0f, None)
            Default = "0"
            Description = "Alto mínimo en píxeles."
            Supports = anyKind }
          { Key = "Gap"
            Type = NumberProperty(Some 0f, None)
            Default = "8"
            Description = "Separación entre hijos."
            Supports = anyKind }
          { Key = "Padding"
            Type = NumberProperty(Some 0f, None)
            Default = "8"
            Description = "Relleno uniforme interior."
            Supports = anyKind }
          { Key = "Grow"
            Type = NumberProperty(Some 0f, None)
            Default = "0"
            Description = "Factor de crecimiento en el layout."
            Supports = anyKind }
          { Key = "Shrink"
            Type = NumberProperty(Some 0f, None)
            Default = "1"
            Description = "Factor de reducción cuando falta espacio."
            Supports = anyKind }
          { Key = "WidthFill"
            Type = BooleanProperty
            Default = "false"
            Description = "Ocupa todo el ancho disponible."
            Supports = anyKind }
          { Key = "HeightFill"
            Type = BooleanProperty
            Default = "false"
            Description = "Ocupa todo el alto disponible."
            Supports = anyKind }
          { Key = "Direction"
            Type = EnumProperty [ "column"; "row" ]
            Default = "column"
            Description = "Dirección de apilado de los hijos."
            Supports = anyKind }
          { Key = "Justify"
            Type = EnumProperty [ "start"; "center"; "end"; "spaceBetween" ]
            Default = "start"
            Description = "Distribución de hijos en el eje principal."
            Supports = anyKind }
          { Key = "Align"
            Type = EnumProperty [ "start"; "center"; "end"; "stretch" ]
            Default = "stretch"
            Description = "Alineación de hijos en el eje transversal."
            Supports = anyKind }
          { Key = "FontSize"
            Type = NumberProperty(Some 1f, None)
            Default = "14"
            Description = "Tamaño de texto en puntos lógicos."
            Supports = anyKind }
          { Key = "Color"
            Type = ColorProperty
            Default = "$textPrimary"
            Description = "Color del texto o del contenido."
            Supports = anyKind }
          { Key = "BgColor"
            Type = ColorProperty
            Default = "$surface"
            Description = "Color de fondo; admite tokens de tema."
            Supports = anyKind }
          { Key = "Radius"
            Type = NumberProperty(Some 0f, None)
            Default = "8"
            Description = "Radio de las esquinas."
            Supports = anyKind }
          { Key = "BorderColor"
            Type = ColorProperty
            Default = "$border"
            Description = "Color del borde."
            Supports = anyKind }
          { Key = "BorderWidth"
            Type = NumberProperty(Some 0f, None)
            Default = "1"
            Description = "Grosor del borde."
            Supports = anyKind }
          { Key = "GradientFrom"
            Type = ColorProperty
            Default = "$accent"
            Description = "Color inicial de un gradiente vertical."
            Supports = anyKind }
          { Key = "GradientTo"
            Type = ColorProperty
            Default = "$accentHover"
            Description = "Color final de un gradiente vertical."
            Supports = anyKind }
          { Key = "ShadowColor"
            Type = ColorProperty
            Default = "$overlay"
            Description = "Color de la sombra."
            Supports = anyKind }
          { Key = "ShadowBlur"
            Type = NumberProperty(Some 0f, None)
            Default = "8"
            Description = "Difuminado de la sombra."
            Supports = anyKind }
          { Key = "ShadowOffsetX"
            Type = NumberProperty(Some 0f, None)
            Default = "0"
            Description = "Desplazamiento horizontal de la sombra."
            Supports = anyKind }
          { Key = "ShadowOffsetY"
            Type = NumberProperty(Some 0f, None)
            Default = "8"
            Description = "Desplazamiento vertical de la sombra."
            Supports = anyKind }
          { Key = "Text"
            Type = TextProperty
            Default = ""
            Description = "Texto visible o etiqueta."
            Supports = kinds textKinds }
          { Key = "TextAlign"
            Type = EnumProperty [ "left"; "center"; "right" ]
            Default = "left"
            Description = "Alineación del texto."
            Supports = kinds [ Text; TextBlock; Button ] }
          { Key = "Wrap"
            Type = BooleanProperty
            Default = "false"
            Description = "Permite varias líneas de texto."
            Supports =
              fun kind ->
                  match kind with
                  | Text
                  | TextBlock
                  | Box
                  | ScrollContainer
                  | Custom _ -> true
                  | _ -> false }
          { Key = "Bold"
            Type = BooleanProperty
            Default = "false"
            Description = "Texto en negrita."
            Supports = kinds textKinds }
          { Key = "Placeholder"
            Type = TextProperty
            Default = ""
            Description = "Texto guía de un campo de entrada."
            Supports = kinds [ TextInput ] }
          { Key = "Checked"
            Type = BooleanProperty
            Default = "false"
            Description = "Estado inicial de una casilla."
            Supports = kinds [ Checkbox ] }
          { Key = "Selected"
            Type = BooleanProperty
            Default = "false"
            Description = "Estado inicial de un radio."
            Supports = kinds [ RadioButton ] }
          { Key = "Value"
            Type = NumberProperty(Some 0f, Some 100f)
            Default = "50"
            Description = "Valor inicial del slider."
            Supports = kinds [ Slider ] }
          { Key = "Min"
            Type = NumberProperty(Some 0f, None)
            Default = "0"
            Description = "Valor mínimo del slider."
            Supports = kinds [ Slider ] }
          { Key = "Max"
            Type = NumberProperty(Some 0f, None)
            Default = "100"
            Description = "Valor máximo del slider."
            Supports = kinds [ Slider ] }
          { Key = "Items"
            Type = TextProperty
            Default = ""
            Description = "Opciones separadas por |."
            Supports = kinds [ ComboBox ] }
          { Key = "Bind"
            Type = TextProperty
            Default = ""
            Description = "Nombre del valor que reemplaza al texto."
            Supports = kinds [ Text; TextBlock; Button; TextInput ] }
          { Key = "Action"
            Type = TextProperty
            Default = ""
            Description = "Identificador de acción al hacer click."
            Supports = kinds [ Button ] }
          { Key = "Slot"
            Type = TextProperty
            Default = "content"
            Description = "Nombre del slot que provee el contenido."
            Supports =
              fun kind ->
                  match kind with
                  | Custom _ -> true
                  | _ -> false } ]

    let tryFind key =
        properties |> List.tryFind (fun property -> property.Key = key)

    let propertyKeys = properties |> List.map (fun property -> property.Key)

    let defaultValue key =
        tryFind key
        |> Option.map (fun property -> property.Default)
        |> Option.defaultValue ""

    let supports kind key =
        tryFind key |> Option.exists (fun property -> property.Supports kind)

    let controls =
        let create kind label container =
            { Kind = kind
              Label = label
              Container = container
              Properties =
                properties
                |> List.filter (fun property -> property.Supports kind)
                |> List.map (fun property -> property.Key) }

        [ create Box "Contenedor" true
          create ScrollContainer "Scroll" true
          create Text "Texto" false
          create Button "Botón" false
          create TextInput "Entrada" false
          create Checkbox "Casilla" false
          create RadioButton "Radio" false
          create Slider "Slider" false
          create ComboBox "Combo" false
          create (Custom "slot") "Slot" false ]

    let private parseNumber (key: string) (minimum: float32 option) (maximum: float32 option) (value: string) =
        match Single.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture) with
        | true, number when Single.IsFinite number ->
            let belowMinimum = minimum |> Option.exists (fun limit -> number < limit)
            let aboveMaximum = maximum |> Option.exists (fun limit -> number > limit)

            if belowMinimum || aboveMaximum then
                let bounds =
                    match minimum, maximum with
                    | Some minValue, Some maxValue -> sprintf " entre %g y %g" minValue maxValue
                    | Some minValue, None -> sprintf " mayor o igual a %g" minValue
                    | None, Some maxValue -> sprintf " menor o igual a %g" maxValue
                    | None, None -> ""

                Error(sprintf "%s requiere un número%s." key bounds)
            else
                Ok(NumberValue number)
        | _ -> Error(sprintf "%s requiere un número finito." key)

    let parse key value =
        match tryFind key with
        | None -> Error(sprintf "Propiedad desconocida: %s." key)
        | Some property ->
            match property.Type with
            | NumberProperty(minimum, maximum) when isToken value -> Ok(TokenValue value)
            | NumberProperty(minimum, maximum) -> parseNumber key minimum maximum value
            | BooleanProperty ->
                match value with
                | "true" -> Ok(BooleanValue true)
                | "false" -> Ok(BooleanValue false)
                | _ -> Error(sprintf "%s requiere true o false." key)
            | ColorProperty when isToken value -> Ok(TokenValue value)
            | ColorProperty ->
                if
                    not (isNull value)
                    && value.Length = 7
                    && value.[0] = '#'
                    && (value.Substring(1) |> Seq.forall Uri.IsHexDigit)
                then
                    Ok(ColorValue value)
                else
                    Error(sprintf "%s requiere un color #RRGGBB o un token $nombre." key)
            | EnumProperty values when values |> List.contains value -> Ok(TextValue value)
            | EnumProperty values -> Error(sprintf "%s requiere uno de: %s." key (String.concat ", " values))
            | TextProperty when isNull value -> Error(sprintf "%s no puede ser null." key)
            | TextProperty -> Ok(TextValue value)

    let private propertyJson property =
        let value = JsonObject()

        match property.Type with
        | NumberProperty(minimum, maximum) ->
            value.["type"] <- JsonValue.Create "number"

            match minimum with
            | Some(number: float32) -> value.["min"] <- JsonValue.Create number
            | None -> ()

            match maximum with
            | Some(number: float32) -> value.["max"] <- JsonValue.Create number
            | None -> ()
        | BooleanProperty -> value.["type"] <- JsonValue.Create "boolean"
        | TextProperty -> value.["type"] <- JsonValue.Create "text"
        | ColorProperty ->
            value.["type"] <- JsonValue.Create "color"
            value.["format"] <- JsonValue.Create "#RRGGBB|$token"
        | EnumProperty values ->
            value.["type"] <- JsonValue.Create "enum"
            let array = JsonArray()
            values |> List.iter (fun item -> array.Add(JsonValue.Create item) |> ignore)
            value.["values"] <- array

        value.["default"] <- JsonValue.Create property.Default
        value.["description"] <- JsonValue.Create property.Description
        value

    let schemaJson (controlFilter: string option) =
        let selectedControls =
            match controlFilter with
            | Some name -> controls |> List.filter (fun control -> ControlKind.name control.Kind = name)
            | None -> controls

        let selectedKeys =
            selectedControls
            |> List.collect (fun control -> control.Properties)
            |> Set.ofList

        let root = JsonObject()
        root.["formatVersion"] <- JsonValue.Create(1: int)

        let controlArray = JsonArray()

        for control in selectedControls do
            let value = JsonObject()
            value.["kind"] <- JsonValue.Create(ControlKind.name control.Kind)
            value.["label"] <- JsonValue.Create control.Label
            value.["container"] <- JsonValue.Create control.Container
            let keys = JsonArray()

            control.Properties
            |> List.iter (fun key -> keys.Add(JsonValue.Create key) |> ignore)

            value.["properties"] <- keys
            controlArray.Add(value) |> ignore

        root.["controls"] <- controlArray

        let propertyObject = JsonObject()

        for property in properties do
            if controlFilter.IsNone || selectedKeys.Contains property.Key then
                propertyObject.[property.Key] <- propertyJson property

        root.["properties"] <- propertyObject

        let operations = JsonObject()

        let operation (required: string list) (optional: string list) =
            let value = JsonObject()
            let requiredArray = JsonArray()

            required
            |> List.iter (fun item -> requiredArray.Add(JsonValue.Create item) |> ignore)

            value.["required"] <- requiredArray

            match optional with
            | [] -> ()
            | items ->
                let optionalArray = JsonArray()

                items
                |> List.iter (fun item -> optionalArray.Add(JsonValue.Create item) |> ignore)

                value.["optional"] <- optionalArray

            value

        operations.["set"] <- operation [ "op"; "id"; "key"; "value" ] []
        operations.["clear"] <- operation [ "op"; "id"; "key" ] []
        operations.["rename"] <- operation [ "op"; "id"; "name" ] []
        operations.["remove"] <- operation [ "op"; "id" ] []
        operations.["move"] <- operation [ "op"; "id"; "parentId"; "index" ] []
        operations.["insert"] <- operation [ "op"; "parentId"; "index"; "id"; "name"; "kind" ] [ "properties" ]
        root.["operations"] <- operations

        root.ToJsonString(JsonSerializerOptions(WriteIndented = false))
