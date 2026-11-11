module Fenix.Controls.Tests.DocumentTabsTests

open System.Numerics
open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let theme = ExtendedTheme.Default

let private bounds =
    { X = 0f
      Y = 0f
      Width = 600f
      Height = 36f }

let private measureText (text: string) (style: TextStyle) : TextMetrics =
    { Width = float32 text.Length * style.Size * 0.6f
      Height = style.Size
      Baseline = style.Size * 0.8f }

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
    | None -> failtest "DocumentTabs must expose a render callback"

    canvas.Texts

let private render (element: Element) width height =
    renderWith element (buildResult element width height)

let private layouts (tabs: TabItem list) =
    DocumentTabs.layoutTabs bounds measureText (toTextStyle theme.Text.Secondary) tabs

let private click (element: Element) x y =
    element.OnPointerDown.Value { X = x; Y = y }
    element.OnClick.Value()

let private tabA =
    { Id = "a"
      Title = "Alpha"
      IsDirty = false
      IsCloseable = true }

let private tabB =
    { Id = "b"
      Title = "Beta"
      IsDirty = true
      IsCloseable = false }

let private tabC =
    { Id = "c"
      Title = "Gamma"
      IsDirty = false
      IsCloseable = true }

let tests =
    testList
        "DocumentTabs"
        [ test "DocumentTabs.create returns Element with Custom kind" {
              let elem =
                  DocumentTabs.create theme [ tabA ] "a" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              match elem.Kind with
              | Custom name -> Expect.equal name "DocumentTabs" "Custom name should be DocumentTabs"
              | _ -> failtest "Kind should be Custom DocumentTabs"
          }

          test "DocumentTabs.create stores activeTabId in Extra" {
              let elem =
                  DocumentTabs.create theme [ tabA ] "a" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              let stored =
                  elem.Extra.TryFind("controls.activeTabIndex")
                  |> Option.map (fun v -> v :?> string)

              Expect.equal stored (Some "a") "activeTabId should be 'a'"
          }

          test "DocumentTabs.create uses a stable key independent of the active tab" {
              let first =
                  DocumentTabs.create theme [ tabA; tabB ] "a" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              let second =
                  DocumentTabs.create theme [ tabA; tabB ] "b" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              Expect.equal first.Key (Some "documentTabs") "Default key should be stable"
              Expect.equal second.Key first.Key "Changing the active tab must not change the key"
          }

          test "DocumentTabs.create lets the key prop override the default key" {
              let elem =
                  DocumentTabs.create theme [] "" [ key "editor-tabs" ] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              Expect.equal elem.Key (Some "editor-tabs") "Key prop should win"
          }

          test "DocumentTabs.create sets Theme" {
              let elem =
                  DocumentTabs.create theme [] "" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              Expect.isSome elem.Theme "Theme should be set"
          }

          test "DocumentTabs.create applies props" {
              let elem =
                  DocumentTabs.create theme [] "" [ width 600f ] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              Expect.equal elem.Style.Width (Some(Dim.Px 600f)) "Width prop should be applied"
          }

          test "DocumentTabs.create wires pointer and click handlers" {
              let elem =
                  DocumentTabs.create theme [ tabA ] "a" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              Expect.isSome elem.RenderCallback "RenderCallback should be set"
              Expect.isSome elem.OnClick "OnClick should be set"
              Expect.isSome elem.OnPointerDown "OnPointerDown should be set"
          }

          test "DocumentTabs.layoutTabs lays tabs out left to right" {
              let result = layouts [ tabA; tabB ]

              Expect.hasLength result 2 "Both tabs should be laid out"
              Expect.equal result.[0].Rect.X 0f "The first tab starts at the left edge"
              Expect.equal result.[1].Rect.X result.[0].Rect.Width "The second tab follows the first"
              Expect.isTrue (result.[0].CloseRect.IsSome) "Closeable tabs expose a close hit area"
              Expect.isNone result.[1].CloseRect "Non-closeable tabs have no close hit area"
          }

          test "DocumentTabs.closeButtonRect stays inside the tab" {
              let rect =
                  { X = 100f
                    Y = 0f
                    Width = 120f
                    Height = 36f }

              let closeRect = DocumentTabs.closeButtonRect rect
              Expect.equal (closeRect.X + closeRect.Width) 220f "The close area should end at the tab edge"

              Expect.isTrue
                  (rect.Contains
                      { X = closeRect.X + 1f
                        Y = closeRect.Y + 1f })
                  "The close area is inside"
          }

          test "DocumentTabs.hitTest maps each tab to its own id" {
              let laidOut = layouts [ tabA; tabB; tabC ]

              for layout in laidOut do
                  let point =
                      { X = layout.Rect.X + 5f
                        Y = layout.Rect.Y + 10f }

                  Expect.equal
                      (DocumentTabs.hitTest bounds laidOut point)
                      (Some(DocumentTabs.TabHit layout.Tab.Id))
                      "The left text area of a tab should hit that tab"
          }

          test "DocumentTabs.hitTest prefers the close button over the tab" {
              let laidOut = layouts [ tabA; tabB ]
              let closeRect = laidOut.[0].CloseRect.Value

              let point =
                  { X = closeRect.X + closeRect.Width / 2f
                    Y = closeRect.Y + closeRect.Height / 2f }

              Expect.equal
                  (DocumentTabs.hitTest bounds laidOut point)
                  (Some(DocumentTabs.CloseHit "a"))
                  "The close area should win over the tab body"
          }

          test "DocumentTabs.hitTest maps the plus area to NewTabHit" {
              let laidOut = layouts [ tabA; tabB ]
              let addRect = DocumentTabs.newTabRect bounds laidOut

              let point =
                  { X = addRect.X + addRect.Width / 2f
                    Y = addRect.Y + addRect.Height / 2f }

              Expect.equal (DocumentTabs.hitTest bounds laidOut point) (Some DocumentTabs.NewTabHit) "Plus should add"
          }

          test "DocumentTabs.hitTest rejects points outside the strip" {
              let laidOut = layouts [ tabA; tabB ]

              Expect.isNone
                  (DocumentTabs.hitTest bounds laidOut { X = 10f; Y = 80f })
                  "Points below the strip should miss"

              let addRect = DocumentTabs.newTabRect bounds laidOut

              Expect.isNone
                  (DocumentTabs.hitTest bounds laidOut { X = addRect.Right + 10f; Y = 10f })
                  "Empty space after the plus should miss"
          }

          test "DocumentTabs click selects the clicked tab without cycling" {
              let clicked = ResizeArray<string>()

              let elem =
                  DocumentTabs.create
                      theme
                      [ tabA; tabB; tabC ]
                      "a"
                      [ width 600f ]
                      (fun id -> clicked.Add id)
                      (fun _ -> ())
                      (fun () -> ())

              render elem 600f 36f |> ignore
              let laidOut = layouts [ tabA; tabB; tabC ]
              let secondRect = laidOut.[1].Rect
              click elem (secondRect.X + 5f) 10f

              Expect.equal (List.ofSeq clicked) [ "b" ] "The clicked tab should be selected, not the next one"
          }

          test "DocumentTabs click on the active tab reports the active id" {
              let clicked = ResizeArray<string>()

              let elem =
                  DocumentTabs.create
                      theme
                      [ tabA; tabB ]
                      "a"
                      [ width 600f ]
                      (fun id -> clicked.Add id)
                      (fun _ -> ())
                      (fun () -> ())

              render elem 600f 36f |> ignore
              let laidOut = layouts [ tabA; tabB ]
              let firstRect = laidOut.[0].Rect
              click elem (firstRect.X + 5f) 10f

              Expect.equal (List.ofSeq clicked) [ "a" ] "Clicking the active tab should still report it"
          }

          test "DocumentTabs close button closes only the clicked tab" {
              let clicked = ResizeArray<string>()
              let closed = ResizeArray<string>()

              let elem =
                  DocumentTabs.create
                      theme
                      [ tabA; tabB; tabC ]
                      "a"
                      [ width 600f ]
                      (fun id -> clicked.Add id)
                      (fun id -> closed.Add id)
                      (fun () -> ())

              render elem 600f 36f |> ignore
              let laidOut = layouts [ tabA; tabB; tabC ]
              let closeRect = laidOut.[2].CloseRect.Value
              click elem (closeRect.X + closeRect.Width / 2f) (closeRect.Y + closeRect.Height / 2f)

              Expect.equal (List.ofSeq closed) [ "c" ] "Only the clicked close button should close"
              Expect.isEmpty clicked "Closing should not also select the tab"
          }

          test "DocumentTabs non-closeable tab click selects the tab" {
              let clicked = ResizeArray<string>()
              let closed = ResizeArray<string>()

              let elem =
                  DocumentTabs.create
                      theme
                      [ tabA; tabB ]
                      "a"
                      [ width 600f ]
                      (fun id -> clicked.Add id)
                      (fun id -> closed.Add id)
                      (fun () -> ())

              render elem 600f 36f |> ignore
              let laidOut = layouts [ tabA; tabB ]
              let secondRect = laidOut.[1].Rect
              click elem (secondRect.Right - 4f) (secondRect.Y + 10f)

              Expect.equal (List.ofSeq clicked) [ "b" ] "The right side of a non-closeable tab selects it"
              Expect.isEmpty closed "A non-closeable tab must not close"
          }

          test "DocumentTabs plus button adds a tab" {
              let added = ResizeArray<unit>()

              let elem =
                  DocumentTabs.create theme [ tabA ] "a" [ width 600f ] (fun _ -> ()) (fun _ -> ()) (fun () ->
                      added.Add(()))

              render elem 600f 36f |> ignore
              let addRect = DocumentTabs.newTabRect bounds (layouts [ tabA ])
              click elem (addRect.X + addRect.Width / 2f) (addRect.Y + addRect.Height / 2f)

              Expect.hasLength added 1 "The plus button should add a tab"
          }

          test "DocumentTabs click outside the strip does nothing" {
              let clicked = ResizeArray<string>()
              let closed = ResizeArray<string>()
              let added = ResizeArray<int>()

              let elem =
                  DocumentTabs.create
                      theme
                      [ tabA; tabB ]
                      "a"
                      [ width 600f ]
                      (fun id -> clicked.Add id)
                      (fun id -> closed.Add id)
                      (fun () -> added.Add 1)

              render elem 600f 36f |> ignore
              click elem 500f 80f

              Expect.isEmpty clicked "No tab should be selected"
              Expect.isEmpty closed "No tab should be closed"
              Expect.isEmpty added "No tab should be added"
          }

          test "DocumentTabs renders titles and the add button" {
              let elem =
                  DocumentTabs.create theme [ tabA; tabB ] "a" [ width 600f ] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              let texts = render elem 600f 36f

              Expect.equal
                  (texts |> List.filter (fun text -> text <> "x" && text <> "+"))
                  [ "Alpha"; "Beta" ]
                  "Every tab title should be painted"

              Expect.contains texts "+" "The add button should be painted"
          } ]
