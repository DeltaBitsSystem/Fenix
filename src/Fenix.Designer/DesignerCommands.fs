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

            match text "op" with
            | "set" -> Ok(SetProperty(text "id", text "key", text "value"))
            | "rename" -> Ok(RenameNode(text "id", text "name"))
            | "remove" -> Ok(RemoveNode(text "id"))
            | "move" -> Ok(MoveNode(text "id", text "parentId", index ()))
            | "insert" ->
                ControlKind.parseName (text "kind")
                |> Result.map (fun kind ->
                    InsertNode(text "parentId", index (), DesignerNode.createDefault (text "id") (text "name") kind))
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
