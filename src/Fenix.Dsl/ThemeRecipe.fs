namespace Fenix.Dsl

open System
open Fenix.Core

module Oklch =
    let private toLinear (channel: byte) =
        let value = float channel / 255.0

        if value <= 0.04045 then
            value / 12.92
        else
            Math.Pow((value + 0.055) / 1.055, 2.4)

    let private toGamma (value: float) =
        if value <= 0.0031308 then
            12.92 * value
        else
            1.055 * Math.Pow(value, 1.0 / 2.4) - 0.055

    let ofColor (color: Color) =
        let r = toLinear color.R
        let g = toLinear color.G
        let b = toLinear color.B
        let l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b)
        let m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b)
        let s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
        let lightness = 0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s
        let a = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s
        let bb = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s
        let hue = (Math.Atan2(bb, a) * 180.0 / Math.PI + 360.0) % 360.0
        lightness, Math.Sqrt(a * a + bb * bb), hue

    let private linearRgb lightness chroma hue =
        let radians = hue * Math.PI / 180.0
        let a = chroma * Math.Cos radians
        let b = chroma * Math.Sin radians
        let l = Math.Pow(lightness + 0.3963377774 * a + 0.2158037573 * b, 3.0)
        let m = Math.Pow(lightness - 0.1055613458 * a - 0.0638541728 * b, 3.0)
        let s = Math.Pow(lightness - 0.0894841775 * a - 1.2914855480 * b, 3.0)

        4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
        -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
        -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s

    let private inGamut (r, g, b) =
        let inside value = value >= -0.0001 && value <= 1.0001
        inside r && inside g && inside b

    let toColor lightness chroma hue =
        let lightness = Math.Clamp(lightness, 0.0, 1.0)
        let mutable low = 0.0
        let mutable high = max chroma 0.0

        if not (inGamut (linearRgb lightness high hue)) then
            for _ in 1..20 do
                let middle = (low + high) / 2.0

                if inGamut (linearRgb lightness middle hue) then
                    low <- middle
                else
                    high <- middle

            high <- low

        let r, g, b = linearRgb lightness high hue

        let channel value =
            byte (Math.Round(Math.Clamp(toGamma value, 0.0, 1.0) * 255.0))

        Color.rgb (channel r) (channel g) (channel b)

type ThemeRecipe =
    { Name: string
      Variant: ThemeVariant
      NeutralHue: float
      NeutralChroma: float
      Accent: Color
      Radius: float32
      Density: ThemeDensity
      UiFamily: string
      MonoFamily: string }

