module Fenix.Elmish.Tests.KeyboardAuditTests

open Expecto
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Elmish

let private resolve element =
    ControlState.resolve (ControlStateStore()) element

let tests =
    testList
        "KeyboardAudit"
        [ test "flags interactive nodes without a focus handler" {
              let unreachable =
                  { Element.Default with
                      Kind = Button
                      Text = Some "Mouse only"
                      OnClick = Some ignore }

              let tree = resolve (vstack [] [ unreachable; button "Fine" [ onClick ignore ] ])
              let findings = KeyboardAudit.audit tree
              Expect.equal (findings |> List.length) 1 "One finding"
              Expect.equal findings.Head.Id "n.0" "Path id"
              Expect.equal findings.Head.Role Role.Button "Role"
          }

          test "disabled and hidden nodes are not reported" {
              let disabled =
                  { Element.Default with
                      Kind = Button
                      Text = Some "Off"
                      OnClick = Some ignore }
                  |> enabled false

              let hidden =
                  { Element.Default with
                      Kind = Button
                      OnClick = Some ignore
                      Semantics = { Semantics.Default with Hidden = true } }

              Expect.isEmpty (KeyboardAudit.audit (resolve (vstack [] [ disabled; hidden ]))) "Exempt"
          } ]
