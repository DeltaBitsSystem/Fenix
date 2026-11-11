module Fenix.Controls.Tests.StudioSurfaceTests

open Expecto
open Fenix.Controls
open Fenix.Dsl
open Fenix.Platform
open Fenix.Core

let tests =
    testList
        "Studio surfaces"
        [ test "typed property inputs reject invalid numbers and colors" {
              Expect.equal (NumberInput.tryValue 0f 100f "42.5") (Some 42.5f) "Invariant numeric input"

              for invalid in [ "NaN"; "Infinity"; "-1"; "101"; "draft" ] do
                  Expect.isNone
                      (NumberInput.tryValue 0f 100f invalid)
                      "Invalid or out of range input cannot change the model"

              Expect.equal (ColorInput.tryColor "#123456") (Some(Color.rgb 0x12uy 0x34uy 0x56uy)) "Typed color"

              for invalid in [ "red"; "#123"; "#gggggg"; "" ] do
                  Expect.isNone (ColorInput.tryColor invalid) "Hex validation"
          }
          test "icons use one bounded 24 unit vector grid" {
              for icon in [ FilesIcon; SearchIcon; ChangesIcon; PackagesIcon; SettingsIcon ] do
                  let segments = StudioIcon.segments icon
                  Expect.isNonEmpty segments "Nonempty geometry"

                  for x1, y1, x2, y2 in segments do
                      Expect.isTrue
                          ([ x1; y1; x2; y2 ] |> List.forall (fun value -> value >= 0f && value <= 24f))
                          "One scale"
          }
          test "diff separates metadata additions removals and hunks" {
              let theme = ExtendedTheme.Default
              Expect.equal (DiffViewer.lineColor theme "+added") theme.Success "Addition"
              Expect.equal (DiffViewer.lineColor theme "-removed") theme.Danger "Removal"
              Expect.equal (DiffViewer.lineColor theme "+++ file") theme.Text.Primary.Color "File header"
              Expect.equal (DiffViewer.lineColor theme "@@ -1 +1 @@") theme.Accent.Primary "Hunk"
              let viewer = DiffViewer.create theme [ "+added" ] []
              Expect.isSome viewer.OnScroll "Review actually scrolls"
              Expect.equal viewer.Style.Direction Direction.Column "Diff lines are stacked, not laid out horizontally"
          }
          test "Ctrl Shift Z redoes instead of undoing again" {
              let initial = CodeEditorState.ofText "a"
              let edited = CodeEditor.handleTextInput "b" initial

              let modifiers =
                  { Ctrl = true
                    Shift = false
                    Alt = false
                    Meta = false }

              let undone, _ = CodeEditor.handleKeyDown KeyZ modifiers edited
              Expect.equal (CodeEditorState.text undone) "a" "One undo"
              let redone, _ = CodeEditor.handleKeyDown KeyZ { modifiers with Shift = true } undone
              Expect.equal (CodeEditorState.text redone) (CodeEditorState.text edited) "Redo restores the edit"
          } ]
