module Fenix.Engine.Core.Tests.FramePlanTests

open System.Numerics
open Expecto
open Fenix.Engine.Core

type private Pass =
    | Shadow
    | Main
    | Bloom
    | Output
    | Debug

type private Target =
    | Cache
    | ShadowMap
    | Hdr
    | BloomChain
    | Surface
    | Overlay

let private io pass reads writes =
    { Pass = pass
      Reads = reads
      Writes = writes }

let private frame =
    [ io Shadow [ Cache ] [ ShadowMap ]
      io Main [ ShadowMap ] [ Hdr ]
      io Bloom [ Hdr ] [ BloomChain ]
      io Output [ Hdr; BloomChain ] [ Surface ] ]

let tests =
    testList
        "FramePlan and projection"
        [ test "a consistent frame validates" {
              let plan =
                  FramePlan.create [ Cache ] [ Surface ] frame
                  |> Result.defaultWith (fun error -> failtest (FramePlan.describe error))

              Expect.equal
                  (plan.Passes |> List.map (fun step -> step.Pass))
                  [ Shadow; Main; Bloom; Output ]
                  "order kept"

              Expect.isEmpty (FramePlan.unusedWrites plan) "every write is read"
          }

          test "reading a target before it is written is rejected" {
              Expect.equal
                  (FramePlan.create [] [ Surface ] frame |> Result.map ignore)
                  (Error(ReadBeforeWrite(Shadow, Cache)))
                  "the cache is not external"
          }

          test "a second writer is rejected" {
              let plan = frame @ [ io Debug [] [ Hdr ] ]

              Expect.equal
                  (FramePlan.create [ Cache ] [] plan |> Result.map ignore)
                  (Error(DuplicateWriter(Debug, Hdr)))
                  "Hdr has one writer"
          }

          test "a repeated pass and a missing output are rejected" {
              Expect.equal
                  (FramePlan.create [ Cache ] [] (frame @ [ io Main [] [ Overlay ] ])
                   |> Result.map ignore)
                  (Error(DuplicatePass Main))
                  "one entry per pass"

              Expect.equal
                  (FramePlan.create [ Cache ] [ Overlay ] frame |> Result.map ignore)
                  (Error(MissingOutput Overlay))
                  "outputs need a writer"
          }

          test "live drops passes no output depends on" {
              let plan =
                  FramePlan.create [ Cache ] [ Surface ] (frame @ [ io Debug [ Hdr ] [ Overlay ] ])
                  |> Result.defaultWith (fun error -> failtest (FramePlan.describe error))

              Expect.equal (FramePlan.unusedWrites plan) [ Overlay ] "the debug overlay is dead work"

              Expect.equal
                  (FramePlan.live plan |> List.map (fun step -> step.Pass))
                  [ Shadow; Main; Bloom; Output ]
                  "debug is pruned"
          }

          test "reversed projection maps near to 1 and far to 0" {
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
