namespace Fenix.Controls

open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props

module internal SurfaceDefaults =
    /// Theme values that apply only where the caller set nothing, so props always win.
    let surface (fill: Theme -> Color) (stroke: Theme -> Color option) (radius: Theme -> float32) : Prop =
        themed (fun theme ->
            [ fun element ->
                  { element with
                      Background = element.Background |> Option.orElse (Some { Color = fill theme })
                      Border =
                          element.Border
                          |> Option.orElse (
                              stroke theme
                              |> Option.map (fun color ->
                                  { Width = theme.BorderWidth
                                    Color = color })
                          )
                      CornerRadius = element.CornerRadius |> Option.orElse (Some(radius theme)) } ])

    let upper (element: Element) =
        { element with
            Text = element.Text |> Option.map _.ToUpperInvariant() }

    /// Upper-cases the text when the theme sets titles in capitals.
    let titleCase: Prop =
        themed (fun theme -> [ (if theme.Typography.UppercaseTitles then upper else id) ])

/// Small text roles that every screen needs.
module Label =
    /// A small upper-case caption above a value or a group.
    let overline (content: string) (props: Prop list) : Element =
        text (content.ToUpperInvariant()) ([ textAlign TextAlign.Left; typography _.Overline; textMaxLines 1 ] @ props)

    let title (content: string) (props: Prop list) : Element =
        text
            content
            ([ textAlign TextAlign.Left; typography _.Title; SurfaceDefaults.titleCase ]
             @ props)

    let display (content: string) (props: Prop list) : Element =
        text
            content
            ([ textAlign TextAlign.Left; typography _.Display; SurfaceDefaults.titleCase ]
             @ props)

    let body (content: string) (props: Prop list) : Element =
        text content ([ textAlign TextAlign.Left; typography _.Body ] @ props)

    let muted (content: string) (props: Prop list) : Element =
        text content ([ textAlign TextAlign.Left; typography _.Body; textColor _.Muted ] @ props)

    let caption (content: string) (props: Prop list) : Element =
        text content ([ textAlign TextAlign.Left; typography _.Caption ] @ props)

/// A bordered surface that groups content. Padding and gap come from props.
module Card =
    let create (props: Prop list) (children: Element list) : Element =
        vstack
            ([ SurfaceDefaults.surface _.Surface (fun theme -> Some theme.Border.Default) _.Metrics.CardRadius ]
             @ props)
            children
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Group }

/// A card with a title: either an overline above the content, or a header bar.
module Panel =
    let create (title: string) (props: Prop list) (children: Element list) : Element =
        Card.create
            ([ widthFill
               themed (fun theme -> [ padding theme.Metrics.CardPadding; gap theme.Metrics.SpacingLg ]) ]
             @ props)
            (Label.overline title [ textColor _.Dim ] :: children)

    /// A header bar for `withHeader`: optional icon, title and trailing elements.
    let header (glyph: IconGlyph option) (title: string) (trailing: Element list) : Element =
        hstack
            [ widthFill
              align Align.Center
              themed (fun theme ->
                  [ gap theme.Metrics.SpacingMd
                    paddingHorizontal theme.Metrics.SpacingXl
                    paddingVertical theme.Metrics.SpacingLg
                    background { Color = theme.SurfaceSunken }
                    borderBottom
                        { Width = theme.BorderWidth
                          Color = theme.Border.Default } ]) ]
            [ match glyph with
              | Some glyph ->
                  Icon.view
                      glyph
                      [ width 16f
                        height 16f
                        shrink 0f
                        themed (fun theme -> [ foreground theme.Accent.Primary ]) ]
              | None -> ()
              text
                  (title.ToUpperInvariant())
                  [ textAlign TextAlign.Left
                    typography _.Heading
                    fontSize 12f
                    flex 1f
                    textMaxLines 1 ]
              yield! trailing ]

    /// A card whose first child is a header bar spanning its width; the content brings its own padding.
    let withHeader (header: Element) (props: Prop list) (content: Element list) : Element =
        Card.create ([ widthFill; overflow Overflow.Hidden ] @ props) (header :: content)

/// A thin rule between groups.
module Divider =
    let horizontal (props: Prop list) : Element =
        hstack
            ([ widthFill
               height 1f
               shrink 0f
               themed (fun theme -> [ background { Color = theme.Border.Default } ]) ]
             @ props)
            []

    let vertical (props: Prop list) : Element =
        vstack
            ([ heightFill
               width 1f
               shrink 0f
               themed (fun theme -> [ background { Color = theme.Border.Default } ]) ]
             @ props)
            []

/// A labelled figure: an overline, a large value in a tone, and an optional detail line.
type StatSpec =
    { Label: string
      Value: string
      Tone: Tone
      Icon: IconGlyph option
      Detail: string option
      ValueSize: float32 option }

