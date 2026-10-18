module Fenix.Layout.Tests.StressTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList "Stress" [
        test "Many children in row" {
            let children = 
                [| for i in 1..50 do
                     elem (sprintf "c%d" i) [||] |> width (Px 10f) |> height (Px 10f) |]
            let container = row 2f children |> width (Px 600f) |> height (Px 100f)
            
            let result = LayoutCompute.compute { Width = 600f; Height = 100f } container
            
            Expect.equal result.Children.Length 50 "Should have 50 children"
        }
        
        test "Many children in column" {
            let children = 
                [| for i in 1..50 do
                     elem (sprintf "c%d" i) [||] |> width (Px 10f) |> height (Px 10f) |]
            let container = col 2f children |> width (Px 100f) |> height (Px 600f)
            
            let result = LayoutCompute.compute { Width = 100f; Height = 600f } container
            
            Expect.equal result.Children.Length 50 "Should have 50 children"
        }
        
        test "Deep nesting depth 5" {
            let rec buildDepth n =
                if n = 0 then
                    elem "leaf" [||] |> width (Px 50f) |> height (Px 50f)
                else
                    col 0f [| buildDepth (n - 1) |]
            
            let container = buildDepth 5 |> width (Px 200f) |> height (Px 200f)
            
            let result = LayoutCompute.compute { Width = 200f; Height = 200f } container
            
            Expect.isTrue (result.Children.Length >= 0) "Should compute without stack overflow"
        }
        
        test "Wide and deep tree" {
            let buildBranch n =
                [| for i in 1..n do
                     elem (sprintf "b%d" i) [||] |> width (Px 20f) |> height (Px 20f) |]
            
            let container = 
                col 0f [| 
                    row 0f (buildBranch 10)
                    row 0f (buildBranch 10)
                    row 0f (buildBranch 10)
                |] |> width (Px 300f) |> height (Px 100f)
            
            let result = LayoutCompute.compute { Width = 300f; Height = 100f } container
            
            Expect.equal result.Children.Length 3 "Should have 3 rows"
        }
    ]
