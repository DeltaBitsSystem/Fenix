namespace Fenix.Dsl

open Fenix.Core

[<AutoOpen>]
module Leaves =
    let text (content: string) (props: Prop list) : Element =
        let elem =
            { Element.Default with
                Kind = Text
                Text = Some content }

        List.fold (fun e p -> p e) elem props

    let textBlock (runs: TextRun list) (props: Prop list) : Element =
        let data =
            { TextBlockData.Default with
                Runs = runs |> List.toArray }

        let elem =
            { Element.Default with
                Kind = TextBlock
                TextBlockData = Some data }

        List.fold (fun e p -> p e) elem props

    let button (label: string) (props: Prop list) : Element =
        let elem =
            { Element.Default with
                Kind = Button
                Text = Some label
                Extra = Map.ofList [ ElementKeys.Cursor, box Fenix.Platform.Cursor.Hand ] }

        let configured = List.fold (fun e p -> p e) elem props

        if configured.OnFocus.IsNone && configured.OnClick.IsSome then
            { configured with
                OnFocus = Some ignore
                OnBlur = Some ignore }
        else
            configured

    let textInput (placeholder: string) (props: Prop list) : Element =
        let elem =
            { Element.Default with
                Kind = TextInput
                Text = Some placeholder }

        List.fold (fun e p -> p e) elem props

    let image (handle: ImageHandle) (props: Prop list) : Element =
        let elem =
            { Element.Default with
                Kind = Image
                Image = Some handle }

        List.fold (fun e p -> p e) elem props
