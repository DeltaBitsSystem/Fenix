module Fenix.Controls.Tests.ScrollContainerTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let theme = ExtendedTheme.Default

let tests =
    testList
        "ScrollContainer"
        [ test "ScrollContainer.create returns Element with Kind = ScrollContainer" {
              let elem = ScrollContainer.create theme [] []
              Expect.equal elem.Kind ScrollContainer "Kind should be ScrollContainer"
          }

          test "ScrollContainer.create stores scrollX in Extra" {
              let elem = ScrollContainer.create theme [] []

              let stored =
                  elem.Extra.TryFind("controls.scrollX") |> Option.map (fun v -> v :?> float32)

              Expect.equal stored (Some 0f) "scrollX should be 0"
          }

          test "ScrollContainer.create stores scrollY in Extra" {
              let elem = ScrollContainer.create theme [] []

              let stored =
                  elem.Extra.TryFind("controls.scrollY") |> Option.map (fun v -> v :?> float32)

              Expect.equal stored (Some 0f) "scrollY should be 0"
          }

          test "ScrollContainer.create sets Overflow to Scroll" {
              let elem = ScrollContainer.create theme [] []
              Expect.equal elem.Style.Overflow Overflow.Scroll "Overflow should be Scroll"
          }

          test "ScrollContainer.create with children" {
              let child = Element.Default
              let elem = ScrollContainer.create theme [] [ child ]
              Expect.hasLength elem.Children 1 "Should have 1 child"
          }

          test "ScrollContainer.create applies props" {
              let elem = ScrollContainer.create theme [ width 400f ] []
              Expect.equal elem.Style.Width (Some(Dim.Px 400f)) "Width prop should be applied"
          }

          test "ScrollContainer.create sets Theme" {
              let elem = ScrollContainer.create theme [] []
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "ScrollContainer.create has OnScroll handler" {
              let elem = ScrollContainer.create theme [] []
              Expect.isSome elem.OnScroll "OnScroll should be set"
          } ]