[<CompilationRepresentation(CompilationRepresentationFlags.ModuleSuffix)>]
module Theme =
    let internal mix (weight: float) (over: Color) (under: Color) =
        let channel (top: byte) (bottom: byte) =
            byte (Math.Round(float top * weight + float bottom * (1.0 - weight)))

        Color.rgba (channel over.R under.R) (channel over.G under.G) (channel over.B under.B) under.A

    let internal withAlpha (alpha: byte) (color: Color) =
        Color.rgba color.R color.G color.B alpha

    let private textStyle family size color : ThemeTextStyle =
        { FontFamily = family
          Size = size
          Color = color
          Bold = false
          Italic = false }

    /// Derives every control style from a palette. Density picks the metrics; `radius` rounds controls.
    let fromPalette (name: string) (density: ThemeDensity) (radius: float32) (palette: ThemePalette) : Theme =
        let dark = palette.Variant = Dark
        let background = palette.Background
        let surface = palette.Surface
        let raised = palette.SurfaceRaised
        let hover = palette.Hover
        let pressed = palette.Pressed
        let border = palette.Border
        let disabledBackground = palette.DisabledSurface
        let primaryText = palette.Text
        let secondaryText = palette.TextSecondary
        let mutedText = palette.TextMuted
        let disabledText = palette.DisabledText
        let accent = palette.Accent
        let onAccent = palette.OnAccent
        let _, accentChroma, accentHue = Oklch.ofColor accent
        let accentSubtle = mix (if dark then 0.22 else 0.14) accent surface
        let _, neutralChroma, neutralHue = Oklch.ofColor background

        let neutral lightness =
            Oklch.toColor lightness neutralChroma neutralHue

        let syntax offset =
            Oklch.toColor (if dark then 0.8 else 0.47) (if dark then 0.12 else 0.15) ((accentHue + offset) % 360.0)

        let ansi bright hue =
            let lightness =
                match dark, bright with
                | true, false -> 0.72
                | true, true -> 0.82
                | false, false -> 0.5
                | false, true -> 0.42

            Oklch.toColor lightness (if dark then 0.15 else 0.16) hue

        ignore accentChroma

        let metrics =
            let baseline =
                match density with
                | Compact -> ThemeMetrics.Compact
                | Comfortable -> ThemeMetrics.Comfortable

            { baseline with
                ControlRadius = radius
                CardRadius = radius + 2f }

        let ui = palette.UiFamily

        let text =
            { Primary = textStyle ui 16f primaryText
              Secondary = textStyle ui 14f secondaryText
              Muted = textStyle ui 12f mutedText
              Dim = textStyle ui 12f palette.TextDim
              Faint = textStyle ui 12f palette.TextFaint
              OnAccent = textStyle ui 14f onAccent }

        let heading family size color : ThemeTextStyle =
            { textStyle family size color with
                Bold = true }

        let typography =
            { Display = heading palette.DisplayFamily 24f primaryText
              Title = heading palette.DisplayFamily 20f primaryText
              Heading = heading ui 16f primaryText
              Body = textStyle ui 14f primaryText
              Label = textStyle ui 12f secondaryText
              Caption = textStyle ui 11f mutedText
              Overline = heading ui 10.5f mutedText
              Code = textStyle palette.MonoFamily 13f primaryText
              UiFamily = ui
              DisplayFamily = palette.DisplayFamily
              MonoFamily = palette.MonoFamily
              UppercaseTitles = false }

        let state background foreground border =
            { Background = background
              Foreground = foreground
              Border = border }

        let transparent = Color.Transparent

        let selectedText =
            if dark then
                primaryText
            else
                Oklch.toColor 0.3 0.12 accentHue

        let control normal hoverBackground selectedBackground selectedForeground radius padding minHeight minWidth =
            ThemeControl.create
                (state normal primaryText transparent)
                (state hoverBackground primaryText transparent)
                (state pressed primaryText transparent)
                (state selectedBackground selectedForeground transparent)
                (state disabledBackground disabledText disabledText)
                (state normal primaryText accent)
                radius
                padding
                minHeight
                minWidth

        let disabledButton = state disabledBackground disabledText disabledText

        let button normal hovered pressedState =
            ThemeControl.create
                normal
                hovered
                pressedState
                (state accent onAccent accent)
                disabledButton
                { normal with Border = palette.Accent }
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.ButtonHeight
                0f

        let buttons =
            { Primary =
                button
                    (state accent onAccent accent)
                    (state palette.AccentHover onAccent palette.AccentHover)
                    (state palette.AccentPressed onAccent palette.AccentPressed)
              Secondary =
                button
                    (state raised primaryText palette.BorderStrong)
                    (state hover primaryText mutedText)
                    (state pressed primaryText accent)
              Ghost =
                { control
                      transparent
                      hover
                      raised
                      primaryText
                      metrics.ControlRadius
                      (Edges.Uniform 6f)
                      metrics.ButtonHeight
                      0f with
                    Normal = state transparent secondaryText transparent
                    Disabled = state transparent disabledText transparent }
              Danger =
                button
                    (state palette.Danger onAccent palette.Danger)
                    (state (mix 0.85 palette.Danger primaryText) onAccent palette.Danger)
                    (state (mix 0.8 palette.Danger background) onAccent palette.Danger) }

        let field =
            ThemeControl.create
                (state surface primaryText border)
                (state surface primaryText mutedText)
                (state surface primaryText accent)
                (state accentSubtle selectedText accent)
                (state disabledBackground disabledText disabledText)
                (state surface primaryText accent)
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.InputHeight
                0f

        let check =
            ThemeControl.create
                (state transparent primaryText border)
                (state hover primaryText mutedText)
                (state pressed primaryText accent)
                (state accent onAccent accent)
                (state disabledBackground disabledText disabledText)
                (state transparent primaryText accent)
                metrics.ControlRadius
                Edges.Zero
                metrics.CheckboxSize
                metrics.CheckboxSize

        let overlay = Color.rgba 0uy 0uy 0uy (if dark then 160uy else 80uy)

        { Name = name
          Variant = palette.Variant
          Density = density
          Background = background
          Surface = surface
          SurfaceRaised = raised
          SurfaceSunken = palette.SurfaceSunken
          Accent =
            { Primary = accent
              Hover = palette.AccentHover
              Pressed = palette.AccentPressed
              Subtle = accentSubtle }
          Text = text
          Border =
            { Default = border
              Strong = palette.BorderStrong
              Width = 1f }
          BorderWidth = metrics.BorderWidth
          Danger = palette.Danger
          Success = palette.Success
          Warning = palette.Warning
          Info = palette.Info
          Highlight = palette.Highlight
          CornerRadius = metrics.ControlRadius
          Gap = metrics.SpacingMd
          Input =
            { Background = surface
              Border = border
              Text = primaryText
              Placeholder = secondaryText
              Caret = accent
              Selection = withAlpha 80uy accent
              SelectionText = primaryText
              HoverBorder = mutedText
              FocusBorder = accent
              DisabledBackground = disabledBackground
              DisabledText = disabledText
              Height = metrics.InputHeight
              Radius = metrics.ControlRadius
              Padding = Edges.Uniform 8f }
          Slider =
            { Track = border
              Fill = accent
              Thumb = primaryText
              ThumbHover = Color.White
              ThumbPressed = palette.AccentHover
              DisabledTrack = disabledBackground
              DisabledFill = border
              DisabledThumb = disabledText
              Height = metrics.SliderHeight
              ThumbSize = metrics.SliderThumb }
          Interactive =
            { HoverBackground = hover
              PressedBackground = pressed
              HoverBorder = mutedText
              PressedBorder = accent
              DisabledBackground = disabledBackground
              DisabledForeground = disabledText }
          Chrome =
            { MenuBar = palette.Chrome
              Toolbar = palette.Chrome
              Sidebar = palette.Chrome
              StatusBar = palette.Chrome
              Canvas = surface
              Border = border }
          Typography = typography
          Metrics = metrics
          Buttons = buttons
          TextField = field
          Checkbox = check
          RadioButton =
            { check with
                Radius = metrics.RadioSize / 2f }
          MenuItem =
            control
                transparent
                hover
                accentSubtle
                selectedText
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.MenuItemHeight
                0f
          Tab =
            control transparent hover raised primaryText metrics.ControlRadius (Edges.Uniform 8f) metrics.TabHeight 0f
          TableRow = control surface hover accentSubtle selectedText 0f Edges.Zero metrics.ButtonHeight 0f
          TreeItem =
            control
                transparent
                hover
                accentSubtle
                selectedText
                metrics.ControlRadius
                (Edges.Uniform 4f)
                metrics.ButtonHeight
                0f
          Tooltip =
            ThemeControl.simple
                palette.Tooltip
                palette.TooltipText
                palette.Tooltip
                palette.Tooltip
                palette.Tooltip
                palette.Tooltip
                palette.Tooltip
                disabledText
                accent
                metrics.ControlRadius
                (Edges.Uniform 8f)
                24f
                0f
          Editor =
            { Background = surface
              Gutter = surface
              GutterBorder = surface
              CurrentLine = withAlpha 10uy primaryText
              Selection = withAlpha 70uy accent
              LineNumber = mutedText
              ActiveLineNumber = primaryText
              Cursor = accent
              IndentGuide = withAlpha 18uy primaryText }
          Dialog =
            { Surface = surface
              TitleBackground = surface
              TitleText = primaryText
              BodyText = secondaryText
              Scrim = overlay
              Border = border
              Radius = metrics.ControlRadius + 2f }
          Scrollbar =
            { Track = transparent
              Thumb = border
              ThumbHover = mutedText
              ThumbPressed = accent
              Width = metrics.ScrollbarWidth
              Radius = metrics.ScrollbarWidth / 2f }
          Table =
            { HeaderBackground = background
              HeaderText = secondaryText
              RowBackground = surface
              AlternateRowBackground = mix 0.5 raised surface
              RowText = primaryText
              Grid = border
              SelectedBackground = accentSubtle
              SelectedText = selectedText }
          Syntax =
            { Keyword = syntax 0.0
              StringLiteral = syntax 95.0
              Comment = mutedText
              NumberLiteral = syntax 40.0
              TypeName = syntax 160.0
              FunctionName = syntax 220.0
              Operator = secondaryText
              Punctuation = secondaryText
              Attribute = syntax 300.0
              MultiLineComment = mutedText
              MultiLineString = syntax 95.0
              QuotedIdentifier = syntax 220.0
              LineNumber = mutedText
              CurrentLine = withAlpha 10uy primaryText
              Selection = withAlpha 70uy accent
              Gutter = surface }
          Diff =
            { Addition = palette.Success
              Deletion = palette.Danger
              Hunk = accent
              Header = primaryText
              Context = secondaryText }
          Output =
            { Info = palette.Info
              Success = palette.Success
              Warning = palette.Warning
              Error = palette.Danger
              Text = primaryText
              Background = surface }
          Terminal =
            { Background = surface
              Foreground = primaryText
              Cursor = accent
              CursorText = onAccent
              Selection = withAlpha 90uy accent
              SelectionText = primaryText
              Black = neutral (if dark then 0.3 else 0.25)
              Red = ansi false 25.0
              Green = ansi false 145.0
              Yellow = ansi false 90.0
              Blue = ansi false 255.0
              Magenta = ansi false 325.0
              Cyan = ansi false 200.0
              White = neutral (if dark then 0.8 else 0.55)
              BrightBlack = neutral (if dark then 0.5 else 0.4)
              BrightRed = ansi true 25.0
              BrightGreen = ansi true 145.0
              BrightYellow = ansi true 90.0
              BrightBlue = ansi true 255.0
              BrightMagenta = ansi true 325.0
              BrightCyan = ansi true 200.0
              BrightWhite = neutral (if dark then 0.96 else 0.18)
              FontFamily = palette.MonoFamily
              FontSize = 13f
              LineHeight = 1.3f
              Padding = 8f }
          Icons =
            { Tint = secondaryText
              HoverTint = primaryText
              DisabledTint = disabledText
              Size = 24f }
          Focus =
            { Color = accent
              Width = metrics.FocusWidth
              Offset = 1f
              Radius = metrics.ControlRadius }
          Overlay = overlay
          Grid = withAlpha 28uy mutedText }

