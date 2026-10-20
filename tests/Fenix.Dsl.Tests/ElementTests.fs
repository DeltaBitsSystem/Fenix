module Fenix.Dsl.Tests.ElementTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

let tests =
    testList
        "Element"
        [ test "Element.Default has expected values" {
              let d = Element.Default
              Expect.equal d.Kind Box "Kind should be Box"
              Expect.equal d.Text None "Text should be None"
              Expect.equal d.Key None "Key should be None"
              Expect.isNone d.OnClick "OnClick should be None"
              Expect.isEmpty d.Children "Children should be empty"
          }
          test "composed props apply correctly" {
              let p1: Prop = fun e -> { e with Text = Some "hello" }
              let p2: Prop = fun e -> { e with Key = Some "k" }
              let result = (p1 >> p2) Element.Default
              Expect.equal result.Text (Some "hello") "Text should be set"
              Expect.equal result.Key (Some "k") "Key should be set"
          }
          test "printfn produces readable output" {
              let elem =
                  { Element.Default with
                      Kind = Text
                      Text = Some "hi" }

              let s = sprintf "%A" elem
              Expect.isFalse (s.Contains("<obj>")) "Should not contain <obj>"
              Expect.isTrue (s.Contains("Text")) "Should mention Text kind"
          } ]
