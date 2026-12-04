namespace Fenix.Designer

open System
open System.Text.Json

module DesignerCommands =
    let deserialize json =
        let readOperation (element: JsonElement) =
            let text (key: string) =
                let value = element.GetProperty(key).GetString()

                if isNull value then
                    raise (JsonException(sprintf "%s no puede ser null." key))

                value

            let index () = element.GetProperty("index").GetInt32()

            let requiredString (value: JsonElement) =
                if value.ValueKind <> JsonValueKind.String then
                    raise (JsonException "Se esperaba texto.")

                let text = value.GetString()

                if isNull text then
                    raise (JsonException "El texto no puede ser null.")

                text

            let properties () =
                match element.TryGetProperty "properties" with
                | false, _ -> []
                | true, value when value.ValueKind = JsonValueKind.Object ->
                    value.EnumerateObject()
                    |> Seq.fold
                        (fun result property ->
                            if result |> List.exists (fun (key, _) -> key = property.Name) then
                                raise (JsonException(sprintf "Propiedad duplicada: %s." property.Name))

                            result @ [ property.Name, requiredString property.Value ])
                        []
                | true, _ -> raise (JsonException "properties debe ser un objeto.")

            match text "op" with
            | "set" -> Ok(SetProperty(text "id", text "key", text "value"))
            | "clear" -> Ok(ClearProperty(text "id", text "key"))
            | "rename" -> Ok(RenameNode(text "id", text "name"))
            | "remove" -> Ok(RemoveNode(text "id"))
            | "move" -> Ok(MoveNode(text "id", text "parentId", index ()))
            | "insert" ->
                ControlKind.parseName (text "kind")
                |> Result.map (fun kind ->
                    let defaults = DesignerNode.createDefault (text "id") (text "name") kind

                    let node =
                        properties ()
                        |> List.fold
                            (fun (node: DesignerNode) (key, value) ->
                                { node with
                                    Properties = Map.add key value node.Properties })
                            defaults

                    InsertNode(text "parentId", index (), node))
            | op -> Error(sprintf "Operacion desconocida: %s." op)

        try
            use document = JsonDocument.Parse(json: string)

            document.RootElement.EnumerateArray()
            |> Seq.fold
                (fun result element ->
                    result
                    |> Result.bind (fun operations ->
                        readOperation element |> Result.map (fun operation -> operation :: operations)))
                (Ok [])
            |> Result.map List.rev
        with
        | :? JsonException as ex -> Error ex.Message
        | :? Collections.Generic.KeyNotFoundException as ex -> Error ex.Message
        | :? InvalidOperationException as ex -> Error ex.Message
        | :? FormatException as ex -> Error ex.Message
        | :? ArgumentException as ex -> Error ex.Message
