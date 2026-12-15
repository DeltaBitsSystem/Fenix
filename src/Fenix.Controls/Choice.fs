namespace Fenix.Controls

open System
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

/// A drop-down choice over `(label, value)` pairs. The theme comes from the injected
/// tree. While closed it shows the selected label, or `placeholder` when nothing is
/// selected, truncated with an ellipsis to the available width; open it shows every
/// label, clickable and reachable with the arrow keys.
module Choice =
    /// The longest prefix of `text` that fits `maxWidth`, suffixed with "..." when
    /// truncated.
    let fitText (measure: string -> TextStyle -> TextMetrics) (style: TextStyle) (maxWidth: float32) (text: string) =
        if maxWidth <= 0f || text = "" then
            ""
        elif (measure text style).Width <= maxWidth then
            text
        else
            let mutable count = text.Length

            while count > 0 && (measure (text.Substring(0, count) + "...") style).Width > maxWidth do
                count <- count - 1

            text.Substring(0, count) + "..."

    let private isEnabled (element: Element) =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private flag key (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? bool as value) -> value
        | _ -> false

    let private dimensionOr (fallback: float32) (dimension: Dim option) =
        match dimension with
        | Some(Dim.Px value) when value > 0f -> value
        | _ -> fallback

    let create
        (items: (string * 'T) list)
        (selected: 'T option)
        (placeholder: string)
        (props: Prop list)
        (onChanged: 'T -> unit)
        : Element =
        let labels = items |> List.map fst

        let selectedIndex =
            selected
            |> Option.bind (fun value ->
                items
                |> List.tryFindIndex (fun (_, candidate) -> Unchecked.equals candidate value))
            |> Option.defaultValue -1

        let mutable isOpen = false
        let mutable highlighted = -1
        let mutable displayIndex = selectedIndex
        let mutable renderedRect: Rect option = None

        let elem = { Element.Default with Kind = ComboBox }

        let elem = List.fold (fun e p -> p e) elem props

        let extra =
            let stateful =
                elem.Extra
                |> fun m -> m.Add(Keys.selectedindex, box selectedIndex)
                |> fun m -> m.Add(Keys.isOpen, box false)

            if stateful.ContainsKey ElementKeys.Cursor then
                stateful
            else
                stateful.Add(ElementKeys.Cursor, box (if isEnabled elem then Cursor.Hand else Cursor.Default))

        let bounds () =
            renderedRect
            |> Option.defaultValue
                { X = 0f
                  Y = 0f
                  Width = dimensionOr 160f elem.Style.Width
                  Height = dimensionOr 32f elem.Style.Height }

        let closeDropdown () =
            isOpen <- false
            highlighted <- -1

        let openDropdown () =
            isOpen <- true
            highlighted <- ComboBox.initialHighlight labels.Length displayIndex

        let select (index: int) =
            if index >= 0 && index < items.Length then
                let value = snd items.[index]
                let changed = displayIndex <> index
                displayIndex <- index
                closeDropdown ()

                if changed then
                    onChanged value

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            renderedRect <- Some result.Rect
            let theme = element.Theme |> Option.defaultValue ExtendedTheme.Default
            let enabled = isEnabled element
            let hovered = enabled && flag ElementKeys.IsHovered element
            let pressed = enabled && flag ElementKeys.IsPressed element

            let baseStyle =
                element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

            let ts =
                if enabled then
                    baseStyle
                else
                    { baseStyle with
                        Color = theme.Interactive.DisabledForeground }

            let hasSelection = displayIndex >= 0 && displayIndex < labels.Length

            let displayText = if hasSelection then labels.[displayIndex] else placeholder

            let textStyle =
                if hasSelection then
                    ts
                else
                    { ts with
                        Color = theme.Input.Placeholder }

            let backgroundColor =
                if not enabled then theme.Interactive.DisabledBackground
                elif pressed then theme.Interactive.PressedBackground
                elif hovered then theme.Interactive.HoverBackground
                else theme.Input.Background

            let borderColor =
                if not enabled then theme.Interactive.DisabledForeground
                elif pressed then theme.Interactive.PressedBorder
                elif hovered then theme.Interactive.HoverBorder
                else theme.Border.Default

            canvas.DrawRoundedRect(
                result.Rect,
                theme.CornerRadius,
                Some { Color = backgroundColor },
                Some
                    { Width = theme.BorderWidth
                      Color = borderColor }
            )

            let available = max 0f (result.Rect.Width - 36f)
            let shown = fitText mt textStyle available displayText
            let textSize = mt shown textStyle

            canvas.DrawText(
                shown,
                { X = result.Rect.X + 8f
                  Y = TextLayout.centeredBaseline result.Rect textSize },
                textStyle
            )

            let arrowX = result.Rect.X + result.Rect.Width - 20f
            let arrowStyle = { ts with Size = 12f }
            let arrowMetrics = mt "v" arrowStyle

            canvas.DrawText(
                "v",
                { X = arrowX
                  Y = TextLayout.centeredBaseline result.Rect arrowMetrics },
                arrowStyle
            )

            if isOpen then
                for i = 0 to labels.Length - 1 do
                    let rect = ComboBox.itemRect result.Rect i

                    let bg =
                        if i = displayIndex then { Color = theme.Accent.Primary }
                        elif i = highlighted then { Color = theme.Accent.Subtle }
                        else { Color = theme.SurfaceRaised }

                    canvas.DrawRect(rect, Some bg, None)

                    let itemStyle =
                        if i = displayIndex then
                            { ts with
                                Color = theme.Text.OnAccent.Color }
                        else
                            ts

                    let itemText = fitText mt itemStyle (max 0f (rect.Width - 16f)) labels.[i]
                    let itemSize = mt itemText itemStyle

                    canvas.DrawText(
                        itemText,
                        { X = rect.X + 8f
                          Y = TextLayout.lineBaseline rect.Y ComboBox.itemHeight itemSize },
                        itemStyle
                    )

        let handlePointerDown (point: Point) =
            if isEnabled elem then
                if isOpen then
                    match ComboBox.itemAt (bounds ()) labels.Length point with
                    | Some index -> select index
                    | None -> closeDropdown ()
                else
                    openDropdown ()

        let handlePointerMove (point: Point) =
            if isEnabled elem && isOpen then
                match ComboBox.itemAt (bounds ()) labels.Length point with
                | Some index -> highlighted <- index
                | None -> ()

        let handlePointerUp (point: Point) =
            if isEnabled elem && isOpen then
                match ComboBox.itemAt (bounds ()) labels.Length point with
                | Some index -> select index
                | None -> ()

        let handleKey (key: Key) (_modifiers: KeyModifiers) =
            if isEnabled elem then
                match ComboBox.keyboardAction isOpen labels.Length highlighted displayIndex key with
                | ComboBox.NoAction -> ()
                | ComboBox.OpenDropdown -> openDropdown ()
                | ComboBox.MoveHighlight index -> highlighted <- index
                | ComboBox.CommitSelection index -> select index
                | ComboBox.CloseDropdown -> closeDropdown ()

        let enabled = isEnabled elem

        { elem with
            Extra = extra
            RenderCallback = Some renderCallback
            OnClick =
                if not enabled then
                    None
                else
                    match elem.OnClick with
                    | Some handler -> Some handler
                    | None -> Some(fun () -> ())
            OnFocus =
                if not enabled then
                    None
                else
                    match elem.OnFocus with
                    | Some handler -> Some handler
                    | None -> Some(fun () -> ())
            OnBlur =
                if not enabled then
                    None
                else
                    Some(fun () ->
                        closeDropdown ()
                        elem.OnBlur |> Option.iter (fun handler -> handler ()))
            OnPointerDown = Some handlePointerDown
            OnPointerMove = Some handlePointerMove
            OnPointerUp = Some handlePointerUp
            OnKeyDown = Some handleKey }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.ComboBox
                Name = if placeholder = "" then None else Some placeholder
                Value =
                    if selectedIndex >= 0 && selectedIndex < labels.Length then
                        Some labels.[selectedIndex]
                    else
                        None
                Expanded = Some false
                Items =
                    labels
                    |> List.mapi (fun index label ->
                        { Semantics.item label with
                            Selected = (index = selectedIndex) }) }
