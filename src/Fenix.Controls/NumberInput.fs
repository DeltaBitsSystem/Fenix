namespace Fenix.Controls

open System
open System.Globalization
open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Platform

/// A numeric field with step buttons, arrow keys and the mouse wheel. The theme comes
/// from the injected tree. Typing an invalid or out-of-range value never reaches
/// `onChanged`; the field shows its invalid state instead. `createInt` is the same
/// control over integers.
module NumberInput =
    let tryValue minimum maximum (text: string) =
        match Single.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture) with
        | true, value when Single.IsFinite value && value >= minimum && value <= maximum -> Some value
        | _ -> None

    let formatValue (value: float32) =
        value.ToString(CultureInfo.InvariantCulture)

    let clampValue minimum maximum (value: float32) =
        if Single.IsNaN value then
            minimum
        else
            max minimum (min maximum value)

    let steppedValue minimum maximum step value steps =
        clampValue minimum maximum (value + step * float32 steps)

    let private invalidProp (invalid: bool) : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("controls.invalid", box invalid) }

    let private createCore
        (text: string)
        (placeholder: string)
        (minimum: float32)
        (maximum: float32)
        (step: float32)
        (props: Prop list)
        (onChanged: float32 -> unit)
        : Element =
        let inputKey =
            (List.fold (fun element prop -> prop element) Element.Default props).Key

        let keyProp suffix : Prop =
            match inputKey with
            | Some key -> Props.key (key + suffix)
            | None -> fun element -> element

        let parsed = tryValue minimum maximum text

        let current =
            parsed
            |> Option.orElse (tryValue minimum maximum placeholder)
            |> Option.defaultValue minimum

        let valid = parsed.IsSome || text = ""

        let emit steps =
            let next = steppedValue minimum maximum step current steps

            if next <> current || parsed.IsNone then
                onChanged next

        let field =
            TextInput.create
                text
                placeholder
                [ keyProp ".text"; Props.grow 1f; Props.height 26f; invalidProp (not valid) ]
                (fun typed -> tryValue minimum maximum typed |> Option.iter onChanged)

        let previousKeyDown = field.OnKeyDown

        let field =
            { field with
                OnKeyDown =
                    Some(fun key modifiers ->
                        match key with
                        | Key.ArrowUp -> emit 1
                        | Key.ArrowDown -> emit -1
                        | _ -> previousKeyDown |> Option.iter (fun handler -> handler key modifiers))
                OnScroll =
                    Some(fun delta ->
                        if delta > 0f then
                            emit 1
                        elif delta < 0f then
                            emit -1) }

        let stepButton label name steps =
            button
                label
                [ keyProp ("." + name)
                  Props.width 26f
                  Props.height 26f
                  Props.shrink 0f
                  Props.variant ButtonVariant.Ghost
                  Props.accessibleName name
                  Props.onClick (fun () -> emit steps) ]

        hstack
            ([ Props.gap 2f; Props.height 28f; Props.align Align.Center ] @ props)
            [ field; stepButton "-" "decrease" -1; stepButton "+" "increase" 1 ]
        |> Semantics.withDefaults
            { Semantics.Default with
                Invalid = not valid
                Value = Some text }

    /// A numeric field over `float32`. `step` applies to the buttons, the arrow keys and
    /// the wheel.
    let create
        (value: float32)
        (minimum: float32)
        (maximum: float32)
        (step: float32)
        (props: Prop list)
        (onChanged: float32 -> unit)
        : Element =
        createCore (formatValue value) (formatValue minimum) minimum maximum step props onChanged

    /// The same field over integers; the value, bounds and step stay integral.
    let createInt
        (value: int)
        (minimum: int)
        (maximum: int)
        (step: int)
        (props: Prop list)
        (onChanged: int -> unit)
        : Element =
        createCore (string value) (string minimum) (float32 minimum) (float32 maximum) (float32 step) props (fun next ->
            onChanged (int (Math.Round(float next))))

    /// A numeric field bound to its text form, for callers that persist strings. Only
    /// valid, in-range values reach `onChanged`.
    let createFromText
        (value: string)
        (placeholder: string)
        (minimum: float32)
        (maximum: float32)
        (step: float32)
        (props: Prop list)
        (onChanged: float32 -> unit)
        : Element =
        createCore value placeholder minimum maximum step props onChanged
