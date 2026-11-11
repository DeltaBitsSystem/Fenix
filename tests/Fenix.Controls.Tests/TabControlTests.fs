module Fenix.Controls.Tests.TabControlTests

open System.Numerics
open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let theme = ExtendedTheme.Default

let private measureText (text: string) (style: TextStyle) : TextMetrics =
    { Width = float32 text.Length * style.Size * 0.6f
      Height = style.Size
      Baseline = style.Size * 0.8f }

let private marker (label: string) =
    { Element.Default with
        Style =
            { LayoutProps.Default with
                Height = Some(Dim.Px 20f) }
        RenderCallback =
            Some(fun canvas _ _ _ -> canvas.DrawText(label, { X = 0f; Y = 0f }, toTextStyle theme.Text.Primary)) }

type private RecordingCanvas() =
    let texts = ResizeArray<string>()
    member _.Texts = List.ofSeq texts

    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(_, _, _) = ()
        member _.DrawRoundedRect(_, _, _, _) = ()
        member _.DrawLine(_, _, _) = ()
        member _.DrawText(text, _, _) = texts.Add text

        member _.MeasureText(text, style) = measureText text style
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

let private buildResult (element: Element) width height =
    let node = ToLayout.toLayoutNode measureText element
    LayoutCompute.compute { Width = width; Height = height } node

let private renderWith (element: Element) (result: LayoutResult) =
    let canvas = RecordingCanvas()

    match element.RenderCallback with
    | Some callback -> callback (canvas :> ICanvas) element result measureText
    | None -> failtest "TabControl must expose a render callback"

    canvas.Texts

let private render (element: Element) width height =
    renderWith element (buildResult element width height)

