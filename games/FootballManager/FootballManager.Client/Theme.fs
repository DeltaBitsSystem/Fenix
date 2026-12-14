namespace FootballManager

open Fenix.Core
open Fenix.Dsl

module Palette =

    let color (hex: string) = Color.hex hex
    let fill value = { Color = value }
    let stroke colorValue = { Width = 1f; Color = colorValue }

    let bgMain = color "#0D0F12"
    let bgSidebar = color "#111418"
    let bgCard = color "#161A20"
    let bgCardHover = color "#1F242D"
    let bgElevated = color "#252B36"
    let bgSubtle = color "#13161B"
    let border = color "#252A33"
    let borderLight = color "#323844"
    let borderStrong = color "#4A5262"
    let textMain = color "#F2EFE9"
    let textSub = color "#D0CCC4"
    let textMuted = color "#969188"
    let textDim = color "#7A766E"
    let textFaint = color "#58554F"
    let accent = color "#E2B448"
    let accentHover = color "#ECC66B"
    let accentPressed = color "#C79A32"
    let onAccent = color "#0D0F12"
    let accentAlt = color "#5B9EE8"
    let success = color "#5DBB78"
    let warning = color "#E8A838"
    let danger = color "#E85662"
    let hot = color "#E87A3E"
    let pitch = color "#1B4A2A"
    let pitchStripe = color "#245C36"

    let displayFamily = "Barlow Condensed"
    let bodyFamily = "Inter"

    let text (size: float32) (colorValue: Color) (bold: bool) (family: string) : TextStyle =
        { FontFamily = family
          Size = size
          Color = colorValue
          Bold = bold
          Italic = false }

    let body size colorValue = text size colorValue false bodyFamily
    let bodyBold size colorValue = text size colorValue true bodyFamily
    let display size colorValue = text size colorValue true displayFamily

    let displayLight size colorValue =
        text size colorValue false displayFamily

    let uiTheme =
        let dark = Themes.dark

        { dark with
            Name = "Stadium Night"
            Background = bgMain
            Surface = bgCard
            SurfaceRaised = bgElevated
            Accent =
                { dark.Accent with
                    Primary = accent
                    Hover = accentHover
                    Subtle =
                        { R = accent.R
                          G = accent.G
                          B = accent.B
                          A = 56uy } }
            Text =
                { dark.Text with
                    Primary =
                        { dark.Text.Primary with
                            FontFamily = bodyFamily
                            Size = 14f
                            Color = textMain }
                    Secondary =
                        { dark.Text.Secondary with
                            FontFamily = bodyFamily
                            Size = 13f
                            Color = textSub }
                    Muted =
                        { dark.Text.Muted with
                            FontFamily = bodyFamily
                            Size = 12f
                            Color = textMuted }
                    Dim =
                        { dark.Text.Dim with
                            FontFamily = bodyFamily
                            Size = 11f
                            Color = textDim }
                    OnAccent =
                        { dark.Text.OnAccent with
                            FontFamily = bodyFamily
                            Color = onAccent } }
            Danger = danger
            Success = success
            Warning = warning
            Info = accentAlt
            Border = { Default = border; Width = 1f }
            CornerRadius = 8f
            Chrome =
                { dark.Chrome with
                    MenuBar = bgSidebar
                    Toolbar = bgCard
                    Sidebar = bgSidebar
                    StatusBar = bgSidebar
                    Canvas = bgMain
                    Border = border }
            Interactive =
                { dark.Interactive with
                    HoverBackground = bgCardHover
                    PressedBackground = bgElevated
                    HoverBorder = borderLight
                    PressedBorder = borderStrong }
            Input =
                { dark.Input with
                    Background = bgSubtle
                    Border = border
                    Text = textMain
                    Placeholder = textDim
                    Caret = accent
                    Selection =
                        { R = accent.R
                          G = accent.G
                          B = accent.B
                          A = 64uy }
                    SelectionText = textMain
                    HoverBorder = borderLight
                    FocusBorder = accent
                    Height = 38f
                    Radius = 8f }
            Table =
                { dark.Table with
                    HeaderBackground = bgElevated
                    HeaderText = textMuted
                    RowBackground = bgCard
                    AlternateRowBackground = bgSubtle
                    RowText = textSub
                    Grid =
                        { R = border.R
                          G = border.G
                          B = border.B
                          A = 120uy }
                    SelectedBackground =
                        { R = accent.R
                          G = accent.G
                          B = accent.B
                          A = 40uy }
                    SelectedText = textMain } }
