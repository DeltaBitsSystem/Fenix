module Fenix.Core.Tests.ContrastTests

open Expecto
open Fenix.Core

let tests =
    testList
        "Fenix.Core.Contrast"
        [ test "black on white is 21:1" {
              Expect.floatClose Accuracy.medium (Contrast.ratio Color.Black Color.White) 21.0 "Maximum ratio"
          }

          test "ratio is symmetric and 1:1 for equal colors" {
              let a = Color.rgb 59uy 130uy 246uy
              let b = Color.rgb 15uy 23uy 42uy
              Expect.floatClose Accuracy.medium (Contrast.ratio a b) (Contrast.ratio b a) "Symmetric"
              Expect.floatClose Accuracy.medium (Contrast.ratio a a) 1.0 "Identity"
          }

          test "relative luminance of primaries follows WCAG weights" {
              Expect.floatClose Accuracy.medium (Contrast.relativeLuminance (Color.rgb 255uy 0uy 0uy)) 0.2126 "Red"
              Expect.floatClose Accuracy.medium (Contrast.relativeLuminance (Color.rgb 0uy 255uy 0uy)) 0.7152 "Green"
              Expect.floatClose Accuracy.medium (Contrast.relativeLuminance (Color.rgb 0uy 0uy 255uy)) 0.0722 "Blue"
          }

          test "known gray pair matches the published ratio" {
              let ratio = Contrast.ratio (Color.rgb 119uy 119uy 119uy) Color.White
              Expect.isTrue (ratio > 4.47 && ratio < 4.49) "#777 on white is about 4.48"
          }

          test "large text lowers the requirement" {
              Expect.equal (Contrast.requiredRatio 16f false) 4.5 "Body"
              Expect.equal (Contrast.requiredRatio 24f false) 3.0 "Large"
              Expect.equal (Contrast.requiredRatio 19f true) 3.0 "Large bold"
              Expect.equal (Contrast.requiredRatio 14f true) 4.5 "Small bold"
          }

          test "composite blends by alpha" {
              let blended = Contrast.composite (Color.rgba 255uy 255uy 255uy 128uy) Color.Black
              Expect.isTrue (blended.R >= 127uy && blended.R <= 129uy) "Half white over black"
              Expect.equal blended.A 255uy "Opaque result"
          } ]
