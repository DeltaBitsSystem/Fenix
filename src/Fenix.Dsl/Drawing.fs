namespace Fenix.Dsl

open Fenix.Core
open Fenix.Layout
open Fenix.Render

/// What a custom-drawn element receives each frame. The theme is the one
/// injected into the tree, so drawings follow theme changes without passing
/// the theme around.
type DrawContext
    internal
    (canvas: ICanvas, bounds: Rect, theme: Theme, element: Element, measureText: string -> TextStyle -> TextMetrics) =
    let flag key =
        match element.Extra.TryFind key with
        | Some(:? bool as value) -> value
        | _ -> false

    member _.Canvas = canvas
    member _.Bounds = bounds
    member _.Theme = theme
    member _.Element = element
    member _.MeasureText(text, style) = measureText text style
    member _.IsHovered = flag ElementKeys.IsHovered
    member _.IsPressed = flag ElementKeys.IsPressed
    member _.IsFocused = flag ElementKeys.IsFocused
    member _.IsDragOver = flag ElementKeys.IsDragOver
    member _.IsDragging = flag ElementKeys.IsDragging

    member _.IsEnabled =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

module Drawing =
    /// Installs `draw` as the painter of `element`. Layout, hit testing,
    /// focus and semantics still come from the element and its props.
    let withPainter (draw: DrawContext -> unit) (element: Element) : Element =
        { element with
            RenderCallback =
                Some(fun canvas element result measure ->
                    let theme = element.Theme |> Option.defaultValue ExtendedTheme.Default
                    draw (DrawContext(canvas, result.Rect, theme, element, measure))) }

    /// Gives a custom element a natural size, used for any dimension not set
    /// with `width`/`height`. Receives the injected theme and a text measurer,
    /// so controls with labels size themselves like built-in ones.
    let withMeasure
        (measure: Theme -> (string -> TextStyle -> TextMetrics) -> Element -> Size)
        (element: Element)
        : Element =
        { element with
            Extra = element.Extra.Add(ElementKeys.IntrinsicSize, box measure) }

    /// A leaf element painted by `draw`. Size it with props (`width`,
    /// `height`, `grow`).
    let create (props: Prop list) (draw: DrawContext -> unit) : Element =
        let element =
            { Element.Default with
                Kind = Custom "drawing"
                // A drawing has fixed geometry; squeezing it distorts it, so it opts out of shrink.
                Style =
                    { Element.Default.Style with
                        Shrink = 0f } }

        List.fold (fun e p -> p e) element props |> withPainter draw
