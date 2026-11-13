namespace Fenix.Designer

open System
open System.Globalization
open System.Text
open System.Text.Json
open Fenix.Dsl

type DesignerNodeDto =
    { Id: string
      Name: string
      Kind: string
      Properties: Map<string, string>
      Children: DesignerNodeDto list }

type DesignerDocumentDto =
    { FormatVersion: int
      Root: DesignerNodeDto }

module DesignerSerializer =
    let private options =
        JsonSerializerOptions(WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase)

    let rec private toDto (node: DesignerNode) : DesignerNodeDto =
        { Id = node.Id
          Name = node.Name
          Kind = ControlKind.name node.Kind
          Properties = node.Properties
          Children = List.map toDto node.Children }

    let serialize root =
        DesignerDocument.validate root
        |> Result.map (fun () -> JsonSerializer.Serialize({ FormatVersion = 1; Root = toDto root }, options))

    let deserialize json =
        let rec readNode (element: JsonElement) : DesignerNode =
            let requiredString (value: JsonElement) =
                if value.ValueKind <> JsonValueKind.String then
                    raise (JsonException "Se esperaba texto.")

                let text = value.GetString()

                if isNull text then
                    raise (JsonException "El texto no puede ser null.")

                text

            let kindName = element.GetProperty("kind") |> requiredString

            let kind =
                match ControlKind.parseName kindName with
                | Ok kind -> kind
                | Error message -> raise (JsonException message)

            let properties =
                element.GetProperty("properties").EnumerateObject()
                |> Seq.map (fun property -> property.Name, requiredString property.Value)
                |> Seq.fold
                    (fun properties (name, value) ->
                        if Map.containsKey name properties then
                            raise (JsonException(sprintf "Propiedad duplicada: %s." name))

                        Map.add name value properties)
                    Map.empty

            { Id = element.GetProperty("id") |> requiredString
              Name = element.GetProperty("name") |> requiredString
              Kind = kind
              Properties = properties
              Children =
                element.GetProperty("children").EnumerateArray()
                |> Seq.map readNode
                |> Seq.toList }

        try
            use document = JsonDocument.Parse(json: string)
            let envelope = document.RootElement
            let version = envelope.GetProperty("formatVersion").GetInt32()

            if version <> 1 then
                Error(sprintf "Version de documento no soportada: %d." version)
            else
                let root = readNode (envelope.GetProperty("root"))
                DesignerDocument.validate root |> Result.map (fun () -> root)
        with
        | :? JsonException as ex -> Error ex.Message
        | :? Collections.Generic.KeyNotFoundException as ex -> Error ex.Message
        | :? InvalidOperationException as ex -> Error ex.Message
        | :? FormatException as ex -> Error ex.Message
        | :? ArgumentException as ex -> Error ex.Message

    let load path =
        try
            System.IO.File.ReadAllText(path: string) |> deserialize
        with ex ->
            Error ex.Message

