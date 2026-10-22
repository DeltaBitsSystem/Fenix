module Fenix.Designer.GeometryTests

open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Designer

let private viewport = { Width = 400f; Height = 300f }

let private nestedDocument () =
    let title = DesignerNode.createDefault "title" "Title" ElementKind.Text
    let action = DesignerNode.createDefault "action" "Action" ElementKind.Button

    let header =
        { DesignerNode.createDefault "header" "Header" ElementKind.Box with
            Properties = Map.ofList [ "Gap", "6"; "Padding", "8" ]
            Children = [ title; action ] }

    let footer = DesignerNode.createDefault "footer" "Footer" ElementKind.Text

    { DesignerNode.createDefault "root" "Root" ElementKind.Box with
        Properties = Map.ofList [ "Gap", "10"; "Padding", "12" ]
        Children = [ header; footer ] }

let private rect (nodeId: string) (geometry: Map<string, Rect>) =
    match DesignerGeometry.tryFind nodeId geometry with
    | Some rect -> rect
    | None -> failtest (sprintf "Missing rect for %s." nodeId)

let private expectNear (label: string) (expected: float32) (actual: float32) =
    Expect.isTrue (abs (expected - actual) < 0.001f) (sprintf "%s: expected %f, got %f" label expected actual)

let private containsRect (outer: Rect) (inner: Rect) =
    inner.X >= outer.X
    && inner.Y >= outer.Y
    && inner.Right <= outer.Right
    && inner.Bottom <= outer.Bottom

[<Tests>]
let tests =
    testList
        "Geometry"
        [ testCase "nested containers produce absolute rects"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = DesignerGeometry.compute ExtendedTheme.Default viewport root

              Expect.equal (Map.count geometry) 5 "Every document node must have a rect"

              let rootRect = rect "root" geometry
              let headerRect = rect "header" geometry
              let titleRect = rect "title" geometry
              let actionRect = rect "action" geometry
              let footerRect = rect "footer" geometry

              expectNear "root x" 16f rootRect.X
              expectNear "root y" 16f rootRect.Y
              expectNear "root width" 368f rootRect.Width
              expectNear "header x" (rootRect.X + 12f) headerRect.X
              expectNear "header y" (rootRect.Y + 12f) headerRect.Y
              expectNear "header width" (rootRect.Width - 24f) headerRect.Width
              expectNear "title x" (headerRect.X + 8f) titleRect.X
              expectNear "title y" (headerRect.Y + 8f) titleRect.Y
              Expect.isTrue (titleRect.Width > 0f) "Text keeps its measured width"
              Expect.isTrue (titleRect.Width < headerRect.Width) "Text does not stretch beyond its measured width"
              expectNear "action x" (headerRect.X + 8f) actionRect.X
              expectNear "action y" (titleRect.Y + titleRect.Height + 6f) actionRect.Y
              expectNear "action width" 100f actionRect.Width
              expectNear "action height" 36f actionRect.Height
              expectNear "footer x" (rootRect.X + 12f) footerRect.X
              expectNear "footer y" (headerRect.Y + headerRect.Height + 10f) footerRect.Y
              Expect.isTrue (footerRect.Width > 0f) "Text keeps its measured width"

              for parent, child in
                  [ rootRect, headerRect
                    rootRect, footerRect
                    headerRect, titleRect
                    headerRect, actionRect ] do
                  Expect.isTrue (containsRect parent child) "A child rect must stay inside its parent rect"

          testCase "preview constraint resizes fill widths"
          <| fun () ->
              let root = nestedDocument ()
              let narrow = DesignerGeometry.compute ExtendedTheme.Default viewport root

              let wide =
                  DesignerGeometry.compute ExtendedTheme.Default { viewport with Width = 600f } root

              for nodeId in [ "root"; "header" ] do
                  expectNear (nodeId + " width") ((rect nodeId narrow).Width + 200f) (rect nodeId wide).Width

              expectNear "title width" (rect "title" narrow).Width (rect "title" wide).Width
              expectNear "footer width" (rect "footer" narrow).Width (rect "footer" wide).Width
              expectNear "action width" 100f (rect "action" wide).Width
              expectNear "action height" (rect "action" narrow).Height (rect "action" wide).Height
              expectNear "root height" (rect "root" narrow).Height (rect "root" wide).Height

          testCase "nodeAt returns the deepest containing node"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = DesignerGeometry.compute ExtendedTheme.Default viewport root
              let headerRect = rect "header" geometry
              let actionRect = rect "action" geometry
              let rootRect = rect "root" geometry
              let footerRect = rect "footer" geometry

              let center (value: Rect) =
                  { X = value.X + value.Width / 2f
                    Y = value.Y + value.Height / 2f }

              Expect.equal
                  (DesignerGeometry.nodeAt geometry (center actionRect))
                  (Some "action")
                  "The button is deeper than its container"

              Expect.equal
                  (DesignerGeometry.nodeAt geometry (center footerRect))
                  (Some "footer")
                  "Leaves must win over the root"

              Expect.equal
                  (DesignerGeometry.nodeAt
                      geometry
                      { X = headerRect.X + 1f
                        Y = headerRect.Bottom - 1f })
                  (Some "header")
                  "Container padding belongs to the container"

              Expect.equal
                  (DesignerGeometry.nodeAt
                      geometry
                      { X = rootRect.X + 1f
                        Y = rootRect.Y + 1f })
                  (Some "root")
                  "Root padding belongs to the root"

              Expect.equal
                  (DesignerGeometry.nodeAt geometry { X = 1000f; Y = 1000f })
                  None
                  "Points outside every rect must not resolve"

          testCase "containerAt returns the nearest drop container"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = DesignerGeometry.compute ExtendedTheme.Default viewport root
              let headerRect = rect "header" geometry
              let actionRect = rect "action" geometry
              let rootRect = rect "root" geometry

              let center (value: Rect) =
                  { X = value.X + value.Width / 2f
                    Y = value.Y + value.Height / 2f }

              Expect.equal
                  (DesignerGeometry.containerAt root geometry (center actionRect))
                  (Some "header")
                  "The nearest container must accept the drop"

              Expect.equal
                  (DesignerGeometry.containerAt
                      root
                      geometry
                      { X = rootRect.X + 1f
                        Y = rootRect.Y + 1f })
                  (Some "root")
                  "Root padding resolves to the root container"

              Expect.equal
                  (DesignerGeometry.containerAt root geometry { X = 1000f; Y = 1000f })
                  None
                  "Points outside the document have no container"

          testCase "same input produces the same geometry"
          <| fun () ->
              let root = nestedDocument ()
              let first = DesignerGeometry.compute ExtendedTheme.Default viewport root
              let second = DesignerGeometry.compute ExtendedTheme.Default viewport root
              let actionRect = rect "action" first

              Expect.equal first second "Geometry must be deterministic"
              Expect.equal (Map.toList first) (Map.toList second) "Key order must be stable"

              let point =
                  { X = actionRect.X + actionRect.Width / 2f
                    Y = actionRect.Y + actionRect.Height / 2f }

              Expect.equal
                  (DesignerGeometry.nodeAt first point)
                  (DesignerGeometry.nodeAt second point)
                  "Hit testing must be deterministic" ]
