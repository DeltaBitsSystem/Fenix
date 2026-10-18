module Fenix.Layout.Tests.IdeShellRegressionTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let private ideShell (leftSidebarWidth: float32) (rightSidebarWidth: float32) =
    let menuBar = elem "menuBar" [||] |> width Dim.Fill |> height (Px 30f)

    let toolBar = elem "toolBar" [||] |> width Dim.Fill |> height (Px 36f)

    let documentTabs = elem "documentTabs" [||] |> width Dim.Fill |> height (Px 32f)

    let leftSidebar =
        elem "leftSidebar" [||]
        |> width (Px leftSidebarWidth)
        |> height Dim.Fill
        |> shrink 0f

    let workspace =
        elem "workspace" [||] |> width Dim.Fill |> height Dim.Fill |> grow 1f

    let rightSidebar =
        elem "rightSidebar" [||]
        |> width (Px rightSidebarWidth)
        |> height Dim.Fill
        |> shrink 0f

    let middleRow =
        row 0f [| leftSidebar; workspace; rightSidebar |]
        |> width Dim.Fill
        |> height Dim.Fill

    let statusBar = elem "statusBar" [||] |> width Dim.Fill |> height (Px 24f)

    col 0f [| menuBar; toolBar; documentTabs; middleRow; statusBar |]
    |> width (Px 1280f)
    |> height (Px 800f)

let private childWidth (result: LayoutResult) (index: int) = result.Children.[index].Rect.Width

let private childX (result: LayoutResult) (index: int) = result.Children.[index].Rect.X

let private middleRowChildren (result: LayoutResult) = result.Children.[3].Children

