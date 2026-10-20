module Fenix.Elmish.Tests.FocusTests

open Expecto
open Fenix.Dsl
open Fenix.Elmish

let private element key onFocus onBlur : Element =
    { Element.Default with
        Key = key
        OnFocus = Some onFocus
        OnBlur = Some onBlur }

let tests =
    testList
        "Focus"
        [ test "focus enters the target and stores the key" {
              let mutable enters = 0

              let target = element (Some "a") (fun () -> enters <- enters + 1) ignore

              let state, actions = Focus.focus (fun _ -> None) target Focus.initial
              List.iter Focus.apply actions

              Expect.equal state.FocusedKey (Some "a") "State owns the focused key"
              Expect.equal enters 1 "Target enters once"
          }
          test "focusing the same key is a no-op" {
              let mutable enters = 0

              let target = element (Some "a") (fun () -> enters <- enters + 1) ignore

              let state, actions = Focus.focus (fun _ -> None) target Focus.initial
              List.iter Focus.apply actions
              let nextState, nextActions = Focus.focus (fun _ -> None) target state
              List.iter Focus.apply nextActions

              Expect.equal nextState state "State is unchanged"
              Expect.isEmpty nextActions "No callbacks are repeated"
              Expect.equal enters 1 "Target enters once"
          }
          test "moving focus blurs the previous element before entering the next" {
              let calls = ResizeArray<string>()

              let first =
                  element (Some "a") (fun () -> calls.Add "focus a") (fun () -> calls.Add "blur a")

              let second =
                  element (Some "b") (fun () -> calls.Add "focus b") (fun () -> calls.Add "blur b")

              let find key = if key = "a" then Some first else None

              let state, actions = Focus.focus find first Focus.initial
              List.iter Focus.apply actions
              let nextState, nextActions = Focus.focus find second state
              List.iter Focus.apply nextActions

              Expect.equal nextState.FocusedKey (Some "b") "State moves to the next key"

              Expect.sequenceEqual calls [ "focus a"; "blur a"; "focus b" ] "Blur precedes focus"
          }
          test "blur clears the state and fires once" {
              let mutable leaves = 0

              let target = element (Some "a") ignore (fun () -> leaves <- leaves + 1)

              let state, actions = Focus.focus (fun _ -> None) target Focus.initial
              List.iter Focus.apply actions
              let nextState, nextActions = Focus.blur (fun _ -> Some target) state
              List.iter Focus.apply nextActions
              let finalState, finalActions = Focus.blur (fun _ -> Some target) nextState
              List.iter Focus.apply finalActions

              Expect.equal nextState.FocusedKey None "State is cleared"
              Expect.equal finalState nextState "Second blur is a no-op"
              Expect.isEmpty finalActions "Second blur fires nothing"
              Expect.equal leaves 1 "Blur fires once"
          }
          test "blurring an element missing from the tree still clears the key" {
              let target = element (Some "a") ignore ignore
              let state, actions = Focus.focus (fun _ -> None) target Focus.initial
              List.iter Focus.apply actions

              let nextState, nextActions = Focus.blur (fun _ -> None) state

              Expect.equal nextState.FocusedKey None "State is cleared"
              Expect.isEmpty nextActions "Missing element has no callback to run"
          }
          test "blur without focus is a no-op" {
              let state, actions = Focus.blur (fun _ -> failtest "must not search") Focus.initial
              Expect.equal state Focus.initial "State is unchanged"
              Expect.isEmpty actions "No callbacks"
          }
          test "keyless targets are entered on every focus call" {
              let mutable enters = 0
              let target = element None (fun () -> enters <- enters + 1) ignore

              let state, actions = Focus.focus (fun _ -> None) target Focus.initial
              List.iter Focus.apply actions
              let nextState, nextActions = Focus.focus (fun _ -> None) target state
              List.iter Focus.apply nextActions

              Expect.equal state.FocusedKey None "Keyless focus cannot be tracked"
              Expect.equal nextState.FocusedKey None "State stays keyless"
              Expect.equal enters 2 "Every request enters the keyless target"
          } ]
