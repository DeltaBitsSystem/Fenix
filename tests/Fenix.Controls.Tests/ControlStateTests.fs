module Fenix.Controls.Tests.ControlStateTests

open Expecto
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let private theme = ExtendedTheme.Default

let private input (log: ResizeArray<string>) =
    TextInput.create theme "" "Search" [] (fun value -> log.Add value)

let private form (children: Element list) =
    { Element.Default with
        Children = children }

let private typeInto (element: Element) (value: string) = element.OnTextChanged.Value value

let tests =
    testList
        "ControlState"
        [ test "repeated placeholders in two forms get distinct keys and state" {
              let store = ControlStateStore()
              let logA = ResizeArray<string>()
              let logB = ResizeArray<string>()

              let tree =
                  form [ form [ input logA ]; form [ input logB ] ] |> ControlState.resolve store

              let first = tree.Children.[0].Children.[0]
              let second = tree.Children.[1].Children.[0]

              Expect.notEqual first.Key second.Key "Forms must not share a focus key"

              typeInto first "abc"
              typeInto second "x"

              Expect.equal (List.ofSeq logA) [ "abc" ] "First form keeps its own text"
              Expect.equal (List.ofSeq logB) [ "x" ] "Second form does not inherit the first text"
          }

          test "two runtimes with identical trees are isolated" {
              let build store log =
                  form [ input log ] |> ControlState.resolve store

              let logA = ResizeArray<string>()
              let logB = ResizeArray<string>()
              let first = (build (ControlStateStore()) logA).Children.[0]
              let second = (build (ControlStateStore()) logB).Children.[0]

              Expect.equal first.Key second.Key "Identical trees resolve to identical keys"

              typeInto first "abc"
              typeInto second "x"

              Expect.equal (List.ofSeq logB) [ "x" ] "Another window store is untouched"
          }

          test "explicit key wins and unkeyed controls fall back to the tree path" {
              let tree =
                  form [ TextInput.create theme "" "a" [ key "named" ] ignore; input (ResizeArray()) ]
                  |> ControlState.resolve (ControlStateStore())

              Expect.equal tree.Children.[0].Key (Some "named") "Explicit key is kept"
              Expect.equal tree.Children.[1].Key (Some "focus.1") "Path key is assigned"
          }

          test "unmount then remount starts clean" {
              let store = ControlStateStore()
              let log = ResizeArray<string>()

              let mounted = form [ input log ] |> ControlState.resolve store
              typeInto mounted.Children.[0] "abc"
              Expect.equal store.Count 1 "State exists while mounted"

              form [] |> ControlState.resolve store |> ignore
              Expect.equal store.Count 0 "Unmount sweeps the state"

              let remounted = form [ input log ] |> ControlState.resolve store
              log.Clear()
              typeInto remounted.Children.[0] "x"

              Expect.equal (List.ofSeq log) [ "x" ] "Remounted control starts empty"
          }

          test "store size stays bounded across many changing trees" {
              let store = ControlStateStore()

              for frame in 1..500 do
                  let count = frame % 5

                  let children =
                      [ for i in 0..count -> TextInput.create theme "" "p" [ key (sprintf "k%d.%d" frame i) ] ignore ]

                  let resolved = form children |> ControlState.resolve store
                  resolved.Children |> List.iter (fun child -> typeInto child "x")

                  Expect.equal store.Count (count + 1) "Only live controls are retained"

              form [] |> ControlState.resolve store |> ignore
              Expect.equal store.Count 0 "Empty tree leaves no state"
          } ]
