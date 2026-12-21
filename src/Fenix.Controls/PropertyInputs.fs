namespace Fenix.Controls

open System
open System.Globalization
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

module ColorInput =
    let tryColor (text: string) =
        if
            isNull text
            || text.Length <> 7
            || text.[0] <> '#'
            || not (text.Substring(1) |> Seq.forall Uri.IsHexDigit)
        then
            None
        else
            let channel index =
                Byte.Parse(text.Substring(index, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)

            Some(Color.rgb (channel 1) (channel 3) (channel 5))

    let createWith (swatch: Theme -> Color) (value: string) (placeholder: string) accept props onChanged =
        let inputKey =
            (List.fold (fun element prop -> prop element) Element.Default props).Key
            |> Option.defaultValue "color.input"

        hstack
            ([ gap 6f; height 28f; align Align.Center ] @ props)
            [ vstack
                  [ width 18f
                    height 18f
                    shrink 0f
                    cornerRadius 4f
                    themed (fun theme ->
                        [ background { Color = swatch theme }
                          border
                              { Width = 1f
                                Color = theme.Border.Default } ]) ]
                  []
              TextInput.create value placeholder [ key (inputKey + ".text"); grow 1f; height 26f ] (fun text ->
                  if accept text then
                      onChanged text) ]

    let create value props onChanged =
        createWith
            (fun theme -> tryColor value |> Option.defaultValue theme.Surface)
            value
            "#RRGGBB"
            (fun text -> tryColor text |> Option.isSome)
            props
            (fun (text: string) -> onChanged (text.ToUpperInvariant()))

module Segmented =
    let create (options: (string * bool * (unit -> unit)) list) (props: Prop list) =
        let segment (label: string, active, handler) =
            button
                label
                ([ height 22f
                   grow 1f
                   shrink 1f
                   minWidth 0f
                   paddingHorizontal 6f
                   variant ButtonVariant.Ghost
                   accessibleName label
                   themed (fun theme ->
                       (textStyle
                           { toTextStyle theme.Text.Secondary with
                               Size = 12f
                               Bold = active
                               Color =
                                   if active then
                                       theme.Text.Primary.Color
                                   else
                                       theme.Text.Muted.Color })
                       :: (if active then
                               [ background { Color = theme.Background } ]
                           else
                               []))
                   onClick handler ])

        hstack
            ([ shrink 0f
               align Align.Center
               padding 2f
               gap 2f
               themed (fun theme ->
                   [ cornerRadius theme.Metrics.ControlRadius
                     background { Color = theme.SurfaceRaised } ]) ]
             @ props)
            (options |> List.map segment)
