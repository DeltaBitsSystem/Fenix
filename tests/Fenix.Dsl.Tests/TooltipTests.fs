module Fenix.Dsl.Tests.TooltipTests

open System
open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Dsl.Tests.PaintTests

let private at (ms: float) = TimeSpan.FromMilliseconds ms
let private point x y = { X = x; Y = y }

let private withTooltip text = Element.Default |> tooltip text

let tests =
    testList
        "Tooltip"
        [ test "a chord reads as people write it" {
              let shown =
                  [ KeyChord.ctrl Fenix.Platform.KeyS
                    KeyChord.alt Fenix.Platform.Digit1
                    { KeyChord.ctrl Fenix.Platform.KeyS with
                        Shift = true }
                    KeyChord.plain Fenix.Platform.Escape
                    KeyChord.ctrl Fenix.Platform.KeyS ]
                  |> List.map KeyChord.text

              Expect.equal shown [ "Ctrl+S"; "Alt+1"; "Ctrl+Shift+S"; "Esc"; "Ctrl+S" ] "also the second time"
          }

          test "the nearest element with a tooltip provides the text" {
              Expect.equal
                  (Tooltip.textOf [ Element.Default; withTooltip "Buscar"; withTooltip "Rail" ])
                  (Some "Buscar")
                  "Nearest"

              Expect.isNone (Tooltip.textOf [ Element.Default; withTooltip "  " ]) "Blank text is ignored"
          }

          test "a tooltip appears only after the hover delay" {
              let state =
                  Tooltip.hover (at 0.0) (point 10f 10f) (Some "Explorador") Tooltip.initial

              Expect.isFalse (Tooltip.visible (at 100.0) state) "Too early"
              Expect.isTrue (Tooltip.visible (at 0.0 + Tooltip.delay) state) "After the delay"
          }

          test "moving over the same target keeps the timer and moving away clears it" {
              let first =
                  Tooltip.hover (at 0.0) (point 10f 10f) (Some "Explorador") Tooltip.initial

              let moved = Tooltip.hover (at 300.0) (point 12f 11f) (Some "Explorador") first
              Expect.equal moved.Since first.Since "Same target keeps its start time"
              Expect.equal moved.Anchor (point 12f 11f) "Anchor follows the pointer until shown"

              let other = Tooltip.hover (at 400.0) (point 50f 10f) (Some "Buscar") moved
              Expect.equal other.Since (at 400.0) "A new target restarts the delay"

              let away = Tooltip.hover (at 500.0) (point 90f 90f) None other
              Expect.equal away Tooltip.initial "Leaving clears the tooltip"
          }

          test "a shown tooltip stays put and a dismissed one does not come back on the same target" {
              let shown = Tooltip.hover (at 0.0) (point 10f 10f) (Some "Run") Tooltip.initial
              let later = Tooltip.hover (at 1000.0) (point 30f 30f) (Some "Run") shown
              Expect.equal later.Anchor (point 10f 10f) "A visible tooltip does not chase the pointer"

              let dismissed = Tooltip.dismiss later
              let stillThere = Tooltip.hover (at 2000.0) (point 31f 30f) (Some "Run") dismissed
              Expect.isFalse (Tooltip.visible (at 3000.0) stillThere) "Dismissed until the pointer leaves"

              let next = Tooltip.hover (at 3000.0) (point 90f 30f) (Some "Build") stillThere
              Expect.isTrue (Tooltip.visible (at 3000.0 + Tooltip.delay) next) "A new target shows again"
          }

          test "the tooltip is painted inside the viewport" {
              let calls = ref []
              let canvas = RecordingCanvas(calls) :> Fenix.Render.ICanvas
              let viewport = { Width = 200f; Height = 100f }

              let state =
                  { Tooltip.initial with
                      Text = Some "Explorador"
                      Anchor = point 190f 95f }

              Tooltip.paint Theme.Default canvas viewport state

              match List.rev calls.Value with
              | RecordedCall.DrawRoundedRect(rect, _, _, _) :: RecordedCall.DrawText _ :: _ ->
                  Expect.isTrue (rect.X >= 0f && rect.X + rect.Width <= viewport.Width) "Fits horizontally"
                  Expect.isTrue (rect.Y >= 0f && rect.Y + rect.Height <= viewport.Height) "Fits vertically"
                  Expect.isTrue (rect.Y < 95f) "Flips above the pointer near the bottom edge"
              | other -> failtestf "Unexpected calls %A" other
          } ]
