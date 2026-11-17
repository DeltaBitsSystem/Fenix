namespace Fenix.Dsl

open System
open Fenix.Core

module Themes =
    let private mix (weight: float32) (over: Color) (under: Color) =
        let weight = max 0f (min 1f weight)
        let alpha = float over.A / 255.0

        let channel (top: byte) (bottom: byte) =
            byte (Math.Round(float top * alpha * float weight + float bottom * (1.0 - alpha * float weight)))

        { R = channel over.R under.R
          G = channel over.G under.G
          B = channel over.B under.B
          A = 255uy }

    let private onColor background =
        if Contrast.ratio Color.White background >= Contrast.NormalTextRatio then
            Color.White
        else
            Color.Black

    let private withSelected (accentColor: Color) (onAccent: Color) (style: ThemeControl) =
        { style with
            Selected =
                { Background = accentColor
                  Foreground = onAccent
                  Border = accentColor }
            Focus =
                { style.Focus with
                    Border = accentColor } }

    let private typography (text: ThemeText) (uiFamily: string) (monoFamily: string) =
        { Display =
            { FontFamily = uiFamily
              Size = 24f
              Color = text.Primary.Color
              Bold = true
              Italic = false }
          Title =
            { FontFamily = uiFamily
              Size = 20f
              Color = text.Primary.Color
              Bold = true
              Italic = false }
          Heading =
            { FontFamily = uiFamily
              Size = 16f
              Color = text.Primary.Color
              Bold = true
              Italic = false }
          Body = text.Primary
          Label =
            { FontFamily = uiFamily
              Size = 12f
              Color = text.Secondary.Color
              Bold = false
              Italic = false }
          Caption =
            { FontFamily = uiFamily
              Size = 11f
              Color = text.Muted.Color
              Bold = false
              Italic = false }
          Code =
            { FontFamily = monoFamily
              Size = 13f
              Color = text.Primary.Color
              Bold = false
              Italic = false }
          UiFamily = uiFamily
          MonoFamily = monoFamily }

    let dark = ExtendedTheme.Default

    let light =
        let textPrimary: ThemeTextStyle =
            { FontFamily = "Inter"
              Size = 16f
              Color = Color.rgb 17uy 24uy 39uy
              Bold = false
              Italic = false }

        let textSecondary: ThemeTextStyle =
            { FontFamily = "Inter"
              Size = 14f
              Color = Color.rgb 75uy 85uy 99uy
              Bold = false
              Italic = false }

        let textMuted: ThemeTextStyle =
            { FontFamily = "Inter"
              Size = 12f
              Color = Color.rgb 107uy 114uy 128uy
              Bold = false
              Italic = false }

        let textDim: ThemeTextStyle =
            { FontFamily = "Inter"
              Size = 14f
              Color = Color.rgb 31uy 41uy 55uy
              Bold = false
              Italic = false }

        let textOnAccent: ThemeTextStyle =
            { FontFamily = "Inter"
              Size = 14f
              Color = Color.White
              Bold = false
              Italic = false }

        let text: ThemeText =
            { Primary = textPrimary
              Secondary = textSecondary
              Muted = textMuted
              Dim = textDim
              OnAccent = textOnAccent }

        let background = Color.rgb 246uy 247uy 249uy
        let surface = Color.rgb 255uy 255uy 255uy
        let surfaceRaised = Color.rgb 241uy 243uy 245uy
        let border = Color.rgb 226uy 230uy 235uy
        let accent = Color.rgb 37uy 99uy 235uy
        let accentHover = Color.rgb 29uy 78uy 216uy
        let accentSubtle = Color.rgb 219uy 234uy 254uy
        let hoverBackground = Color.rgb 233uy 236uy 240uy
        let pressedBackground = Color.rgb 226uy 230uy 235uy
        let disabledBackground = Color.rgb 244uy 246uy 248uy
        let disabledForeground = Color.rgb 148uy 158uy 171uy
        let metrics = ThemeMetrics.Comfortable
        let transparent = Color.Transparent

        let state background foreground border =
            { Background = background
              Foreground = foreground
              Border = border }

        let controlBackground = Color.rgb 255uy 255uy 255uy

        let button =
            ThemeControl.create
                (state transparent textPrimary.Color transparent)
                (state hoverBackground textPrimary.Color accent)
                (state pressedBackground textPrimary.Color accentHover)
                (state accent textOnAccent.Color accent)
                (state disabledBackground disabledForeground disabledForeground)
                (state transparent textPrimary.Color accent)
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.ButtonHeight
                0f

        let textField =
            ThemeControl.simple
                controlBackground
                textPrimary.Color
                border
                controlBackground
                surfaceRaised
                accentSubtle
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.InputHeight
                0f

        let check =
            ThemeControl.simple
                transparent
                textPrimary.Color
                border
                hoverBackground
                pressedBackground
                accent
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                Edges.Zero
                metrics.CheckboxSize
                metrics.CheckboxSize

        let menuItem =
            ThemeControl.simple
                transparent
                textDim.Color
                transparent
                hoverBackground
                pressedBackground
                accent
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.MenuItemHeight
                0f

        let tab =
            ThemeControl.simple
                transparent
                textSecondary.Color
                transparent
                hoverBackground
                pressedBackground
                accent
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                (Edges.Uniform 8f)
                metrics.TabHeight
                0f

        let tableRow =
            ThemeControl.simple
                controlBackground
                textPrimary.Color
                transparent
                surfaceRaised
                hoverBackground
                accentSubtle
                disabledBackground
                disabledForeground
                accent
                0f
                Edges.Zero
                metrics.ButtonHeight
                0f

        let treeItem =
            ThemeControl.simple
                transparent
                textPrimary.Color
                transparent
                surfaceRaised
                hoverBackground
                accentSubtle
                disabledBackground
                disabledForeground
                accent
                metrics.ControlRadius
                (Edges.Uniform 4f)
                metrics.ButtonHeight
                0f

        let tooltip =
            ThemeControl.simple
                (Color.rgb 30uy 41uy 59uy)
                (Color.rgb 248uy 250uy 252uy)
                (Color.rgb 51uy 65uy 85uy)
                (Color.rgb 30uy 41uy 59uy)
                (Color.rgb 30uy 41uy 59uy)
                (Color.rgb 30uy 41uy 59uy)
                (Color.rgb 51uy 65uy 85uy)
                (Color.rgb 148uy 163uy 184uy)
                accent
                metrics.ControlRadius
                (Edges.Uniform 8f)
                24f
                0f

        { ExtendedTheme.Default with
            Name = "Fenix Light"
            Variant = Light
            Background = background
            Surface = surface
            SurfaceRaised = surfaceRaised
            Accent =
                { Primary = accent
                  Hover = accentHover
                  Subtle = accentSubtle }
            Text = text
            Border = { Default = border; Width = 1f }
            Danger = Color.rgb 220uy 38uy 38uy
            Success = Color.rgb 22uy 163uy 74uy
            Warning = Color.rgb 217uy 119uy 6uy
            Info = Color.rgb 2uy 132uy 199uy
            Input =
                { Background = controlBackground
                  Border = border
                  Text = textPrimary.Color
                  Placeholder = textSecondary.Color
                  Caret = textPrimary.Color
                  Selection = accentSubtle
                  SelectionText = Color.rgb 30uy 58uy 138uy
                  HoverBorder = Color.rgb 148uy 163uy 184uy
                  FocusBorder = accent
                  DisabledBackground = disabledBackground
                  DisabledText = disabledForeground
                  Height = metrics.InputHeight
                  Radius = metrics.ControlRadius
                  Padding = Edges.Uniform 8f }
            Slider =
                { Track = Color.rgb 226uy 232uy 240uy
                  Fill = accent
                  Thumb = Color.White
                  ThumbHover = surfaceRaised
                  ThumbPressed = pressedBackground
                  DisabledTrack = disabledBackground
                  DisabledFill = border
                  DisabledThumb = disabledForeground
                  Height = metrics.SliderHeight
                  ThumbSize = metrics.SliderThumb }
            Interactive =
                { HoverBackground = hoverBackground
                  PressedBackground = pressedBackground
                  HoverBorder = accent
                  PressedBorder = accentHover
                  DisabledBackground = disabledBackground
                  DisabledForeground = disabledForeground }
            Editor =
                { Background = controlBackground
                  Gutter = surfaceRaised
                  GutterBorder = border
                  CurrentLine = Color.rgba 17uy 24uy 39uy 8uy
                  Selection = Color.rgba 37uy 99uy 235uy 35uy
                  LineNumber = Color.rgb 148uy 158uy 171uy
                  ActiveLineNumber = Color.rgb 75uy 85uy 99uy
                  Cursor = accent
                  IndentGuide = Color.rgba 17uy 24uy 39uy 10uy }
            Chrome =
                { MenuBar = surface
                  Toolbar = surfaceRaised
                  Sidebar = Color.rgb 248uy 249uy 251uy
                  StatusBar = surface
                  Canvas = background
                  Border = border }
            Typography = typography text "Inter" "JetBrains Mono"
            Metrics = metrics
            Button = button
            TextField = textField
            Checkbox = check
            RadioButton =
                { check with
                    Radius = metrics.RadioSize / 2f }
            MenuItem = menuItem
            Tab = tab
            TableRow = tableRow
            TreeItem = treeItem
            Tooltip = tooltip
            Dialog =
                { Surface = surface
                  TitleBackground = surfaceRaised
                  TitleText = textPrimary.Color
                  BodyText = textSecondary.Color
                  Scrim = Color.rgba 0uy 0uy 0uy 80uy
                  Border = border
                  Radius = metrics.ControlRadius }
            Scrollbar =
                { Track = Color.rgb 226uy 232uy 240uy
                  Thumb = Color.rgb 148uy 163uy 184uy
                  ThumbHover = Color.rgb 100uy 116uy 139uy
                  ThumbPressed = accent
                  Width = metrics.ScrollbarWidth
                  Radius = 4f }
            Table =
                { HeaderBackground = surfaceRaised
                  HeaderText = textSecondary.Color
                  RowBackground = surface
                  AlternateRowBackground = background
                  RowText = textPrimary.Color
                  Grid = Color.rgb 226uy 232uy 240uy
                  SelectedBackground = accentSubtle
                  SelectedText = Color.rgb 30uy 58uy 138uy }
            Syntax =
                { Keyword = Color.rgb 124uy 58uy 237uy
                  StringLiteral = Color.rgb 180uy 83uy 9uy
                  Comment = Color.rgb 21uy 128uy 61uy
                  NumberLiteral = Color.rgb 3uy 105uy 161uy
                  TypeName = Color.rgb 15uy 118uy 110uy
                  FunctionName = Color.rgb 161uy 98uy 7uy
                  Operator = Color.rgb 51uy 65uy 85uy
                  Punctuation = Color.rgb 100uy 116uy 139uy
                  Attribute = Color.rgb 147uy 51uy 234uy
                  MultiLineComment = Color.rgb 21uy 128uy 61uy
                  MultiLineString = Color.rgb 180uy 83uy 9uy
                  QuotedIdentifier = Color.rgb 161uy 98uy 7uy
                  LineNumber = Color.rgb 148uy 163uy 184uy
                  CurrentLine = Color.rgba 15uy 23uy 42uy 8uy
                  Selection = Color.rgba 37uy 99uy 235uy 40uy
                  Gutter = surfaceRaised }
            Diff =
                { Addition = Color.rgb 22uy 163uy 74uy
                  Deletion = Color.rgb 220uy 38uy 38uy
                  Hunk = accent
                  Header = textPrimary.Color
                  Context = textSecondary.Color }
            Output =
                { Info = Color.rgb 2uy 132uy 199uy
                  Success = Color.rgb 22uy 163uy 74uy
                  Warning = Color.rgb 217uy 119uy 6uy
                  Error = Color.rgb 220uy 38uy 38uy
                  Text = textPrimary.Color
                  Background = background }
            Terminal =
                { Background = Color.rgb 255uy 255uy 255uy
                  Foreground = Color.rgb 31uy 41uy 55uy
                  Cursor = accent
                  CursorText = Color.White
                  Selection = Color.rgba 37uy 99uy 235uy 60uy
                  SelectionText = Color.rgb 17uy 24uy 39uy
                  Black = Color.rgb 30uy 30uy 30uy
                  Red = Color.rgb 197uy 15uy 31uy
                  Green = Color.rgb 22uy 130uy 93uy
                  Yellow = Color.rgb 154uy 103uy 0uy
                  Blue = Color.rgb 0uy 92uy 197uy
                  Magenta = Color.rgb 130uy 80uy 223uy
                  Cyan = Color.rgb 0uy 123uy 138uy
                  White = Color.rgb 110uy 119uy 129uy
                  BrightBlack = Color.rgb 87uy 96uy 106uy
                  BrightRed = Color.rgb 220uy 38uy 38uy
                  BrightGreen = Color.rgb 22uy 163uy 74uy
                  BrightYellow = Color.rgb 202uy 138uy 4uy
                  BrightBlue = Color.rgb 37uy 99uy 235uy
                  BrightMagenta = Color.rgb 147uy 51uy 234uy
                  BrightCyan = Color.rgb 14uy 116uy 144uy
                  BrightWhite = Color.rgb 17uy 24uy 39uy
                  FontFamily = "JetBrains Mono"
                  FontSize = 13f
                  LineHeight = 1.3f
                  Padding = 8f }
            Icons =
                { Tint = textSecondary.Color
                  HoverTint = textPrimary.Color
                  DisabledTint = disabledForeground
                  Size = 24f }
            Focus =
                { Color = accent
                  Width = metrics.FocusWidth
                  Offset = 1f
                  Radius = metrics.ControlRadius }
            Overlay = Color.rgba 0uy 0uy 0uy 80uy
            Grid = Color.rgba 100uy 116uy 139uy 28uy }

    let ofVariant variant =
        match variant with
        | Light -> light
        | Dark -> dark

    let withAccent (accent: Color) (theme: Theme) =
        let hover =
            if theme.Variant = Dark then
                mix 0.18f accent Color.Black
            else
                mix 0.18f accent Color.White

        let subtle =
            if theme.Variant = Dark then
                mix 0.28f accent theme.Surface
            else
                mix 0.18f accent theme.Surface

        let onAccent = onColor accent

        let applied =
            { theme.Accent with
                Primary = accent
                Hover = hover
                Subtle = subtle }

        { theme with
            Accent = applied
            Text =
                { theme.Text with
                    OnAccent =
                        { theme.Text.OnAccent with
                            Color = onAccent } }
            Button = withSelected accent onAccent theme.Button
            TextField = withSelected accent onAccent theme.TextField
            Checkbox = withSelected accent onAccent theme.Checkbox
            RadioButton = withSelected accent onAccent theme.RadioButton
            MenuItem = withSelected accent onAccent theme.MenuItem
            Tab = withSelected accent onAccent theme.Tab
            TableRow = withSelected accent onAccent theme.TableRow
            TreeItem = withSelected accent onAccent theme.TreeItem
            Input =
                { theme.Input with
                    HoverBorder = accent
                    FocusBorder = accent
                    Selection = Color.rgba accent.R accent.G accent.B 70uy }
            Slider = { theme.Slider with Fill = accent }
            Interactive =
                { theme.Interactive with
                    HoverBorder = accent
                    PressedBorder = hover }
            Table =
                { theme.Table with
                    SelectedBackground = subtle }
            Focus = { theme.Focus with Color = accent }
            Diff = { theme.Diff with Hunk = accent }
            Scrollbar =
                { theme.Scrollbar with
                    ThumbPressed = accent } }

    let withDensity (density: ThemeDensity) (theme: Theme) =
        let metrics =
            match density with
            | Compact -> ThemeMetrics.Compact
            | Comfortable -> ThemeMetrics.Comfortable

        { theme with
            Density = density
            Metrics = metrics
            CornerRadius = metrics.ControlRadius
            Gap = metrics.SpacingMd
            Button =
                { theme.Button with
                    Radius = metrics.ControlRadius
                    MinHeight = metrics.ButtonHeight }
            TextField =
                { theme.TextField with
                    Radius = metrics.ControlRadius
                    MinHeight = metrics.InputHeight }
            Checkbox =
                { theme.Checkbox with
                    MinHeight = metrics.CheckboxSize
                    MinWidth = metrics.CheckboxSize }
            RadioButton =
                { theme.RadioButton with
                    MinHeight = metrics.RadioSize
                    MinWidth = metrics.RadioSize }
            MenuItem =
                { theme.MenuItem with
                    MinHeight = metrics.MenuItemHeight }
            Tab =
                { theme.Tab with
                    MinHeight = metrics.TabHeight }
            TableRow =
                { theme.TableRow with
                    MinHeight = metrics.ButtonHeight }
            TreeItem =
                { theme.TreeItem with
                    MinHeight = metrics.ButtonHeight }
            Input =
                { theme.Input with
                    Height = metrics.InputHeight
                    Radius = metrics.ControlRadius }
            Slider =
                { theme.Slider with
                    Height = metrics.SliderHeight
                    ThumbSize = metrics.SliderThumb }
            Scrollbar =
                { theme.Scrollbar with
                    Width = metrics.ScrollbarWidth }
            Focus =
                { theme.Focus with
                    Width = metrics.FocusWidth } }

    let defaultSettings =
        { Variant = Dark
          Accent = Color.rgb 37uy 99uy 235uy
          Density = Comfortable }

    let resolve (settings: ThemeSettings) =
        ofVariant settings.Variant
        |> withAccent settings.Accent
        |> withDensity settings.Density

    let tryAccent (value: string) =
        let text = if isNull value then "" else value.Trim()

        let parseHex (hex: string) =
            let channel index =
                Byte.TryParse(
                    hex.Substring(index, 2),
                    Globalization.NumberStyles.HexNumber,
                    Globalization.CultureInfo.InvariantCulture
                )

            match channel 0, channel 2, channel 4 with
            | (true, red), (true, green), (true, blue) -> Some(Color.rgb red green blue)
            | _ -> None

        if text.StartsWith "#" && text.Length = 7 then
            parseHex (text.Substring 1)
        elif text.StartsWith "#" && text.Length = 4 then
            let expanded =
                text.Substring 1
                |> Seq.collect (fun character -> [ character; character ])
                |> Array.ofSeq
                |> String

            parseHex expanded
        else
            None

    let accentPresets =
        [ "Azul", Color.rgb 37uy 99uy 235uy
          "Verde", Color.rgb 22uy 163uy 74uy
          "Violeta", Color.rgb 124uy 58uy 237uy
          "Naranja", Color.rgb 234uy 88uy 12uy
          "Rosa", Color.rgb 219uy 39uy 119uy ]
