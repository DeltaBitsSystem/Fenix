module Fenix.Elmish.Tests.ThemeTests

open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Elmish

let tests =
    testList
        "Theme injection"
        [ test "injection fills unthemed elements with the active theme" {
              let element =
                  { Element.Default with
                      Children =
                          [ { Element.Default with
                                Text = Some "child" } ] }

              let injected = Render.injectTheme Themes.light element

              Expect.equal injected.Theme (Some Themes.light) "Root receives the active theme"
              Expect.equal injected.Children.Head.Theme (Some Themes.light) "Child inherits the active theme"
          }

          test "explicit element theme wins over injection" {
              let explicit =
                  { Element.Default with
                      Theme = Some Themes.dark
                      Text = Some "explicit" }

              let injected =
                  Render.injectTheme
                      Themes.light
                      { Element.Default with
                          Children = [ explicit ] }

              Expect.equal injected.Children.Head.Theme (Some Themes.dark) "Explicit theme is not overwritten"
          }

          test "nested unthemed elements inherit the active theme" {
              let nested =
                  { Element.Default with
                      Children =
                          [ { Element.Default with
                                Text = Some "nested" } ] }

              let injected =
                  Render.injectTheme
                      Themes.dark
                      { Element.Default with
                          Children = [ nested ] }

              Expect.equal injected.Children.Head.Theme (Some Themes.dark) "Outer child"
              Expect.equal injected.Children.Head.Children.Head.Theme (Some Themes.dark) "Nested child"
          } ]
