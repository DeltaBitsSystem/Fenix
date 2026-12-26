module Fenix.Engine.Core.Tests.MeshSimplifierTests

open System
open System.Collections.Generic
open System.Numerics
open Expecto
open Fenix.Engine.Core

/// A flat square of `cells` by `cells`, in two halves that share no vertex along the middle.
let private halves cells =
    let positions = ResizeArray<Vector3>()
    let indices = ResizeArray<uint32>()

    for half in 0..1 do
        let first = uint32 positions.Count

        for y in 0..cells do
            for x in 0 .. cells / 2 do
                positions.Add(Vector3(float32 (x + half * cells / 2), float32 y, 0f))

        let row = uint32 (cells / 2 + 1)

        for y in 0 .. cells - 1 do
            for x in 0 .. cells / 2 - 1 do
                let a = first + uint32 y * row + uint32 x
                indices.AddRange [ a; a + 1u; a + row; a + row; a + 1u; a + row + 1u ]

    positions.ToArray(), indices.ToArray()

let private triangles (positions: Vector3[]) (indices: uint32[]) =
    indices
    |> Array.chunkBySize 3
    |> Array.map (fun t -> positions[int t[0]], positions[int t[1]], positions[int t[2]])

let private area (a, b, c) =
    Vector3.Cross(b - a, c - a).Length() * 0.5f

/// Edges, by position, that have no triangle on their other side.
let private openEdges (positions: Vector3[]) indices =
    let edges = HashSet<struct (Vector3 * Vector3)>()

    for a, b, c in triangles positions indices do
        for edge in [ struct (a, b); struct (b, c); struct (c, a) ] do
            edges.Add edge |> ignore

    edges
    |> Seq.filter (fun (struct (a, b)) -> not (edges.Contains(struct (b, a))))
    |> Seq.length

let tests =
    testList
        "mesh simplifier"
        [ test "a flat sheet keeps its outline and the join of its halves" {
              let positions, indices = halves 16
              let level = (MeshSimplifier.levels positions indices [| 0.001f |])[0]
              Expect.isLessThan level.Length (indices.Length / 20) "flat cells are gone"

              Expect.floatClose
                  Accuracy.medium
                  (triangles positions level |> Array.sumBy (area >> float))
                  256.0
                  "the sheet covers the same ground"

              let ofFirstHalf index = int index < positions.Length / 2

              for triangle in Array.chunkBySize 3 level do
                  Expect.equal
                      (triangle |> Array.distinctBy ofFirstHalf |> Array.length)
                      1
                      "no triangle mixes the vertices of both halves"
          }

          test "a sphere with a texture seam stays closed and near its surface" {
              let sphere = Meshes.sphere 64 32
              let positions = sphere.Vertices |> Array.map _.Position
              // The seam's two sides must be the same place to the bit, as an exporter writes them.
              let positions =
                  positions
                  |> Array.map (fun p ->
                      Vector3(MathF.Round(p.X, 5) + 0f, MathF.Round(p.Y, 5) + 0f, MathF.Round(p.Z, 5) + 0f))

              let errors = [| 0.002f; 0.01f; 0.05f |]
              let levels = MeshSimplifier.levels positions sphere.Indices errors

              let counts = levels |> Array.map _.Length
              Expect.isLessThan counts[0] sphere.Indices.Length "the first level is coarser than the mesh"
              Expect.isTrue (counts[1] < counts[0] && counts[2] < counts[1]) "each level is coarser than the one before"

              Expect.isLessThan
                  counts[2]
                  (sphere.Indices.Length / 8)
                  "a loose limit removes most of it, but the fans at the poles, where many vertices meet"

              for error, level in Array.zip errors levels do
                  Expect.equal (openEdges positions level) 0 "no crack opens along the seam"

                  for a, b, c in triangles positions level do
                      let depth = 1f - ((a + b + c) / 3f).Length()
                      Expect.isLessThan depth (error * 4f) "the surface stays near the sphere"
          }

          test "no triangle turns over" {
              let sphere = Meshes.sphere 48 24
              let positions = sphere.Vertices |> Array.map _.Position

              let outward (a, b, c) =
                  Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c)

              let before = triangles positions sphere.Indices
              let facing = Math.Sign(outward before[before.Length / 2])
              let level = (MeshSimplifier.levels positions sphere.Indices [| 0.03f |])[0]

              for triangle in triangles positions level do
                  Expect.equal (Math.Sign(outward triangle)) facing "every face still looks outward"
          }
          test "a level is chosen by its size in the picture, not by its distance" {
              let errors = [| 0f; 0.01f; 0.04f |]

              let at height distance =
                  DetailLevel.pixelsPerMetre height 0.6f distance |> DetailLevel.choose 1f errors

              Expect.equal (at 1440 5f) 0 "close by"
              Expect.isGreaterThan (at 1440 40f) 0 "farther away"
              Expect.equal (at 1440 1000f) 2 "the coarsest far away"
              Expect.isGreaterThan (at 360 20f) (at 1440 20f) "a small picture needs less at the same distance"
              Expect.equal (DetailLevel.choose 1f [| 5f |] 1000f) 0 "the first is always allowed"
          } ]
