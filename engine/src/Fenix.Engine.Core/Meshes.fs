namespace Fenix.Engine.Core

open System
open System.Numerics

/// Built-in meshes. Every mesh is centered on its origin unless stated otherwise.
[<RequireQualifiedAccess>]
module Meshes =
    let private vertexUv position normal uv =
        { Position = position
          Normal = normal
          Uv = uv }

    let private vertex position normal =
        vertexUv position normal Vector2.Zero

    /// Unit cube with hard per-face normals so flat faces shade correctly.
    let cube: Mesh =
        let half = 0.5f

        let faces =
            [| // +X
               Vector3.UnitX,
               [| Vector3(half, -half, -half)
                  Vector3(half, -half, half)
                  Vector3(half, half, half)
                  Vector3(half, half, -half) |]
               // -X
               -Vector3.UnitX,
               [| Vector3(-half, -half, half)
                  Vector3(-half, -half, -half)
                  Vector3(-half, half, -half)
                  Vector3(-half, half, half) |]
               // +Y
               Vector3.UnitY,
               [| Vector3(-half, half, -half)
                  Vector3(half, half, -half)
                  Vector3(half, half, half)
                  Vector3(-half, half, half) |]
               // -Y
               -Vector3.UnitY,
               [| Vector3(-half, -half, half)
                  Vector3(half, -half, half)
                  Vector3(half, -half, -half)
                  Vector3(-half, -half, -half) |]
               // +Z
               Vector3.UnitZ,
               [| Vector3(-half, -half, half)
                  Vector3(-half, half, half)
                  Vector3(half, half, half)
                  Vector3(half, -half, half) |]
               // -Z
               -Vector3.UnitZ,
               [| Vector3(half, -half, -half)
                  Vector3(half, half, -half)
                  Vector3(-half, half, -half)
                  Vector3(-half, -half, -half) |] |]

        let vertices = ResizeArray<Vertex>()
        let indices = ResizeArray<uint32>()

        let faceUvs =
            [| Vector2(0f, 0f)
               Vector2(1f, 0f)
               Vector2(1f, 1f)
               Vector2(0f, 1f) |]

        for normal, corners in faces do
            let baseIndex = uint32 vertices.Count

            for index in 0 .. 3 do
                vertices.Add(vertexUv corners[index] normal faceUvs[index])

            // Counter-clockwise when viewed from outside the cube.
            indices.Add baseIndex
            indices.Add(baseIndex + 2u)
            indices.Add(baseIndex + 1u)
            indices.Add baseIndex
            indices.Add(baseIndex + 3u)
            indices.Add(baseIndex + 2u)

        { Vertices = vertices.ToArray()
          Indices = indices.ToArray()
          BoundsRadius = sqrt 3f * half }

    /// Ground plane of the given half extent on the XZ plane, facing +Y.
    let plane (halfExtent: float32) : Mesh =
        { Vertices =
            [| vertexUv (Vector3(-halfExtent, 0f, -halfExtent)) Vector3.UnitY (Vector2(0f, 0f))
               vertexUv (Vector3(-halfExtent, 0f, halfExtent)) Vector3.UnitY (Vector2(0f, 1f))
               vertexUv (Vector3(halfExtent, 0f, halfExtent)) Vector3.UnitY (Vector2(1f, 1f))
               vertexUv (Vector3(halfExtent, 0f, -halfExtent)) Vector3.UnitY (Vector2(1f, 0f)) |]
          Indices = [| 0u; 1u; 2u; 0u; 2u; 3u |]
          BoundsRadius = halfExtent }

    /// Unit cylinder aligned with +Y, radius 1 and height 1, centered at the origin.
    /// Sides use smooth normals and both caps are flat.
    let cylinder (segments: int) : Mesh =
        let segments = max 3 segments
        let step = MathF.PI * 2f / float32 segments
        let half = 0.5f
        let vertices = ResizeArray<Vertex>()
        let indices = ResizeArray<uint32>()

        for segment in 0 .. segments - 1 do
            let angle0 = float32 segment * step
            let angle1 = float32 (segment + 1) * step
            let cos0, sin0 = MathF.Cos angle0, MathF.Sin angle0
            let cos1, sin1 = MathF.Cos angle1, MathF.Sin angle1
            let normal0 = Vector3(cos0, 0f, sin0)
            let normal1 = Vector3(cos1, 0f, sin1)
            let baseIndex = uint32 vertices.Count

            vertices.Add(vertex (Vector3(cos0, -half, sin0)) normal0)
            vertices.Add(vertex (Vector3(cos1, -half, sin1)) normal1)
            vertices.Add(vertex (Vector3(cos1, half, sin1)) normal1)
            vertices.Add(vertex (Vector3(cos0, half, sin0)) normal0)

            // Counter-clockwise when viewed from outside the cylinder.
            indices.Add baseIndex
            indices.Add(baseIndex + 2u)
            indices.Add(baseIndex + 1u)
            indices.Add baseIndex
            indices.Add(baseIndex + 3u)
            indices.Add(baseIndex + 2u)

        let addCap (y: float32) (normal: Vector3) (reverse: bool) =
            let centerIndex = uint32 vertices.Count
            vertices.Add(vertex (Vector3(0f, y, 0f)) normal)
            let ringStart = uint32 vertices.Count

            for segment in 0 .. segments - 1 do
                let angle = float32 segment * step
                vertices.Add(vertex (Vector3(MathF.Cos angle, y, MathF.Sin angle)) normal)

            for segment in 0 .. segments - 1 do
                let current = ringStart + uint32 segment
                let next = ringStart + uint32 ((segment + 1) % segments)

                if reverse then
                    indices.Add centerIndex
                    indices.Add current
                    indices.Add next
                else
                    indices.Add centerIndex
                    indices.Add next
                    indices.Add current

        addCap half Vector3.UnitY false
        addCap -half -Vector3.UnitY true

        { Vertices = vertices.ToArray()
          Indices = indices.ToArray()
          BoundsRadius = sqrt 1.25f }

    /// Unit UV sphere with radius 1 centered at the origin.
    let sphere (segments: int) (rings: int) : Mesh =
        let segments = max 3 segments
        let rings = max 2 rings
        let stride = segments + 1
        let vertices = ResizeArray<Vertex>()
        let indices = ResizeArray<uint32>()

        for ring in 0..rings do
            let phi = MathF.PI * float32 ring / float32 rings
            let y = MathF.Cos phi
            let radius = MathF.Sin phi

            for segment in 0..segments do
                let theta = MathF.PI * 2f * float32 segment / float32 segments
                let normal = Vector3(radius * MathF.Cos theta, y, radius * MathF.Sin theta)
                vertices.Add(vertex normal normal)

        for ring in 0 .. rings - 1 do
            for segment in 0 .. segments - 1 do
                let top = uint32 (ring * stride + segment)
                let topNext = top + 1u
                let bottomNext = uint32 ((ring + 1) * stride + segment + 1)
                let bottom = bottomNext - 1u

                // The first triangle collapses at the north pole and the second
                // collapses at the south pole, so each is skipped there.
                if ring > 0 then
                    indices.Add top
                    indices.Add topNext
                    indices.Add bottomNext

                if ring < rings - 1 then
                    indices.Add top
                    indices.Add bottomNext
                    indices.Add bottom

        { Vertices = vertices.ToArray()
          Indices = indices.ToArray()
          BoundsRadius = 1f }