module ThemeRecipe =
    let ember =
        { Name = "Ember"
          Variant = Dark
          NeutralHue = 285.0
          NeutralChroma = 0.008
          Accent = Color.rgb 255uy 122uy 69uy
          Radius = 6f
          Density = Comfortable
          UiFamily = "Inter"
          MonoFamily = "JetBrains Mono" }

    let paper =
        { Name = "Paper"
          Variant = Light
          NeutralHue = 85.0
          NeutralChroma = 0.010
          Accent = Color.rgb 43uy 89uy 195uy
          Radius = 4f
          Density = Comfortable
          UiFamily = "Inter"
          MonoFamily = "JetBrains Mono" }

    let graphite =
        { Name = "Graphite"
          Variant = Dark
          NeutralHue = 250.0
          NeutralChroma = 0.022
          Accent = Color.rgb 79uy 209uy 197uy
          Radius = 3f
          Density = Compact
          UiFamily = "Inter"
          MonoFamily = "JetBrains Mono" }

    let stock = [ ember; paper; graphite ]

    let tryFind (name: string) =
        stock
        |> List.tryFind (fun recipe -> String.Equals(recipe.Name, name, StringComparison.OrdinalIgnoreCase))

    type private Ramp =
        { Background: float
          Sunken: float
          Surface: float
          Raised: float
          Hover: float
          Pressed: float
          Border: float
          BorderStrong: float
          Disabled: float
          Primary: float
          Secondary: float
          Muted: float
          Dim: float
          Faint: float
          DisabledText: float
          Tooltip: float
          TooltipText: float
          Status: float
          StatusChroma: float }

    let private darkRamp =
        { Background = 0.165
          Sunken = 0.175
          Surface = 0.19
          Raised = 0.225
          Hover = 0.26
          Pressed = 0.21
          Border = 0.29
          BorderStrong = 0.37
          Disabled = 0.2
          Primary = 0.93
          Secondary = 0.76
          Muted = 0.66
          Dim = 0.6
          Faint = 0.54
          DisabledText = 0.5
          Tooltip = 0.32
          TooltipText = 0.95
          Status = 0.74
          StatusChroma = 0.15 }

    let private lightRamp =
        { Background = 0.975
          Sunken = 0.965
          Surface = 1.0
          Raised = 0.955
          Hover = 0.93
          Pressed = 0.905
          Border = 0.9
          BorderStrong = 0.8
          Disabled = 0.965
          Primary = 0.22
          Secondary = 0.43
          Muted = 0.5
          Dim = 0.55
          Faint = 0.6
          DisabledText = 0.68
          Tooltip = 0.27
          TooltipText = 0.97
          Status = 0.5
          StatusChroma = 0.16 }

    let private accessibleAccent (variant: ThemeVariant) (background: Color) (accent: Color) =
        let lightness, chroma, hue = Oklch.ofColor accent
        let step = if variant = Dark then 0.01 else -0.01

        let rec adjust lightness attempts =
            let candidate = Oklch.toColor lightness chroma hue

            if Contrast.ratio candidate background >= Contrast.LargeTextRatio || attempts = 0 then
                candidate
            else
                adjust (lightness + step) (attempts - 1)

        if Contrast.ratio accent background >= Contrast.LargeTextRatio then
            accent
        else
            adjust lightness 80

    /// The palette a recipe stands for: neutrals on one hue, an accessible accent, status hues.
    let palette (recipe: ThemeRecipe) : ThemePalette =
        let ramp = if recipe.Variant = Dark then darkRamp else lightRamp

        let neutral lightness =
            Oklch.toColor lightness recipe.NeutralChroma recipe.NeutralHue

        let tinted lightness =
            Oklch.toColor lightness (recipe.NeutralChroma * 0.5) recipe.NeutralHue

        let background = neutral ramp.Background
        let accent = accessibleAccent recipe.Variant background recipe.Accent
        let accentLightness, accentChroma, accentHue = Oklch.ofColor accent
        let accentShift = if recipe.Variant = Dark then 0.06 else -0.06

        let onAccent =
            [ Color.White; neutral 0.16; Color.Black ]
            |> List.find (fun candidate ->
                candidate = Color.Black
                || Contrast.ratio candidate accent >= Contrast.NormalTextRatio)

        let status hue =
            Oklch.toColor ramp.Status ramp.StatusChroma hue

        { Variant = recipe.Variant
          Background = background
          Chrome = background
          Surface = neutral ramp.Surface
          SurfaceRaised = neutral ramp.Raised
          SurfaceSunken = neutral ramp.Sunken
          Hover = neutral ramp.Hover
          Pressed = neutral ramp.Pressed
          Border = neutral ramp.Border
          BorderStrong = neutral ramp.BorderStrong
          Text = tinted ramp.Primary
          TextSecondary = tinted ramp.Secondary
          TextMuted = tinted ramp.Muted
          TextDim = tinted ramp.Dim
          TextFaint = tinted ramp.Faint
          Accent = accent
          AccentHover = Oklch.toColor (accentLightness + accentShift) accentChroma accentHue
          AccentPressed = Oklch.toColor (accentLightness - accentShift) accentChroma accentHue
          OnAccent = onAccent
          Info = status 235.0
          Success = status 150.0
          Warning = status 75.0
          Danger = status 25.0
          Highlight = status 350.0
          DisabledSurface = neutral ramp.Disabled
          DisabledText = tinted ramp.DisabledText
          Tooltip = neutral ramp.Tooltip
          TooltipText = tinted ramp.TooltipText
          UiFamily = recipe.UiFamily
          DisplayFamily = recipe.UiFamily
          MonoFamily = recipe.MonoFamily }

    let build (recipe: ThemeRecipe) : Theme =
        Theme.fromPalette recipe.Name recipe.Density recipe.Radius (palette recipe)

[<AutoOpen>]
module ThemeDefaults =
    let private defaultTheme = ThemeRecipe.build ThemeRecipe.ember

    type Theme with

        static member Default = defaultTheme
