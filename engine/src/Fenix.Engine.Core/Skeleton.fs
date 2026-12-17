namespace Fenix.Engine.Core

open System
open System.Numerics
open System.Runtime.InteropServices

/// One bone's local pose relative to its parent.
[<Struct>]
type BonePose =
    { Translation: Vector3
      Rotation: Quaternion
      Scale: Vector3 }

    static member Identity =
        { Translation = Vector3.Zero
          Rotation = Quaternion.Identity
          Scale = Vector3.One }

    member this.Matrix =
        Matrix4x4.CreateScale(this.Scale)
        * Matrix4x4.CreateFromQuaternion(this.Rotation)
        * Matrix4x4.CreateTranslation(this.Translation)

/// A bone hierarchy in parent-before-child order. `InverseBind` maps model space into each bone's
/// bind space, so `palette[i] = inverseBind[i] * world[i]` (System.Numerics row-vector order).
type Skeleton =
    private
        { names: string[]
          parents: int[]
          inverseBind: Matrix4x4[] }

    member this.BoneCount = this.parents.Length
    member this.Names: string[] = this.names
    member this.Parents: ReadOnlySpan<int> = ReadOnlySpan this.parents
    member this.InverseBind: ReadOnlySpan<Matrix4x4> = ReadOnlySpan this.inverseBind

module Skeleton =
    /// Builds a skeleton. Every parent index must be -1 (a root) or point at an earlier bone, which
    /// makes the palette a single forward pass.
    let create (names: string[]) (parents: int[]) (inverseBind: Matrix4x4[]) : Result<Skeleton, string> =
        if names.Length <> parents.Length || parents.Length <> inverseBind.Length then
            Error "names, parents and inverse bind matrices must have one entry per bone"
        else
            match
                parents
                |> Array.indexed
                |> Array.tryFind (fun (index, parent) -> parent < -1 || parent >= index)
            with
            | Some(index, parent) -> Error $"bone {index} has parent {parent}; parents must precede their children"
            | None ->
                Ok
                    { names = Array.copy names
                      parents = Array.copy parents
                      inverseBind = Array.copy inverseBind }

    let tryFindBone (name: string) (skeleton: Skeleton) =
        match Array.IndexOf(skeleton.Names, name) with
        | -1 -> None
        | index -> Some index

    /// Writes each pose's local matrix. Allocation free.
    let localMatrices (poses: ReadOnlySpan<BonePose>) (locals: Span<Matrix4x4>) =
        if locals.Length < poses.Length then
            invalidArg (nameof locals) "The local matrix span is shorter than the pose span."

        for index in 0 .. poses.Length - 1 do
            locals[index] <- poses[index].Matrix

    /// Composes local matrices into model-space `world` matrices and the skinning `palette`.
    /// Allocation free; `world` and `palette` need one slot per bone.
    let computePalette
        (skeleton: Skeleton)
        (locals: ReadOnlySpan<Matrix4x4>)
        (world: Span<Matrix4x4>)
        (palette: Span<Matrix4x4>)
        =
        let count = skeleton.BoneCount

        if locals.Length < count || world.Length < count || palette.Length < count then
            invalidArg (nameof palette) $"Every span needs {count} matrices."

        let parents = skeleton.Parents
        let inverseBind = skeleton.InverseBind

        for index in 0 .. count - 1 do
            let parent = parents[index]

            world[index] <-
                if parent < 0 then
                    locals[index]
                else
                    Matrix4x4.Multiply(locals[index], world[parent])

            palette[index] <- Matrix4x4.Multiply(inverseBind[index], world[index])

    /// Inverse bind matrices for a skeleton whose bind pose is `poses`: the inverse of each bone's
    /// model-space bind matrix.
    let inverseBindFromPoses (parents: int[]) (poses: BonePose[]) =
        let world = Array.zeroCreate<Matrix4x4> poses.Length

        for index in 0 .. poses.Length - 1 do
            let local = poses[index].Matrix

            world[index] <-
                if parents[index] < 0 then
                    local
                else
                    Matrix4x4.Multiply(local, world[parents[index]])

        world
        |> Array.map (fun matrix ->
            let mutable inverse = Matrix4x4.Identity

            if Matrix4x4.Invert(matrix, &inverse) then
                inverse
            else
                Matrix4x4.Identity)

/// A vertex bound to up to four bones. The layout matches `SkinnedVertexLayout` on the GPU:
/// position, normal, uv, four `uint16` joints and four weights (56 bytes).
[<Struct; StructLayout(LayoutKind.Sequential, Pack = 4)>]
type SkinnedVertex =
    { Position: Vector3
      Normal: Vector3
      Uv: Vector2
      Joint0: uint16
      Joint1: uint16
      Joint2: uint16
      Joint3: uint16
      Weights: Vector4 }

module SkinnedVertex =
    /// A vertex driven by a single bone.
    let rigid (position: Vector3) (normal: Vector3) (uv: Vector2) (bone: int) =
        { Position = position
          Normal = normal
          Uv = uv
          Joint0 = uint16 bone
          Joint1 = 0us
          Joint2 = 0us
          Joint3 = 0us
          Weights = Vector4(1f, 0f, 0f, 0f) }

    /// CPU reference of the GPU skinning: the weighted blend of the palette transforms.
    let skinPosition (palette: ReadOnlySpan<Matrix4x4>) (vertex: SkinnedVertex) =
        let w = vertex.Weights

        Vector3.Transform(vertex.Position, palette[int vertex.Joint0]) * w.X
        + Vector3.Transform(vertex.Position, palette[int vertex.Joint1]) * w.Y
        + Vector3.Transform(vertex.Position, palette[int vertex.Joint2]) * w.Z
        + Vector3.Transform(vertex.Position, palette[int vertex.Joint3]) * w.W

type SkinnedMesh =
    { Vertices: SkinnedVertex[]
      Indices: uint32[]
      BoundsRadius: float32
      Skeleton: Skeleton }
