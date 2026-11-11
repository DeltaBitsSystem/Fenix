module Fenix.Controls.Tests.SliderTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Platform

let theme = ExtendedTheme.Default

type private CanvasCall = RoundedRect of Rect * FillStyle option

type private RecordingCanvas() =
    let calls = ResizeArray<CanvasCall>()

    member _.Calls = List.ofSeq calls

    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(_, _, _) = ()
        member _.DrawRoundedRect(rect, _, fill, _) = calls.Add(RoundedRect(rect, fill))
        member _.DrawLine(_, _, _) = ()
        member _.DrawText(_, _, _) = ()

        member _.MeasureText(_, style) =
            { Width = 0f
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

let private render (element: Element) =
    let canvas = RecordingCanvas()

    element.RenderCallback.Value
        (canvas :> ICanvas)
        element
        { Node = Unchecked.defaultof<LayoutNode>
          Rect =
            { X = 0f
              Y = 0f
              Width = 200f
              Height = 20f }
          Children = [||] }
        (fun _ style -> (canvas :> ICanvas).MeasureText("", style))

    canvas.Calls
    |> List.choose (function
        | RoundedRect(_, Some fill) -> Some fill.Color
        | _ -> None)

let noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let pointerDown (element: Element) x =
    element.OnPointerDown.Value { X = x; Y = 10f }

let pointerMove (element: Element) x =
    element.OnPointerMove.Value { X = x; Y = 10f }

let pointerUp (element: Element) x =
    element.OnPointerUp.Value { X = x; Y = 10f }

let disabled: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add("controls.isEnabled", box false) }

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
        "Slider"
        [ test "Slider.create returns Element with Kind = Slider" {
              let elem = Slider.create theme 0.5f 0f 1f [] ignore
              Expect.equal elem.Kind Slider "Kind should be Slider"
          }

          test "Slider.create stores sliderValue in Extra" {
              let elem = Slider.create theme 0.75f 0f 1f [] ignore

              let stored =
                  elem.Extra.TryFind("controls.sliderValue")
                  |> Option.map (fun v -> v :?> float32)

              Expect.equal stored (Some 0.75f) "sliderValue should be 0.75"
          }

          test "Slider.create clamps the initial value into the range" {
              let elem = Slider.create theme 150f 0f 100f [] ignore

              let stored =
                  elem.Extra.TryFind("controls.sliderValue")
                  |> Option.map (fun v -> v :?> float32)

              Expect.equal stored (Some 100f) "sliderValue should be clamped"
          }

          test "Slider.create applies props" {
              let elem = Slider.create theme 0.5f 0f 1f [ width 300f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 300f)) "Width prop should be applied"
          }

          test "Slider.create sets Theme" {
              let elem = Slider.create theme 0.5f 0f 1f [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "Slider.create uses a stable key independent of the value" {
              let first = Slider.create theme 0.3f 0f 1f [] ignore
              let second = Slider.create theme 0.8f 0f 1f [] ignore

              Expect.equal first.Key (Some "slider") "Default key should be stable"
              Expect.equal second.Key first.Key "Key must not include the value"
          }

          test "Slider.create lets the key prop override the default key" {
              let elem = Slider.create theme 0.3f 0f 1f [ key "volume" ] ignore
              Expect.equal elem.Key (Some "volume") "Key prop should win"
          }

          test "Slider.create wires pointer, keyboard and focus handlers" {
              let elem = Slider.create theme 0.5f 0f 1f [] ignore
              Expect.isSome elem.OnPointerDown "OnPointerDown should be set"
              Expect.isSome elem.OnPointerMove "OnPointerMove should be set"
              Expect.isSome elem.OnPointerUp "OnPointerUp should be set"
              Expect.isSome elem.OnKeyDown "OnKeyDown should be set"
              Expect.isSome elem.OnFocus "OnFocus should be set"
              Expect.isSome elem.OnBlur "OnBlur should be set"
          }

          test "Slider.clampValue clamps below, inside and above the range" {
              Expect.equal (Slider.clampValue 0f 10f -3f) 0f "Below range should clamp to min"
              Expect.equal (Slider.clampValue 0f 10f 4f) 4f "Inside range should be unchanged"
              Expect.equal (Slider.clampValue 0f 10f 12f) 10f "Above range should clamp to max"
          }

          test "Slider.normalizeValue maps values into 0..1" {
              Expect.equal (Slider.normalizeValue 0f 100f 25f) 0.25f "Quarter value should be 0.25"
              Expect.equal (Slider.normalizeValue 0f 100f 150f) 1f "Above range should normalize to 1"
              Expect.equal (Slider.normalizeValue 10f 10f 10f) 0f "Empty range should normalize to 0"
          }

          test "Slider.valueAtX maps the track position to a value and clamps" {
              Expect.equal (Slider.valueAtX 0f 200f 0f 100f 0f) 0f "Left edge should map to min"
              Expect.equal (Slider.valueAtX 0f 200f 0f 100f 100f) 50f "Middle should map to midpoint"
              Expect.equal (Slider.valueAtX 0f 200f 0f 100f 200f) 100f "Right edge should map to max"
              Expect.equal (Slider.valueAtX 0f 200f 0f 100f -50f) 0f "Before track should clamp to min"
              Expect.equal (Slider.valueAtX 0f 200f 0f 100f 250f) 100f "After track should clamp to max"
              Expect.equal (Slider.valueAtX 10f 0f 0f 100f 50f) 0f "Zero width should map to min"
          }

          test "Slider.xAtValue inverts valueAtX" {
              Expect.equal (Slider.xAtValue 0f 200f 0f 100f 25f) 50f "Quarter value should be at x=50"
              Expect.equal (Slider.xAtValue 20f 200f 0f 100f 100f) 220f "Max should be at the track end"
          }

          test "Slider.keyboardStep is one percent of the range" {
              Expect.equal (Slider.keyboardStep 0f 100f) 1f "0..100 should step by 1"
              Expect.equal (Slider.keyboardStep 0f 1f) 0.01f "0..1 should step by 0.01"
              Expect.equal (Slider.keyboardStep 5f 5f) 0f "Empty range should not step"
          }

          test "Slider.valueForKey maps arrow and Home/End keys" {
              Expect.equal (Slider.valueForKey 0f 100f 50f ArrowRight) (Some 51f) "Right should increment"
              Expect.equal (Slider.valueForKey 0f 100f 50f ArrowUp) (Some 51f) "Up should increment"
              Expect.equal (Slider.valueForKey 0f 100f 50f ArrowLeft) (Some 49f) "Left should decrement"
              Expect.equal (Slider.valueForKey 0f 100f 50f ArrowDown) (Some 49f) "Down should decrement"
              Expect.equal (Slider.valueForKey 0f 100f 50f Home) (Some 0f) "Home should select min"
              Expect.equal (Slider.valueForKey 0f 100f 50f End) (Some 100f) "End should select max"
              Expect.equal (Slider.valueForKey 0f 100f 50f KeyA) None "Other keys should be ignored"
          }

          test "Slider.valueForKey clamps at the range boundaries" {
              Expect.equal (Slider.valueForKey 0f 100f 100f ArrowRight) (Some 100f) "Above max should clamp"
              Expect.equal (Slider.valueForKey 0f 100f 0f ArrowLeft) (Some 0f) "Below min should clamp"
          }

          test "Slider.OnPointerDown maps the pointer x to a value" {
              let values = ResizeArray<float32>()
              let elem = Slider.create theme 0f 0f 100f [ width 200f ] (fun v -> values.Add v)

              pointerDown elem 100f
              Expect.equal (List.ofSeq values) [ 50f ] "Press at the middle should emit 50"
          }

          test "Slider drag updates the value on move and release without duplicates" {
              let values = ResizeArray<float32>()
              let elem = Slider.create theme 0f 0f 100f [ width 200f ] (fun v -> values.Add v)

              pointerDown elem 50f
              pointerMove elem 100f
              pointerMove elem 250f
              pointerUp elem 250f

              Expect.equal (List.ofSeq values) [ 25f; 50f; 100f ] "Each real change should emit once"
          }

          test "Slider drag clamps pointer positions outside the track" {
              let values = ResizeArray<float32>()
              let elem = Slider.create theme 50f 0f 100f [ width 200f ] (fun v -> values.Add v)

              pointerDown elem -100f
              pointerMove elem 500f

              Expect.equal (List.ofSeq values) [ 0f; 100f ] "Pointer outside the track should clamp"
          }

          test "Slider pointer press on the current value does not emit" {
              let values = ResizeArray<float32>()
              let elem = Slider.create theme 50f 0f 100f [ width 200f ] (fun v -> values.Add v)

              pointerDown elem 100f
              pointerUp elem 100f

              Expect.isEmpty values "An unchanged value should not notify"
          }

          test "Slider pointer release commits the final position" {
              let values = ResizeArray<float32>()
              let elem = Slider.create theme 0f 0f 100f [ width 200f ] (fun v -> values.Add v)

              pointerDown elem 50f
              pointerUp elem 150f

              Expect.equal (List.ofSeq values) [ 25f; 75f ] "Release should commit the final value"
          }

          test "Slider keyboard arrows, Home and End update the value" {
              let values = ResizeArray<float32>()
              let elem = Slider.create theme 50f 0f 100f [ width 200f ] (fun v -> values.Add v)

              elem.OnKeyDown.Value ArrowRight noModifiers
              elem.OnKeyDown.Value Home noModifiers
              elem.OnKeyDown.Value End noModifiers
              elem.OnKeyDown.Value ArrowLeft noModifiers

              Expect.equal (List.ofSeq values) [ 51f; 0f; 100f; 99f ] "Keyboard should emit each change"
          }

          test "Slider keyboard at the boundary does not emit" {
              let values = ResizeArray<float32>()
              let elem = Slider.create theme 100f 0f 100f [ width 200f ] (fun v -> values.Add v)

              elem.OnKeyDown.Value ArrowRight noModifiers
              elem.OnKeyDown.Value End noModifiers

              Expect.isEmpty values "Clamped keyboard changes should not notify"
          }

          test "Slider ignores pointer and keyboard input when disabled" {
              let values = ResizeArray<float32>()

              let elem =
                  Slider.create theme 50f 0f 100f [ width 200f; disabled ] (fun v -> values.Add v)

              pointerDown elem 200f
              pointerMove elem 150f
              pointerUp elem 0f
              elem.OnKeyDown.Value ArrowRight noModifiers
              elem.OnKeyDown.Value Home noModifiers

              Expect.isEmpty values "Disabled slider should not change"
              Expect.isNone elem.OnClick "Disabled slider should not be clickable"
              Expect.isNone elem.OnFocus "Disabled slider should not take focus"
              Expect.isNone elem.OnBlur "Disabled slider should not take focus"
          }

          test "Slider invokes the onValueChanged prop" {
              let values = ResizeArray<float32>()

              let elem =
                  Slider.create theme 0f 0f 100f [ width 200f; onValueChanged (fun v -> values.Add v) ] ignore

              pointerDown elem 100f
              Expect.equal (List.ofSeq values) [ 50f ] "onValueChanged should receive the new value"
          }

          test "Slider advertises the hand cursor" {
              let elem = Slider.create theme 0.5f 0f 1f [] ignore

              let cursor =
                  elem.Extra.TryFind ElementKeys.Cursor
                  |> Option.map (fun value -> value :?> Cursor)

              Expect.equal cursor (Some Cursor.Hand) "Enabled sliders use Cursor.Hand"
          }

          test "Slider hover accents the fill and thumb" {
              let elem = Slider.create theme 0.5f 0f 1f [ width 200f; hovered ] ignore
              let fills = render elem
              Expect.equal fills.Length 3 "The slider paints track, fill and thumb"

              Expect.equal (List.item 1 fills) theme.Accent.Hover "Hover uses the accent hover fill"

              Expect.equal (List.item 2 fills) theme.Interactive.HoverBorder "Hover uses the interactive hover thumb"
          }

          test "Slider pressed uses the interactive pressed colors" {
              let elem = Slider.create theme 0.5f 0f 1f [ width 200f; pressed ] ignore
              let fills = render elem
              Expect.equal (List.item 0 fills) theme.Interactive.PressedBackground "Press uses the pressed track"
              Expect.equal (List.item 1 fills) theme.Interactive.PressedBorder "Press uses the pressed fill"
              Expect.equal (List.item 2 fills) theme.Interactive.PressedBorder "Press uses the pressed thumb"
          }

          test "disabled Slider paints muted track, fill and thumb" {
              let elem = Slider.create theme 0.5f 0f 1f [ width 200f; disabled ] ignore
              let fills = render elem
              Expect.equal (List.item 0 fills) theme.Interactive.DisabledBackground "Disabled track is muted"
              Expect.equal (List.item 1 fills) theme.Interactive.DisabledForeground "Disabled fill is muted"
              Expect.equal (List.item 2 fills) theme.Interactive.DisabledForeground "Disabled thumb is muted"

              let cursor =
                  elem.Extra.TryFind ElementKeys.Cursor
                  |> Option.map (fun value -> value :?> Cursor)

              Expect.equal cursor (Some Cursor.Default) "Disabled sliders do not advertise a hand cursor"
          } ]
