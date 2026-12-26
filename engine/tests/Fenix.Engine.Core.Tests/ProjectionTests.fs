module Fenix.Engine.Core.Tests.ProjectionTests

open System.Numerics
open Expecto
open Fenix.Engine.Core

let tests =
    testList
        "projection"
        [ test "reversed projection maps near to 1 and far to 0" {
              let camera =
                  { Camera.Default with
                      Position = Vector3.Zero
                      Target = -Vector3.UnitZ
                      NearPlane = 0.5f
                      FarPlane = 200f }

              let depthAt distance =
                  let clip =
                      Vector4.Transform(Vector4(0f, 0f, -distance, 1f), camera.ReversedViewProjection 1.5f)

                  clip.Z / clip.W

              Expect.floatClose Accuracy.medium (float (depthAt 0.5f)) 1.0 "near plane"
              Expect.floatClose Accuracy.medium (float (depthAt 200f)) 0.0 "far plane"
              Expect.isGreaterThan (depthAt 10f) (depthAt 20f) "nearer is greater"

              let standard =
                  Vector4.Transform(Vector4(0f, 0f, -10f, 1f), camera.ViewProjection 1.5f)

              Expect.floatClose
                  Accuracy.medium
                  (float (depthAt 10f))
                  (float (1f - standard.Z / standard.W))
                  "z' = 1 - z"
          } ]
