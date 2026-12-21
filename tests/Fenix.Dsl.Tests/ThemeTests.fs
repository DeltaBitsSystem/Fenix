module Fenix.Dsl.Tests.ThemeTests

open Expecto
open FsCheck
open Fenix.Core
open Fenix.Dsl

let private contrastAtLeast minimum foreground background context =
    let ratio = Contrast.ratio foreground background
    Expect.isTrue (ratio >= minimum) (sprintf "%s: contrast %.2f below %.1f" context ratio minimum)

let private stockThemes =
    ThemeRecipe.stock
    |> List.map (fun recipe -> recipe.Name, ThemeRecipe.build recipe)

let private forEachStockTheme check =
    for name, theme in stockThemes do
        check name theme

let private readableSurfaces (theme: Theme) =
    [ "background", theme.Background
      "surface", theme.Surface
      "raised", theme.SurfaceRaised
      "input", theme.Input.Background ]

let private accessibleTheme (theme: Theme) =
    Contrast.ratio theme.Accent.Primary theme.Background >= Contrast.LargeTextRatio
    && Contrast.ratio theme.Text.OnAccent.Color theme.Accent.Primary
       >= Contrast.NormalTextRatio

let tests =
    testList
        "Theme"
        [ test "Ember is the canonical default" {
              Expect.equal Themes.dark Theme.Default "The default record is the Ember theme"
              Expect.equal Themes.dark.Name "Ember" "Default name"
              Expect.equal Themes.dark.Variant Dark "Default variant"
              Expect.equal Themes.dark.Density Comfortable "Default density"
          }

          test "stock recipes produce distinct themes" {
              let backgrounds =
                  stockThemes |> List.map (fun (_, theme) -> theme.Background) |> List.distinct

              let accents =
                  stockThemes
                  |> List.map (fun (_, theme) -> theme.Accent.Primary)
                  |> List.distinct

              Expect.hasLength backgrounds 3 "Each recipe has its own neutral"
              Expect.hasLength accents 3 "Each recipe has its own accent"
              Expect.equal Themes.light.Variant Light "Paper is light"
              Expect.equal Themes.graphite.Density Compact "Graphite is compact"
          }

          test "recipes are found by name and unknown names fall back to Ember" {
              Expect.equal (ThemeRecipe.tryFind "paper") (Some ThemeRecipe.paper) "Case-insensitive lookup"
              Expect.isNone (ThemeRecipe.tryFind "unknown") "Unknown recipe"

              let theme =
                  Themes.resolve
                      { Recipe = "unknown"
                        Accent = ThemeRecipe.ember.Accent
                        Density = Comfortable }

              Expect.equal theme.Name "Ember" "Fallback recipe"
          }

          test "text meets AA contrast on every surface of every recipe" {
              forEachStockTheme (fun name theme ->
                  for surfaceName, surface in readableSurfaces theme do
                      let context role =
                          sprintf "%s %s on %s" name role surfaceName

                      contrastAtLeast Contrast.NormalTextRatio theme.Text.Primary.Color surface (context "primary")
                      contrastAtLeast Contrast.NormalTextRatio theme.Text.Secondary.Color surface (context "secondary")
                      contrastAtLeast Contrast.NormalTextRatio theme.Text.Muted.Color surface (context "muted")

                  contrastAtLeast
                      Contrast.NormalTextRatio
                      theme.Text.Primary.Color
                      theme.Accent.Subtle
                      (sprintf "%s text on subtle accent" name))
          }

          test "accent, focus and status colors are visible in every recipe" {
              forEachStockTheme (fun name theme ->
                  contrastAtLeast Contrast.LargeTextRatio theme.Accent.Primary theme.Background (name + " accent")

                  contrastAtLeast
                      Contrast.NormalTextRatio
                      theme.Text.OnAccent.Color
                      theme.Accent.Primary
                      (name + " on accent")

                  for status, color in
                      [ "danger", theme.Danger
                        "success", theme.Success
                        "warning", theme.Warning
                        "info", theme.Info ] do
                      contrastAtLeast Contrast.NormalTextRatio color theme.Surface (sprintf "%s %s" name status))
          }

          test "syntax colors are readable on the editor background" {
              forEachStockTheme (fun name theme ->
                  let syntax = theme.Syntax

                  for role, color in
                      [ "keyword", syntax.Keyword
                        "string", syntax.StringLiteral
                        "comment", syntax.Comment
                        "number", syntax.NumberLiteral
                        "type", syntax.TypeName
                        "function", syntax.FunctionName
                        "attribute", syntax.Attribute ] do
                      contrastAtLeast
                          Contrast.NormalTextRatio
                          color
                          theme.Editor.Background
                          (sprintf "%s %s" name role))
          }

          test "terminal palettes follow the recipe variant" {
              Expect.notEqual Themes.light.Terminal.Background Themes.dark.Terminal.Background "Background differs"
              Expect.notEqual Themes.light.Terminal.Foreground Themes.dark.Terminal.Foreground "Foreground differs"

              forEachStockTheme (fun name theme ->
                  let terminal = theme.Terminal

                  let colors =
                      [ terminal.Black
                        terminal.Red
                        terminal.Green
                        terminal.Yellow
                        terminal.Blue
                        terminal.Magenta
                        terminal.Cyan
                        terminal.White ]

                  Expect.hasLength (List.distinct colors) 8 (name + " ANSI base colors are distinct"))
          }

          test "resolved settings select recipe, accent and density" {
              let settings =
                  { Recipe = "Paper"
                    Accent = Color.rgb 22uy 120uy 60uy
                    Density = Compact }

              let theme = Themes.resolve settings
              Expect.equal theme.Name "Paper" "Recipe"
              Expect.equal theme.Variant Light "Variant"
              Expect.equal theme.Density Compact "Density"
              Expect.equal theme.Accent.Primary settings.Accent "An accessible accent is kept as given"
              Expect.equal theme.Metrics.ButtonHeight ThemeMetrics.Compact.ButtonHeight "Compact button height"
          }

          test "an inaccessible accent is adjusted until it is visible" {
              let theme = Themes.withAccent (Color.rgb 20uy 30uy 60uy) Themes.dark
              Expect.notEqual theme.Accent.Primary (Color.rgb 20uy 30uy 60uy) "Too dark for Ember"
              Expect.isTrue (accessibleTheme theme) "The adjusted accent is accessible"
          }

          test "any accent yields an accessible theme in every recipe" {
              let property (r: byte) (g: byte) (b: byte) =
                  ThemeRecipe.stock
                  |> List.forall (fun recipe ->
                      accessibleTheme (ThemeRecipe.build { recipe with Accent = Color.rgb r g b }))

              Check.One(Config.QuickThrowOnFailure, property)
          }

          test "accent drives selection and focus" {
              let accent = Color.rgb 234uy 88uy 12uy
              let theme = Themes.withAccent accent Themes.dark
              Expect.equal theme.Accent.Primary accent "Primary accent"
              Expect.notEqual theme.Accent.Hover accent "Hover is derived"
              Expect.notEqual theme.Accent.Subtle accent "Subtle is derived"
              Expect.equal theme.Buttons.Secondary.Selected.Background accent "Selected button follows the accent"
              Expect.equal theme.Focus.Color accent "Focus follows the accent"
          }

          test "density changes control metrics and keeps the recipe" {
              let compact = Themes.withDensity Compact Themes.dark
              let comfortable = Themes.withDensity Comfortable compact

              Expect.isLessThan compact.Metrics.ButtonHeight Themes.dark.Metrics.ButtonHeight "Compact is shorter"
              Expect.isLessThan compact.Metrics.InputHeight Themes.dark.Metrics.InputHeight "Compact input is shorter"
              Expect.equal compact.Name "Ember" "The recipe is kept"

              Expect.equal
                  comfortable.Metrics.ButtonHeight
                  Themes.dark.Metrics.ButtonHeight
                  "Comfortable restores height"
          }

          test "accent hex parsing accepts short and long forms" {
              Expect.equal (Themes.tryAccent "#2563EB") (Some(Color.rgb 37uy 99uy 235uy)) "Long form"
              Expect.equal (Themes.tryAccent "#fff") (Some(Color.White)) "Short form"
              Expect.isNone (Themes.tryAccent "blue") "Invalid color"
              Expect.isNone (Themes.tryAccent "#12345") "Invalid length"
          }

          test "OKLCH conversion round-trips sRGB colors" {
              for color in
                  [ Color.rgb 255uy 122uy 69uy
                    Color.rgb 43uy 89uy 195uy
                    Color.rgb 18uy 18uy 20uy
                    Color.White ] do
                  let lightness, chroma, hue = Oklch.ofColor color
                  Expect.equal (Oklch.toColor lightness chroma hue) color (sprintf "%A" color)
          } ]
