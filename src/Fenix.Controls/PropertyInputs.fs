namespace Fenix.Controls

open System
open System.Globalization
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

module NumberInput =
    let tryValue minimum maximum (text: string) =
        match Single.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture) with
        | true, value when Single.IsFinite value && value >= minimum && value <= maximum -> Some value
        | _ -> None

    let createWith (theme: ExtendedTheme) (value: string) (placeholder: string) minimum maximum props onChanged =
        let inputKey =
            (List.fold (fun element prop -> prop element) Element.Default props).Key
            |> Option.defaultValue "number.input"

        let current =
            tryValue minimum maximum value
            |> Option.orElse (tryValue minimum maximum placeholder)
            |> Option.defaultValue minimum

        let control label delta =
            let next = max minimum (min maximum (current + delta))

            button
                label
                [ width 22f
                  height 26f
                  shrink 0f
                  ghost
                  accessibleName label
                  textStyle (toTextStyle theme.Text.Secondary)
                  onClick (fun () ->
                      if next <> current || value = "" then
                          onChanged next) ]

        hstack
            ([ gap 2f; height 28f; align Align.Center ] @ props)
            [ TextInput.create theme value placeholder [ key (inputKey + ".text"); grow 1f; height 26f ] (fun text ->
                  tryValue minimum maximum text |> Option.iter onChanged)
              control "-" -1f
              control "+" 1f ]

    let create (theme: ExtendedTheme) (value: float32) minimum maximum props onChanged =
        createWith theme (value.ToString(CultureInfo.InvariantCulture)) "0" minimum maximum props onChanged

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

    let createWith (theme: ExtendedTheme) (swatch: Color) (value: string) (placeholder: string) accept props onChanged =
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
                    background { Color = swatch }
                    border
                        { Width = 1f
                          Color = theme.Border.Default } ]
                  []
              TextInput.create theme value placeholder [ key (inputKey + ".text"); grow 1f; height 26f ] (fun text ->
                  if accept text then
                      onChanged text) ]

    let create (theme: ExtendedTheme) value props onChanged =
        createWith
            theme
            (tryColor value |> Option.defaultValue theme.Surface)
            value
            "#RRGGBB"
            (fun text -> tryColor text |> Option.isSome)
            props
            (fun (text: string) -> onChanged (text.ToUpperInvariant()))

module Segmented =
    let create (theme: ExtendedTheme) (options: (string * bool * (unit -> unit)) list) (props: Prop list) =
        let segment (label: string, active, handler) =
            button
                label
                ([ height 22f
                   grow 1f
                   shrink 1f
                   minWidth 0f
                   paddingHorizontal 6f
                   ghost
                   accessibleName label
                   textStyle
                       { toTextStyle theme.Text.Secondary with
                           Size = 12f
                           Bold = active
                           Color =
                               if active then
                                   theme.Text.Primary.Color
                               else
                                   theme.Text.Muted.Color }
                   onClick handler ]
                 @ (if active then
                        [ background { Color = theme.Background } ]
                    else
                        []))

        hstack
            ([ shrink 0f
               align Align.Center
               padding 2f
               gap 2f
               cornerRadius theme.Metrics.ControlRadius
               background { Color = theme.SurfaceRaised } ]
             @ props)
            (options |> List.map segment)
