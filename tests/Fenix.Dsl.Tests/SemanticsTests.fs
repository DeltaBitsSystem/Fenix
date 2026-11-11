module Fenix.Dsl.Tests.SemanticsTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props

let private measure (text: string) (style: TextStyle) : TextMetrics =
    { Width = float32 text.Length * style.Size * 0.6f
      Height = style.Size
      Baseline = style.Size * 0.8f }

let private treeOf element =
    let layout =
        ToLayout.toLayoutNode measure element
        |> LayoutCompute.compute { Width = 400f; Height = 300f }

    SemanticTree.build element layout

let private style size color : TextStyle =
    { FontFamily = "Arial"
      Size = size
      Color = color
      Bold = false
      Italic = false }

let private theme = ExtendedTheme.Default

let tests =
    testList
        "Semantics"
        [ test "props set typed semantics" {
              let element =
                  button
                      "Go"
                      [ role Role.Group
                        accessibleName "Run"
                        accessibleDescription "Runs it"
                        required true
                        invalid true ]

              Expect.equal element.Semantics.Role (Some Role.Group) "Role"
              Expect.equal element.Semantics.Name (Some "Run") "Name"
              Expect.equal element.Semantics.Description (Some "Runs it") "Description"
              Expect.isTrue (element.Semantics.Required && element.Semantics.Invalid) "Flags"
          }

          test "merge keeps explicit values over defaults" {
              let merged =
                  Semantics.merge
                      { Semantics.Default with
                          Name = Some "default"
                          Value = Some "v" }
                      { Semantics.Default with
                          Name = Some "explicit" }

              Expect.equal merged.Name (Some "explicit") "Explicit wins"
              Expect.equal merged.Value (Some "v") "Default fills gaps"
          }

          test "decorative boxes are skipped and children hoisted" {
              let tree =
                  treeOf (vstack [] [ vstack [] [ button "A" [ onClick ignore ] ]; text "  " []; text "B" [] ])

              let names = tree.Children |> List.map (fun node -> node.Name)
              Expect.equal names [ Some "A"; Some "B" ] "Only meaningful nodes remain"
          }

          test "hidden subtrees and presentation nodes are skipped" {
              let hidden =
                  { Element.Default with
                      Kind = Text
                      Text = Some "secret"
                      Semantics = { Semantics.Default with Hidden = true } }

              let tree =
                  treeOf (vstack [] [ hidden; text "plain" [ decorative ]; text "shown" [] ])

              Expect.equal (tree.Children |> List.map (fun node -> node.Name)) [ Some "shown" ] "Skipped"
          }

          test "disabled state comes from enabled prop and bounds from layout" {
              let tree =
                  treeOf (vstack [] [ button "Off" [ enabled false; onClick ignore; width 80f; height 30f ] ])

              let node = tree.Children.Head
              Expect.isTrue node.Disabled "Disabled"
              Expect.isFalse node.Focusable "Disabled controls are not focusable"
              Expect.equal node.Bounds.Width 80f "Bounds"
          }

          test "JSON snapshot is stable" {
              let tree =
                  treeOf (vstack [] [ button "Save" [ key "save"; onClick ignore; width 80f; height 30f ] ])

              let expected =
                  [ "{"
                    "  \"id\": \"root\","
                    "  \"role\": \"window\","
                    "  \"bounds\": {"
                    "    \"x\": 0,"
                    "    \"y\": 0,"
                    "    \"width\": 400,"
                    "    \"height\": 300"
                    "  },"
                    "  \"children\": ["
                    "    {"
                    "      \"id\": \"save\","
                    "      \"role\": \"button\","
                    "      \"name\": \"Save\","
                    "      \"bounds\": {"
                    "        \"x\": 0,"
                    "        \"y\": 0,"
                    "        \"width\": 80,"
                    "        \"height\": 30"
                    "      },"
                    "      \"focusable\": true,"
                    "      \"children\": []"
                    "    }"
                    "  ]"
                    "}" ]
                  |> String.concat "\n"

              Expect.equal (SemanticTree.toJson tree) expected "Snapshot"
          }

          test "contrast audit uses the effective background" {
              let light = style 16f (Color.rgb 200uy 200uy 200uy)

              let tree =
                  vstack
                      [ background { Color = Color.White } ]
                      [ text "faint" [ textStyle light ]
                        vstack [ background { Color = Color.Black } ] [ text "ok" [ textStyle light ] ] ]

              let findings = ContrastAudit.audit Color.Black tree
              Expect.equal (findings |> List.map (fun f -> f.Passed)) [ false; true ] "Per-background result"
              Expect.equal (ContrastAudit.failures findings |> List.length) 1 "One failure"
          }

          test "default theme body text passes 4.5:1 on every surface" {
              let surfaces =
                  [ "Background", theme.Background
                    "Surface", theme.Surface
                    "SurfaceRaised", theme.SurfaceRaised
                    "Input.Background", theme.Input.Background
                    "Accent.Subtle", theme.Accent.Subtle ]

              let foregrounds =
                  [ "Text.Primary", theme.Text.Primary.Color
                    "Text.Secondary", theme.Text.Secondary.Color
                    "Input.Text", theme.Input.Text
                    "Input.Placeholder", theme.Input.Placeholder ]

              for fgName, fg in foregrounds do
                  for bgName, bg in surfaces do
                      let ratio = Contrast.ratio fg bg
                      Expect.isTrue (ratio >= Contrast.NormalTextRatio) (sprintf "%s on %s is %.2f" fgName bgName ratio)

              for bgName, bg in [ "Accent.Primary", theme.Accent.Primary; "Accent.Hover", theme.Accent.Hover ] do
                  let ratio = Contrast.ratio theme.Text.OnAccent.Color bg
                  Expect.isTrue (ratio >= Contrast.NormalTextRatio) (sprintf "OnAccent on %s is %.2f" bgName ratio)
          } ]
