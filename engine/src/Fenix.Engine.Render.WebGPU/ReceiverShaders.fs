namespace Fenix.Engine.Render.WebGPU

/// WGSL for soft shadow edges, to import where a receiver samples a shadow map.
[<RequireQualifiedAccess>]
module SoftShadowShader =
    /// `softShadow(map, compare, uv, depth, radius, pixel)`: the lit share of a point, averaged over
    /// sixteen filtered samples in a disk of `radius` (in map coordinates). `pixel` is the fragment
    /// position; it turns the disk so that banding becomes fine grain.
    let declarations =
        """
fn softShadowRotation(pixel: vec2<f32>) -> f32 {
    return fract(52.9829189 * fract(dot(floor(pixel), vec2<f32>(0.06711056, 0.00583715)))) * 6.2831853;
}

fn softShadow(
    map: texture_depth_2d,
    compare: sampler_comparison,
    uv: vec2<f32>,
    depth: f32,
    radius: f32,
    pixel: vec2<f32>,
) -> f32 {
    let rotation = softShadowRotation(pixel);
    var sum = 0.0;
    for (var i = 0; i < 16; i += 1) {
        let r = radius * sqrt((f32(i) + 0.5) / 16.0);
        let angle = f32(i) * 2.3999632 + rotation;
        sum += textureSampleCompareLevel(map, compare, uv + vec2<f32>(cos(angle), sin(angle)) * r, depth);
    }
    return sum / 16.0;
}
"""

/// WGSL for soft particles: transparent surfaces that fade out where they approach solid ones
/// instead of being cut by them. Draw them in a pass without a depth attachment, after the pass
/// that wrote the reversed depth (see `ReversedDepth`) and stored it.
[<RequireQualifiedAccess>]
module DepthFadeShader =
    /// Declares the depth texture (its first sample when `multisampled`) and
    /// `depthFade(position, near, far, distance)`, where `position` is the fragment's
    /// `@builtin(position)`: 0 behind what is already drawn, rising to 1 at `distance` in front of it.
    let declarations (group: int) (binding: int) (multisampled: bool) =
        let texture =
            if multisampled then
                "texture_depth_multisampled_2d"
            else
                "texture_depth_2d"

        $"""
@group({group}) @binding({binding}) var fadeDepth: {texture};
"""
        + """
fn distanceOfReversedDepth(depth: f32, near: f32, far: f32) -> f32 {
    return near * far / (near + depth * (far - near));
}

fn depthFade(position: vec4<f32>, near: f32, far: f32, distance: f32) -> f32 {
    let solid = distanceOfReversedDepth(textureLoad(fadeDepth, vec2<i32>(position.xy), 0), near, far);
    let own = distanceOfReversedDepth(position.z, near, far);
    return smoothstep(0.0, 1.0, (solid - own) / max(distance, 1e-4));
}
"""
