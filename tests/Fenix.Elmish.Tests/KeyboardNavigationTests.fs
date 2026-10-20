module Fenix.Elmish.Tests.KeyboardNavigationTests

open Expecto
open Fenix.Dsl
open Fenix.Elmish

let private makeButton key onClick onFocus =
    { Element.Default with
        Kind = Button
        Key = Some key
        OnClick = Some onClick
        OnFocus = Some onFocus }

let tests =
    testList
        "KeyboardNavigation"
        [ test "collectFocusable returns elements with OnFocus" {
              let calls = ResizeArray<string>()
              let btn1 = makeButton "btn1" (fun () -> ()) (fun () -> calls.Add("focus1"))
              let btn2 = makeButton "btn2" (fun () -> ()) (fun () -> calls.Add("focus2"))
              let btn3 = makeButton "btn3" (fun () -> ()) (fun () -> calls.Add("focus3"))

              let tree =
                  { Element.Default with
                      Children = [ btn1; btn2; btn3 ] }

              let focusable = KeyboardNavigation.collectFocusable tree
              Expect.hasLength focusable 3 "Should find 3 focusable elements"
              Expect.equal focusable.[0].Key (Some "btn1") "First should be btn1"
              Expect.equal focusable.[1].Key (Some "btn2") "Second should be btn2"
              Expect.equal focusable.[2].Key (Some "btn3") "Third should be btn3"
          }

          test "collectFocusable skips non-focusable elements" {
              let btn = makeButton "btn1" (fun () -> ()) (fun () -> ())
              let box = { Element.Default with Kind = Box }

              let tree =
                  { Element.Default with
                      Children = [ box; btn ] }

              let focusable = KeyboardNavigation.collectFocusable tree
              Expect.hasLength focusable 1 "Should find 1 focusable element"
              Expect.equal focusable.[0].Key (Some "btn1") "Should be btn1"
          }

          test "findNextFocusable cycles forward from first" {
              let btn1 = makeButton "btn1" (fun () -> ()) (fun () -> ())
              let btn2 = makeButton "btn2" (fun () -> ()) (fun () -> ())
              let btn3 = makeButton "btn3" (fun () -> ()) (fun () -> ())
              let focusable = [ btn1; btn2; btn3 ]
              let result = KeyboardNavigation.findNextFocusable focusable None true
              Expect.isSome result "Should return Some"
              Expect.equal result.Value.Key (Some "btn1") "Should start at first"
          }

          test "findNextFocusable cycles forward from middle" {
              let btn1 = makeButton "btn1" (fun () -> ()) (fun () -> ())
              let btn2 = makeButton "btn2" (fun () -> ()) (fun () -> ())
              let btn3 = makeButton "btn3" (fun () -> ()) (fun () -> ())
              let focusable = [ btn1; btn2; btn3 ]
              let result = KeyboardNavigation.findNextFocusable focusable (Some "btn1") true
              Expect.isSome result "Should return Some"
              Expect.equal result.Value.Key (Some "btn2") "Should move to second"
          }

          test "findNextFocusable wraps around at end" {
              let btn1 = makeButton "btn1" (fun () -> ()) (fun () -> ())
              let btn2 = makeButton "btn2" (fun () -> ()) (fun () -> ())
              let btn3 = makeButton "btn3" (fun () -> ()) (fun () -> ())
              let focusable = [ btn1; btn2; btn3 ]
              let result = KeyboardNavigation.findNextFocusable focusable (Some "btn3") true
              Expect.isSome result "Should return Some"
              Expect.equal result.Value.Key (Some "btn1") "Should wrap to first"
          }

          test "findNextFocusable cycles backward" {
              let btn1 = makeButton "btn1" (fun () -> ()) (fun () -> ())
              let btn2 = makeButton "btn2" (fun () -> ()) (fun () -> ())
              let btn3 = makeButton "btn3" (fun () -> ()) (fun () -> ())
              let focusable = [ btn1; btn2; btn3 ]
              let result = KeyboardNavigation.findNextFocusable focusable (Some "btn1") false
              Expect.isSome result "Should return Some"
              Expect.equal result.Value.Key (Some "btn3") "Should wrap to last"
          }

          test "findNextFocusable backward from middle" {
              let btn1 = makeButton "btn1" (fun () -> ()) (fun () -> ())
              let btn2 = makeButton "btn2" (fun () -> ()) (fun () -> ())
              let btn3 = makeButton "btn3" (fun () -> ()) (fun () -> ())
              let focusable = [ btn1; btn2; btn3 ]
              let result = KeyboardNavigation.findNextFocusable focusable (Some "btn3") false
              Expect.isSome result "Should return Some"
              Expect.equal result.Value.Key (Some "btn2") "Should move to second"
          }

          test "findNextFocusable returns None for empty list" {
              let result = KeyboardNavigation.findNextFocusable [] None true
              Expect.isNone result "Should return None for empty list"
          }

          test "Tab activates OnClick of focused element" {
              let mutable activated = None
              let btn = makeButton "btn1" (fun () -> activated <- Some "btn1") (fun () -> ())

              let tree =
                  { Element.Default with
                      Children = [ btn ] }

              let focusable = KeyboardNavigation.collectFocusable tree
              let next = KeyboardNavigation.findNextFocusable focusable None true
              Expect.isSome next "Should have next"
              next.Value.OnClick |> Option.iter (fun f -> f ())
              Expect.equal activated (Some "btn1") "Should have activated btn1"
          }

          test "Full Tab cycle: focuses each button in order" {
              let mutable focused = []

              let btn1 =
                  makeButton "btn1" (fun () -> ()) (fun () -> focused <- focused @ [ "btn1" ])

              let btn2 =
                  makeButton "btn2" (fun () -> ()) (fun () -> focused <- focused @ [ "btn2" ])

              let btn3 =
                  makeButton "btn3" (fun () -> ()) (fun () -> focused <- focused @ [ "btn3" ])

              let tree =
                  { Element.Default with
                      Children = [ btn1; btn2; btn3 ] }

              let focusable = KeyboardNavigation.collectFocusable tree

              let mutable currentKey = None
              let next1 = KeyboardNavigation.findNextFocusable focusable currentKey true
              next1 |> Option.iter (fun el -> el.OnFocus |> Option.iter (fun f -> f ()))
              currentKey <- next1.Value.Key

              let next2 = KeyboardNavigation.findNextFocusable focusable currentKey true
              next2 |> Option.iter (fun el -> el.OnFocus |> Option.iter (fun f -> f ()))
              currentKey <- next2.Value.Key

              let next3 = KeyboardNavigation.findNextFocusable focusable currentKey true
              next3 |> Option.iter (fun el -> el.OnFocus |> Option.iter (fun f -> f ()))

              Expect.equal focused [ "btn1"; "btn2"; "btn3" ] "Should focus all three in order"
          }

          test "collectFocusable skips disabled elements" {
              let btn1 = makeButton "btn1" (fun () -> ()) (fun () -> ())
              let btn3 = makeButton "btn3" (fun () -> ()) (fun () -> ())

              let disabled =
                  { makeButton "btn2" (fun () -> ()) (fun () -> ()) with
                      Extra = Map.ofList [ "controls.isEnabled", box false ] }

              let tree =
                  { Element.Default with
                      Children = [ btn1; disabled; btn3 ] }

              let focusable = KeyboardNavigation.collectFocusable tree
              Expect.hasLength focusable 2 "Should skip the disabled element"
              Expect.equal focusable.[0].Key (Some "btn1") "First should be btn1"
              Expect.equal focusable.[1].Key (Some "btn3") "Second should be btn3"
          }

          test "collectFocusable keeps elements explicitly enabled" {
              let enabled =
                  { makeButton "btn1" (fun () -> ()) (fun () -> ()) with
                      Extra = Map.ofList [ "controls.isEnabled", box true ] }

              let tree =
                  { Element.Default with
                      Children = [ enabled ] }

              let focusable = KeyboardNavigation.collectFocusable tree
              Expect.hasLength focusable 1 "Should keep the enabled element"
              Expect.equal focusable.[0].Key (Some "btn1") "Should be btn1"
          }

          test "findNextFocusable wraps forward while skipping disabled elements" {
              let btn1 = makeButton "btn1" (fun () -> ()) (fun () -> ())
              let btn3 = makeButton "btn3" (fun () -> ()) (fun () -> ())

              let disabled =
                  { makeButton "btn2" (fun () -> ()) (fun () -> ()) with
                      Extra = Map.ofList [ "controls.isEnabled", box false ] }

              let tree =
                  { Element.Default with
                      Children = [ btn1; disabled; btn3 ] }

              let focusable = KeyboardNavigation.collectFocusable tree
              let result = KeyboardNavigation.findNextFocusable focusable (Some "btn3") true
              Expect.equal result.Value.Key (Some "btn1") "Should wrap to the first enabled element"
          }

          test "findNextFocusable wraps backward while skipping disabled elements" {
              let btn1 = makeButton "btn1" (fun () -> ()) (fun () -> ())
              let btn3 = makeButton "btn3" (fun () -> ()) (fun () -> ())

              let disabled =
                  { makeButton "btn2" (fun () -> ()) (fun () -> ()) with
                      Extra = Map.ofList [ "controls.isEnabled", box false ] }

              let tree =
                  { Element.Default with
                      Children = [ btn1; disabled; btn3 ] }

              let focusable = KeyboardNavigation.collectFocusable tree
              let result = KeyboardNavigation.findNextFocusable focusable (Some "btn1") false
              Expect.equal result.Value.Key (Some "btn3") "Should wrap to the last enabled element"
          }

          test "findNextFocusable wraps a single focusable element" {
              let btn = makeButton "btn1" (fun () -> ()) (fun () -> ())
              let focusable = [ btn ]
              let forward = KeyboardNavigation.findNextFocusable focusable (Some "btn1") true
              let backward = KeyboardNavigation.findNextFocusable focusable (Some "btn1") false
              Expect.equal forward.Value.Key (Some "btn1") "Forward should stay on the only element"
              Expect.equal backward.Value.Key (Some "btn1") "Backward should stay on the only element"
          } ]
