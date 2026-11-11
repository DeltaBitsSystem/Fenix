module Fenix.Controls.Tests.RadioButtonTests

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

let private outlineStroke calls =
    calls
    |> List.pick (function
        | RoundedRect(_, _, Some stroke) -> Some stroke.Color
        | _ -> None)

let private labelStyle calls =
    calls
    |> List.pick (function
        | Text("Option", style) -> Some style
        | _ -> None)

let tests =
    testList
        "RadioButton"
        [ test "RadioButton.create returns Element with Kind = RadioButton" {
              let mutable changed = false
              let elem = RadioButton.create theme true "Option1" [] (fun v -> changed <- v)
              Expect.equal elem.Kind RadioButton "Kind should be RadioButton"
              Expect.equal elem.Text (Some "Option1") "Text should be Option1"
          }

          test "RadioButton.create stores isSelected in Extra" {
              let elem = RadioButton.create theme false "Opt" [] ignore

              let stored =
                  elem.Extra.TryFind("controls.isChecked") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some false) "isChecked should be false"
          }

          test "RadioButton.create applies props" {
              let elem = RadioButton.create theme false "R" [ height 40f ] ignore
              Expect.equal elem.Style.Height (Some(Dim.Px 40f)) "Height prop should be applied"
          }

          test "RadioButton.create wires OnClick" {
              let mutable called = false
              let elem = RadioButton.create theme false "Test" [] (fun _ -> called <- true)
              elem.OnClick.Value()
              Expect.isTrue called "OnClick should trigger onChanged"
          }

          test "RadioButton.create sets Theme" {
              let elem = RadioButton.create theme true "Themed" [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "RadioButton.create sets Key" {
              let elem = RadioButton.create theme false "MyRb" [] ignore
              Expect.equal elem.Key (Some "rb.MyRb") "Key should be rb.MyRb"
          }

          test "RadioButton advertises the hand cursor" {
              let elem = RadioButton.create theme false "Option" [] ignore

              let cursor =
                  elem.Extra.TryFind ElementKeys.Cursor
                  |> Option.map (fun value -> value :?> Cursor)

              Expect.equal cursor (Some Cursor.Hand) "Enabled radio buttons use Cursor.Hand"
          }

          test "RadioButton hover accents the outline" {
              let elem = RadioButton.create theme false "Option" [ hovered ] ignore
              let stroke = outlineStroke (render elem)
              Expect.equal stroke theme.Interactive.HoverBorder "Hover uses the interactive hover border"
          }

          test "RadioButton pressed accents the outline" {
              let elem = RadioButton.create theme false "Option" [ pressed ] ignore
              let stroke = outlineStroke (render elem)
              Expect.equal stroke theme.Interactive.PressedBorder "Press uses the interactive pressed border"
          }

          test "disabled RadioButton paints muted outline and label" {
              let elem = RadioButton.create theme true "Option" [ disabled ] ignore
              let calls = render elem

              Expect.equal
                  (outlineStroke calls)
                  theme.Interactive.DisabledForeground
                  "Disabled outline uses the muted foreground"

              Expect.equal
                  (labelStyle calls).Color
                  theme.Interactive.DisabledForeground
                  "Disabled label uses the muted foreground"

              Expect.isNone elem.OnClick "Disabled radio buttons do not toggle"
          } ]
