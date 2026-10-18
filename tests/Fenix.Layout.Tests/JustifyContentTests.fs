module Fenix.Layout.Tests.JustifyContentTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList "JustifyContent" [
        test "Justify.Start aligns to left" {
            let c1 = elem "c1" [||] |> width (Px 50f) |> height (Px 50f)
            let c2 = elem "c2" [||] |> width (Px 50f) |> height (Px 50f)
            let container = row 0f [| c1; c2 |] 
                           |> width (Px 200f) |> height (Px 100f)
                           |> justifyStart
            
            let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
            
            Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "Child 1 X"
            Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 50.0 "Child 2 X"
        }
        
        test "Justify.Center centers children" {
            let c1 = elem "c1" [||] |> width (Px 50f) |> height (Px 50f)
            let c2 = elem "c2" [||] |> width (Px 50f) |> height (Px 50f)
            let container = row 0f [| c1; c2 |] 
                           |> width (Px 200f) |> height (Px 100f)
                           |> justifyCenter
            
            let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
            
            Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 50.0 "Child 1 X"
            Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 100.0 "Child 2 X"
        }
        
        test "Justify.End aligns to right" {
            let c1 = elem "c1" [||] |> width (Px 50f) |> height (Px 50f)
            let c2 = elem "c2" [||] |> width (Px 50f) |> height (Px 50f)
            let container = row 0f [| c1; c2 |] 
                           |> width (Px 200f) |> height (Px 100f)
                           |> justifyEnd
            
            let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
            
            Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 100.0 "Child 1 X"
            Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 150.0 "Child 2 X"
        }
        
        test "Justify.Between spaces evenly" {
            let c1 = elem "c1" [||] |> width (Px 50f) |> height (Px 50f)
            let c2 = elem "c2" [||] |> width (Px 50f) |> height (Px 50f)
            let c3 = elem "c3" [||] |> width (Px 50f) |> height (Px 50f)
            let container = row 0f [| c1; c2; c3 |] 
                           |> width (Px 200f) |> height (Px 100f)
                           |> justifyBetween
            
            let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
            
            Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "Child 1 X"
            Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 75.0 "Child 2 X"
            Expect.floatClose Accuracy.medium (float result.Children.[2].Rect.X) 150.0 "Child 3 X"
        }
    ]
