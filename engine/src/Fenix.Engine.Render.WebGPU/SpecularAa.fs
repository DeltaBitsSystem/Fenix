namespace Fenix.Engine.Render.WebGPU

/// Geometric specular anti-aliasing (Kaplanyan / Toksvig): raises roughness automatically where
/// screen-space normal curvature exceeds a pixel, preventing sub-pixel highlight shimmer on thin
/// geometry, hair sheen and distant glossy surfaces.
[<RequireQualifiedAccess>]
module SpecularAa =
    let wgsl =
        """
fn specularRoughness(roughness: f32, worldNormal: vec3<f32>) -> f32 {
    let dndx = dpdx(worldNormal);
    let dndy = dpdy(worldNormal);
    let variance = min(0.25 * (dot(dndx, dndx) + dot(dndy, dndy)), 0.18);
    return sqrt(clamp(roughness * roughness + variance, 0.0004, 1.0));
}
"""
