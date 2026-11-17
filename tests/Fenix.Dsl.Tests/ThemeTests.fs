module Fenix.Dsl.Tests.ThemeTests

open Expecto
open Fenix.Core
open Fenix.Dsl

let private contrastAtLeast minimum foreground background =
    let ratio = Contrast.ratio foreground background
    Expect.isTrue (ratio >= minimum) (sprintf "contrast %.2f" ratio)

let tests =
    testList
        "Theme"
        [ test "dark theme is the canonical default" {
              Expect.equal Themes.dark ExtendedTheme.Default "The default record is the dark theme"
              Expect.equal Themes.dark.Variant Dark "Default variant"
              Expect.equal Themes.dark.Density Comfortable "Default density"
          }

          test "light theme is a complete light palette" {
              Expect.equal Themes.light.Variant Light "Light variant"
              Expect.equal Themes.light.Name "Fenix Light" "Light name"
              Expect.isFalse (Themes.light.Background = Themes.dark.Background) "Light background differs"
              Expect.isFalse (Themes.light.Text.Primary.Color = Themes.dark.Text.Primary.Color) "Light text differs"
              Expect.equal Themes.light.Chrome.Canvas Themes.light.Background "Canvas follows the background"
          }

          test "terminal palettes follow the theme variant" {
              Expect.isFalse
                  (Themes.light.Terminal.Background = Themes.dark.Terminal.Background)
                  "Terminal background differs"

              Expect.isFalse
                  (Themes.light.Terminal.Foreground = Themes.dark.Terminal.Foreground)
                  "Terminal foreground differs"

              let colors =
                  [ Themes.dark.Terminal.Black
                    Themes.dark.Terminal.Red
                    Themes.dark.Terminal.Green
                    Themes.dark.Terminal.Yellow
                    Themes.dark.Terminal.Blue
                    Themes.dark.Terminal.Magenta
                    Themes.dark.Terminal.Cyan
                    Themes.dark.Terminal.White ]

              Expect.equal (List.distinct colors |> List.length) 8 "ANSI base colors are distinct"
          }

          test "resolved settings select variant accent and density" {
              let settings =
                  { Variant = Light
                    Accent = Color.rgb 22uy 163uy 74uy
                    Density = Compact }

              let theme = Themes.resolve settings
              Expect.equal theme.Variant Light "Variant"
              Expect.equal theme.Density Compact "Density"
              Expect.equal theme.Accent.Primary settings.Accent "Accent"
              Expect.equal theme.Metrics.ButtonHeight ThemeMetrics.Compact.ButtonHeight "Compact button height"
          }

          test "accent derives states and accessible on-accent text" {
              let accent = Color.rgb 234uy 88uy 12uy
              let theme = Themes.withAccent accent Themes.dark
              Expect.equal theme.Accent.Primary accent "Primary accent"
              Expect.isFalse (theme.Accent.Hover = accent) "Hover is derived"
              Expect.isFalse (theme.Accent.Subtle = accent) "Subtle is derived"
              Expect.equal theme.Button.Selected.Background accent "Selected button follows the accent"
              Expect.equal theme.Focus.Color accent "Focus follows the accent"
              contrastAtLeast Contrast.NormalTextRatio theme.Text.OnAccent.Color accent
          }

          test "density changes control metrics" {
              let compact = Themes.withDensity Compact Themes.dark
              let comfortable = Themes.withDensity Comfortable compact

              Expect.isLessThan compact.Metrics.ButtonHeight Themes.dark.Metrics.ButtonHeight "Compact is shorter"
              Expect.isLessThan compact.Metrics.InputHeight Themes.dark.Metrics.InputHeight "Compact input is shorter"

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

          test "dark body text meets contrast on every surface" {
              let theme = Themes.dark

              for background in
                  [ theme.Background
                    theme.Surface
                    theme.SurfaceRaised
                    theme.Input.Background
                    theme.Accent.Subtle ] do
                  contrastAtLeast Contrast.NormalTextRatio theme.Text.Primary.Color background
                  contrastAtLeast Contrast.NormalTextRatio theme.Text.Secondary.Color background

              contrastAtLeast Contrast.NormalTextRatio theme.Text.OnAccent.Color theme.Accent.Primary
          }

          test "light body text meets contrast on every surface" {
              let theme = Themes.light

              for background in
                  [ theme.Background
                    theme.Surface
                    theme.SurfaceRaised
                    theme.Input.Background
                    theme.Accent.Subtle ] do
                  contrastAtLeast Contrast.NormalTextRatio theme.Text.Primary.Color background
                  contrastAtLeast Contrast.NormalTextRatio theme.Text.Secondary.Color background

              contrastAtLeast Contrast.NormalTextRatio theme.Text.OnAccent.Color theme.Accent.Primary
          } ]
