namespace Fenix.Engine.Render.WebGPU

open System
open System.Numerics
open System.Runtime.InteropServices
open Fenix.Gpu

/// A light that shines equally in every direction. Its light falls with the square of the distance
/// and a smooth window brings it to exactly zero at `Range`, so lights can be culled by distance.
[<Struct; StructLayout(LayoutKind.Sequential)>]
type PointLight =
    {
        Position: Vector3
        Range: float32
        /// Scene-linear light received one metre away, head on.
        Color: Vector3
        /// Size of the source. Nearer than this the light does not grow, so surfaces beside it do not burn out.
        Radius: float32
    }

module PointLight =
    let create position range color radius =
        { Position = position
          Range = range
          Color = color
          Radius = radius }

    /// Share of `Color` that arrives at `distance`. The WGSL `pointLightAttenuation` computes the same.
    let attenuation (light: PointLight) (distance: float32) =
        if distance >= light.Range || light.Range <= 0f then
            0f
        else
            let source = max light.Radius 1e-3f
            let share = distance / light.Range
            let window = 1f - share * share * share * share
            window * window / max (distance * distance) (source * source)

/// WGSL for receivers of point lights. `declarations group binding` declares the light buffer,
/// `pointLightAttenuation` and `pointLighting(world, normal)`, the diffuse light a surface receives.
[<RequireQualifiedAccess>]
module PointLightShader =
    let declarations (group: int) (binding: int) =
        $"""
struct PointLight {{
    position: vec3<f32>,
    range: f32,
    color: vec3<f32>,
    radius: f32,
}}

struct PointLights {{
    count: vec4<u32>,
    lights: array<PointLight>,
}}

@group({group}) @binding({binding}) var<storage, read> pointLights: PointLights;
"""
        + """
fn pointLightAttenuation(light: PointLight, distance: f32) -> f32 {
    if distance >= light.range { return 0.0; }
    let source = max(light.radius, 1e-3);
    let share = distance / light.range;
    let window = 1.0 - share * share * share * share;
    return window * window / max(distance * distance, source * source);
}

fn pointLighting(world: vec3<f32>, normal: vec3<f32>) -> vec3<f32> {
    var sum = vec3<f32>(0.0);
    for (var i = 0u; i < pointLights.count.x; i += 1u) {
        let light = pointLights.lights[i];
        let towards = light.position - world;
        let distance = length(towards);
        let facing = max(dot(normal, towards), 0.0) / max(distance, 1e-4);
        sum += light.color * (facing * pointLightAttenuation(light, distance));
    }
    return sum;
}
"""

/// The point lights of one frame on the GPU. `Clear`, `Add` each light, then `Upload`; none of them
/// allocates. When there are more lights than `capacity`, the weakest ones are left out.
[<Sealed>]
type PointLightBuffer(gpu: GpuDevice, label: string, capacity: int) =
    let capacity = max 1 capacity

    // One leading element holds the count, padded to the 16 bytes that align the array.
    let headerSize = 16
    let lightSize = Marshal.SizeOf<PointLight>()
    let bytes = Array.zeroCreate<byte> (headerSize + capacity * lightSize)
    let lights = Array.zeroCreate<PointLight> capacity
    let mutable count = 0

    let buffer =
        gpu.CreateBuffer(label, BufferUsage.Storage ||| BufferUsage.CopyDst, uint64 bytes.Length)

    let strength (light: PointLight) =
        max light.Color.X (max light.Color.Y light.Color.Z)

    static member LayoutEntry(binding: uint32, visibility: ShaderStage) =
        BindGroupLayouts.storage binding visibility true

    member _.Capacity = capacity
    member _.Count = count
    member _.Lights = ReadOnlySpan(lights, 0, count)
    member _.Buffer = buffer
    member _.Binding(binding: uint32) = BindGroups.buffer binding buffer
    member _.Clear() = count <- 0

    member _.Add(light: PointLight) =
        if light.Range > 0f && strength light > 0f then
            if count < capacity then
                lights[count] <- light
                count <- count + 1
            else
                let mutable weakest = 0

                for index in 1 .. count - 1 do
                    if strength lights[index] < strength lights[weakest] then
                        weakest <- index

                if strength light > strength lights[weakest] then
                    lights[weakest] <- light

    member _.Upload() =
        let header = MemoryMarshal.Cast<byte, uint32>(Span(bytes, 0, headerSize))
        header[0] <- uint32 count

        MemoryMarshal.AsBytes(ReadOnlySpan(lights, 0, count)).CopyTo(Span(bytes, headerSize, bytes.Length - headerSize))

        buffer.Write(ReadOnlySpan(bytes, 0, headerSize + count * lightSize))

    interface IDisposable with
        member _.Dispose() = (buffer :> IDisposable).Dispose()
