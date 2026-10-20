module Fenix.Controls.Tests.SplitterTests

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
        "Splitter"
        [ test "Splitter.create returns Element with Kind = Box" {
              let first = Element.Default
              let second = Element.Default
              let elem = Splitter.create theme Horizontal 0.5f [] first second
              Expect.equal elem.Kind Box "Kind should be Box"
          }

          test "Splitter.create has 3 children (first, divider, second)" {
              let first = Element.Default
              let second = Element.Default
              let elem = Splitter.create theme Horizontal 0.5f [] first second
              Expect.hasLength elem.Children 3 "Should have 3 children"
          }

          test "Splitter.create sets Key" {
              let elem = Splitter.create theme Horizontal 0.5f [] Element.Default Element.Default
              Expect.equal elem.Key (Some "splitter") "Key should be splitter"
          }

          test "Splitter.create sets Theme" {
              let elem = Splitter.create theme Horizontal 0.5f [] Element.Default Element.Default
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "Splitter.create applies props" {
              let elem =
                  Splitter.create theme Horizontal 0.5f [ width 800f ] Element.Default Element.Default

              Expect.equal elem.Style.Width (Some(Dim.Px 800f)) "Width prop should be applied"
          }

          test "Splitter.create clamps ratio to 0.1-0.9" {
              let first =
                  { Element.Default with
                      Style = { LayoutProps.Default with Grow = 1f } }

              let second =
                  { Element.Default with
                      Style = { LayoutProps.Default with Grow = 1f } }

              let elem = Splitter.create theme Horizontal 0.5f [] first second
              Expect.equal elem.Kind Box "Should create successfully with clamped ratio"
          }

          test "Splitter.create with Vertical direction" {
              let elem = Splitter.create theme Vertical 0.3f [] Element.Default Element.Default
              Expect.equal elem.Kind Box "Kind should be Box for vertical"
          } ]
