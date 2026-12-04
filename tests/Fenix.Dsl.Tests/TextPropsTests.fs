module Fenix.Dsl.Tests.TextPropsTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props

let private theme = ExtendedTheme.Default

let private styled (props: Prop list) =
    let element =
        { Element.Default with
            Kind = Text
            Text = Some "hola"
            Theme = Some theme }

    List.fold (fun e p -> p e) element props |> applyTextAdjust

let private measure (text: string) (style: TextStyle) : TextMetrics =
    { Width = float32 text.Length * style.Size * 0.6f
      Height = style.Size
      Baseline = style.Size * 0.8f }

let tests =
    testList
        "Text props"
        [ test "partial props merge with the theme's primary text" {
              let style = (styled [ fontSize 30f; bold ]).TextStyle.Value
              Expect.equal style.Size 30f "size"
              Expect.isTrue style.Bold "bold"
              Expect.equal style.Color theme.Text.Primary.Color "theme color kept"
              Expect.equal style.FontFamily theme.Text.Primary.FontFamily "theme family kept"
          }
          test "props apply in order" {
              let style = (styled [ fontSize 30f; typography _.Caption; italic ]).TextStyle.Value
              Expect.equal style.Size theme.Typography.Caption.Size "typography replaces the base"
              Expect.isTrue style.Italic "later props still apply"
          }
          test "theme roles and explicit colors" {
              let muted = (styled [ textColor _.Muted ]).TextStyle.Value
              Expect.equal muted.Color theme.Text.Muted.Color "muted"
              let red = Color.rgb 255uy 0uy 0uy
              Expect.equal (styled [ textColor _.Muted; foreground red ]).TextStyle.Value.Color red "foreground wins"
          }
          test "mono uses the theme mono family" {
              Expect.equal (styled [ mono ]).TextStyle.Value.FontFamily theme.Typography.MonoFamily "mono"
          }
          test "adjusting starts from an explicit textStyle" {
              let element =
                  { Element.Default with
                      Kind = Text
                      Text = Some "x"
                      Theme = Some theme }
                  |> textStyle { TextStyle.Default with Size = 9f }
                  |> bold
                  |> applyTextAdjust

              Expect.equal element.TextStyle.Value.Size 9f "explicit base kept"
              Expect.isTrue element.TextStyle.Value.Bold "bold applied"
          }
          test "applying is idempotent" {
              let once = styled [ fontSize 4f ]
              let twice = applyTextAdjust once
              Expect.equal twice.TextStyle once.TextStyle "same style"
              Expect.isFalse (twice.Extra.ContainsKey ElementKeys.TextAdjust) "key consumed"
          }
          test "text props change the measured size" {
              let small =
                  ToLayout.toLayoutNode measure (styled [ fontSize 10f ])
                  |> LayoutCompute.compute { Width = 500f; Height = 500f }

              let large =
                  ToLayout.toLayoutNode measure (styled [ fontSize 20f ])
                  |> LayoutCompute.compute { Width = 500f; Height = 500f }

              Expect.equal large.Rect.Width (small.Rect.Width * 2f) "twice as wide"
          }
          test "custom elements size themselves with withMeasure" {
              let element =
                  Drawing.create [] ignore
                  |> Drawing.withMeasure (fun _ _ _ -> { Width = 42f; Height = 7f })

              let result =
                  ToLayout.toLayoutNode measure element
                  |> LayoutCompute.compute { Width = 500f; Height = 500f }

              Expect.equal (result.Rect.Width, result.Rect.Height) (42f, 7f) "intrinsic size"

              let fixedWidth =
                  ToLayout.toLayoutNode measure (element |> width 10f)
                  |> LayoutCompute.compute { Width = 500f; Height = 500f }

              Expect.equal (fixedWidth.Rect.Width, fixedWidth.Rect.Height) (10f, 7f) "explicit width wins"
          }
          test "themed props resolve against the theme" {
              let element =
                  { Element.Default with
                      Theme = Some theme }
                  |> themed (fun t -> [ background { Color = t.SurfaceRaised }; padding t.Metrics.SpacingMd ])
                  |> themed (fun t -> [ cornerRadius t.CornerRadius ])
                  |> applyThemeAdjustments

              Expect.equal element.Background (Some { Color = theme.SurfaceRaised }) "background"
              Expect.equal element.Style.Padding (Edges.Uniform theme.Metrics.SpacingMd) "padding"
              Expect.isFalse (element.Extra.ContainsKey ElementKeys.Themed) "consumed"
          }
          test "themed props can add text props" {
              let element =
                  { Element.Default with
                      Kind = Text
                      Text = Some "x"
                      Theme = Some theme }
                  |> themed (fun t -> [ fontSize (t.Typography.Body.Size * 2f) ])
                  |> applyThemeAdjustments

              Expect.equal element.TextStyle.Value.Size (theme.Typography.Body.Size * 2f) "size"
          } ]
