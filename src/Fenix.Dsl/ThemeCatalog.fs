namespace Fenix.Dsl

open Fenix.Core

module Themes =
    let dark = Theme.Default
    let light = ThemeRecipe.build ThemeRecipe.paper
    let graphite = ThemeRecipe.build ThemeRecipe.graphite

    let private recipeOf (theme: Theme) =
        ThemeRecipe.tryFind theme.Name
        |> Option.defaultValue (
            if theme.Variant = Dark then
                ThemeRecipe.ember
            else
                ThemeRecipe.paper
        )

    let withAccent (accent: Color) (theme: Theme) =
        ThemeRecipe.build
            { recipeOf theme with
                Accent = accent
                Density = theme.Density }

    let withDensity (density: ThemeDensity) (theme: Theme) =
        ThemeRecipe.build
            { recipeOf theme with
                Accent = theme.Accent.Primary
                Density = density }

    let defaultSettings =
        { Recipe = ThemeRecipe.ember.Name
          Accent = ThemeRecipe.ember.Accent
          Density = ThemeRecipe.ember.Density }

    let settingsFor (recipe: ThemeRecipe) =
        { Recipe = recipe.Name
          Accent = recipe.Accent
          Density = recipe.Density }

    let resolve (settings: ThemeSettings) =
        let recipe =
            ThemeRecipe.tryFind settings.Recipe |> Option.defaultValue ThemeRecipe.ember

        ThemeRecipe.build
            { recipe with
                Accent = settings.Accent
                Density = settings.Density }

    /// An opaque `#rgb` or `#rrggbb` accent; anything else is rejected.
    let tryAccent (value: string) =
        let text = if isNull value then "" else value.Trim()

        if text.StartsWith "#" && (text.Length = 4 || text.Length = 7) then
            Color.tryHex text
        else
            None

    let accentPresets =
        [ "Brasa", ThemeRecipe.ember.Accent
          "Azul", ThemeRecipe.paper.Accent
          "Turquesa", ThemeRecipe.graphite.Accent
          "Verde", Color.rgb 22uy 163uy 74uy
          "Violeta", Color.rgb 124uy 58uy 237uy
          "Rosa", Color.rgb 219uy 39uy 119uy ]
