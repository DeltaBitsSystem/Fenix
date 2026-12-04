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

    let private mix (weight: float) (over: Color) (under: Color) =
        let channel (top: byte) (bottom: byte) =
            byte (Math.Round(float top * weight + float bottom * (1.0 - weight)))

        Color.rgb (channel over.R under.R) (channel over.G under.G) (channel over.B under.B)

    let private withAlpha (alpha: byte) (color: Color) =
        Color.rgba color.R color.G color.B alpha

    type private Ramp =
        { Background: float
          Surface: float
          Raised: float
          Hover: float
          Pressed: float
          Border: float
          Disabled: float
          Primary: float
          Dim: float
          Secondary: float
          Muted: float
          DisabledText: float
          Tooltip: float
          TooltipText: float
          Status: float
          StatusChroma: float
          Syntax: float
          SyntaxChroma: float
          Ansi: float
          AnsiBright: float }

    let private darkRamp =
        { Background = 0.165
          Surface = 0.19
          Raised = 0.225
          Hover = 0.26
          Pressed = 0.21
          Border = 0.29
          Disabled = 0.2
          Primary = 0.93
          Dim = 0.86
          Secondary = 0.76
          Muted = 0.66
          DisabledText = 0.5
          Tooltip = 0.32
          TooltipText = 0.95
          Status = 0.74
          StatusChroma = 0.15
          Syntax = 0.8
          SyntaxChroma = 0.12
          Ansi = 0.72
          AnsiBright = 0.82 }

    let private lightRamp =
        { Background = 0.975
          Surface = 1.0
          Raised = 0.955
          Hover = 0.93
          Pressed = 0.905
          Border = 0.9
          Disabled = 0.965
          Primary = 0.22
          Dim = 0.32
          Secondary = 0.43
          Muted = 0.5
          DisabledText = 0.68
          Tooltip = 0.27
          TooltipText = 0.97
          Status = 0.5
          StatusChroma = 0.16
          Syntax = 0.47
          SyntaxChroma = 0.15
          Ansi = 0.5
          AnsiBright = 0.42 }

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

    let private textStyle family size color : ThemeTextStyle =
        { FontFamily = family
          Size = size
          Color = color
          Bold = false
          Italic = false }

    let build (recipe: ThemeRecipe) : Theme =
        let ramp = if recipe.Variant = Dark then darkRamp else lightRamp

        let neutral lightness =
            Oklch.toColor lightness recipe.NeutralChroma recipe.NeutralHue

        let tinted lightness =
            Oklch.toColor lightness (recipe.NeutralChroma * 0.5) recipe.NeutralHue

        let background = neutral ramp.Background
        let surface = neutral ramp.Surface
        let raised = neutral ramp.Raised
        let hover = neutral ramp.Hover
        let pressed = neutral ramp.Pressed
        let border = neutral ramp.Border
        let disabledBackground = neutral ramp.Disabled
        let primaryText = tinted ramp.Primary
        let dimText = tinted ramp.Dim
        let secondaryText = tinted ramp.Secondary
        let mutedText = tinted ramp.Muted
        let disabledText = tinted ramp.DisabledText

        let accent = accessibleAccent recipe.Variant background recipe.Accent
        let accentLightness, accentChroma, accentHue = Oklch.ofColor accent
        let accentShift = if recipe.Variant = Dark then 0.06 else -0.06

        let accentHover =
            Oklch.toColor (accentLightness + accentShift) accentChroma accentHue

        let accentSubtle = mix (if recipe.Variant = Dark then 0.22 else 0.14) accent surface

        let onAccent =
            [ Color.White; neutral 0.16; Color.Black ]
            |> List.find (fun candidate ->
                candidate = Color.Black
                || Contrast.ratio candidate accent >= Contrast.NormalTextRatio)

        let status hue =
            Oklch.toColor ramp.Status ramp.StatusChroma hue

        let danger = status 25.0
        let success = status 150.0
        let warning = status 75.0
        let info = status 235.0

        let syntax offset =
            Oklch.toColor ramp.Syntax ramp.SyntaxChroma ((accentHue + offset) % 360.0)

        let ansi lightness hue =
            Oklch.toColor lightness ramp.StatusChroma hue

        let metrics =
            let baseline =
                match recipe.Density with
                | Compact -> ThemeMetrics.Compact
                | Comfortable -> ThemeMetrics.Comfortable

            { baseline with
                ControlRadius = recipe.Radius }

        let ui = recipe.UiFamily
        let primary = textStyle ui 16f primaryText
        let secondary = textStyle ui 14f secondaryText
        let muted = textStyle ui 12f mutedText

        let text =
            { Primary = primary
              Secondary = secondary
              Muted = muted
              Dim = textStyle ui 14f dimText
              OnAccent = textStyle ui 14f onAccent }

        let heading size color : ThemeTextStyle =
            { textStyle ui size color with
                Bold = true }

        let typography =
            { Display = heading 24f primaryText
              Title = heading 20f primaryText
              Heading = heading 16f primaryText
              Body = primary
              Label = textStyle ui 12f secondaryText
              Caption = textStyle ui 11f mutedText
              Code = textStyle recipe.MonoFamily 13f primaryText
              UiFamily = ui
              MonoFamily = recipe.MonoFamily }

        let state background foreground border =
            { Background = background
              Foreground = foreground
              Border = border }

        let transparent = Color.Transparent

        let selectedText =
            if recipe.Variant = Dark then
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

        let button =
            ThemeControl.create
                (state raised primaryText border)
                (state hover primaryText mutedText)
                (state pressed primaryText accent)
                (state accent onAccent accent)
                (state disabledBackground disabledText disabledText)
                (state raised primaryText accent)
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.ButtonHeight
                0f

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

        let overlay = Color.rgba 0uy 0uy 0uy (if recipe.Variant = Dark then 160uy else 80uy)

        let tooltipBackground = neutral ramp.Tooltip
        let tooltipText = tinted ramp.TooltipText

        { Name = recipe.Name
          Variant = recipe.Variant
          Density = recipe.Density
          Background = background
          Surface = surface
          SurfaceRaised = raised
          Accent =
            { Primary = accent
              Hover = accentHover
              Subtle = accentSubtle }
          Text = text
          Border = { Default = border; Width = 1f }
          BorderWidth = metrics.BorderWidth
          Danger = danger
          Success = success
          Warning = warning
          Info = info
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
              ThumbPressed = accentHover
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
            { MenuBar = background
              Toolbar = background
              Sidebar = background
              StatusBar = background
              Canvas = surface
              Border = border }
          Typography = typography
          Metrics = metrics
          Button = button
          GhostButton =
            control
                transparent
                hover
                raised
                primaryText
                metrics.ControlRadius
                (Edges.Uniform 6f)
                metrics.ButtonHeight
                0f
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
                tooltipBackground
                tooltipText
                tooltipBackground
                tooltipBackground
                tooltipBackground
                tooltipBackground
                tooltipBackground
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
            { Addition = success
              Deletion = danger
              Hunk = accent
              Header = primaryText
              Context = secondaryText }
          Output =
            { Info = info
              Success = success
              Warning = warning
              Error = danger
              Text = primaryText
              Background = surface }
          Terminal =
            { Background = surface
              Foreground = primaryText
              Cursor = accent
              CursorText = onAccent
              Selection = withAlpha 90uy accent
              SelectionText = primaryText
              Black = neutral (if recipe.Variant = Dark then 0.3 else 0.25)
              Red = ansi ramp.Ansi 25.0
              Green = ansi ramp.Ansi 145.0
              Yellow = ansi ramp.Ansi 90.0
              Blue = ansi ramp.Ansi 255.0
              Magenta = ansi ramp.Ansi 325.0
              Cyan = ansi ramp.Ansi 200.0
              White = neutral (if recipe.Variant = Dark then 0.8 else 0.55)
              BrightBlack = neutral (if recipe.Variant = Dark then 0.5 else 0.4)
              BrightRed = ansi ramp.AnsiBright 25.0
              BrightGreen = ansi ramp.AnsiBright 145.0
              BrightYellow = ansi ramp.AnsiBright 90.0
              BrightBlue = ansi ramp.AnsiBright 255.0
              BrightMagenta = ansi ramp.AnsiBright 325.0
              BrightCyan = ansi ramp.AnsiBright 200.0
              BrightWhite = neutral (if recipe.Variant = Dark then 0.96 else 0.18)
              FontFamily = recipe.MonoFamily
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

[<AutoOpen>]
module ThemeDefaults =
    let private defaultTheme = ThemeRecipe.build ThemeRecipe.ember

    type Theme with

        static member Default = defaultTheme
