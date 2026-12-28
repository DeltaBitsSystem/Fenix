namespace Fenix.Engine.Render.WebGPU

open System
open Fenix.Gpu

module internal MsaaResolveShaders =
    // Standard WebGPU 4x MSAA rotated grid sample offsets from pixel center, paired with a
    // Blackman-Harris reconstruction filter (radius 0.95 px) and Karis perceptual luminance weights.
    // Resolves center (4 samples) + 4 closest cardinal neighbor sub-samples (8 loads total),
    // eliminating linear-HDR fireflies and smoothing 2x2 coverage dither in one frame with zero ghosting.
    let source =
        """
@group(0) @binding(0) var msaaColor: texture_multisampled_2d<f32>;
@group(0) @binding(1) var resolvedColor: texture_storage_2d<rgba16float, write>;

// Blackman-Harris window evaluated at normalized radius r in [0, 1]:
// Center 4 samples sit at r = sqrt(0.125^2 + 0.375^2) / 0.95 = 0.4160 -> w = 0.6591
// Closest axial neighbor sub-samples sit at r = sqrt(0.625^2 + 0.125^2) / 0.95 = 0.6710 -> w = 0.2704
const CENTER_WEIGHT: f32 = 0.6591;
const NEIGHBOR_WEIGHT: f32 = 0.2704;

fn karisWeight(rgb: vec3<f32>) -> f32 {
    let luma = max(dot(max(rgb, vec3<f32>(0.0)), vec3<f32>(0.2126, 0.7152, 0.0722)), 0.0);
    return 1.0 / (1.0 + luma);
}

@compute @workgroup_size(8, 8, 1)
fn resolve4x(@builtin(global_invocation_id) id: vec3<u32>) {
    let dims = textureDimensions(resolvedColor);
    if id.x >= dims.x || id.y >= dims.y {
        return;
    }

    let p = vec2<i32>(id.xy);
    let last = vec2<i32>(dims) - vec2<i32>(1);

    let c0 = textureLoad(msaaColor, p, 0);
    let c1 = textureLoad(msaaColor, p, 1);
    let c2 = textureLoad(msaaColor, p, 2);
    let c3 = textureLoad(msaaColor, p, 3);

    // Closest sub-sample in each axial neighbor under standard WebGPU 4x MSAA sample positions:
    // s0=(-0.125,-0.375), s1=(0.375,-0.125), s2=(-0.375,0.125), s3=(0.125,0.375)
    let nL = textureLoad(msaaColor, vec2<i32>(max(p.x - 1, 0), p.y), 1);
    let nR = textureLoad(msaaColor, vec2<i32>(min(p.x + 1, last.x), p.y), 2);
    let nU = textureLoad(msaaColor, vec2<i32>(p.x, max(p.y - 1, 0)), 3);
    let nD = textureLoad(msaaColor, vec2<i32>(p.x, min(p.y + 1, last.y)), 0);

    var sumRgb = vec3<f32>(0.0);
    var sumW = 0.0;

    let w0 = CENTER_WEIGHT * karisWeight(c0.rgb);
    let w1 = CENTER_WEIGHT * karisWeight(c1.rgb);
    let w2 = CENTER_WEIGHT * karisWeight(c2.rgb);
    let w3 = CENTER_WEIGHT * karisWeight(c3.rgb);
    sumRgb += c0.rgb * w0 + c1.rgb * w1 + c2.rgb * w2 + c3.rgb * w3;
    sumW += w0 + w1 + w2 + w3;

    let wL = NEIGHBOR_WEIGHT * karisWeight(nL.rgb);
    let wR = NEIGHBOR_WEIGHT * karisWeight(nR.rgb);
    let wU = NEIGHBOR_WEIGHT * karisWeight(nU.rgb);
    let wD = NEIGHBOR_WEIGHT * karisWeight(nD.rgb);
    sumRgb += nL.rgb * wL + nR.rgb * wR + nU.rgb * wU + nD.rgb * wD;
    sumW += wL + wR + wU + wD;

    // Preserve the center pixel's alpha (emissive markers > 1.0 used by AO) without neighbor bleed.
    let alpha = 0.25 * (c0.a + c1.a + c2.a + c3.a);
    let rgb = sumRgb / max(sumW, 1e-6);
    textureStore(resolvedColor, p, vec4<f32>(rgb, alpha));
}
"""

/// Resolves a multisampled HDR scene target into its single-sample texture via Karis luminance
/// weighting and a Blackman-Harris wide filter. Emits no passes when the scene is single-sampled.
[<Sealed>]
type MsaaResolvePass(gpu: GpuDevice) =
    let owner = new GpuOwner()

    let layout =
        owner.Own(
            gpu.CreateBindGroupLayout(
                "msaa resolve",
                [| BindGroupLayouts.multisampledTexture2d 0u ShaderStage.Compute
                   BindGroupLayouts.storageTexture2dWrite 1u ShaderStage.Compute SceneTargets.hdrFormat |]
            )
        )

    let pipelineLayout =
        owner.Own(gpu.CreatePipelineLayout("msaa resolve", [| layout |]))

    let shader = owner.Own(gpu.CreateShader("msaa resolve", MsaaResolveShaders.source))

    let pipeline =
        owner.Own(
            gpu.CreateComputePipeline
                { Label = "msaa resolve 4x"
                  Layout = pipelineLayout
                  Shader = shader
                  Entry = "resolve4x" }
        )

    let mutable disposed = false

    /// Returns the compute resolve pass when `targets.Color` is multisampled, or an empty list when single-sampled.
    member _.Resolve<'Frame>(targets: SceneTargets) : FramePass<'Frame> list =
        if disposed then
            raise (ObjectDisposedException(nameof MsaaResolvePass))

        if targets.Color = targets.Resolved then
            []
        else
            let spec = targets.Resolved.Spec

            [ FramePass.compute "msaa resolve" (fun _ pass ->
                  pass.SetPipeline pipeline
                  pass.Dispatch((spec.Width + 7) / 8, (spec.Height + 7) / 8, 1))
              |> FramePass.binding
                  0
                  layout
                  [ FrameEntry.Texture(0u, targets.Color)
                    FrameEntry.Texture(1u, targets.Resolved) ]
              |> FramePass.inStage "resolve" ]

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                (owner :> IDisposable).Dispose()
