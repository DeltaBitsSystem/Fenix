module Fenix.Layout.Tests.GapTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList "Gap" [
        test "Gap 0 means no spacing" {
            let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
            let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)
            let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)
            
            let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
            
            Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 80.0 "Child 2 X"
        }
        
        test "Gap adds spacing between children" {
            let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
            let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)
            let container = row 20f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)
            
            let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
            
            Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 100.0 "Child 2 X (80 + 20 gap)"
        }
        
        test "Gap works in column direction" {
            let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
            let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)
            let container = col 15f [| c1; c2 |] |> width (Px 200f) |> height (Px 120f)
            
            let result = LayoutCompute.compute { Width = 200f; Height = 120f } container
            
            Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Y) 65.0 "Child 2 Y (50 + 15 gap)"
        }
        
        test "Gap with multiple children" {
            let c1 = elem "c1" [||] |> width (Px 50f) |> height (Px 50f)
            let c2 = elem "c2" [||] |> width (Px 50f) |> height (Px 50f)
            let c3 = elem "c3" [||] |> width (Px 50f) |> height (Px 50f)
            let container = row 10f [| c1; c2; c3 |] |> width (Px 200f) |> height (Px 100f)
            
            let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
            
            Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "Child 1 X"
            Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 60.0 "Child 2 X (50 + 10)"
            Expect.floatClose Accuracy.medium (float result.Children.[2].Rect.X) 120.0 "Child 3 X (60 + 50 + 10)"
        }
    ]
