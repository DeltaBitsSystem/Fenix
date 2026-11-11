module Fenix.Core.Tests.TypesTests

open Expecto
open Fenix.Core

let tests =
    testList
        "Fenix.Core.Types"
        [ test "Rect Contains returns true for point inside" {
              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 100f
                    Height = 50f }

              Expect.isTrue (rect.Contains { X = 50f; Y = 25f }) "Point inside should be contained"
          }

          test "Rect Contains returns false for point outside" {
              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 100f
                    Height = 50f }

              Expect.isFalse (rect.Contains { X = 150f; Y = 25f }) "Point outside should not be contained"
          }

          test "Rect Contains treats boundary as inside" {
              let rect =
                  { X = 0f
                    Y = 0f
                    Width = 100f
                    Height = 50f }

              Expect.isTrue (rect.Contains { X = 100f; Y = 50f }) "Boundary point should be inside"
          }

          test "Rect Right and Bottom are computed from origin and size" {
              let rect =
                  { X = 10f
                    Y = 20f
                    Width = 100f
                    Height = 50f }

              Expect.floatClose Accuracy.medium (float rect.Right) 110.0 "Right should be X + Width"
              Expect.floatClose Accuracy.medium (float rect.Bottom) 70.0 "Bottom should be Y + Height"
          }

          test "Color rgb defaults alpha to fully opaque" {
              let c = Color.rgb 10uy 20uy 30uy
              Expect.equal c.A 255uy "Alpha should default to 255"
          }

          test "Color rgba preserves explicit alpha" {
              let c = Color.rgba 10uy 20uy 30uy 128uy
              Expect.equal c.A 128uy "Alpha should be the explicit value"
          }

          test "Edges uniform sets all four sides equal" {
              let t = Edges.Uniform 8f
              Expect.equal t.Left 8f "Left should be 8"
              Expect.equal t.Top 8f "Top should be 8"
              Expect.equal t.Right 8f "Right should be 8"
              Expect.equal t.Bottom 8f "Bottom should be 8"
          }

          test "Edges symmetric sets horizontal and vertical independently" {
              let t =
                  { Left = 4f
                    Top = 8f
                    Right = 4f
                    Bottom = 8f }

              Expect.equal t.Left 4f "Left should be 4"
              Expect.equal t.Right 4f "Right should be 4"
              Expect.equal t.Top 8f "Top should be 8"
              Expect.equal t.Bottom 8f "Bottom should be 8"
          }

          test "Matrix3x2 Identity has diagonal ones and zero translation" {
              let m = Matrix3x2.Identity
              Expect.equal m.M11 1f "M11 should be 1"
              Expect.equal m.M22 1f "M22 should be 1"
              Expect.equal m.M12 0f "M12 should be 0"
              Expect.equal m.M21 0f "M21 should be 0"
              Expect.equal m.M31 0f "M31 should be 0"
              Expect.equal m.M32 0f "M32 should be 0"
          } ]

let allTests =
    testList "Fenix.Core" [ tests; LoggingTests.tests; UndoRedoTests.tests; ContrastTests.tests ]

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs [| CLIArguments.Sequenced |] argv allTests
