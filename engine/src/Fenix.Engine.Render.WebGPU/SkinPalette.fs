namespace Fenix.Engine.Render.WebGPU

open System
open System.Numerics
open Fenix.Engine.Core
open Fenix.Gpu
open Silk.NET.WebGPU

/// GPU vertex layout of `Fenix.Engine.Core.SkinnedVertex`: locations 0 position, 1 normal, 2 uv,
/// 3 joints (`vec4<u32>`), 4 weights.
[<RequireQualifiedAccess>]
module SkinnedVertexLayout =
    let stride = uint64 sizeof<SkinnedVertex>

    let buffer =
        VertexBufferSpec.perVertex
            [ VertexFormat.Float32x3
              VertexFormat.Float32x3
              VertexFormat.Float32x2
              VertexFormat.Uint16x4
              VertexFormat.Float32x4 ]

/// WGSL for skinned vertex shaders. `declarations group binding` declares the palette storage
/// buffer, the `SkinnedVertexInput` struct and `skinMatrix`, which blends the four bone matrices.
[<RequireQualifiedAccess>]
module SkinShader =
    let declarations (group: int) (binding: int) =
        $"""
@group({group}) @binding({binding}) var<storage, read> skinPalette: array<mat4x4<f32>>;

struct SkinnedVertexInput {{
    @location(0) position: vec3<f32>,
    @location(1) normal: vec3<f32>,
    @location(2) uv: vec2<f32>,
    @location(3) joints: vec4<u32>,
    @location(4) weights: vec4<f32>,
}};

fn skinMatrix(joints: vec4<u32>, weights: vec4<f32>) -> mat4x4<f32> {{
    return skinPalette[joints.x] * weights.x
        + skinPalette[joints.y] * weights.y
        + skinPalette[joints.z] * weights.z
        + skinPalette[joints.w] * weights.w;
}}
"""

/// One skeleton's bone palette on the GPU, as a read-only storage buffer of `mat4x4<f32>`.
/// System.Numerics matrices upload as they are: their row-major memory is the column-major
/// transpose WGSL expects for `matrix * vector`.
[<Sealed>]
type SkinPalette(gpu: GpuDevice, label: string, capacity: int) =
    let capacity = max 1 capacity
    let buffer = StorageBuffer<Matrix4x4>.Create(gpu, label, capacity)

    static member LayoutEntry(binding: uint32, visibility: ShaderStage) =
        BindGroupLayouts.storage binding visibility true

    member _.Capacity = capacity
    member _.Buffer = buffer.Buffer
    member _.Binding(binding: uint32) = buffer.Binding binding

    /// Uploads `palette` (one matrix per bone, from `Skeleton.computePalette`). Allocation free.
    member _.Upload(palette: ReadOnlySpan<Matrix4x4>) =
        if palette.Length > capacity then
            invalidArg (nameof palette) $"The palette has {palette.Length} bones; '{label}' holds {capacity}."

        buffer.Write palette

    interface IDisposable with
        member _.Dispose() = (buffer :> IDisposable).Dispose()
