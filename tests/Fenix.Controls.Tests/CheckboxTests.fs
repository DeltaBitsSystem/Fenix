module Fenix.Controls.Tests.CheckboxTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Platform

let theme = ExtendedTheme.Default

type private CanvasCall =
    | RoundedRect of Rect * FillStyle option * StrokeStyle option
    | Text of string * TextStyle

type private RecordingCanvas() =
    let calls = ResizeArray<CanvasCall>()

    member _.Calls = List.ofSeq calls

    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(_, _, _) = ()

        member _.DrawRoundedRect(rect, _, fill, stroke) =
            calls.Add(RoundedRect(rect, fill, stroke))

        member _.DrawLine(_, _, _) = ()

        member _.DrawText(text, _, style) = calls.Add(Text(text, style))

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

let private hovered: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add(ElementKeys.IsHovered, box true) }

let private pressed: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add(ElementKeys.IsPressed, box true) }

let private disabled: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add("controls.isEnabled", box false) }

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
              Height = 24f }
          Children = [||] }
        (fun text style -> (canvas :> ICanvas).MeasureText(text, style))

    canvas.Calls

let private boxFill calls =
    calls
    |> List.pick (function
        | RoundedRect(_, Some fill, _) -> Some fill.Color
        | _ -> None)

let private labelStyle calls =
    calls
    |> List.pick (function
        | Text("Accept", style) -> Some style
        | _ -> None)

let tests =
    testList
        "Checkbox"
        [ test "Checkbox.create returns Element with Kind = Checkbox" {
              let mutable changed = false
              let elem = Checkbox.create theme false "Accept" [] (fun v -> changed <- v)
              Expect.equal elem.Kind Checkbox "Kind should be Checkbox"
              Expect.equal elem.Text (Some "Accept") "Text should be Accept"
          }

          test "Checkbox.create stores isChecked in Extra" {
              let elem = Checkbox.create theme true "Checked" [] ignore

              let stored =
                  elem.Extra.TryFind("controls.isChecked") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some true) "isChecked should be true"
          }

          test "Checkbox.create applies props" {
              let elem = Checkbox.create theme false "Label" [ width 200f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 200f)) "Width prop should be applied"
          }

          test "Checkbox.create wires OnClick" {
              let mutable called = false
              let elem = Checkbox.create theme false "Test" [] (fun _ -> called <- true)
              elem.OnClick.Value()
              Expect.isTrue called "OnClick should trigger onChanged"
          }

          test "Checkbox.create default unchecked" {
              let elem = Checkbox.create theme false "Default" [] ignore

              let stored =
                  elem.Extra.TryFind("controls.isChecked") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some false) "isChecked should be false"
          }

          test "Checkbox.create sets Theme" {
              let elem = Checkbox.create theme false "Themed" [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "Checkbox.create sets Key" {
              let elem = Checkbox.create theme false "MyCb" [] ignore
              Expect.equal elem.Key (Some "cb.MyCb") "Key should be cb.MyCb"
          }

          test "Checkbox advertises the hand cursor" {
              let elem = Checkbox.create theme false "Accept" [] ignore

              let cursor =
                  elem.Extra.TryFind ElementKeys.Cursor
                  |> Option.map (fun value -> value :?> Cursor)

              Expect.equal cursor (Some Cursor.Hand) "Enabled checkboxes use Cursor.Hand"
          }

          test "Checkbox hover uses the interactive hover background" {
              let elem = Checkbox.create theme false "Accept" [ hovered ] ignore
              Expect.equal (boxFill (render elem)) theme.Interactive.HoverBackground "Hover uses the hover background"
          }

          test "Checkbox pressed uses the interactive pressed background" {
              let elem = Checkbox.create theme false "Accept" [ pressed ] ignore

              Expect.equal
                  (boxFill (render elem))
                  theme.Interactive.PressedBackground
                  "Press uses the pressed background"
          }

          test "disabled Checkbox paints muted box and label" {
              let elem = Checkbox.create theme true "Accept" [ disabled ] ignore
              let calls = render elem

              Expect.equal (boxFill calls) theme.Interactive.DisabledBackground "Disabled box uses the muted background"

              Expect.equal
                  (labelStyle calls).Color
                  theme.Interactive.DisabledForeground
                  "Disabled label uses the muted foreground"

              Expect.isNone elem.OnClick "Disabled checkboxes do not toggle"
          } ]
