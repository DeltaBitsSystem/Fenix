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

    let create (theme: ExtendedTheme) (value: float32) minimum maximum props onChanged =
        let inputKey =
            (List.fold (fun element prop -> prop element) Element.Default props).Key
            |> Option.defaultValue "number.input"

        let step delta =
            max minimum (min maximum (value + delta))

        let control label delta =
            let next = step delta

            button
                label
                [ width 24f
                  height 26f
                  shrink 0f
                  textStyle (toTextStyle theme.Text.Secondary)
                  onClick (fun () ->
                      if next <> value then
                          onChanged next) ]

        hstack
            ([ gap 2f; height 28f ] @ props)
            [ TextInput.create
                  theme
                  (value.ToString(CultureInfo.InvariantCulture))
                  "Numero"
                  [ key (inputKey + ".text"); grow 1f; height 26f ]
                  (fun text -> tryValue minimum maximum text |> Option.iter onChanged)
              control "-" -1f
              control "+" 1f ]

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

    let create (theme: ExtendedTheme) value props onChanged =
        let inputKey =
            (List.fold (fun element prop -> prop element) Element.Default props).Key
            |> Option.defaultValue "color.input"

        let color = tryColor value |> Option.defaultValue theme.Surface

        hstack
            ([ gap 4f; height 28f ] @ props)
            [ vstack
                  [ width 20f
                    height 20f
                    shrink 0f
                    background { Color = color }
                    border
                        { Width = 1f
                          Color = theme.Border.Default } ]
                  []
              TextInput.create theme value "#RRGGBB" [ key (inputKey + ".text"); grow 1f; height 26f ] (fun text ->
                  if tryColor text |> Option.isSome then
                      onChanged (text.ToUpperInvariant())) ]