let tests =
    testList
        "IdeShellRegression"
        [ test "Sidebars keep explicit width at 1280x800" {
              let shell = ideShell 250f 280f
              let result = LayoutCompute.compute { Width = 1280f; Height = 800f } shell
              let middle = middleRowChildren result

              Expect.floatClose Accuracy.medium (float middle.[0].Rect.Width) 250.0 "leftSidebar width"
              Expect.floatClose Accuracy.medium (float middle.[2].Rect.Width) 280.0 "rightSidebar width"
          }

          test "Sidebars keep explicit width at narrow 800x600" {
              let shell = ideShell 250f 280f
              let result = LayoutCompute.compute { Width = 800f; Height = 600f } shell
              let middle = middleRowChildren result

              Expect.floatClose Accuracy.medium (float middle.[0].Rect.Width) 250.0 "leftSidebar width at narrow"
              Expect.floatClose Accuracy.medium (float middle.[2].Rect.Width) 280.0 "rightSidebar width at narrow"
          }

          test "Workspace expands to fill remaining space" {
              let shell = ideShell 250f 280f
              let result = LayoutCompute.compute { Width = 1280f; Height = 800f } shell
              let middle = middleRowChildren result

              Expect.floatClose Accuracy.medium (float middle.[1].Rect.Width) 750.0 "workspace width (1280 - 250 - 280)"
          }

          test "Workspace gets remaining space at narrow width" {
              let shell = ideShell 250f 280f
              let result = LayoutCompute.compute { Width = 800f; Height = 600f } shell
              let middle = middleRowChildren result

              Expect.floatClose Accuracy.medium (float middle.[1].Rect.Width) 270.0 "workspace width (800 - 250 - 280)"
          }

          test "No overlap between middle row children" {
              let shell = ideShell 250f 280f
              let result = LayoutCompute.compute { Width = 1280f; Height = 800f } shell
              let middle = middleRowChildren result

              let leftRight = middle.[0].Rect.Right
              let workspaceX = middle.[1].Rect.X
              Expect.floatClose Accuracy.medium (float leftRight) (float workspaceX) "left sidebar touches workspace"

              let workspaceRight = middle.[1].Rect.Right
              let rightX = middle.[2].Rect.X
              Expect.floatClose Accuracy.medium (float workspaceRight) (float rightX) "workspace touches right sidebar"
          }

          test "No overlap at narrow width" {
              let shell = ideShell 250f 280f
              let result = LayoutCompute.compute { Width = 800f; Height = 600f } shell
              let middle = middleRowChildren result

              let leftRight = middle.[0].Rect.Right
              let workspaceX = middle.[1].Rect.X

              Expect.floatClose
                  Accuracy.medium
                  (float leftRight)
                  (float workspaceX)
                  "left sidebar touches workspace at narrow"

              let workspaceRight = middle.[1].Rect.Right
              let rightX = middle.[2].Rect.X

              Expect.floatClose
                  Accuracy.medium
                  (float workspaceRight)
                  (float rightX)
                  "workspace touches right sidebar at narrow"
          }

          test "Stacked rows do not overlap vertically" {
              let shell = ideShell 250f 280f
              let result = LayoutCompute.compute { Width = 1280f; Height = 800f } shell

              let menuBottom = result.Children.[0].Rect.Bottom
              let toolTop = result.Children.[1].Rect.Y
              Expect.floatClose Accuracy.medium (float menuBottom) (float toolTop) "menuBar touches toolBar"

              let toolBottom = result.Children.[1].Rect.Bottom
              let tabsTop = result.Children.[2].Rect.Y
              Expect.floatClose Accuracy.medium (float toolBottom) (float tabsTop) "toolBar touches documentTabs"

              let tabsBottom = result.Children.[2].Rect.Bottom
              let middleTop = result.Children.[3].Rect.Y
              Expect.floatClose Accuracy.medium (float tabsBottom) (float middleTop) "documentTabs touches middleRow"

              let middleBottom = result.Children.[3].Rect.Bottom
              let statusTop = result.Children.[4].Rect.Y
              Expect.floatClose Accuracy.medium (float middleBottom) (float statusTop) "middleRow touches statusBar"
          }

          test "Total height equals container height" {
              let shell = ideShell 250f 280f
              let result = LayoutCompute.compute { Width = 1280f; Height = 800f } shell

              Expect.floatClose Accuracy.medium (float result.Rect.Height) 800.0 "total height"
          }

          test "Nested container keeps declared height" {
              let header =
                  row 0f [| elem "label" [||] |> width (Px 80f) |> height (Px 16f) |]
                  |> width Dim.Fill
                  |> height (Px 36f)

              let shell =
                  col 0f [| header; elem "body" [||] |> width Dim.Fill |> height (Px 64f) |]

              let result = LayoutCompute.compute { Width = 300f; Height = 100f } shell

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Height) 36.0 "nested fixed height"
          }

          test "Flex children reflow to the arranged parent width" {
              let flexNode id growValue =
                  let node = elem id [||]

                  { node with
                      Layout =
                          { node.Layout with
                              Basis = Some(Px 0f)
                              Grow = growValue
                              Shrink = 0f } }

              let first = flexNode "first" 0.5f

              let divider = elem "divider" [||] |> width (Px 4f) |> shrink 0f

              let second = flexNode "second" 0.5f

              let workspace =
                  row 0f [| first; divider; second |]
                  |> width Dim.Fill
                  |> height Dim.Fill
                  |> grow 1f

              let shell =
                  row
                      0f
                      [| elem "left" [||] |> width (Px 250f) |> shrink 0f
                         workspace
                         elem "right" [||] |> width (Px 280f) |> shrink 0f |]
                  |> width (Px 1280f)
                  |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 1280f; Height = 100f } shell
              let split = result.Children.[1]

              Expect.floatClose Accuracy.medium (float split.Rect.Width) 750.0 "workspace width"
              Expect.floatClose Accuracy.medium (float split.Children.[0].Rect.Width) 373.0 "first flex width"
              Expect.floatClose Accuracy.medium (float split.Children.[1].Rect.Width) 4.0 "divider width"
              Expect.floatClose Accuracy.medium (float split.Children.[2].Rect.Width) 373.0 "second flex width"
          } ]
