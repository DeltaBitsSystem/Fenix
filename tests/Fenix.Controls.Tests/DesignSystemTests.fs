module Fenix.Controls.Tests.DesignSystemTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Render.Testing
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let private theme = Theme.Default

let private measure text style =
    RecordingCanvas.MeasureText(text, style)

let private paintWith (activeTheme: Theme) (element: Element) =
    let element = Fenix.Elmish.ElementTree.injectTheme activeTheme element
    let canvas = RecordingCanvas()

    let layout =
        ToLayout.toLayoutNode measure element
        |> LayoutCompute.compute { Width = 600f; Height = 400f }

    Paint.paint measure canvas element layout
    canvas

let private paint = paintWith theme

let private fills (canvas: RecordingCanvas) =
    canvas.Ops
    |> List.choose (fun op ->
        match op with
        | OpRoundedRect(_, _, Some fill, _) -> Some fill.Color
        | OpRect(_, Some fill, _) -> Some fill.Color
        | _ -> None)

let private textColor (canvas: RecordingCanvas) (content: string) =
    canvas.Ops
    |> List.pick (fun op ->
        match op with
        | OpText(text, _, style) when text = content -> Some style.Color
        | _ -> None)

let private glyph = Icon.ofSvg "dot" [ "M12 12h.01" ]

let private brand =
    { ThemeRecipe.palette ThemeRecipe.ember with
        Accent = Color.rgb 240uy 196uy 25uy
        Surface = Color.rgb 20uy 30uy 48uy
        Highlight = Color.rgb 255uy 64uy 96uy
        DisplayFamily = "Barlow Condensed" }