module Stat =
    let spec (label: string) (value: string) : StatSpec =
        { Label = label
          Value = value
          Tone = Tone.Neutral
          Icon = None
          Detail = None
          ValueSize = None }

    let private valueProps (spec: StatSpec) =
        [ typography _.Title
          textMaxLines 1
          match spec.Tone with
          | Tone.Neutral -> textColor _.Primary
          | tone -> textTone tone
          match spec.ValueSize with
          | Some size -> fontSize size
          | None -> () ]

    let private children (spec: StatSpec) =
        [ match spec.Icon with
          | Some glyph ->
              hstack
                  [ gap 8f; align Align.Center ]
                  [ Icon.view
                        glyph
                        [ width 16f
                          height 16f
                          shrink 0f
                          themed (fun theme -> [ foreground theme.Accent.Primary ]) ]
                    Label.overline spec.Label [ textColor _.Muted ] ]
          | None -> Label.overline spec.Label [ textColor _.Muted ]
          text spec.Value (textAlign TextAlign.Left :: valueProps spec)
          match spec.Detail with
          | Some detail -> Label.caption detail [ textColor _.Dim ]
          | None -> () ]

    let view (spec: StatSpec) (props: Prop list) : Element =
        vstack ([ gap 3f ] @ props) (children spec)
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Group
                Name = Some spec.Label
                Value = Some spec.Value }

    /// The figure inside its own card.
    let tile (spec: StatSpec) (props: Prop list) : Element =
        Card.create
            ([ flex 1f; themed (fun theme -> [ padding theme.Metrics.CardPadding ]); gap 6f ]
             @ props)
            (children spec)
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Group
                Name = Some spec.Label
                Value = Some spec.Value }

/// A label beside a value on one ruled line.
module KeyValue =
    let row (label: string) (value: Element) (props: Prop list) : Element =
        hstack
            ([ widthFill
               paddingVertical 6f
               gap 12f
               align Align.Center
               themed (fun theme ->
                   [ borderBottom
                         { Width = theme.BorderWidth
                           Color = theme.Border.Default } ]) ]
             @ props)
            [ text
                  label
                  [ textAlign TextAlign.Left
                    typography _.Label
                    textColor _.Muted
                    flex 1f
                    shrink 0f ]
              value ]

/// The centred message a list or page shows when it has nothing to show.
module EmptyState =
    let create (glyph: IconGlyph) (title: string) (subtitle: string) (props: Prop list) : Element =
        vstack
            ([ widthFill; gap 8f; padding 28f; align Align.Center; justify Justify.Center ]
             @ props)
            [ Icon.view
                  glyph
                  [ width 28f
                    height 28f
                    themed (fun theme -> [ foreground theme.Text.Dim.Color ]) ]
              text title [ typography _.Heading; textAlign TextAlign.Center ]
              text
                  subtitle
                  [ typography _.Body
                    textColor _.Muted
                    textAlign TextAlign.Center
                    textWrap true ] ]

    /// Shown while data is on its way.
    let loading (glyph: IconGlyph) (message: string) (props: Prop list) : Element =
        vstack
            ([ widthFill; heightFill; gap 10f; align Align.Center; justify Justify.Center ]
             @ props)
            [ Icon.view
                  glyph
                  [ width 26f
                    height 26f
                    themed (fun theme -> [ foreground theme.Accent.Primary ]) ]
              text message [ typography _.Body; textColor _.Secondary ] ]

/// A tinted message strip: info, success, warning or error.
module Banner =
    let create (tone: Tone) (glyph: IconGlyph) (title: string) (message: string) (props: Prop list) : Element =
        hstack
            ([ widthFill
               gap 12f
               padding 14f
               align Align.Start
               themed (fun theme ->
                   let color = Tone.color theme tone

                   [ cornerRadius theme.Metrics.ControlRadius
                     background { Color = color.WithOpacity 0.12f }
                     border
                         { Width = theme.BorderWidth
                           Color = color.WithOpacity 0.45f } ]) ]
             @ props)
            [ Icon.view
                  glyph
                  [ width 18f
                    height 18f
                    shrink 0f
                    themed (fun theme -> [ foreground (Tone.color theme tone) ]) ]
              vstack
                  [ gap 3f; flex 1f ]
                  [ text
                        title
                        [ textAlign TextAlign.Left
                          typography _.Body
                          bold
                          textTone tone
                          textWrap true ]
                    if message <> "" then
                        text
                            message
                            [ textAlign TextAlign.Left
                              typography _.Body
                              textColor _.Secondary
                              textWrap true ] ] ]
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some(Role.Custom "status")
                Name = Some title
                Description = Some message }

/// The title row of a page: title, optional context line, and actions on the right.
module PageHeader =
    let create (title: string) (context: string option) (actions: Element list) (props: Prop list) : Element =
        hstack
            ([ widthFill; align Align.Center; paddingBottom 18f ] @ props)
            [ vstack
                  [ gap 2f; flex 1f ]
                  [ Label.display title []
                    match context with
                    | Some line -> text line [ textAlign TextAlign.Left; typography _.Body; textColor _.Muted ]
                    | None -> () ]
              hstack [ gap 10f; shrink 0f; align Align.Center ] actions ]

/// The title row of a section inside a page, ruled below.
module SectionHeader =
    let create (title: string) (description: string option) (action: Element option) (props: Prop list) : Element =
        hstack
            ([ widthFill
               paddingVertical 12f
               align Align.Center
               themed (fun theme ->
                   [ borderBottom
                         { Width = theme.BorderWidth
                           Color = theme.Border.Default } ]) ]
             @ props)
            [ vstack
                  [ gap 2f; flex 1f ]
                  [ Label.title title []
                    match description with
                    | Some line -> text line [ textAlign TextAlign.Left; typography _.Label; textColor _.Secondary ]
                    | None -> () ]
              match action with
              | Some view -> view
              | None -> () ]
