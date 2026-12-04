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
        [ test "overlapping siblings resolve to the topmost (last) one" {
              let below =
                  { Element.Default with
                      Key = Some "below"
                      OnClick = Some ignore }

              let above =
                  { Element.Default with
                      Key = Some "above"
                      OnClick = Some ignore }

              let root =
                  { Element.Default with
                      Children = [ below; above ] }

              let result =
                  { makeResult (0f, 0f, 100f, 100f) with
                      Children = [| makeResult (0f, 0f, 100f, 100f); makeResult (50f, 50f, 50f, 50f) |] }

              Expect.equal
                  ((findTarget root result { X = 60f; Y = 60f }) |> Option.bind _.Key)
                  (Some "above")
                  "toast over content"

              Expect.equal
                  ((findTarget root result { X = 10f; Y = 10f }) |> Option.bind _.Key)
                  (Some "below")
                  "content outside the overlay"
          }
          test "point inside clickable element returns it" {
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
          }
          test "findChain returns the deepest element first" {
              let child =
                  { Element.Default with
                      Key = Some "child" }

              let parent =
                  { Element.Default with
                      Children = [ child ] }

              let childResult = makeResult (10f, 10f, 20f, 20f)

              let parentResult =
                  { Node = emptyNode
                    Rect =
                      { X = 0f
                        Y = 0f
                        Width = 100f
                        Height = 100f }
                    Children = [| childResult |] }

              let chain = findChain parent parentResult { X = 15f; Y = 15f }
              Expect.equal (chain |> List.map (fun e -> e.Key)) [ Some "child"; None ] "Child first, then ancestor"
          }
          test "findChain is empty outside the root" {
              let elem =
                  { Element.Default with
                      Key = Some "root" }

              let result = makeResult (0f, 0f, 100f, 100f)
              Expect.isEmpty (findChain elem result { X = 150f; Y = 150f }) "Point outside the root has no chain"
          } ]
