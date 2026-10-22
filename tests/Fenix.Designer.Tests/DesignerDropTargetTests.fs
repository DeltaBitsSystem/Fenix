module Fenix.Designer.DropTargetTests

open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Designer

let private viewport = { Width = 400f; Height = 300f }

let private fixedMeasure (text: string) (style: TextStyle) : TextMetrics =
    { Width = float32 (max 1 text.Length) * style.Size
      Height = style.Size
      Baseline = style.Size * 0.8f }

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

let private geometryOf root =
    DesignerGeometry.computeWithMeasure fixedMeasure ExtendedTheme.Default viewport root

let private rect (nodeId: string) (geometry: Map<string, Rect>) =
    match DesignerGeometry.tryFind nodeId geometry with
    | Some value -> value
    | None -> failtest (sprintf "Missing rect for %s." nodeId)

let private center (value: Rect) =
    { X = value.X + value.Width / 2f
      Y = value.Y + value.Height / 2f }

let private midpointY (value: Rect) = value.Y + value.Height / 2f

let private target parentId index = { ParentId = parentId; Index = index }

[<Tests>]
let tests =
    testList
        "Drop targets"
        [ testCase "nested containers choose the deepest container"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = geometryOf root
              let actionRect = rect "action" geometry

              Expect.equal
                  (DragDrop.find root geometry (center actionRect))
                  (Some(target "header" 1))
                  "A leaf inside a nested container must drop into that container"

              Expect.equal
                  (DragDrop.find
                      root
                      geometry
                      { X = actionRect.X + 1f
                        Y = actionRect.Bottom - 1f })
                  (Some(target "header" 2))
                  "The container still owns its padding"

              Expect.equal
                  (DragDrop.find
                      root
                      geometry
                      { X = actionRect.X + 1f
                        Y = actionRect.Y + 1f })
                  (Some(target "header" 1))
                  "The upper half of a child inserts before it"

          testCase "insertion index follows child midpoints"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = geometryOf root
              let titleRect = rect "title" geometry
              let actionRect = rect "action" geometry
              let headerRect = rect "header" geometry

              let point y = { X = headerRect.X + 1f; Y = y }

              Expect.equal
                  (DragDrop.find root geometry (point titleRect.Y))
                  (Some(target "header" 0))
                  "Above the first child inserts at the start"

              Expect.equal
                  (DragDrop.find root geometry (point (titleRect.Bottom + 1f)))
                  (Some(target "header" 1))
                  "Between two children inserts between them"

              Expect.equal
                  (DragDrop.find root geometry (point (actionRect.Bottom + 1f)))
                  (Some(target "header" 2))
                  "Below the last child inserts at the end"

              Expect.equal
                  (DragDrop.find root geometry (point (midpointY titleRect)))
                  (Some(target "header" 0))
                  "A pointer exactly on the first midpoint inserts before it"

              Expect.equal
                  (DragDrop.find root geometry (point (midpointY actionRect)))
                  (Some(target "header" 1))
                  "A pointer exactly on the second midpoint inserts before it"

          testCase "container borders count as inside"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = geometryOf root
              let rootRect = rect "root" geometry

              Expect.equal
                  (DragDrop.find root geometry { X = rootRect.X; Y = rootRect.Bottom })
                  (Some(target "root" 2))
                  "The bottom left border belongs to the container"

              Expect.equal
                  (DragDrop.find root geometry { X = rootRect.Right; Y = rootRect.Y })
                  (Some(target "root" 0))
                  "The top right border belongs to the container"

              Expect.equal
                  (DragDrop.find root geometry { X = 1000f; Y = 1000f })
                  None
                  "A pointer outside every container has no drop target"

          testCase "an empty container accepts at index zero"
          <| fun () ->
              let empty =
                  { DesignerNode.createDefault "empty" "Empty" ElementKind.Box with
                      Properties = Map.ofList [ "Width", "200"; "Height", "100" ] }

              let root =
                  { DesignerNode.createDefault "root" "Root" ElementKind.Box with
                      Children = [ empty ] }

              let geometry = geometryOf root
              let emptyRect = rect "empty" geometry

              Expect.equal
                  (DragDrop.find root geometry (center emptyRect))
                  (Some(target "empty" 0))
                  "An empty container only accepts at the start"

          testCase "zero size children do not create insertion slots"
          <| fun () ->
              let zero =
                  { DesignerNode.createDefault "zero" "Zero" ElementKind.Text with
                      Properties =
                          Map.ofList
                              [ "Text", "Zero"
                                "FontSize", "14"
                                "Color", "#E0E0E0"
                                "Width", "0"
                                "Height", "0" ] }

              let first = DesignerNode.createDefault "first" "First" ElementKind.Button
              let second = DesignerNode.createDefault "second" "Second" ElementKind.Button

              let root =
                  { DesignerNode.createDefault "root" "Root" ElementKind.Box with
                      Children = [ zero; first; second ] }

              let geometry = geometryOf root
              let firstRect = rect "first" geometry
              let secondRect = rect "second" geometry

              Expect.equal (rect "zero" geometry).Width 0f "The fixture needs a zero width child"
              Expect.equal (rect "zero" geometry).Height 0f "The fixture needs a zero height child"

              Expect.equal
                  (DragDrop.find
                      root
                      geometry
                      { X = firstRect.X + 1f
                        Y = midpointY firstRect })
                  (Some(target "root" 1))
                  "A zero size sibling does not add a midpoint of its own"

              Expect.equal
                  (DragDrop.find
                      root
                      geometry
                      { X = secondRect.X + 1f
                        Y = midpointY secondRect })
                  (Some(target "root" 2))
                  "Zero size siblings must not shift later insertion indices"

          testCase "overlapping rects stay deterministic in document order"
          <| fun () ->
              let first = DesignerNode.createDefault "first" "First" ElementKind.Text
              let second = DesignerNode.createDefault "second" "Second" ElementKind.Text

              let root =
                  { DesignerNode.createDefault "root" "Root" ElementKind.Box with
                      Children = [ first; second ] }

              let geometry =
                  Map.ofList
                      [ "root",
                        { X = 0f
                          Y = 0f
                          Width = 200f
                          Height = 200f }
                        "first",
                        { X = 10f
                          Y = 10f
                          Width = 100f
                          Height = 40f }
                        "second",
                        { X = 10f
                          Y = 40f
                          Width = 100f
                          Height = 40f } ]

              Expect.equal
                  (DragDrop.find root geometry { X = 20f; Y = 35f })
                  (Some(target "root" 1))
                  "Overlapping rects still insert after the first midpoint"

              Expect.equal
                  (DragDrop.find root geometry { X = 20f; Y = 65f })
                  (Some(target "root" 2))
                  "Overlapping rects still insert after the last midpoint"

              let identical = geometry |> Map.add "second" geometry.["first"]

              let firstResult = DragDrop.find root identical { X = 20f; Y = 30f }

              Expect.equal firstResult (Some(target "root" 0)) "Identical rects insert before the first document child"

              Expect.equal
                  (List.init 10 (fun _ -> DragDrop.find root identical { X = 20f; Y = 30f }))
                  (List.replicate 10 firstResult)
                  "Identical rects must resolve identically on every call"

          testCase "repeated queries produce the same target"
          <| fun () ->
              let root = nestedDocument ()
              let geometry = geometryOf root
              let actionRect = rect "action" geometry
              let point = center actionRect

              let results = List.init 10 (fun _ -> DragDrop.find root geometry point)

              Expect.equal
                  results
                  (List.replicate 10 (Some(target "header" 1)))
                  "Drop target selection must be deterministic" ]
