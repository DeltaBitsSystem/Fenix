module Fenix.Controls.Tests.ComboBoxTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Platform

let theme = Theme.Default

let noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let pointerDown (element: Element) x y =
    element.OnPointerDown.Value { X = x; Y = y }

let disabled: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add("controls.isEnabled", box false) }

type RecordingCanvas() =
    let texts = ResizeArray<string>()
    let textStyles = ResizeArray<TextStyle>()
    let rounded = ResizeArray<FillStyle option * StrokeStyle option>()

    member _.Texts = List.ofSeq texts
    member _.TextStyles = List.ofSeq textStyles
    member _.Rounded = List.ofSeq rounded

    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(_, _, _) = ()
        member _.DrawRoundedRect(_, _, fill, stroke) = rounded.Add(fill, stroke)
        member _.DrawLine(_, _, _) = ()

        member _.DrawText(text, _, style) =
            texts.Add text
            textStyles.Add style

        member _.MeasureText(text, style) =
            { Width = float32 text.Length * style.Size * 0.6f
              Height = style.Size
              Baseline = style.Size * 0.8f }

        member _.DrawImage(_, _) = ()
        member _.PushClip _ = ()
        member _.PopClip() = ()
        member _.PushTransform _ = ()
        member _.PopTransform() = ()
        member _.Save() = 0
        member _.RestoreTo _ = ()
        member _.DrawRectGradient(_, _, _) = ()
        member _.DrawRoundedRectGradient(_, _, _, _) = ()
        member _.DrawRectShadow(_, _, _, _) = ()
        member _.DrawRoundedRectShadow(_, _, _, _, _) = ()
        member _.DrawPath(_, _, _) = ()
        member _.PushLayer _ = ()
        member _.PopLayer() = ()
        member _.DrawImage(_, _, _) = ()

let layoutResult rect : LayoutResult =
    { Node = Unchecked.defaultof<LayoutNode>
      Rect = rect
      Children = [||] }

let renderCanvas (element: Element) (rect: Rect) =
    let canvas = RecordingCanvas()

    let measure text style =
        (canvas :> ICanvas).MeasureText(text, style)

    element.RenderCallback.Value (canvas :> ICanvas) element (layoutResult rect) measure
    canvas

let render (element: Element) (rect: Rect) = (renderCanvas element rect).Texts

let window: Size = { Width = 800f; Height = 600f }

let private control =
    { X = 0f
      Y = 0f
      Width = 200f
      Height = 32f }

let private popupOf (element: Element) =
    element.Extra[ElementKeys.Popup] :?> Popup

/// Where the list of an element drawn at the top of the window goes.
let private areaOf element = (popupOf element).Area window control

let private choose (element: Element) x y =
    let popup = popupOf element

    if popup.IsOpen() then
        popup.Choose (areaOf element) { X = x; Y = y }

let private hoverList (element: Element) x y =
    (popupOf element).Hover (areaOf element) { X = x; Y = y }

let private listTexts (element: Element) =
    let canvas = RecordingCanvas()
    (popupOf element).Paint theme canvas (areaOf element)
    canvas.Texts

let private hovered: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add(ElementKeys.IsHovered, box true) }

let private pressed: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add(ElementKeys.IsPressed, box true) }

