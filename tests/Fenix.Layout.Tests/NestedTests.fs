module Fenix.Layout.Tests.NestedTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList "Nested" [
        test "Row inside column" {
            let inner1 = elem "inner1" [||] |> width (Px 50f) |> height (Px 30f)
            let inner2 = elem "inner2" [||] |> width (Px 50f) |> height (Px 30f)
            let row = row 10f [| inner1; inner2 |]
            
            let outer1 = elem "outer1" [||] |> width (Px 200f) |> height (Px 50f)
            let container = col 0f [| outer1; row |] |> width (Px 200f) |> height (Px 120f)
            
            let result = LayoutCompute.compute { Width = 200f; Height = 120f } container
            
            Expect.equal result.Children.Length 2 "Should have 2 children"
            Expect.equal result.Children.[1].Children.Length 2 "Row should have 2 children"
        }
        
        test "Column inside row" {
            let inner1 = elem "inner1" [||] |> width (Px 50f) |> height (Px 30f)
            let inner2 = elem "inner2" [||] |> width (Px 50f) |> height (Px 30f)
            let col = col 10f [| inner1; inner2 |]
            
            let outer1 = elem "outer1" [||] |> width (Px 80f) |> height (Px 100f)
            let container = row 0f [| outer1; col |] |> width (Px 200f) |> height (Px 100f)
            
            let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
            
            Expect.equal result.Children.Length 2 "Should have 2 children"
            Expect.equal result.Children.[1].Children.Length 2 "Column should have 2 children"
        }
        
        test "Deeply nested layout" {
            let leaf = elem "leaf" [||] |> width (Px 50f) |> height (Px 30f)
            let innerCol = col 0f [| leaf |]
            let innerRow = row 0f [| innerCol |]
            let outerCol = col 0f [| innerRow |]
            let container = row 0f [| outerCol |] |> width (Px 200f) |> height (Px 100f)
            
            let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
            
            Expect.equal result.Children.Length 1 "Should have 1 child"
        }
        
        test "Grow works in nested layout" {
            let inner1 = elem "inner1" [||] |> width (Px 50f) |> height (Px 30f)
            let inner2 = elem "inner2" [||] |> width (Px 50f) |> height (Px 30f) |> grow 1f
            let innerRow = row 0f [| inner1; inner2 |]
            
            let outer1 = elem "outer1" [||] |> width (Px 200f) |> height (Px 50f)
            let container = col 0f [| outer1; innerRow |] |> width (Px 200f) |> height (Px 100f)
            
            let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
            
            Expect.equal result.Children.[1].Children.Length 2 "Inner row has 2 children"
        }
    ]
