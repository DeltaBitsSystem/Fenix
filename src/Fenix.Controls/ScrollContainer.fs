namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module ScrollContainer =
    let create (theme: ExtendedTheme) (props: Prop list) (children: Element list) : Element =
        let elem =
            { Element.Default with
                Kind = ScrollContainer
                Children = children }

        let elem =
            { elem with
                Style =
                    { elem.Style with
                        Overflow = Overflow.Scroll } }

        let elem = List.fold (fun e p -> p e) elem props

        let extra =
            elem.Extra
            |> fun m -> m.Add(Keys.scrollX, box 0f)
            |> fun m -> m.Add(Keys.scrollY, box 0f)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let scrollX =
                element.Extra.TryFind(Keys.scrollX)
                |> Option.map (fun v -> v :?> float32)
                |> Option.defaultValue 0f

            let scrollY =
                element.Extra.TryFind(Keys.scrollY)
                |> Option.map (fun v -> v :?> float32)
                |> Option.defaultValue 0f

            canvas.PushClip(result.Rect)

            if scrollX <> 0f || scrollY <> 0f then
                let matrix = Matrix3x2.CreateTranslation(-scrollX, -scrollY)
                canvas.PushTransform(matrix)

            let childElems = element.Children
            let childResults = result.Children
            let mutable i = 0
            let mutable elems = childElems

            while not (List.isEmpty elems) do
                match elems with
                | ce :: rest when i < childResults.Length ->
                    Paint.paint mt canvas ce childResults.[i]
                    elems <- rest
                    i <- i + 1
                | _ -> ()

            if scrollX <> 0f || scrollY <> 0f then
                canvas.PopTransform()

            canvas.PopClip()

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnScroll =
                Some(fun delta ->
                    let currentY =
                        elem.Extra.TryFind(Keys.scrollY)
                        |> Option.map (fun v -> v :?> float32)
                        |> Option.defaultValue 0f

                    elem.Extra.Add(Keys.scrollY, box (currentY + delta)) |> ignore) }
