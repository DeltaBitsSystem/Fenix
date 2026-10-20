module Fenix.Controls.Tests.OutputPanelTests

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
        "OutputPanel"
        [ test "OutputPanel.create returns Element with Custom kind" {
              let messages =
                  [ { Timestamp = "10:00"
                      Kind = Info
                      Text = "hello" } ]

              let elem = OutputPanel.create theme messages [] (fun () -> ())

              match elem.Kind with
              | Custom name -> Expect.equal name "OutputPanel" "Custom name should be OutputPanel"
              | _ -> failtest "Kind should be Custom OutputPanel"
          }

          test "OutputPanel.create stores outputScrollY in Extra" {
              let elem = OutputPanel.create theme [] [] (fun () -> ())

              let stored =
                  elem.Extra.TryFind("controls.outputScrollY")
                  |> Option.map (fun v -> v :?> float32)

              Expect.equal stored (Some 0f) "outputScrollY should be 0"
          }

          test "OutputPanel.create sets Key" {
              let elem = OutputPanel.create theme [] [] (fun () -> ())
              Expect.equal elem.Key (Some "outputPanel") "Key should be outputPanel"
          }

          test "OutputPanel.create sets Theme" {
              let elem = OutputPanel.create theme [] [] (fun () -> ())
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "OutputPanel.create has OnScroll handler" {
              let elem = OutputPanel.create theme [] [] (fun () -> ())
              Expect.isSome elem.OnScroll "OnScroll should be set"
          }

          test "OutputPanel.create with multiple messages" {
              let msgs =
                  [ { Timestamp = "1"
                      Kind = Info
                      Text = "a" }
                    { Timestamp = "2"
                      Kind = Error
                      Text = "b" }
                    { Timestamp = "3"
                      Kind = Warning
                      Text = "c" } ]

              let elem = OutputPanel.create theme msgs [] (fun () -> ())
              Expect.equal elem.Kind (Custom "OutputPanel") "Kind should be Custom OutputPanel"
          }

          test "OutputPanel.create applies props" {
              let elem = OutputPanel.create theme [] [ width 400f ] (fun () -> ())
              Expect.equal elem.Style.Width (Some(Dim.Px 400f)) "Width prop should be applied"
          } ]
