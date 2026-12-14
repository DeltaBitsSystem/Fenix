namespace FootballEngine

/// The night palette the match HUD and the play-reading overlay paint with. The values are the client's default
/// theme, kept here so the viewer draws the same colours without depending on any UI toolkit.
module Theme =
    type ColorTokens =
        { Canvas: string
          Surface1: string
          BorderSubtle: string
          TextPrimary: string
          TextSecondary: string
          Accent: string
          Warning: string
          Negative: string }

    type TypographyTokens = { Family: string }

    type RadiusTokens = { Panel: float }

    type ThemeTokens =
        { Colors: ColorTokens
          Typography: TypographyTokens
          Radii: RadiusTokens }

    let defaultTokens =
        { Colors =
            { Canvas = "#0D0F12"
              Surface1 = "#111418"
              BorderSubtle = "#252A33"
              TextPrimary = "#F2EFE9"
              TextSecondary = "#D0CCC4"
              Accent = "#E2B448"
              Warning = "#E8A838"
              Negative = "#E85662" }
          Typography = { Family = "Inter" }
          Radii = { Panel = 4.0 } }

    /// The client replaces this when the player changes the theme; the HUD redraws on the next frame.
    let currentTokens: ThemeTokens ref = ref defaultTokens
