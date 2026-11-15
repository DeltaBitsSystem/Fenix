module Fenix.Designer.CatalogTests

open System.Text.Json
open Expecto
open Fenix.Dsl
open Fenix.Designer

let private unwrap =
    function
    | Ok value -> value
    | Error message -> failtest message

[<Tests>]
let tests =
    testList
        "Design catalog"
        [ testCase "every offered property has a valid default and a supported control"
          <| fun () ->
              for property in DesignCatalog.properties do
                  Expect.isOk
                      (DesignCatalog.parse property.Key property.Default)
                      (sprintf "Default for %s is valid" property.Key)

                  Expect.isTrue
                      (DesignCatalog.controls
                       |> List.exists (fun control -> control.Properties |> List.contains property.Key))
                      (sprintf "%s belongs to at least one control" property.Key)

          testCase "the schema exposes controls, properties and operations"
          <| fun () ->
              use document = JsonDocument.Parse(DesignCatalog.schemaJson None)
              let root = document.RootElement
              Expect.equal (root.GetProperty("formatVersion").GetInt32()) 1 "Schema version is stable"

              let controls =
                  root.GetProperty("controls").EnumerateArray()
                  |> Seq.map (fun item -> item.GetProperty("kind").GetString())
                  |> Set.ofSeq

              Expect.isTrue (controls.Contains "Button") "Button is documented"
              Expect.isTrue (controls.Contains "Custom(slot)") "Slots are documented"
              Expect.isTrue (root.GetProperty("properties").TryGetProperty "Direction" |> fst) "Direction is typed"
              Expect.isTrue (root.GetProperty("operations").TryGetProperty "set" |> fst) "Set is typed"
              Expect.isTrue (root.GetProperty("operations").TryGetProperty "insert" |> fst) "Insert is typed"

          testCase "control filtering keeps the schema small"
          <| fun () ->
              use document = JsonDocument.Parse(DesignCatalog.schemaJson (Some "Button"))
              let root = document.RootElement
              let controls = root.GetProperty("controls").EnumerateArray() |> Seq.toList
              Expect.hasLength controls 1 "Only the requested control remains"
              Expect.equal (controls.Head.GetProperty("kind").GetString()) "Button" "The filter is exact"
              Expect.isTrue (root.GetProperty("properties").TryGetProperty "Action" |> fst) "Button properties remain"

              Expect.isFalse
                  (root.GetProperty("properties").TryGetProperty "Slot" |> fst)
                  "Unrelated properties are removed"

          testCase "insert accepts typed initial properties in one transaction"
          <| fun () ->
              let operations =
                  """[{"op":"insert","parentId":"root","index":0,"id":"action","name":"Action","kind":"Button","properties":{"Text":"Guardar","Action":"save","BgColor":"$accent"}}]"""

              let operations = unwrap (DesignerCommands.deserialize operations)

              let updated =
                  unwrap (DesignerDocument.transact operations DesignerState.initial.RootNode)

              let node = updated.Children.Head
              Expect.equal (node.Properties.["Text"]) "Guardar" "Text is set"
              Expect.equal (node.Properties.["Action"]) "save" "Action is set"
              Expect.equal (node.Properties.["BgColor"]) "$accent" "Color token is set"

          testCase "insert rejects invalid initial properties"
          <| fun () ->
              let operations =
                  """[{"op":"insert","parentId":"root","index":0,"id":"action","name":"Action","kind":"Button","properties":{"Color":"not-a-color"}}]"""

              let operations = unwrap (DesignerCommands.deserialize operations)

              Expect.isError
                  (DesignerDocument.transact operations DesignerState.initial.RootNode)
                  "The whole insert is rejected" ]