let tests =
    testList
        "TabControl"
        [ test "TabControl.create returns Element with Kind = TabControl" {
              let tabs = [ ("Tab1", Element.Default); ("Tab2", Element.Default) ]
              let elem = TabControl.create theme tabs 0 [] ignore
              Expect.equal elem.Kind TabControl "Kind should be TabControl"
          }

          test "TabControl.create stores activeTabIndex in Extra" {
              let tabs = [ ("Tab1", Element.Default) ]
              let elem = TabControl.create theme tabs 0 [] ignore

              let stored =
                  elem.Extra.TryFind("controls.activeTabIndex") |> Option.map (fun v -> v :?> int)

              Expect.equal stored (Some 0) "activeTabIndex should be 0"
          }

          test "TabControl.create keeps only the active page as a child" {
              let elem =
                  TabControl.create theme [ ("One", text "First page" []); ("Two", text "Second page" []) ] 1 [] ignore

              Expect.hasLength elem.Children 1 "Only the active page should be a child"
              Expect.equal elem.Children.Head.Text (Some "Second page") "The active page should be selected"
          }

          test "TabControl.create applies props" {
              let tabs = [ ("Tab1", Element.Default) ]
              let elem = TabControl.create theme tabs 0 [ width 500f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 500f)) "Width prop should be applied"
          }

          test "TabControl.create sets Theme" {
              let elem = TabControl.create theme [ ("Tab", Element.Default) ] 0 [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "TabControl.create uses a stable key independent of the active tab" {
              let tabs = [ ("One", Element.Default); ("Two", Element.Default) ]
              let first = TabControl.create theme tabs 0 [] ignore
              let second = TabControl.create theme tabs 1 [] ignore

              Expect.equal first.Key (Some "tabs") "Default key should be stable"
              Expect.equal second.Key first.Key "Changing the active tab must not change the key"
          }

          test "TabControl.create lets the key prop override the default key" {
              let elem =
                  TabControl.create theme [ ("Tab", Element.Default) ] 0 [ key "editor" ] ignore

              Expect.equal elem.Key (Some "editor") "Key prop should win"
          }

          test "TabControl derives the page key from the control key and tab index" {
              let tabs = [ ("One", Element.Default); ("Two", Element.Default) ]

              let elem = TabControl.create theme tabs 1 [ key "editor" ] ignore

              Expect.equal elem.Children.Head.Key (Some "editor.tab.1") "Page key should use the tab index"

              let keyed =
                  TabControl.create
                      theme
                      [ ("One",
                         { Element.Default with
                             Key = Some "own-page" }) ]
                      0
                      [ key "editor" ]
                      ignore

              Expect.equal keyed.Children.Head.Key (Some "own-page") "An explicit page key should win"
          }

          test "TabControl.tabHeaderRect maps indexes to equal header slices" {
              let bounds =
                  { X = 100f
                    Y = 50f
                    Width = 300f
                    Height = 200f }

              Expect.equal
                  (TabControl.tabHeaderRect bounds 3 1)
                  (Some
                      { X = 200f
                        Y = 50f
                        Width = 100f
                        Height = TabControl.tabHeight })
                  "Middle header should start at x=200"

              Expect.isNone (TabControl.tabHeaderRect bounds 3 3) "Out-of-range indexes should miss"
              Expect.isNone (TabControl.tabHeaderRect bounds 0 0) "An empty header row should miss"
          }

          test "TabControl.tabAt maps points to tab indexes and rejects the page area" {
              let bounds =
                  { X = 100f
                    Y = 50f
                    Width = 300f
                    Height = 200f }

              Expect.equal (TabControl.tabAt bounds 3 { X = 100f; Y = 60f }) (Some 0) "Left edge is tab 0"
              Expect.equal (TabControl.tabAt bounds 3 { X = 250f; Y = 60f }) (Some 1) "Middle is tab 1"
              Expect.equal (TabControl.tabAt bounds 3 { X = 399f; Y = 60f }) (Some 2) "Right edge is tab 2"
              Expect.isNone (TabControl.tabAt bounds 3 { X = 250f; Y = 86f }) "Below the header row should miss"
              Expect.isNone (TabControl.tabAt bounds 3 { X = 400f; Y = 60f }) "Past the right edge should miss"
              Expect.isNone (TabControl.tabAt bounds 0 { X = 100f; Y = 60f }) "No tabs should miss"
          }

          test "TabControl lays out only the active page below the header row" {
              let elem =
                  TabControl.create
                      theme
                      [ ("One", text "First" []); ("Two", text "Second" []) ]
                      1
                      [ width 300f; height 200f ]
                      ignore

              let node = ToLayout.toLayoutNode measureText elem
              Expect.hasLength node.Children 1 "Only the active page should be measured"
              Expect.equal node.Layout.Padding.Top TabControl.tabHeight "The header row should reserve page space"

              let result = LayoutCompute.compute { Width = 300f; Height = 200f } node
              Expect.hasLength result.Children 1 "Only one child result should exist"
              Expect.equal result.Children.[0].Rect.Y TabControl.tabHeight "The page rect should be offset below tabs"
          }

          test "TabControl renders headers and only the active page" {
              let elem =
                  TabControl.create
                      theme
                      [ ("One", marker "active-page"); ("Two", marker "inactive-page") ]
                      0
                      [ width 400f; height 200f ]
                      ignore

              let texts = render elem 400f 200f

              Expect.equal texts [ "One"; "Two"; "active-page" ] "Only the active page should be painted"
          }

          test "TabControl pointer press and click change the active tab" {
              let changes = ResizeArray<int>()

              let elem =
                  TabControl.create
                      theme
                      [ ("One", Element.Default)
                        ("Two", Element.Default)
                        ("Three", Element.Default) ]
                      0
                      [ width 300f; height 200f ]
                      (fun index -> changes.Add index)

              render elem 300f 200f |> ignore
              elem.OnPointerDown.Value { X = 150f; Y = 10f }
              elem.OnClick.Value()

              Expect.equal (List.ofSeq changes) [ 1 ] "Clicking the middle header should select tab 1"
          }

          test "TabControl click on the active tab does not report a change" {
              let changes = ResizeArray<int>()

              let elem =
                  TabControl.create
                      theme
                      [ ("One", Element.Default); ("Two", Element.Default) ]
                      0
                      [ width 300f; height 200f ]
                      (fun index -> changes.Add index)

              render elem 300f 200f |> ignore
              elem.OnPointerDown.Value { X = 50f; Y = 10f }
              elem.OnClick.Value()

              Expect.isEmpty changes "Clicking the active tab should not emit onTabChanged"
          }

          test "TabControl click below the header row does not change the tab" {
              let changes = ResizeArray<int>()

              let elem =
                  TabControl.create
                      theme
                      [ ("One", Element.Default); ("Two", Element.Default) ]
                      0
                      [ width 300f; height 200f ]
                      (fun index -> changes.Add index)

              render elem 300f 200f |> ignore
              elem.OnPointerDown.Value { X = 150f; Y = 120f }
              elem.OnClick.Value()

              Expect.isEmpty changes "Page clicks should not select a tab"
          }

          test "TabControl with an out-of-range active index has no page" {
              let elem =
                  TabControl.create theme [ ("One", Element.Default) ] 4 [ width 300f; height 200f ] ignore

              Expect.isEmpty elem.Children "No page should be selected"
              Expect.isEmpty (ToLayout.toLayoutNode measureText elem).Children "No page should be laid out"
              Expect.equal (render elem 300f 200f) [ "One" ] "Only the header should be painted"
          }

          test "TabControl wires the render and pointer handlers" {
              let elem = TabControl.create theme [ ("Tab", Element.Default) ] 0 [] ignore
              Expect.isSome elem.RenderCallback "RenderCallback should be set"
              Expect.isSome elem.OnClick "OnClick should be set"
              Expect.isSome elem.OnPointerDown "OnPointerDown should be set"
          } ]
