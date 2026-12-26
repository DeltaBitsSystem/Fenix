module Fenix.Controls.Tests.DialogTests

open System.Numerics
open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Platform

let theme = Theme.Default

let noModifiers: KeyModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

type private RecordingCanvas() =
    let rects = ResizeArray<Rect * FillStyle option>()

    member _.Rects = rects |> Seq.toList

    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(rect, fill, _) = rects.Add(rect, fill)
        member _.DrawRoundedRect(rect, _, fill, _) = rects.Add(rect, fill)
        member _.DrawLine(_, _, _) = ()
        member _.DrawText(_, _, _) = ()

        member _.MeasureText(text, _) =
            { Width = 8f * float32 text.Length
              Height = 18f
              Baseline = 14f }

        member _.DrawImage(_, _) = ()
        member _.PushClip _ = ()
        member _.PopClip() = ()
        member _.PushTransform(_: Matrix3x2) = ()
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

let private emptyNode =
    { Layout = LayoutProps.Default
      Children = [||]
      MeasureContent = None
      TextBlockData = None
      Parent = None
      CachedConstraint = None
      CachedMeasure = None
      CachedArrange = None
      IsMeasureValid = true
      IsArrangeValid = true }

let rec private resultFor (element: Element) (rect: Rect) =
    let width = max 1f (rect.Width / float32 (max 1 element.Children.Length))
    let height = max 1f (rect.Height / float32 (max 1 element.Children.Length))

    let children =
        element.Children
        |> List.mapi (fun index child ->
            resultFor
                child
                { X = rect.X
                  Y = rect.Y + float32 index * height
                  Width = width
                  Height = height })
        |> Array.ofList

    { Node = emptyNode
      Rect = rect
      Children = children }

let private openDialog (onClose: unit -> unit) =
    Dialog.create "Confirm" true [] onClose (button "Ok" [ key "dialog.ok"; onClick ignore ])

let tests =
    testList
        "Dialog"
        [ test "Dialog.create returns Element with Kind = Dialog" {
              let elem = openDialog ignore
              Expect.equal elem.Kind Dialog "Kind should be Dialog"
          }

          test "Dialog.create stores dialogOpen in Extra" {
              let elem = openDialog ignore

              let stored =
                  elem.Extra.TryFind("controls.dialogOpen") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some true) "dialogOpen should be true"
          }

          test "closed dialog marks itself closed and not modal" {
              let elem = Dialog.create "T" false [] ignore Element.Default

              let stored =
                  elem.Extra.TryFind("controls.dialogOpen") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some false) "dialogOpen should be false"
              Expect.isNone (elem.Extra.TryFind Dialog.ModalKey) "A closed dialog must not trap focus"
          }

          test "open dialog marks itself modal" {
              let elem = openDialog ignore
              Expect.isSome (elem.Extra.TryFind Dialog.ModalKey) "An open dialog traps focus"
          }

          test "dialog content is nested under a surface" {
              let content = button "Ok" [ key "dialog.ok" ]
              let elem = Dialog.create "T" true [] ignore content
              Expect.hasLength elem.Children 1 "The dialog has one surface child"
              let surface = elem.Children.Head
              Expect.isNone surface.Key "The surface follows tree position"
              Expect.hasLength surface.Children 2 "The surface has a header and a content box"
              let contentBox = surface.Children.[1]
              Expect.isNone contentBox.Key "The content box follows tree position"
              Expect.equal contentBox.Children.Head.Key (Some "dialog.ok") "User content keeps its key"
          }

          test "open dialog fills the window up to a bounded surface" {
              let elem = openDialog ignore
              Expect.equal elem.Style.Width (Some Dim.Fill) "The overlay fills the window width"
              Expect.equal elem.Style.Height (Some Dim.Fill) "The overlay fills the window height"
              let surface = elem.Children.Head
              Expect.equal surface.Style.MaxWidth (Some 720f) "The surface caps its width"
              Expect.equal surface.Style.MaxHeight (Some 560f) "The surface caps its height"
              Expect.equal surface.Style.Margin (Edges.Uniform 48f) "Margins keep the surface off the window edges"
          }

          test "a fitted dialog takes the height of its content up to a limit" {
              let elem = Dialog.createFitted 400f 700f "T" true [] ignore Element.Default
              let surface = elem.Children.Head
              Expect.equal surface.Style.Width (Some(Dim.Px 400f)) "The width is the one asked for"
              Expect.isNone surface.Style.Height "The content decides the height"
              Expect.equal surface.Style.MaxHeight (Some 700f) "The height has a limit"
          }

          test "closed dialog has no hit area" {
              let elem = Dialog.create "T" false [] ignore Element.Default
              Expect.equal elem.Style.Width (Some(Dim.Px 0f)) "Closed dialogs collapse horizontally"
              Expect.equal elem.Style.Height (Some(Dim.Px 0f)) "Closed dialogs collapse vertically"
          }

          test "only explicit buttons close the dialog" {
              let mutable closed = false
              let elem = openDialog (fun () -> closed <- true)
              Expect.isNone elem.OnClick "The overlay itself must not close the dialog"
              let closeButton = elem.Children.Head.Children.Head.Children.[1]
              Expect.isSome closeButton.OnClick "The close button owns the close callback"
              closeButton.OnClick.Value()
              Expect.isTrue closed "The close button closes the dialog"
          }

          test "Escape maps to onClose and other keys do not" {
              let mutable closed = false
              let elem = openDialog (fun () -> closed <- true)
              Expect.isSome elem.OnKeyDown "The dialog root handles keys"
              elem.OnKeyDown.Value Escape noModifiers
              Expect.isTrue closed "Escape closes the dialog"

              closed <- false
              elem.OnKeyDown.Value Enter noModifiers
              Expect.isFalse closed "Enter is handled by the focused button, not the dialog root"
          }

          test "render callback paints a window-sized scrim before the surface" {
              let elem = openDialog ignore
              let canvas = RecordingCanvas()

              let windowRect =
                  { X = 0f
                    Y = 0f
                    Width = 1000f
                    Height = 800f }

              let result = resultFor elem windowRect

              elem.RenderCallback.Value (canvas :> ICanvas) elem result (fun text _ ->
                  { Width = 8f * float32 text.Length
                    Height = 18f
                    Baseline = 14f })

              let firstRect, firstFill = canvas.Rects.Head
              Expect.equal firstRect windowRect "The scrim covers the whole window"
              Expect.equal firstFill (Some { Color = Color.rgba 0uy 0uy 0uy 160uy }) "The scrim is translucent black"
          }

          test "closed dialog paints nothing" {
              let elem = Dialog.create "T" false [] ignore Element.Default
              let canvas = RecordingCanvas()

              let result =
                  resultFor
                      elem
                      { X = 0f
                        Y = 0f
                        Width = 1000f
                        Height = 800f }

              elem.RenderCallback.Value (canvas :> ICanvas) elem result (fun _ _ ->
                  { Width = 0f
                    Height = 0f
                    Baseline = 0f })

              Expect.isEmpty canvas.Rects "A closed dialog draws no overlay"
          } ]
