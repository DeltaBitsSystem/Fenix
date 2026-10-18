module Fenix.Dsl.Tests.HitTestTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.HitTest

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

let private makeResult (x, y, w, h) =
    { Node = emptyNode
      Rect = { X = x; Y = y; Width = w; Height = h }
      Children = [||] }

let tests =
    testList
        "HitTest"
        [ test "point inside clickable element returns it" {
              let onClick () = ()

              let elem =
                  { Element.Default with
                      OnClick = Some onClick }

              let result = makeResult (0f, 0f, 100f, 100f)
              let hit = findTarget elem result { X = 50f; Y = 50f }
              Expect.isSome hit "Should find element"
          }
          test "point outside returns None" {
              let onClick () = ()

              let elem =
                  { Element.Default with
                      OnClick = Some onClick }

              let result = makeResult (0f, 0f, 100f, 100f)
              let hit = findTarget elem result { X = 150f; Y = 150f }
              Expect.isNone hit "Should not find element"
          }
          test "element without OnClick returns None" {
              let elem = { Element.Default with OnClick = None }
              let result = makeResult (0f, 0f, 100f, 100f)
              let hit = findTarget elem result { X = 50f; Y = 50f }
              Expect.isNone hit "Should not find element without OnClick"
          } ]
