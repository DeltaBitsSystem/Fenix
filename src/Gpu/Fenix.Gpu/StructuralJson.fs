namespace Fenix.Gpu

open System
open System.Collections.Generic
open System.Text.Json.Nodes
open Microsoft.FSharp.Reflection
open FSharp.Reflection.FSharpReflectionExtensions

/// Writes F# records, unions, enums and arrays as JSON by their shape, and GPU objects as names given by the caller.
/// A field added to a spec is captured without touching this. Values at their default are left out and read back so.
module internal StructuralJson =
    let private isResource (kind: Type) =
        typeof<GpuResource>.IsAssignableFrom kind

    let private isOptional (kind: Type) =
        kind.IsGenericType
        && (let definition = kind.GetGenericTypeDefinition()
            definition = typedefof<_ option> || definition = typedefof<_ voption>)

    let private valueType (some: UnionCaseInfo) =
        let fields = some.GetFields()
        fields[0].PropertyType

    let private zero (kind: Type) =
        if kind.IsValueType then
            Activator.CreateInstance kind
        else
            null

    let private primitive (value: obj) : JsonNode =
        match value with
        | :? string as value -> JsonValue.Create value
        | :? bool as value -> JsonValue.Create value
        | :? byte as value -> JsonValue.Create value
        | :? uint16 as value -> JsonValue.Create value
        | :? int as value -> JsonValue.Create value
        | :? uint32 as value -> JsonValue.Create value
        | :? int64 as value -> JsonValue.Create value
        | :? uint64 as value -> JsonValue.Create value
        | :? float32 as value -> JsonValue.Create value
        | :? float as value -> JsonValue.Create value
        | other -> invalidOp $"A capture cannot hold a {other.GetType().Name}."

    let rec write (name: GpuResource -> string) (kind: Type) (value: obj) : JsonNode =
        let fields (properties: Reflection.PropertyInfo[]) (values: obj[]) (into: JsonObject) =
            for index in 0 .. properties.Length - 1 do
                let property = properties[index]

                if not (Object.Equals(values[index], zero property.PropertyType)) then
                    into[property.Name] <- write name property.PropertyType values[index]

        if isNull value then
            null
        elif isResource kind then
            JsonValue.Create(name (value :?> GpuResource))
        elif kind.IsEnum then
            JsonValue.Create(string value)
        elif kind.IsArray then
            let items = JsonArray()

            for item in value :?> Array do
                items.Add(write name (kind.GetElementType()) item)

            items
        elif isOptional kind then
            let case, values = FSharpValue.GetUnionFields(value, kind, true)

            if values.Length = 0 then
                null
            else
                write name (valueType case) values[0]
        elif FSharpType.IsRecord(kind, true) then
            let item = JsonObject()
            fields (FSharpType.GetRecordFields(kind, true)) (FSharpValue.GetRecordFields(value, true)) item
            item
        elif FSharpType.IsUnion(kind, true) then
            let case, values = FSharpValue.GetUnionFields(value, kind, true)

            if values.Length = 0 then
                JsonValue.Create case.Name
            else
                let item = JsonObject()
                item["case"] <- JsonValue.Create case.Name
                fields (case.GetFields()) values item
                item
        else
            primitive value

    let rec read (find: string -> GpuResource) (kind: Type) (node: JsonNode) : obj =
        let fields (properties: Reflection.PropertyInfo[]) =
            properties
            |> Array.map (fun property ->
                match node[property.Name] with
                | null when property.PropertyType = typeof<string> -> box ""
                | null when property.PropertyType.IsArray ->
                    Array.CreateInstance(property.PropertyType.GetElementType(), 0)
                | value -> read find property.PropertyType value)

        if isNull node then
            zero kind
        elif isResource kind then
            find (node.GetValue<string>())
        elif kind.IsEnum then
            Enum.Parse(kind, node.GetValue<string>())
        elif kind.IsArray then
            let element = kind.GetElementType()
            let items = node.AsArray()
            let result = Array.CreateInstance(element, items.Count)

            for index in 0 .. items.Count - 1 do
                result.SetValue(read find element items[index], index)

            result
        elif isOptional kind then
            let some =
                FSharpType.GetUnionCases(kind, true)
                |> Array.find (fun case -> case.GetFields().Length = 1)

            FSharpValue.MakeUnion(some, [| read find (valueType some) node |])
        elif FSharpType.IsRecord(kind, true) then
            FSharpValue.MakeRecord(kind, fields (FSharpType.GetRecordFields(kind, true)), true)
        elif FSharpType.IsUnion(kind, true) then
            let name =
                match node with
                | :? JsonObject -> node["case"].GetValue<string>()
                | _ -> node.GetValue<string>()

            let case =
                FSharpType.GetUnionCases(kind, true)
                |> Array.find (fun case -> case.Name = name)

            let values =
                if node :? JsonObject then
                    fields (case.GetFields())
                else
                    [||]

            FSharpValue.MakeUnion(case, values, true)
        else
            Text.Json.JsonSerializer.Deserialize(node, kind)