module CodeGenerator =
    let private literal (value: string) =
        let result = StringBuilder("\"")

        for character in value do
            match character with
            | '"' -> result.Append("\\\"") |> ignore
            | '\\' -> result.Append("\\\\") |> ignore
            | '\n' -> result.Append("\\n") |> ignore
            | '\r' -> result.Append("\\r") |> ignore
            | '\t' -> result.Append("\\t") |> ignore
            | c when Char.IsControl c -> result.Append(sprintf "\\u%04x" (int c)) |> ignore
            | c -> result.Append(c) |> ignore

        result.Append('"').ToString()

    let private number (value: string) =
        DesignTokens.fsharpNumber Theme.Default value

    let private color (value: string) =
        DesignTokens.fsharpColor Theme.Default value

    let private supported kind =
        match kind with
        | Box
        | Text
        | Button
        | TextInput
        | Checkbox
        | RadioButton
        | Slider
        | ComboBox
        | ScrollContainer -> true
        | _ -> false

    let rec private allNodes (node: DesignerNode) =
        node :: (node.Children |> List.collect allNodes)

    let private runtimeOnlyProperty (node: DesignerNode) =
        [ "Bind"; "Action" ]
        |> List.tryFind (fun key -> Map.containsKey key node.Properties)

    let canGenerate root =
        DesignerDocument.validate root
        |> Result.bind (fun () ->
            let nodes = allNodes root

            match nodes |> List.tryFind (fun node -> not (supported node.Kind)) with
            | Some node ->
                Error(sprintf "Exportacion no implementada para %s (%s)." node.Id (ControlKind.name node.Kind))
            | None ->
                match
                    nodes
                    |> List.tryPick (fun node -> runtimeOnlyProperty node |> Option.map (fun key -> node, key))
                with
                | Some(node, key) ->
                    Error(
                        sprintf
                            "La propiedad %s de %s requiere el runtime de diseno y no se puede exportar como vista estatica."
                            key
                            node.Id
                    )
                | None -> Ok())

    let private justify value =
        match value with
        | "center" -> "Justify.Center"
        | "end" -> "Justify.End"
        | "spaceBetween" -> "Justify.SpaceBetween"
        | _ -> "Justify.Start"

    let private align value =
        match value with
        | "center" -> "Align.Center"
        | "end" -> "Align.End"
        | "stretch" -> "Align.Stretch"
        | _ -> "Align.Start"

    let private textAlign value =
        match value with
        | "center" -> "TextAlign.Center"
        | "right" -> "TextAlign.Right"
        | _ -> "TextAlign.Left"

    let private formatProps properties =
        let style =
            if
                Map.containsKey "FontSize" properties
                || Map.containsKey "Color" properties
                || Map.containsKey "Bold" properties
            then
                let size =
                    Map.tryFind "FontSize" properties
                    |> Option.map number
                    |> Option.defaultValue "theme.Text.Primary.Size"

                let color =
                    Map.tryFind "Color" properties
                    |> Option.map color
                    |> Option.defaultValue "theme.Text.Primary.Color"

                let bold =
                    Map.tryFind "Bold" properties
                    |> Option.map (fun value -> value = "true")
                    |> Option.defaultValue false

                [ sprintf
                      "textStyle (toTextStyle { theme.Text.Primary with Size = %s; Color = %s; Bold = %b })"
                      size
                      color
                      bold ]
            else
                []

        let layout =
            properties
            |> Map.toList
            |> List.choose (fun (key, value) ->
                match key with
                | "Width" -> Some("width " + number value)
                | "Height" -> Some("height " + number value)
                | "MinWidth" -> Some("minWidth " + number value)
                | "MinHeight" -> Some("minHeight " + number value)
                | "Gap" -> Some("gap " + number value)
                | "Padding" -> Some("padding " + number value)
                | "Grow" -> Some("grow " + number value)
                | "Shrink" -> Some("shrink " + number value)
                | "WidthFill" when value = "true" -> Some "widthFill"
                | "HeightFill" when value = "true" -> Some "heightFill"
                | "Justify" -> Some("justify " + justify value)
                | "Align" -> Some("align " + align value)
                | "BgColor" -> Some(sprintf "background { Color = %s }" (color value))
                | "GradientFrom" -> None
                | "GradientTo" -> None
                | "Radius" -> Some("cornerRadius " + number value)
                | "BorderColor" ->
                    let width =
                        Map.tryFind "BorderWidth" properties
                        |> Option.map number
                        |> Option.defaultValue "1f"

                    Some(sprintf "border { Width = %s; Color = %s }" width (color value))
                | "ShadowColor" ->
                    let offsetX =
                        Map.tryFind "ShadowOffsetX" properties
                        |> Option.map number
                        |> Option.defaultValue "0f"

                    let offsetY =
                        Map.tryFind "ShadowOffsetY" properties
                        |> Option.map number
                        |> Option.defaultValue "2f"

                    let blur =
                        Map.tryFind "ShadowBlur" properties
                        |> Option.map number
                        |> Option.defaultValue "6f"

                    Some(sprintf "shadow (Shadow.Drop(%s, %s, %s, %s))" offsetX offsetY blur (color value))
                | "TextAlign" -> Some("textAlign " + textAlign value)
                | "Wrap" -> Some(sprintf "textWrap %b" (value = "true"))
                | _ -> None)

        let gradient =
            match Map.tryFind "GradientFrom" properties, Map.tryFind "GradientTo" properties with
            | Some fromColor, Some toColor ->
                [ sprintf "gradient (LinearGradient.Vertical(%s, %s))" (color fromColor) (color toColor) ]
            | _ -> []

        layout @ style @ gradient |> String.concat "; "

    let rec private generateNode indent (node: DesignerNode) =
        let prefix = String(' ', indent * 4)

        let property key fallback =
            Map.tryFind key node.Properties |> Option.defaultValue fallback

        let props = formatProps node.Properties

        let props =
            sprintf "[ key %s%s ]" (literal node.Id) (if props = "" then "" else "; " + props)

        let id = literal node.Id
        let label = property "Text" node.Name |> literal

        let body =
            match node.Kind with
            | Box
            | ScrollContainer ->
                let builder =
                    if node.Kind = Box then
                        if
                            Map.tryFind "Direction" node.Properties
                            |> Option.exists (fun value -> value = "row")
                        then
                            "hstack"
                        else
                            "vstack"
                    else
                        "ScrollContainer.create theme"

                let children =
                    node.Children |> List.map (generateNode (indent + 1)) |> String.concat "\n"

                sprintf "%s %s [\n%s\n%s]" builder props children prefix
            | Text -> sprintf "text %s %s" label props
            | Button -> sprintf "button %s (%s @ [ onClick (fun () -> dispatch (ButtonClicked %s)) ])" label props id
            | TextInput ->
                sprintf
                    "TextInput.create theme model.Texts.[%s] %s %s (fun value -> dispatch (TextChanged (%s, value)))"
                    id
                    (property "Placeholder" "" |> literal)
                    props
                    id
            | Checkbox ->
                sprintf
                    "Checkbox.create theme model.Flags.[%s] %s %s (fun value -> dispatch (FlagChanged (%s, value)))"
                    id
                    label
                    props
                    id
            | RadioButton ->
                sprintf
                    "RadioButton.create theme model.Flags.[%s] %s %s (fun value -> dispatch (FlagChanged (%s, value)))"
                    id
                    label
                    props
                    id
            | Slider ->
                sprintf
                    "Slider.create theme model.Numbers.[%s] 0f 100f %s (fun value -> dispatch (NumberChanged (%s, value)))"
                    id
                    props
                    id
            | ComboBox ->
                sprintf
                    "ComboBox.create theme [ \"Opcion 1\"; \"Opcion 2\"; \"Opcion 3\" ] model.Selections.[%s] %s (fun value -> dispatch (SelectionChanged (%s, value)))"
                    id
                    props
                    id
            | _ -> invalidOp "El documento debe validarse antes de generar codigo."

        prefix + body

    let generateViewModule moduleName root =
        canGenerate root
        |> Result.bind (fun () ->
            let nodes = allNodes root

            if
                String.IsNullOrWhiteSpace moduleName
                || not (Char.IsLetter moduleName.[0])
                || (moduleName |> Seq.exists (fun c -> not (Char.IsLetterOrDigit c)))
            then
                Error "El nombre del modulo debe contener solo letras y numeros y comenzar con una letra."
            else
                let entries choose =
                    nodes |> List.choose choose |> String.concat "; " |> sprintf "Map.ofList [ %s ]"

                let property (node: DesignerNode) key fallback =
                    Map.tryFind key node.Properties |> Option.defaultValue fallback

                let texts =
                    entries (fun node ->
                        if node.Kind = TextInput then
                            Some(sprintf "%s, %s" (literal node.Id) (property node "Text" "" |> literal))
                        else
                            None)

                let flags =
                    entries (fun node ->
                        match node.Kind with
                        | Checkbox -> Some(sprintf "%s, %s" (literal node.Id) (property node "Checked" "false"))
                        | RadioButton -> Some(sprintf "%s, %s" (literal node.Id) (property node "Selected" "false"))
                        | _ -> None)

                let numbers =
                    entries (fun node ->
                        if node.Kind = Slider then
                            Some(sprintf "%s, %s" (literal node.Id) (property node "Value" "50" |> number))
                        else
                            None)

                let selections =
                    entries (fun node ->
                        if node.Kind = ComboBox then
                            Some(sprintf "%s, 0" (literal node.Id))
                        else
                            None)

                Ok(
                    String.concat
                        "\n"
                        [ "module ``" + moduleName + "``"
                          ""
                          "open Fenix.Core"
                          "open Fenix.Dsl"
                          "open Fenix.Dsl.Leaves"
                          "open Fenix.Dsl.Props"
                          "open Fenix.Controls"
                          ""
                          "type Model = { Texts: Map<string, string>; Flags: Map<string, bool>; Numbers: Map<string, float32>; Selections: Map<string, int> }"
                          "type Msg = ButtonClicked of string | TextChanged of string * string | FlagChanged of string * bool | NumberChanged of string * float32 | SelectionChanged of string * int"
                          ""
                          sprintf
                              "let initial = { Texts = %s; Flags = %s; Numbers = %s; Selections = %s }"
                              texts
                              flags
                              numbers
                              selections
                          ""
                          "let update msg model ="
                          "    match msg with"
                          "    | ButtonClicked _ -> model"
                          "    | TextChanged (id, value) -> { model with Texts = Map.add id value model.Texts }"
                          "    | FlagChanged (id, value) -> { model with Flags = Map.add id value model.Flags }"
                          "    | NumberChanged (id, value) -> { model with Numbers = Map.add id value model.Numbers }"
                          "    | SelectionChanged (id, value) -> { model with Selections = Map.add id value model.Selections }"
                          ""
                          "let view (model: Model) (dispatch: Msg -> unit) ="
                          "    let theme = Themes.dark"
                          generateNode 1 root
                          "" ]
                ))

    let applicationModule =
        String.concat
            "\n"
            [ "module MainForm"
              ""
              "open Fenix.Core"
              "open Fenix.Dsl"
              "open Fenix.Platform"
              "open Fenix.Platform.Sdl"
              "open Fenix.Presentation.WebGPU.Sdl"
              "open Fenix.Elmish"
              ""
              "let init () = MainFormView.initial, Cmd.none"
              "let update msg model = MainFormView.update msg model, Cmd.none"
              "let view model dispatch = MainFormView.view model dispatch"
              ""
              "[<EntryPoint>]"
              "let main _ ="
              "    let program = Program.mkProgram init update view"
              "    use application = new SdlApplicationHost()"
              "    let host = (application :> IApplicationHost).CreateWindow(\"Fenix App\", { Width = 800f; Height = 600f })"
              "    use presenter = new WebGpuSdlPresenter(host, None)"
              "    Render.run host presenter Themes.dark.Background Themes.dark (fun _ -> None) view program"
              "    0"
              "" ]