let tests =
    testList
        "ComboBox"
        [ test "ComboBox.create returns Element with Kind = ComboBox" {
              let elem =
                  ComboBox.create (ComboBox.indexed [ "A"; "B"; "C" ]) (Some 0) "" [] ignore

              Expect.equal elem.Kind ComboBox "Kind should be ComboBox"
          }

          test "ComboBox.create stores selectedIndex in Extra" {
              let elem = ComboBox.create (ComboBox.indexed [ "X"; "Y" ]) (Some 1) "" [] ignore

              let stored =
                  elem.Extra.TryFind("controls.selectedIndex") |> Option.map (fun v -> v :?> int)

              Expect.equal stored (Some 1) "selectedIndex should be 1"
          }

          test "ComboBox.create stores isOpen in Extra" {
              let elem = ComboBox.create (ComboBox.indexed [ "A" ]) (Some 0) "" [] ignore

              let stored =
                  elem.Extra.TryFind("controls.isOpen") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some false) "isOpen should be false"
          }

          test "ComboBox.create applies props" {
              let elem =
                  ComboBox.create (ComboBox.indexed [ "A" ]) (Some 0) "" [ width 150f ] ignore

              Expect.equal elem.Style.Width (Some(Dim.Px 150f)) "Width prop should be applied"
          }

          test "ComboBox.create leaves the theme to the runtime" {
              let elem = ComboBox.create (ComboBox.indexed [ "A" ]) (Some 0) "" [] ignore
              Expect.isNone elem.Theme "Theme comes from the tree"
          }

          test "ComboBox.create leaves identity to the tree position" {
              let first = ComboBox.create (ComboBox.indexed [ "A" ]) (Some 0) "" [] ignore

              let second =
                  ComboBox.create (ComboBox.indexed [ "A"; "B"; "C" ]) (Some 2) "" [] ignore

              Expect.isNone first.Key "no forced key"
              Expect.isNone second.Key "no forced key"
          }

          test "ComboBox.create lets the key prop override the default key" {
              let elem =
                  ComboBox.create (ComboBox.indexed [ "A" ]) (Some 0) "" [ key "country" ] ignore

              Expect.equal elem.Key (Some "country") "Key prop should win"
          }

          test "ComboBox.create wires pointer, keyboard and focus handlers" {
              let elem = ComboBox.create (ComboBox.indexed [ "A" ]) (Some 0) "" [] ignore
              Expect.isSome elem.OnPointerDown "OnPointerDown should be set"
              Expect.isFalse ((popupOf elem).IsOpen()) "The list starts closed"
              Expect.isSome elem.OnKeyDown "OnKeyDown should be set"
              Expect.isSome elem.OnClick "OnClick should be set"
              Expect.isSome elem.OnFocus "OnFocus should be set"
              Expect.isSome elem.OnBlur "OnBlur should be set"
          }

          test "ComboBox.listArea opens under the control when the list fits there" {
              let control =
                  { X = 10f
                    Y = 20f
                    Width = 100f
                    Height = 30f }

              let area = ComboBox.listArea window control 0f 3

              Expect.equal
                  area
                  { X = 10f
                    Y = 50f
                    Width = 100f
                    Height = 84f }
                  "Three rows under the control"
          }

          test "ComboBox.listArea opens over a control at the bottom of the window" {
              let control =
                  { X = 10f
                    Y = 560f
                    Width = 100f
                    Height = 30f }

              let area = ComboBox.listArea window control 0f 3
              Expect.equal (area.Y + area.Height) control.Y "The list ends where the control starts"
              Expect.equal area.Height 84f "Every row is shown"
          }

          test "ComboBox.listArea stays inside the window and grows to its labels" {
              let control =
                  { X = 740f
                    Y = 300f
                    Width = 50f
                    Height = 30f }

              let area = ComboBox.listArea window control 180f 100
              Expect.equal area.Width 180f "As wide as the longest label"
              Expect.isLessThanOrEqual (area.X + area.Width) window.Width "Inside on the right"
              Expect.isLessThanOrEqual (area.Y + area.Height) window.Height "Inside at the bottom"
              Expect.isLessThan (ComboBox.visibleRows area) 100 "A long list scrolls"
          }

          test "ComboBox.itemAt finds the row under the pointer" {
              let area =
                  { X = 10f
                    Y = 50f
                    Width = 100f
                    Height = 84f }

              let at firstRow x y =
                  ComboBox.itemAt area firstRow 5 { X = x; Y = y }

              Expect.equal (at 0 20f 50f) (Some 0) "First item"
              Expect.equal (at 0 20f 78f) (Some 1) "Second item"
              Expect.equal (at 2 20f 78f) (Some 3) "A scrolled list"
              Expect.equal (at 0 20f 49f) None "Over the list"
              Expect.equal (at 0 5f 60f) None "Beside the list"
          }

          test "ComboBox.moveHighlight moves and clamps the highlight" {
              Expect.equal (ComboBox.moveHighlight 3 -1 1) (Some 0) "Down from none should start at first"
              Expect.equal (ComboBox.moveHighlight 3 -1 -1) (Some 2) "Up from none should start at last"
              Expect.equal (ComboBox.moveHighlight 3 0 1) (Some 1) "Down should move forward"
              Expect.equal (ComboBox.moveHighlight 3 2 1) (Some 2) "Down should clamp at the last item"
              Expect.equal (ComboBox.moveHighlight 3 0 -1) (Some 0) "Up should clamp at the first item"
              Expect.equal (ComboBox.moveHighlight 0 0 1) None "Empty list has no highlight"
          }

          test "ComboBox.initialHighlight prefers the selected item" {
              Expect.equal (ComboBox.initialHighlight 3 2) 2 "Selected item should be highlighted"
              Expect.equal (ComboBox.initialHighlight 3 7) 0 "Invalid selection should fall back to first"
              Expect.equal (ComboBox.initialHighlight 0 0) -1 "Empty list has no highlight"
          }

          test "ComboBox.keyboardAction opens and dismisses the dropdown" {
              Expect.equal
                  (ComboBox.keyboardAction false 3 -1 1 Enter)
                  ComboBox.OpenDropdown
                  "Enter on a closed combo should open"

              Expect.equal
                  (ComboBox.keyboardAction false 3 -1 1 Space)
                  ComboBox.OpenDropdown
                  "Space on a closed combo should open"

              Expect.equal (ComboBox.keyboardAction true 3 1 1 Escape) ComboBox.CloseDropdown "Escape should close"

              Expect.equal
                  (ComboBox.keyboardAction false 3 -1 1 Escape)
                  ComboBox.NoAction
                  "Escape on a closed combo should do nothing"
          }

          test "ComboBox.keyboardAction commits the highlighted item" {
              Expect.equal
                  (ComboBox.keyboardAction true 3 1 2 Enter)
                  (ComboBox.CommitSelection 1)
                  "Enter should select the highlighted item"

              Expect.equal
                  (ComboBox.keyboardAction true 3 -1 2 Enter)
                  (ComboBox.CommitSelection 2)
                  "Enter without a highlight should use the selected item"
          }

          test "ComboBox.keyboardAction navigates with arrows, Home and End" {
              Expect.equal
                  (ComboBox.keyboardAction true 3 0 0 ArrowDown)
                  (ComboBox.MoveHighlight 1)
                  "Down should move down"

              Expect.equal (ComboBox.keyboardAction true 3 1 1 ArrowUp) (ComboBox.MoveHighlight 0) "Up should move up"

              Expect.equal
                  (ComboBox.keyboardAction true 3 1 1 Home)
                  (ComboBox.MoveHighlight 0)
                  "Home should select the first item"

              Expect.equal
                  (ComboBox.keyboardAction true 3 1 1 End)
                  (ComboBox.MoveHighlight 2)
                  "End should select the last item"

              Expect.equal
                  (ComboBox.keyboardAction false 3 -1 1 ArrowDown)
                  ComboBox.OpenDropdown
                  "Down on a closed combo should open it"

              Expect.equal
                  (ComboBox.keyboardAction false 3 -1 1 ArrowUp)
                  ComboBox.OpenDropdown
                  "Up on a closed combo should open it"
          }

          test "ComboBox.keyboardAction ignores an empty item list" {
              Expect.equal
                  (ComboBox.keyboardAction false 0 -1 -1 Enter)
                  ComboBox.NoAction
                  "Empty combo should ignore Enter"

              Expect.equal
                  (ComboBox.keyboardAction true 0 -1 -1 ArrowDown)
                  ComboBox.NoAction
                  "Empty combo should ignore arrows"
          }

          test "ComboBox opens on press and selects an item on release" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 0)
                      ""
                      [ width 200f; height 32f ]
                      (fun i -> changes.Add i)

              pointerDown elem 10f 10f
              choose elem 10f 74f

              Expect.equal (List.ofSeq changes) [ 1 ] "Selecting the second item should notify once"
          }

          test "ComboBox pointer press on an item selects it" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 0)
                      ""
                      [ width 200f; height 32f ]
                      (fun i -> changes.Add i)

              pointerDown elem 10f 10f
              choose elem 10f 104f

              Expect.equal (List.ofSeq changes) [ 2 ] "Pressing the third item should select it"
          }

          test "ComboBox hover updates the item committed by Enter" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 0)
                      ""
                      [ width 200f; height 32f ]
                      (fun i -> changes.Add i)

              pointerDown elem 10f 10f
              hoverList elem 10f 104f
              elem.OnKeyDown.Value Enter noModifiers

              Expect.equal (List.ofSeq changes) [ 2 ] "Hovered item should be committed"
          }

          test "ComboBox selecting the current item does not notify" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 1)
                      ""
                      [ width 200f; height 32f ]
                      (fun i -> changes.Add i)

              pointerDown elem 10f 10f
              choose elem 10f 74f

              Expect.isEmpty changes "Selecting the already selected item should not notify"
          }

          test "ComboBox pressing the closed control again dismisses the dropdown" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 0)
                      ""
                      [ width 200f; height 32f ]
                      (fun i -> changes.Add i)

              pointerDown elem 10f 10f
              pointerDown elem 10f 10f
              choose elem 10f 74f

              Expect.isEmpty changes "The second press should close without selecting"
          }

          test "ComboBox Escape closes the dropdown" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 0)
                      ""
                      [ width 200f; height 32f ]
                      (fun i -> changes.Add i)

              pointerDown elem 10f 10f
              elem.OnKeyDown.Value Escape noModifiers
              choose elem 10f 74f

              Expect.isEmpty changes "Escape should prevent the pending selection"
          }

          test "ComboBox blur closes the dropdown" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 0)
                      ""
                      [ width 200f; height 32f ]
                      (fun i -> changes.Add i)

              pointerDown elem 10f 10f
              elem.OnBlur.Value()
              choose elem 10f 74f

              Expect.isEmpty changes "Losing focus should close the dropdown"
          }

          test "ComboBox keyboard navigation selects an item" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 0)
                      ""
                      [ width 200f; height 32f ]
                      (fun i -> changes.Add i)

              elem.OnKeyDown.Value ArrowDown noModifiers
              elem.OnKeyDown.Value ArrowDown noModifiers
              elem.OnKeyDown.Value Enter noModifiers

              Expect.equal (List.ofSeq changes) [ 1 ] "Down twice then Enter should select the second item"
          }

          test "ComboBox keyboard navigation wraps up from the selected item" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 2)
                      ""
                      [ width 200f; height 32f ]
                      (fun i -> changes.Add i)

              elem.OnKeyDown.Value ArrowUp noModifiers
              elem.OnKeyDown.Value ArrowUp noModifiers
              elem.OnKeyDown.Value Enter noModifiers

              Expect.equal (List.ofSeq changes) [ 1 ] "Up should move above the selected item"
          }

          test "ComboBox keyboard Enter opens a closed dropdown" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 0)
                      ""
                      [ width 200f; height 32f ]
                      (fun i -> changes.Add i)

              elem.OnKeyDown.Value Enter noModifiers
              choose elem 10f 104f

              Expect.equal (List.ofSeq changes) [ 2 ] "Enter should open so a pointer release can select"
          }

          test "ComboBox ignores pointer and keyboard input when disabled" {
              let changes = ResizeArray<int>()

              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 0)
                      ""
                      [ width 200f; height 32f; disabled ]
                      (fun i -> changes.Add i)

              pointerDown elem 10f 10f
              hoverList elem 10f 104f
              choose elem 10f 104f
              elem.OnKeyDown.Value ArrowDown noModifiers
              elem.OnKeyDown.Value Enter noModifiers

              Expect.isEmpty changes "Disabled combo should not change"
              Expect.isNone elem.OnClick "Disabled combo should not be clickable"
              Expect.isNone elem.OnFocus "Disabled combo should not take focus"
              Expect.isNone elem.OnBlur "Disabled combo should not take focus"
          }

          test "ComboBox renders the selected label, dropdown items and new selection" {
              let elem =
                  ComboBox.create
                      (ComboBox.indexed [ "Alpha"; "Beta"; "Gamma" ])
                      (Some 0)
                      ""
                      [ width 200f; height 32f ]
                      ignore

              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 200f
                    Height = 32f }

              Expect.equal (render elem rect) [ "Alpha" ] "Closed combo should render its label"

              pointerDown elem 10f 10f

              Expect.equal (render elem rect) [ "Alpha" ] "The page only has the closed box"
              Expect.equal (listTexts elem) [ "Alpha"; "Beta"; "Gamma" ] "The open list has every item"

              choose elem 10f 74f
              Expect.equal (render elem rect) [ "Beta" ] "Selected label should update after selection"
          }

          test "ComboBox advertises the hand cursor" {
              let elem = ComboBox.create (ComboBox.indexed [ "Alpha" ]) (Some 0) "" [] ignore

              let cursor =
                  elem.Extra.TryFind ElementKeys.Cursor
                  |> Option.map (fun value -> value :?> Cursor)

              Expect.equal cursor (Some Cursor.Hand) "Enabled combos use the hand cursor"
          }

          test "ComboBox hover accents the background and border" {
              let elem =
                  ComboBox.create (ComboBox.indexed [ "Alpha" ]) (Some 0) "" [ width 200f; height 32f; hovered ] ignore

              let canvas =
                  renderCanvas
                      elem
                      { X = 0f
                        Y = 0f
                        Width = 200f
                        Height = 32f }

              let fill, stroke = canvas.Rounded.Head

              Expect.equal fill (Some { Color = theme.Interactive.HoverBackground }) "Hover uses the hover background"

              Expect.equal
                  stroke
                  (Some
                      { Width = theme.BorderWidth
                        Color = theme.Interactive.HoverBorder })
                  "Hover uses the hover border"
          }

          test "ComboBox pressed uses the pressed background and border" {
              let elem =
                  ComboBox.create (ComboBox.indexed [ "Alpha" ]) (Some 0) "" [ width 200f; height 32f; pressed ] ignore

              let canvas =
                  renderCanvas
                      elem
                      { X = 0f
                        Y = 0f
                        Width = 200f
                        Height = 32f }

              let fill, stroke = canvas.Rounded.Head

              Expect.equal
                  fill
                  (Some { Color = theme.Interactive.PressedBackground })
                  "Press uses the pressed background"

              Expect.equal
                  stroke
                  (Some
                      { Width = theme.BorderWidth
                        Color = theme.Interactive.PressedBorder })
                  "Press uses the pressed border"
          }

          test "disabled ComboBox paints muted colors and cursor" {
              let elem =
                  ComboBox.create (ComboBox.indexed [ "Alpha" ]) (Some 0) "" [ width 200f; height 32f; disabled ] ignore

              let canvas =
                  renderCanvas
                      elem
                      { X = 0f
                        Y = 0f
                        Width = 200f
                        Height = 32f }

              let fill, stroke = canvas.Rounded.Head

              Expect.equal fill (Some { Color = theme.Interactive.DisabledBackground }) "Disabled background is muted"

              Expect.equal
                  stroke
                  (Some
                      { Width = theme.BorderWidth
                        Color = theme.Interactive.DisabledForeground })
                  "Disabled border is muted"

              Expect.equal (canvas.TextStyles.Head).Color theme.Interactive.DisabledForeground "Disabled label is muted"

              let cursor =
                  elem.Extra.TryFind ElementKeys.Cursor
                  |> Option.map (fun value -> value :?> Cursor)

              Expect.equal cursor (Some Cursor.Default) "Disabled combos do not advertise the text cursor"
          } ]
