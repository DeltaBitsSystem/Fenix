module Fenix.Engine.Core.Tests.SkeletonTests

open System
open System.Numerics
open Expecto
open Fenix.Engine.Core

let private near (expected: Vector3) (actual: Vector3) message =
    Expect.isLessThan (Vector3.Distance(expected, actual)) 1e-4f $"{message}: expected {expected}, got {actual}"

/// A two-bone arm along +X: the root at the origin, the elbow one unit out.
let private bindPoses =
    [| BonePose.Identity
       { BonePose.Identity with
           Translation = Vector3(1f, 0f, 0f) } |]

let private parents = [| -1; 0 |]

let private arm () =
    Skeleton.create [| "root"; "elbow" |] parents (Skeleton.inverseBindFromPoses parents bindPoses)
    |> Result.defaultWith failwith

let tests =
    testList
        "Skeleton"
        [ test "children must follow their parents" {
              Expect.isError
                  (Skeleton.create [| "a"; "b" |] [| 1; -1 |] [| Matrix4x4.Identity; Matrix4x4.Identity |])
                  "forward parent"

              Expect.isError (Skeleton.create [| "a" |] [| -1 |] [||]) "missing inverse bind"
              Expect.equal (Skeleton.tryFindBone "elbow" (arm ())) (Some 1) "names resolve"
          }

          test "the bind pose produces an identity palette" {
              let skeleton = arm ()
              let locals = Array.zeroCreate<Matrix4x4> 2
              let world = Array.zeroCreate<Matrix4x4> 2
              let palette = Array.zeroCreate<Matrix4x4> 2
              Skeleton.localMatrices (ReadOnlySpan bindPoses) (Span locals)
              Skeleton.computePalette skeleton (ReadOnlySpan locals) (Span world) (Span palette)

              for matrix in palette do
                  Expect.isTrue (matrix.IsIdentity || (matrix - Matrix4x4.Identity).M41 < 1e-5f) "no deformation"

              near (Vector3(1f, 0f, 0f)) world[1].Translation "the elbow sits at x = 1"
          }

          test "rotating the root carries the elbow and its vertices" {
              let skeleton = arm ()

              let poses =
                  [| { BonePose.Identity with
                         Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f) }
                     bindPoses[1] |]

              let locals = Array.zeroCreate<Matrix4x4> 2
              let world = Array.zeroCreate<Matrix4x4> 2
              let palette = Array.zeroCreate<Matrix4x4> 2
              Skeleton.localMatrices (ReadOnlySpan poses) (Span locals)
              Skeleton.computePalette skeleton (ReadOnlySpan locals) (Span world) (Span palette)

              let tip = SkinnedVertex.rigid (Vector3(2f, 0f, 0f)) Vector3.UnitY Vector2.Zero 1
              near (Vector3(0f, 2f, 0f)) (SkinnedVertex.skinPosition (ReadOnlySpan palette) tip) "the tip swings to +Y"

              let blended =
                  { tip with
                      Joint0 = 0us
                      Joint1 = 1us
                      Weights = Vector4(0.5f, 0.5f, 0f, 0f) }

              near
                  (Vector3(0f, 2f, 0f))
                  (SkinnedVertex.skinPosition (ReadOnlySpan palette) blended)
                  "a rigid chain blends to the same point"
          }

          test "the skinned vertex is 56 bytes" { Expect.equal sizeof<SkinnedVertex> 56 "matches the GPU layout" }

          test "palette evaluation does not allocate" {
              let skeleton = arm ()
              let poses = Array.copy bindPoses
              let locals = Array.zeroCreate<Matrix4x4> 2
              let world = Array.zeroCreate<Matrix4x4> 2
              let palette = Array.zeroCreate<Matrix4x4> 2

              let bytes =
                  Allocation.measure 1000 (fun () ->
                      Skeleton.localMatrices (ReadOnlySpan poses) (Span locals)
                      Skeleton.computePalette skeleton (ReadOnlySpan locals) (Span world) (Span palette))

              Expect.equal bytes 0L "zero bytes per frame"
          } ]