let tests =
    testList
        "Design system"
        [ testList
              "Theme"
              [ test "fromPalette keeps the brand colours and fonts" {
                    let built = Theme.fromPalette "Brand" Comfortable 8f brand
                    Expect.equal built.Accent.Primary brand.Accent "accent"
                    Expect.equal built.Surface brand.Surface "surface"
                    Expect.equal built.Highlight brand.Highlight "highlight"
                    Expect.equal built.Buttons.Primary.Normal.Background brand.Accent "primary button"
                    Expect.equal built.Typography.Title.FontFamily "Barlow Condensed" "display family"
                    Expect.equal built.Metrics.CardRadius 10f "card radius follows control radius"
                }
                test "text levels fade in order on dark and light recipes" {
                    for recipe in ThemeRecipe.stock do
                        let built = ThemeRecipe.build recipe

                        let contrasts =
                            [ built.Text.Primary
                              built.Text.Secondary
                              built.Text.Muted
                              built.Text.Dim
                              built.Text.Faint ]
                            |> List.map (fun style -> Contrast.ratio style.Color built.Background)

                        Expect.equal contrasts (List.sortDescending contrasts) recipe.Name
                }
                test "tones map to theme colours" {
                    Expect.equal (Tone.color theme Tone.Danger) theme.Danger "danger"
                    Expect.equal (Tone.color theme Tone.Highlight) theme.Highlight "highlight"
                    Expect.equal (Tone.color theme Tone.Accent) theme.Accent.Primary "accent"
                } ]
          testList
              "Button"
              [ test "each variant paints its theme background" {
                    for variant, expected in
                        [ ButtonVariant.Primary, theme.Buttons.Primary.Normal.Background
                          ButtonVariant.Secondary, theme.Buttons.Secondary.Normal.Background
                          ButtonVariant.Danger, theme.Buttons.Danger.Normal.Background ] do
                        let canvas = paint (Button.create variant None "Go" [ onClick ignore ])
                        Expect.contains (fills canvas) expected (string variant)
                }
                test "the label takes the variant foreground" {
                    let canvas = paint (Button.primary "Go" [ onClick ignore ])
                    Expect.equal (textColor canvas "Go") theme.Buttons.Primary.Normal.Foreground "on accent"
                }
                test "a disabled button explains why and paints disabled" {
                    let element = Button.primary "Sign" [ disabledBecause "No budget" ]
                    Expect.equal (element.Extra.TryFind ElementKeys.Tooltip) (Some(box "No budget")) "tooltip"
                    Expect.equal element.Semantics.Description (Some "No budget") "description"
                    let canvas = paint element
                    Expect.equal (textColor canvas "Sign") theme.Buttons.Primary.Disabled.Foreground "disabled text"
                }
                test "buttons with the same label do not share identity" {
                    let first = Button.secondary "Save" [ onClick ignore ]
                    let second = Button.secondary "Save" [ onClick ignore ]
                    Expect.isNone first.Key "no forced key"
                    Expect.isNone second.Key "no forced key"
                }
                test "toggle reports selection and switches variant" {
                    let active = Button.toggle true "All" [ onClick ignore ]
                    let inactive = Button.toggle false "All" [ onClick ignore ]
                    Expect.equal active.Semantics.Selected (Some true) "selected"
                    Expect.equal (ButtonVariant.ofElement active) ButtonVariant.Primary "primary"
                    Expect.equal (ButtonVariant.ofElement inactive) ButtonVariant.Secondary "secondary"
                }
                test "an icon button needs a tooltip" {
                    Expect.throws (fun () -> Button.icon " " glyph [] |> ignore) "empty tooltip"
                    let element = Button.icon "Close" glyph [ onClick ignore ]
                    Expect.equal element.Semantics.Name (Some "Close") "name"
                } ]
          testList
              "Surfaces"
              [ test "a card paints the surface, border and card radius" {
                    let canvas = paint (Card.create [ width 100f; height 50f ] [])
                    let _, radius, fill, stroke = canvas.RoundedRects.Head
                    Expect.equal fill (Some { Color = theme.Surface }) "surface"
                    Expect.equal radius theme.Metrics.CardRadius "radius"
                    Expect.equal (stroke |> Option.map _.Color) (Some theme.Border.Default) "border"
                }
                test "props win over the card defaults" {
                    let custom = Color.rgb 1uy 2uy 3uy

                    let canvas =
                        paint (
                            Card.create [ width 100f; height 50f; background { Color = custom }; cornerRadius 2f ] []
                        )

                    let _, radius, fill, _ = canvas.RoundedRects.Head
                    Expect.equal fill (Some { Color = custom }) "background"
                    Expect.equal radius 2f "radius"
                }
                test "block text starts at the left edge" {
                    let canvas =
                        paint (
                            Panel.header None "Inbox" [ text "All" [ width 40f ] ]
                            |> fun header -> vstack [ width 400f ] [ header ]
                        )

                    let x =
                        canvas.Ops
                        |> List.pick (fun op ->
                            match op with
                            | OpText("INBOX", origin, _) -> Some origin.X
                            | _ -> None)

                    Expect.isLessThan x 40f "title is left aligned"
                }
                test "a panel puts its title above the content in capitals" {
                    let canvas = paint (Panel.create "Results" [] [ text "Body" [] ])
                    Expect.equal canvas.Texts [ "RESULTS"; "Body" ] "texts"
                }
                test "titles follow the theme casing" {
                    let upper =
                        { theme with
                            Typography =
                                { theme.Typography with
                                    UppercaseTitles = true } }

                    Expect.equal (paintWith upper (Label.title "Squad" [])).Texts [ "SQUAD" ] "upper"
                    Expect.equal (paint (Label.title "Squad" [])).Texts [ "Squad" ] "as written"
                }
                test "a stat reports its label and value" {
                    let element =
                        Stat.view
                            { Stat.spec "Balance" "1.2M" with
                                Tone = Tone.Success }
                            []

                    Expect.equal element.Semantics.Name (Some "Balance") "name"
                    Expect.equal element.Semantics.Value (Some "1.2M") "value"
                    Expect.equal (textColor (paint element) "1.2M") theme.Success "tone"
                }
                test "a banner is named by its title in its tone" {
                    let element = Banner.create Tone.Warning glyph "Careful" "Budget is low" []
                    Expect.equal element.Semantics.Name (Some "Careful") "name"
                    Expect.equal (textColor (paint element) "Careful") theme.Warning "tone"
                }
                test "a banner wraps a long title and has no line for an empty message" {
                    let column (element: Element) = element.Children |> List.last

                    let titled =
                        column (Banner.create Tone.Danger glyph "A title longer than its card" "" [])

                    Expect.hasLength titled.Children 1 "the title alone"
                    Expect.equal (titled.Children.Head.Extra.TryFind ElementKeys.TextWrap) (Some(box true)) "it wraps"

                    Expect.hasLength
                        (column (Banner.create Tone.Danger glyph "Title" "Message" [])).Children
                        2
                        "title and message"
                }
                test "a tone badge tints its fill and colours its text" {
                    let canvas = paint (Badge.create Tone.Danger "OUT" [])
                    let _, _, fill, _ = canvas.RoundedRects.Head
                    Expect.equal fill (Some { Color = theme.Danger.WithOpacity 0.16f }) "tinted"
                    Expect.equal (textColor canvas "OUT") theme.Danger "text"
                }
                test "a count badge is solid highlight" {
                    let canvas = paint (Badge.count 3 [])
                    let _, _, fill, _ = canvas.RoundedRects.Head
                    Expect.equal fill (Some { Color = theme.Highlight }) "highlight"
                    Expect.equal canvas.Texts [ "3" ] "count"
                } ] ]
