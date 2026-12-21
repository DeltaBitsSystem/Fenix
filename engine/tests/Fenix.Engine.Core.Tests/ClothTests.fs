module Fenix.Engine.Core.Tests.ClothTests

open System
open System.Numerics
open Expecto
open Fenix.Engine.Core

let private settings =
    { Damping = 0.98f
      RestStiffness = 0f
      Gravity = Vector3(0f, -9.81f, 0f)
      Iterations = 8
      ContactResponse = 1f
      Floor = ValueNone }

/// A vertical strip of `count` particles 0.1 m apart hanging from a pinned top particle.
let private strip count =
    let rest =
        Array.init count (fun index -> Vector3(0f, 2f - float32 index * 0.1f, 0f))

    let pinned = Array.init count (fun index -> index = 0)

    let constraints =
        Array.init (count - 1) (fun index ->
            { A = index
              B = index + 1
              RestLength = 0.1f })

    rest, pinned, constraints

let private step (cloth: Cloth) =
    cloth.Integrate(1f / 60f, 0f, null)
    cloth.Solve()

let tests =
    testList
        "Cloth"
        [ test "a hanging strip keeps its pin and its length while gravity pulls it" {
              let rest, pinned, constraints = strip 10
              let cloth = Cloth(rest, pinned, constraints, settings)

              for _ in 1..300 do
                  step cloth

              Expect.equal cloth.Positions[0] rest[0] "the pinned particle never moves"

              for c in constraints do
                  let length = Vector3.Distance(cloth.Positions[c.A], cloth.Positions[c.B])
                  Expect.floatClose { absolute = 0.01; relative = 0.0 } (float length) 0.1 "each link stays near 0.1 m"

              Expect.isLessThan cloth.Positions[9].X 0.001f "nothing pushes it sideways"
          }

          test "the rest tether pulls a displaced free particle back" {
              let cloth =
                  Cloth(
                      [| Vector3.Zero |],
                      [| false |],
                      [||],
                      { settings with
                          Gravity = Vector3.Zero
                          RestStiffness = 40f }
                  )

              cloth.Positions[0] <- Vector3(1f, 0f, 0f)

              for _ in 1..600 do
                  step cloth

              Expect.isLessThan (cloth.Positions[0].Length()) 0.05f "back near rest"
          }

          test "a fast sphere passing between two steps still hits the cloth" {
              let cloth =
                  Cloth([| Vector3(0f, 0f, 0f) |], [| false |], [||], { settings with Gravity = Vector3.Zero })

              cloth.CollideSweptSphere(Vector3(-5f, 0.05f, 0f), Vector3(5f, 0.05f, 0f), 0.2f, Vector3.Zero)
              Expect.floatClose Accuracy.medium (float cloth.Positions[0].Y) -0.15 "pushed out of the swept path"

              let untouched = Cloth([| Vector3(0f, 3f, 0f) |], [| false |], [||], settings)
              untouched.CollideSweptSphere(Vector3(-5f, 0f, 0f), Vector3(5f, 0f, 0f), 0.2f, Vector3.UnitX)
              Expect.equal untouched.Positions[0] (Vector3(0f, 3f, 0f)) "a particle outside the path is left alone"
          }

          test "an upright cylinder pushes sideways only within its height and never moves pins" {
              let rest = [| Vector3(0.1f, 1f, 0f); Vector3(0.1f, 3f, 0f); Vector3(0.1f, 1f, 0f) |]
              let cloth = Cloth(rest, [| false; false; true |], [||], settings)
              cloth.CollideUprightCylinder(Vector3.Zero, 0.4f, 0f, 1.8f)
              Expect.floatClose Accuracy.medium (float cloth.Positions[0].X) 0.4 "pushed to the surface"
              Expect.equal cloth.Positions[0].Y 1f "only horizontally"
              Expect.equal cloth.Positions[1] rest[1] "above the top"
              Expect.equal cloth.Positions[2] rest[2] "pinned"
          }

          test "the floor holds free particles up and reset restores the rest shape" {
              let rest, pinned, constraints = strip 30

              let cloth =
                  Cloth(rest, pinned, constraints, { settings with Floor = ValueSome 0.5f })

              for _ in 1..300 do
                  step cloth

              Expect.isTrue (cloth.Positions |> Array.forall (fun p -> p.Y >= 0.5f)) "nothing sinks below the floor"
              cloth.Reset()
              Expect.equal cloth.Positions rest "reset"
          }

          test "edge constraints are unique per shared edge and normals face the winding" {
              let rest = [| Vector3.Zero; Vector3.UnitX; Vector3.UnitZ; Vector3(1f, 0f, 1f) |]
              let triangles = [| 0; 2; 1; 1; 2; 3 |]
              let constraints = ClothTopology.edgeConstraints rest triangles
              Expect.hasLength constraints 5 "two triangles share one edge"
              let cloth = Cloth(rest, Array.zeroCreate 4, constraints, settings)
              let normals = Array.zeroCreate<Vector3> 4
              cloth.ComputeNormals(ReadOnlySpan triangles, Span normals)
              Expect.isTrue (normals |> Array.forall (fun n -> Vector3.Distance(n, Vector3.UnitY) < 1e-5f)) "up"
          }

          test "invalid topology is rejected" {
              Expect.throwsT<ArgumentException>
                  (fun () -> Cloth([| Vector3.Zero |], [||], [||], settings) |> ignore)
                  "missing pinned flags"

              Expect.throwsT<ArgumentException>
                  (fun () ->
                      Cloth([| Vector3.Zero |], [| false |], [| { A = 0; B = 3; RestLength = 1f } |], settings)
                      |> ignore)
                  "a constraint to nowhere"
          }

          test "a full cloth step allocates nothing" {
              let rest, pinned, constraints = strip 50
              let cloth = Cloth(rest, pinned, constraints, settings)

              let wind =
                  ClothForce(fun position time -> Vector3(MathF.Sin(time + position.Y), 0f, 0f))

              let triangles = [| 0; 1; 2 |]
              let normals = Array.zeroCreate<Vector3> 50

              let bytes =
                  Allocation.measure 200 (fun () ->
                      cloth.Integrate(1f / 60f, 1f, wind)
                      cloth.CollideSweptSphere(Vector3.Zero, Vector3.UnitY, 0.2f, Vector3.Zero)
                      cloth.CollideUprightCylinder(Vector3.Zero, 0.3f, 0f, 1.8f)
                      cloth.Solve()
                      cloth.ComputeNormals(ReadOnlySpan triangles, Span normals))

              Expect.equal bytes 0L "no allocation per step"
          } ]
