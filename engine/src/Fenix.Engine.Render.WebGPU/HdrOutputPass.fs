#nowarn "9"

namespace Fenix.Engine.Render.WebGPU

open System
open System.Collections.Generic
open System.Numerics
open Fenix.Gpu

[<RequireQualifiedAccess>]
type ToneMapping =
    /// ACES-style filmic fit: rolls highlights off smoothly.
    | Aces
    /// `x / (1 + x)` per channel: soft, desaturates highlights less than ACES.
    | Reinhard
    /// Clamp only, for already display-referred scenes.
    | Clamp

/// Scene-linear grade applied before the display curve. `Neutral` leaves the image untouched.
type ColorGrade =
    {
        ExposureStops: float32
        Saturation: float32
        Contrast: float32
        Tint: Vector3
        /// Corner darkening, 0 for none.
        Vignette: float32
    }

    static member Neutral =
        { ExposureStops = 0f
          Saturation = 1f
          Contrast = 1f
          Tint = Vector3.One
          Vignette = 0f }

/// Bloom comes from pixels brighter than `Threshold`. A scene pixel whose alpha is above 2 glows
/// whatever its brightness, fully at 3, so a small lamp can glow in a scene where white walls do not.
type BloomSettings =
    {
        Enabled: bool
        /// Downsample levels; each halves the resolution.
        Mips: int
        /// Exposed radiance above which pixels glow.
        Threshold: float32
        /// Width of the soft transition around the threshold.
        Knee: float32
        Intensity: float32
        /// Weight of each smaller mip added into the next larger one.
        Spread: float32
    }

    static member Default =
        { Enabled = true
          Mips = 5
          Threshold = 1f
          Knee = 0.5f
          Intensity = 0.06f
          Spread = 1f }

    static member Off =
        { BloomSettings.Default with
            Enabled = false }

/// Screen-space ambient occlusion reconstructed from a reversed depth buffer (see `ReversedDepth`).
/// It needs the depth handed to `Present` and the camera from `SetProjection`. Scene
/// pixels whose alpha exceeds 1 are emissive and are not darkened.
type AmbientOcclusionSettings =
    {
        Enabled: bool
        /// Blend from no occlusion (0) to the full estimate (1).
        Intensity: float32
        /// World-space sampling radius.
        Radius: float32
        /// Nothing nearer than this takes part. Arms and tools drawn into a slice of depth of their own
        /// have no true place in the world, and would shade the walls behind them.
        Nearest: float32
    }

    static member Default =
        { Enabled = true
          Intensity = 0.75f
          Radius = 0.5f
          Nearest = 0f }

    static member Off =
        { AmbientOcclusionSettings.Default with
            Enabled = false }

type HdrOutputSettings =
    {
        ToneMapping: ToneMapping
        Grade: ColorGrade
        Bloom: BloomSettings
        AmbientOcclusion: AmbientOcclusionSettings
        /// Robust Contrast Adaptive Sharpening (RCAS) applied in display space after tone mapping, 0 to 1.
        Sharpness: float32
    }

    static member Default =
        { ToneMapping = ToneMapping.Aces
          Grade = ColorGrade.Neutral
          Bloom = BloomSettings.Default
          AmbientOcclusion = AmbientOcclusionSettings.Off
          Sharpness = 0f }

/// What a single frame adds over the settled look. Setting it writes a uniform and allocates nothing.
[<Struct>]
type HdrFrameEffects =
    {
        /// Light added to every pixel before the display curve, as from a glare in the eyes.
        Glare: Vector3
        /// Colour that covers the finished image.
        Flash: Vector3
        /// How much of the image `Flash` covers, 0 to 1.
        FlashAmount: float32
        /// Colour of the vignette that grows from the borders.
        EdgeColor: Vector3
        /// How far the vignette covers each border, 0 to 1: left, right, top and bottom.
        Edges: Vector4
        /// Radius in pixels of a blur over the scene, 0 for none.
        Blur: float32
    }

    static member None =
        { Glare = Vector3.Zero
          Flash = Vector3.One
          FlashAmount = 0f
          EdgeColor = Vector3.Zero
          Edges = Vector4.Zero
          Blur = 0f }

[<RequireQualifiedAccess>]
type internal DepthInput =
    | None
    | Single
    | Multisampled

module internal HdrShaders =
    let fullscreen =
        """
struct FullscreenOut {
    @builtin(position) position: vec4<f32>,
    @location(0) uv: vec2<f32>,
}

@vertex fn vs(@builtin(vertex_index) index: u32) -> FullscreenOut {
    let x = f32((index << 1u) & 2u);
    let y = f32(index & 2u);
    var out: FullscreenOut;
    out.position = vec4<f32>(x * 2.0 - 1.0, y * 2.0 - 1.0, 0.0, 1.0);
    out.uv = vec2<f32>(x, 1.0 - y);
    return out;
}
"""

    let bloom =
        fullscreen
        + """
struct BloomStep {
    // x: threshold, y: knee, z: exposure scale, w: upsample weight
    params: vec4<f32>,
}

@group(0) @binding(0) var source: texture_2d<f32>;
@group(0) @binding(1) var linearClamp: sampler;
@group(0) @binding(2) var<uniform> step: BloomStep;

// 13-tap downsample (Jimenez 2014): overlapping boxes keep moving highlights from flickering.
fn downsample13(uv: vec2<f32>) -> vec3<f32> {
    let t = vec2<f32>(1.0) / vec2<f32>(textureDimensions(source));
    let a = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(-2.0, -2.0), 0.0).rgb;
    let b = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(0.0, -2.0), 0.0).rgb;
    let c = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(2.0, -2.0), 0.0).rgb;
    let d = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(-2.0, 0.0), 0.0).rgb;
    let e = textureSampleLevel(source, linearClamp, uv, 0.0).rgb;
    let f = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(2.0, 0.0), 0.0).rgb;
    let g = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(-2.0, 2.0), 0.0).rgb;
    let h = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(0.0, 2.0), 0.0).rgb;
    let i = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(2.0, 2.0), 0.0).rgb;
    let j = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(-1.0, -1.0), 0.0).rgb;
    let k = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(1.0, -1.0), 0.0).rgb;
    let l = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(-1.0, 1.0), 0.0).rgb;
    let m = textureSampleLevel(source, linearClamp, uv + t * vec2<f32>(1.0, 1.0), 0.0).rgb;
    return e * 0.125 + (a + c + g + i) * 0.03125 + (b + d + f + h) * 0.0625 + (j + k + l + m) * 0.125;
}

@fragment fn fsPrefilter(in: FullscreenOut) -> @location(0) vec4<f32> {
    let colour = downsample13(in.uv) * step.params.z;
    let brightness = max(colour.r, max(colour.g, colour.b));
    let knee = max(step.params.y, 1e-4);
    let soft = clamp(brightness - step.params.x + knee, 0.0, 2.0 * knee);
    let bright = max(soft * soft / (4.0 * knee), brightness - step.params.x) / max(brightness, 1e-4);
    let marked = clamp(textureSampleLevel(source, linearClamp, in.uv, 0.0).a - 2.0, 0.0, 1.0);
    let contribution = max(bright, marked);
    return vec4<f32>(min(colour * max(contribution, 0.0), vec3<f32>(64.0)), 1.0);
}

@fragment fn fsDown(in: FullscreenOut) -> @location(0) vec4<f32> {
    return vec4<f32>(downsample13(in.uv), 1.0);
}

@fragment fn fsUp(in: FullscreenOut) -> @location(0) vec4<f32> {
    let t = vec2<f32>(1.0) / vec2<f32>(textureDimensions(source));
    var sum = textureSampleLevel(source, linearClamp, in.uv, 0.0).rgb * 4.0;
    sum += textureSampleLevel(source, linearClamp, in.uv + vec2<f32>(-t.x, 0.0), 0.0).rgb * 2.0;
    sum += textureSampleLevel(source, linearClamp, in.uv + vec2<f32>(t.x, 0.0), 0.0).rgb * 2.0;
    sum += textureSampleLevel(source, linearClamp, in.uv + vec2<f32>(0.0, -t.y), 0.0).rgb * 2.0;
    sum += textureSampleLevel(source, linearClamp, in.uv + vec2<f32>(0.0, t.y), 0.0).rgb * 2.0;
    sum += textureSampleLevel(source, linearClamp, in.uv + vec2<f32>(-t.x, -t.y), 0.0).rgb;
    sum += textureSampleLevel(source, linearClamp, in.uv + vec2<f32>(t.x, -t.y), 0.0).rgb;
    sum += textureSampleLevel(source, linearClamp, in.uv + vec2<f32>(-t.x, t.y), 0.0).rgb;
    sum += textureSampleLevel(source, linearClamp, in.uv + vec2<f32>(t.x, t.y), 0.0).rgb;
    return vec4<f32>(sum / 16.0 * step.params.w, 1.0);
}
"""

    let private settingsStruct =
        """
struct OutputSettings {
    // x: exposure stops, y: bloom intensity, z: vignette, w: tone mapping (0 ACES, 1 Reinhard, 2 clamp)
    params: vec4<f32>,
    // x: saturation, y: contrast, z: bloom enabled, w: encode sRGB in the shader
    grade: vec4<f32>,
    // xyz: tint
    tint: vec4<f32>,
    // x: occlusion intensity, y: world radius, z: RCAS sharpness, w: blur radius in pixels
    occlusion: vec4<f32>,
    // x: near, y: far, z: tan(fovY / 2), w: aspect
    projection: vec4<f32>,
    // xyz: light, w: nearest depth that occludes
    glare: vec4<f32>,
    // w: amount
    flash: vec4<f32>,
    edgeColor: vec4<f32>,
    // left, right, top, bottom
    edges: vec4<f32>,
}

fn linearDepth(reversed: f32) -> f32 {
    let n = settings.projection.x;
    let f = settings.projection.y;
    return n * f / (n + reversed * (f - n));
}
"""

    let private outputHeader =
        """
@group(0) @binding(0) var scene: texture_2d<f32>;
@group(0) @binding(1) var<uniform> settings: OutputSettings;
@group(0) @binding(2) var bloomImage: texture_2d<f32>;
@group(0) @binding(3) var linearClamp: sampler;
"""

    let private depthType depth =
        match depth with
        | DepthInput.Multisampled -> "texture_depth_multisampled_2d"
        | DepthInput.None
        | DepthInput.Single -> "texture_depth_2d"

    let private noOcclusion =
        """
fn occlusionFactor(uv: vec2<f32>, alpha: f32) -> f32 {
    return 1.0;
}
"""

    /// Reads the half-size estimate back at full size. Of its four neighbours, those at this pixel's depth count most,
    /// so the shade of a wall does not leak onto what stands in front of it.
    let private enlargedOcclusion depth =
        $"""
@group(0) @binding(4) var sceneDepth: {depthType depth};
@group(0) @binding(5) var occlusionImage: texture_2d<f32>;
"""
        + """
fn occlusionFactor(uv: vec2<f32>, alpha: f32) -> f32 {
    let depthDims = vec2<i32>(textureDimensions(sceneDepth));
    let pixel = clamp(vec2<i32>(uv * vec2<f32>(depthDims)), vec2<i32>(0), depthDims - vec2<i32>(1));
    let depth = linearDepth(textureLoad(sceneDepth, pixel, 0));
    let last = vec2<i32>(textureDimensions(occlusionImage)) - vec2<i32>(1);
    // Texel n of the estimate was taken at pixel 2n, so odd pixels lie halfway between two.
    let along = 0.5 * vec2<f32>(pixel & vec2<i32>(1));
    var sum = 0.0;
    var total = 0.0;
    for (var i = 0; i < 4; i += 1) {
        let corner = vec2<i32>(i & 1, i >> 1);
        let near = textureLoad(occlusionImage, min(pixel / 2 + corner, last), 0).rg;
        let share = mix(vec2<f32>(1.0) - along, along, vec2<f32>(corner));
        let weight = (share.x * share.y + 0.001) / (abs(near.g - depth) / depth + 0.001);
        sum += near.r * weight;
        total += weight;
    }
    let emissive = clamp(alpha - 1.0, 0.0, 1.0);
    return mix(mix(1.0, sum / total, settings.occlusion.x), 1.0, emissive);
}
"""

    /// One pixel in four of the scene's depth, as distance along the view.
    let occlusionDepth depth =
        fullscreen
        + settingsStruct
        + $"""
@group(0) @binding(0) var source: {depthType depth};
@group(0) @binding(1) var<uniform> settings: OutputSettings;
"""
        + """
@fragment fn fsDepth(in: FullscreenOut) -> @location(0) vec4<f32> {
    return vec4<f32>(linearDepth(textureLoad(source, vec2<i32>(in.position.xy) * 2, 0)), 0.0, 0.0, 1.0);
}
"""

    /// Both entry points write the open share of the sky and the depth it was measured at.
    let occlusion =
        fullscreen
        + settingsStruct
        + """
@group(0) @binding(0) var source: texture_2d<f32>;
@group(0) @binding(1) var<uniform> settings: OutputSettings;

// Rasterised depth is only good to about this share of its distance; a neighbour nearer to the
// surface than this is precision noise, not an occluder.
const PLANE_TOLERANCE: f32 = 0.002;
const CONTACT_FLOOR: f32 = 0.004;
const TAPS: i32 = 12;

fn viewPosition(pixel: vec2<i32>) -> vec3<f32> {
    let size = vec2<i32>(textureDimensions(source));
    let at = clamp(pixel, vec2<i32>(0), size - vec2<i32>(1));
    let depth = textureLoad(source, at, 0).r;
    // The depth was read at the first pixel of each two by two block, not at the block's centre.
    let ndc = (vec2<f32>(at) + vec2<f32>(0.25)) / vec2<f32>(size) * 2.0 - vec2<f32>(1.0);
    let t = settings.projection.z;
    return vec3<f32>(ndc.x * t * settings.projection.w * depth, -ndc.y * t * depth, -depth);
}

// The flatter side stays on this surface at silhouettes and at the screen border.
fn surfaceTangent(pixel: vec2<i32>, p: vec3<f32>, axis: vec2<i32>) -> vec3<f32> {
    let forward = viewPosition(pixel + axis) - p;
    let backward = p - viewPosition(pixel - axis);
    if all(forward == vec3<f32>(0.0)) { return backward; }
    if all(backward == vec3<f32>(0.0)) { return forward; }
    return select(backward, forward, abs(forward.z) < abs(backward.z));
}

// A disk projected from a world radius, range-checked so silhouettes do not halo the background. Each pixel of a
// four by four tile takes its own part of one disk of sixteen times the taps, which fsBlur puts together.
@fragment fn fsEstimate(in: FullscreenOut) -> @location(0) vec4<f32> {
    let pixel = vec2<i32>(in.position.xy);
    let p = viewPosition(pixel);
    let depth = -p.z;
    let nearest = settings.glare.w;
    if depth >= settings.projection.y * 0.999 || depth < nearest { return vec4<f32>(1.0, depth, 0.0, 1.0); }
    let normal = normalize(cross(surfaceTangent(pixel, p, vec2<i32>(0, 1)), surfaceTangent(pixel, p, vec2<i32>(1, 0))));
    let tolerance = CONTACT_FLOOR + PLANE_TOLERANCE * depth;
    let radius = settings.occlusion.y;
    let pixelsPerUnit = f32(textureDimensions(source).y) / (2.0 * settings.projection.z * depth);
    let screenRadius = clamp(radius * pixelsPerUnit, 1.0, 32.0);
    // Ordered so that neighbours take parts far from each other.
    let tile = vec2<u32>(pixel & vec2<i32>(3));
    let mixed = tile.x ^ tile.y;
    let part = f32(((mixed & 1u) << 3u) | ((tile.y & 1u) << 2u) | (mixed & 2u) | (tile.y >> 1u));
    let rotation = part * 0.39269908;
    var occluded = 0.0;
    for (var i = 0; i < TAPS; i += 1) {
        let fi = f32(i);
        let angle = fi * 2.3999632 + rotation;
        let r = screenRadius * sqrt((fi + (part + 0.5) / 16.0) / f32(TAPS));
        let q = viewPosition(pixel + vec2<i32>(round(vec2<f32>(cos(angle), sin(angle)) * r)));
        let v = q - p;
        let distance = length(v);
        let range = 1.0 - smoothstep(radius * 0.5, radius * 1.5, distance);
        let height = dot(normal, v);
        let above = smoothstep(tolerance, 2.0 * tolerance, height);
        occluded += max(height / max(distance, 1e-4) - 0.08, 0.0) * range * above * step(nearest, -q.z);
    }
    return vec4<f32>(clamp(1.0 - occluded / f32(TAPS) * 1.6, 0.0, 1.0), depth, 0.0, 1.0);
}

fn slope(pixel: vec2<i32>, last: vec2<i32>, axis: vec2<i32>, depth: f32) -> f32 {
    let forward = textureLoad(source, min(pixel + axis, last), 0).g - depth;
    let backward = depth - textureLoad(source, max(pixel - axis, vec2<i32>(0)), 0).g;
    return select(backward, forward, abs(forward) < abs(backward));
}

// Mean over one tile, of the pixels on the same plane only.
@fragment fn fsBlur(in: FullscreenOut) -> @location(0) vec4<f32> {
    let pixel = vec2<i32>(in.position.xy);
    let last = vec2<i32>(textureDimensions(source)) - vec2<i32>(1);
    let here = textureLoad(source, pixel, 0).rg;
    let plane = vec2<f32>(slope(pixel, last, vec2<i32>(1, 0), here.g), slope(pixel, last, vec2<i32>(0, 1), here.g));
    let reach = 0.004 * here.g + 0.01;
    var sum = 0.0;
    var total = 0.0;
    for (var y = -2; y < 2; y += 1) {
        for (var x = -2; x < 2; x += 1) {
            let near = textureLoad(source, clamp(pixel + vec2<i32>(x, y), vec2<i32>(0), last), 0).rg;
            let off = abs(near.g - here.g - dot(plane, vec2<f32>(f32(x), f32(y))));
            let weight = max(1.0 - off / reach, 0.0);
            sum += near.r * weight;
            total += weight;
        }
    }
    // This pixel is on its own plane, so the total is never zero.
    return vec4<f32>(sum / total, here.g, 0.0, 1.0);
}
"""

    let private outputBody =
        """
fn toneMap(x: vec3<f32>) -> vec3<f32> {
    let mode = settings.params.w;
    if mode < 0.5 {
        return clamp((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14), vec3<f32>(0.0), vec3<f32>(1.0));
    }
    if mode < 1.5 {
        return x / (vec3<f32>(1.0) + x);
    }
    return clamp(x, vec3<f32>(0.0), vec3<f32>(1.0));
}

fn encodeSrgb(linear: vec3<f32>) -> vec3<f32> {
    let low = linear * 12.92;
    let high = 1.055 * pow(linear, vec3<f32>(1.0 / 2.4)) - vec3<f32>(0.055);
    return select(high, low, linear <= vec3<f32>(0.0031308));
}

fn lanczos2(x: f32) -> f32 {
    let ax = abs(x);
    if ax < 1e-4 {
        return 1.0;
    }
    if ax >= 2.0 {
        return 0.0;
    }
    let pix = 3.14159265359 * ax;
    return (sin(pix) / pix) * (sin(pix * 0.5) / (pix * 0.5));
}

// 5-tap Catmull-Rom cubic reconstruction (Jimenez / Filmic SMAA): sharper than bilinear when upscaling.
fn sampleCatmullRom(uv: vec2<f32>, texSize: vec2<f32>) -> vec4<f32> {
    let invSize = 1.0 / texSize;
    let pos = uv * texSize;
    let tc1 = floor(pos - 0.5) + 0.5;
    let f = pos - tc1;
    let f2 = f * f;
    let f3 = f2 * f;

    let w0 = f2 - 0.5 * (f3 + f);
    let w1 = 1.5 * f3 - 2.5 * f2 + 1.0;
    let w3 = 0.5 * (f3 - f2);
    let w2 = 1.0 - w0 - w1 - w3;

    let w12 = w1 + w2;
    let tc0 = (tc1 - 1.0) * invSize;
    let tc3 = (tc1 + 2.0) * invSize;
    let tc12 = (tc1 + w2 / max(w12, vec2<f32>(1e-5))) * invSize;

    var result = vec4<f32>(0.0);
    result += textureSampleLevel(scene, linearClamp, vec2<f32>(tc12.x, tc0.y), 0.0) * (w12.x * w0.y);
    result += textureSampleLevel(scene, linearClamp, vec2<f32>(tc0.x, tc12.y), 0.0) * (w0.x * w12.y);
    result += textureSampleLevel(scene, linearClamp, vec2<f32>(tc12.x, tc12.y), 0.0) * (w12.x * w12.y);
    result += textureSampleLevel(scene, linearClamp, vec2<f32>(tc3.x, tc12.y), 0.0) * (w3.x * w12.y);
    result += textureSampleLevel(scene, linearClamp, vec2<f32>(tc12.x, tc3.y), 0.0) * (w12.x * w3.y);
    let norm = (w12.x * w0.y) + (w0.x * w12.y) + (w12.x * w12.y) + (w3.x * w12.y) + (w12.x * w3.y);
    return max(result / max(norm, 1e-5), vec4<f32>(0.0));
}

// 4x4 Lanczos-2 downsampling in perceptual Karis-weighted HDR space for true supersampling (RenderScale > 1.0).
fn sampleLanczosDown(uv: vec2<f32>, texSize: vec2<f32>, ratio: vec2<f32>) -> vec4<f32> {
    let center = uv * texSize - 0.5;
    let base = vec2<i32>(floor(center));
    let last = vec2<i32>(texSize) - vec2<i32>(1);
    let invRatio = 1.0 / max(ratio, vec2<f32>(1.0));
    var sum = vec4<f32>(0.0);
    var total = 0.0;
    for (var dy = -1; dy <= 2; dy += 1) {
        let wy = lanczos2((f32(base.y + dy) - center.y) * invRatio.y);
        for (var dx = -1; dx <= 2; dx += 1) {
            let wx = lanczos2((f32(base.x + dx) - center.x) * invRatio.x);
            let p = clamp(base + vec2<i32>(dx, dy), vec2<i32>(0), last);
            let tap = textureLoad(scene, p, 0);
            let luma = max(dot(max(tap.rgb, vec3<f32>(0.0)), vec3<f32>(0.2126, 0.7152, 0.0722)), 0.0);
            let w = wx * wy / (1.0 + luma);
            sum += tap * w;
            total += w;
        }
    }
    return max(sum / max(total, 1e-5), vec4<f32>(0.0));
}

fn sampleScene(uv: vec2<f32>, texSize: vec2<f32>, ratio: vec2<f32>) -> vec4<f32> {
    if ratio.x > 1.05 || ratio.y > 1.05 {
        return sampleLanczosDown(uv, texSize, ratio);
    }
    if ratio.x < 0.95 || ratio.y < 0.95 {
        return sampleCatmullRom(uv, texSize);
    }
    return textureSampleLevel(scene, linearClamp, uv, 0.0);
}

fn blurred(uv: vec2<f32>, texSize: vec2<f32>, center: vec3<f32>, radius: f32) -> vec3<f32> {
    var sum = center;
    for (var i = 0; i < 24; i += 1) {
        let r = radius * sqrt((f32(i) + 0.5) / 24.0);
        let angle = f32(i) * 2.3999632;
        let at = uv + vec2<f32>(cos(angle), sin(angle)) * r / texSize;
        sum += max(textureSampleLevel(scene, linearClamp, at, 0.0).rgb, vec3<f32>(0.0));
    }
    return sum / 25.0;
}

fn edgeCover(uv: vec2<f32>) -> f32 {
    let inward = vec4<f32>(uv.x, 1.0 - uv.x, uv.y, 1.0 - uv.y);
    let side = settings.edges * (vec4<f32>(1.0) - smoothstep(vec4<f32>(0.0), vec4<f32>(0.35), inward));
    return clamp(1.0 - (1.0 - side.x) * (1.0 - side.y) * (1.0 - side.z) * (1.0 - side.w), 0.0, 1.0);
}

fn gradeAndMap(uv: vec2<f32>, texSize: vec2<f32>, ratio: vec2<f32>) -> vec3<f32> {
    let loaded = sampleScene(uv, texSize, ratio);
    var color = max(loaded.rgb, vec3<f32>(0.0));
    if settings.occlusion.w > 0.0 {
        color = blurred(uv, texSize, color, settings.occlusion.w);
    }
    let radiance = color * occlusionFactor(uv, loaded.a) + settings.glare.rgb;
    var x = radiance * exp2(settings.params.x);
    if settings.grade.z > 0.5 {
        x += textureSampleLevel(bloomImage, linearClamp, uv, 0.0).rgb * settings.params.y;
    }
    x *= settings.tint.rgb;
    let luminance = dot(x, vec3<f32>(0.2126, 0.7152, 0.0722));
    x = max(mix(vec3<f32>(luminance), x, settings.grade.x), vec3<f32>(0.0));
    x = 0.18 * pow(x / 0.18, vec3<f32>(settings.grade.y));
    return toneMap(x);
}

// Robust Contrast Adaptive Sharpening (AMD RCAS) in display space: crisp edges without HDR halos.
fn applyRcas(c: vec3<f32>, uv: vec2<f32>, stepUv: vec2<f32>, texSize: vec2<f32>, ratio: vec2<f32>, sharpness: f32) -> vec3<f32> {
    let n = gradeAndMap(clamp(uv + vec2<f32>(0.0, -stepUv.y), vec2<f32>(0.0), vec2<f32>(1.0)), texSize, ratio);
    let s = gradeAndMap(clamp(uv + vec2<f32>(0.0, stepUv.y), vec2<f32>(0.0), vec2<f32>(1.0)), texSize, ratio);
    let w = gradeAndMap(clamp(uv + vec2<f32>(-stepUv.x, 0.0), vec2<f32>(0.0), vec2<f32>(1.0)), texSize, ratio);
    let e = gradeAndMap(clamp(uv + vec2<f32>(stepUv.x, 0.0), vec2<f32>(0.0), vec2<f32>(1.0)), texSize, ratio);

    let minRgb = min(c, min(min(n, s), min(w, e)));
    let maxRgb = max(c, max(max(n, s), max(w, e)));
    let limitMin = -minRgb / max(4.0 * maxRgb, vec3<f32>(1e-4));
    let limitMax = -(1.0 - maxRgb) / max(4.0 * (1.0 - minRgb), vec3<f32>(1e-4));
    let lobeRgb = max(limitMin, limitMax);
    let peak = -0.1875 * clamp(sharpness, 0.0, 1.0);
    let lobe = clamp(max(lobeRgb.r, max(lobeRgb.g, lobeRgb.b)), peak, 0.0);
    return clamp((c + lobe * (n + s + w + e)) / (1.0 + 4.0 * lobe), vec3<f32>(0.0), vec3<f32>(1.0));
}

@fragment fn fsOutput(in: FullscreenOut) -> @location(0) vec4<f32> {
    let texSize = vec2<f32>(textureDimensions(scene));
    let stepUv = vec2<f32>(abs(dpdx(in.uv.x)), abs(dpdy(in.uv.y)));
    let ratio = texSize * stepUv;
    var mapped = gradeAndMap(in.uv, texSize, ratio);
    let sharpness = settings.occlusion.z;
    if sharpness > 0.001 {
        mapped = applyRcas(mapped, in.uv, stepUv, texSize, ratio, sharpness);
    }
    let centered = in.uv * 2.0 - vec2<f32>(1.0);
    mapped *= 1.0 - smoothstep(0.65, 1.55, length(centered)) * settings.params.z;
    mapped = mix(mapped, settings.edgeColor.rgb, edgeCover(in.uv));
    mapped = mix(mapped, settings.flash.rgb, settings.flash.w);
    if settings.grade.w > 0.5 {
        mapped = encodeSrgb(mapped);
    }
    return vec4<f32>(mapped, 1.0);
}
"""

    let output (depth: DepthInput) =
        let occlusionSource =
            match depth with
            | DepthInput.None -> noOcclusion
            | input -> enlargedOcclusion input

        fullscreen + settingsStruct + outputHeader + occlusionSource + outputBody

/// The settings that decide which passes the output has. Part of the key of the frame it belongs to.
[<Struct>]
type HdrOutputShape =
    { BloomMips: int
      AmbientOcclusion: bool }

/// Bloom, ambient occlusion, grade, tone mapping and display encoding from a scene-linear HDR
/// texture to an output target, as passes of a frame: `Prepare` and then `Present`. The output may be
/// larger than the scene, which is then enlarged smoothly: a scene drawn at a lower resolution under
/// a sharp interface. On a non-sRGB output format the shader applies the sRGB curve itself.
[<Sealed>]
type HdrOutputPass(gpu: GpuDevice, outputFormat: TextureFormat, initial: HdrOutputSettings) =
    let bloomFloats = 4
    let outputFloats = 36
    let owner = new GpuOwner()
    let bloomShader = owner.Own(gpu.CreateShader("hdr bloom", HdrShaders.bloom))

    let sampler =
        owner.Own(
            gpu.CreateSampler(
                "hdr post",
                { SamplerSpec.linearClamp with
                    MipmapFilter = MipmapFilterMode.Nearest }
            )
        )

    let bloomLayout =
        owner.Own(
            gpu.CreateBindGroupLayout(
                "hdr bloom",
                [| BindGroupLayouts.texture2d 0u ShaderStage.Fragment
                   BindGroupLayouts.sampler 1u ShaderStage.Fragment
                   BindGroupLayouts.uniform 2u ShaderStage.Fragment (uint64 (bloomFloats * 4)) |]
            )
        )

    let bloomPipelineLayout =
        owner.Own(gpu.CreatePipelineLayout("hdr bloom", [| bloomLayout |]))

    let fullscreenPipeline label layout shader entry format blend =
        owner.Own(
            gpu.CreateRenderPipeline(
                RenderPipelineSpec.create label layout shader "vs" entry format
                |> RenderPipelineSpec.withBlend blend
            )
        )

    let bloomPipeline label entry blend =
        fullscreenPipeline label bloomPipelineLayout bloomShader entry SceneTargets.hdrFormat blend

    let prefilterPipeline =
        bloomPipeline "hdr bloom prefilter" "fsPrefilter" ColorBlend.Replace

    let downPipeline = bloomPipeline "hdr bloom down" "fsDown" ColorBlend.Replace
    let upPipeline = bloomPipeline "hdr bloom up" "fsUp" ColorBlend.Additive

    let depthEntry binding input =
        match input with
        | DepthInput.Multisampled -> BindGroupLayouts.depthMultisampled binding ShaderStage.Fragment
        | DepthInput.None
        | DepthInput.Single -> BindGroupLayouts.depthTexture binding ShaderStage.Fragment

    let occlusionStep label shader entry source format =
        let layout =
            owner.Own(
                gpu.CreateBindGroupLayout(
                    label,
                    [| source
                       BindGroupLayouts.uniform 1u ShaderStage.Fragment (uint64 (outputFloats * 4)) |]
                )
            )

        let pipelineLayout = owner.Own(gpu.CreatePipelineLayout(label, [| layout |]))
        struct (layout, fullscreenPipeline label pipelineLayout shader entry format ColorBlend.Replace)

    let occlusionShader =
        lazy owner.Own(gpu.CreateShader("occlusion", HdrShaders.occlusion))

    let occlusionFilter label entry =
        lazy
            occlusionStep
                label
                occlusionShader.Value
                entry
                (BindGroupLayouts.unfilterableTexture2d 0u ShaderStage.Fragment)
                TextureFormat.RG16Float

    let estimate = occlusionFilter "occlusion estimate" "fsEstimate"
    let blur = occlusionFilter "occlusion blur" "fsBlur"

    let depthSteps =
        Dictionary<DepthInput, struct (GpuBindGroupLayout * GpuRenderPipeline)>()

    let depthStep input =
        match depthSteps.TryGetValue input with
        | true, step -> step
        | _ ->
            let shader =
                owner.Own(gpu.CreateShader("occlusion depth", HdrShaders.occlusionDepth input))

            let step =
                occlusionStep "occlusion depth" shader "fsDepth" (depthEntry 0u input) TextureFormat.R32Float

            depthSteps[input] <- step
            step

    let outputVariants =
        Dictionary<DepthInput, struct (GpuBindGroupLayout * GpuRenderPipeline)>()

    let outputVariant (depth: DepthInput) =
        match outputVariants.TryGetValue depth with
        | true, variant -> variant
        | _ ->
            let layout =
                owner.Own(
                    gpu.CreateBindGroupLayout(
                        "hdr output",
                        [| BindGroupLayouts.texture2d 0u ShaderStage.Fragment
                           BindGroupLayouts.uniform 1u ShaderStage.Fragment (uint64 (outputFloats * 4))
                           BindGroupLayouts.texture2d 2u ShaderStage.Fragment
                           BindGroupLayouts.sampler 3u ShaderStage.Fragment
                           if depth <> DepthInput.None then
                               depthEntry 4u depth
                               BindGroupLayouts.unfilterableTexture2d 5u ShaderStage.Fragment |]
                    )
                )

            let pipelineLayout = owner.Own(gpu.CreatePipelineLayout("hdr output", [| layout |]))
            let shader = owner.Own(gpu.CreateShader("hdr output", HdrShaders.output depth))

            let pipeline =
                fullscreenPipeline "hdr output" pipelineLayout shader "fsOutput" outputFormat ColorBlend.Replace

            let variant = struct (layout, pipeline)
            outputVariants[depth] <- variant
            variant

    let uniform label floats =
        owner.Own(gpu.CreateBuffer(label, BufferUsage.Uniform ||| BufferUsage.CopyDst, uint64 (floats * 4)))

    let bloomUniform = uniform "hdr bloom settings" bloomFloats
    let outputUniform = uniform "hdr output settings" outputFloats

    /// Bound where the glow would be when there is none.
    let noGlow =
        owner.Own(
            gpu.CreateTexture(
                TextureSpec.create
                    "hdr no bloom"
                    1
                    1
                    TextureFormat.RGBA8Unorm
                    (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
            )
        )

    let outputValues = Array.zeroCreate<float32> outputFloats
    let encodeSrgb = not (TextureFormats.isSrgb outputFormat)
    let mutable settings = initial
    let mutable effects = HdrFrameEffects.None
    let mutable near = 0.1f
    let mutable far = 1000f
    let mutable tanHalfFov = 0.5f
    let mutable aspect = 1f
    let mutable disposed = false

    let glows () =
        settings.Bloom.Enabled && settings.Bloom.Intensity > 0f

    let occludes () =
        settings.AmbientOcclusion.Enabled && settings.AmbientOcclusion.Intensity > 0f

    let mips () =
        if glows () then max 1 settings.Bloom.Mips else 0

    let glowTexture (scene: FrameTexture) index =
        let spec = scene.Spec

        FrameTexture.transient
            $"bloom {index}"
            SceneTargets.hdrFormat
            (spec.Width >>> (index + 1))
            (spec.Height >>> (index + 1))

    let depthInput (depth: FrameTexture) =
        if not (occludes ()) then DepthInput.None
        elif depth.Spec.Samples > 1 then DepthInput.Multisampled
        else DepthInput.Single

    let halfSize name format (depth: FrameTexture) =
        FrameTexture.transient name format ((depth.Spec.Width + 1) / 2) ((depth.Spec.Height + 1) / 2)

    let openShare depth =
        halfSize "occlusion" TextureFormat.RG16Float depth

    let within highest (value: float32) = Math.Clamp(value, 0f, highest)

    let writeOutputSettings () =
        let grade = settings.Grade

        let toneMapping =
            match settings.ToneMapping with
            | ToneMapping.Aces -> 0f
            | ToneMapping.Reinhard -> 1f
            | ToneMapping.Clamp -> 2f

        let values = outputValues
        values[0] <- grade.ExposureStops
        values[1] <- settings.Bloom.Intensity
        values[2] <- grade.Vignette
        values[3] <- toneMapping
        values[4] <- grade.Saturation
        values[5] <- grade.Contrast
        values[6] <- if glows () then 1f else 0f
        values[7] <- if encodeSrgb then 1f else 0f
        values[8] <- grade.Tint.X
        values[9] <- grade.Tint.Y
        values[10] <- grade.Tint.Z
        values[12] <- settings.AmbientOcclusion.Intensity
        values[13] <- settings.AmbientOcclusion.Radius
        values[14] <- within 1f settings.Sharpness
        values[15] <- within 64f effects.Blur
        values[16] <- near
        values[17] <- far
        values[18] <- tanHalfFov
        values[19] <- aspect
        values[20] <- effects.Glare.X
        values[21] <- effects.Glare.Y
        values[22] <- effects.Glare.Z
        values[23] <- settings.AmbientOcclusion.Nearest
        values[24] <- effects.Flash.X
        values[25] <- effects.Flash.Y
        values[26] <- effects.Flash.Z
        values[27] <- within 1f effects.FlashAmount
        values[28] <- effects.EdgeColor.X
        values[29] <- effects.EdgeColor.Y
        values[30] <- effects.EdgeColor.Z
        values[32] <- within 1f effects.Edges.X
        values[33] <- within 1f effects.Edges.Y
        values[34] <- within 1f effects.Edges.Z
        values[35] <- within 1f effects.Edges.W
        outputUniform.Write(ReadOnlySpan values)

    let writeSettings () =
        let bloom = settings.Bloom

        bloomUniform.Write(
            ReadOnlySpan
                [| bloom.Threshold
                   bloom.Knee
                   MathF.Pow(2f, settings.Grade.ExposureStops)
                   bloom.Spread |]
        )

        writeOutputSettings ()

    let ensureLive () =
        if disposed then
            raise (ObjectDisposedException(nameof HdrOutputPass))

    do writeSettings ()

    new(gpu: GpuDevice, outputFormat: TextureFormat) = new HdrOutputPass(gpu, outputFormat, HdrOutputSettings.Default)

    member _.OutputFormat = outputFormat

    /// Takes effect on the next frame. When `Shape` changes with it, the frame has to be described again.
    member _.Settings
        with get () = settings
        and set (value: HdrOutputSettings) =
            ensureLive ()
            settings <- value
            writeSettings ()

    /// The flash, glare, vignette and blur of the next frame.
    member _.Effects
        with get () = effects
        and set (value: HdrFrameEffects) =
            ensureLive ()
            effects <- value
            writeOutputSettings ()

    member _.Shape =
        { BloomMips = mips ()
          AmbientOcclusion = occludes () }

    /// The camera ambient occlusion reconstructs view positions with. Writes only on change.
    member _.SetProjection(nearPlane: float32, farPlane: float32, fieldOfViewY: float32, aspectRatio: float32) =
        ensureLive ()
        let tangent = MathF.Tan(fieldOfViewY * 0.5f)

        if
            Single.IsFinite nearPlane
            && Single.IsFinite farPlane
            && Single.IsFinite tangent
            && Single.IsFinite aspectRatio
            && nearPlane > 0f
            && farPlane > nearPlane
            && tangent > 0f
            && aspectRatio > 0f
            && (nearPlane <> near
                || farPlane <> far
                || tangent <> tanHalfFov
                || aspectRatio <> aspect)
        then
            near <- nearPlane
            far <- farPlane
            tanHalfFov <- tangent
            aspect <- aspectRatio
            writeOutputSettings ()

    /// What `Present` reads besides the scene: the glow and the ambient occlusion. An effect that is off has no passes.
    /// `depth` is the reversed depth of the scene, single or multisampled.
    member _.Prepare<'Frame>(scene: FrameTexture, depth: FrameTexture) : FramePass<'Frame> list =
        ensureLive ()
        let count = mips ()
        let glow = glowTexture scene

        let step name source target (pipeline: GpuRenderPipeline) =
            FramePass.draw name [ target ] None (fun _ pass ->
                pass.SetPipeline pipeline
                pass.Draw 3)
            |> FramePass.binding
                0
                bloomLayout
                [ FrameEntry.Texture(0u, source)
                  FrameEntry.Fixed(BindGroups.sampler 1u sampler)
                  FrameEntry.Fixed(BindGroups.buffer 2u bloomUniform) ]
            |> FramePass.inStage "bloom"

        let occlusionStep name source target (struct (layout, pipeline: GpuRenderPipeline)) =
            FramePass.draw name [ FrameColor.clear target 1.0 1.0 0.0 1.0 ] None (fun _ pass ->
                pass.SetPipeline pipeline
                pass.Draw 3)
            |> FramePass.binding
                0
                layout
                [ FrameEntry.Texture(0u, source)
                  FrameEntry.Fixed(BindGroups.buffer 1u outputUniform) ]
            |> FramePass.inStage "occlusion"

        // Half the size in each direction costs a quarter, and occlusion is smooth enough not to show it.
        [ match depthInput depth with
          | DepthInput.None -> ()
          | input ->
              let distance = halfSize "occlusion depth" TextureFormat.R32Float depth
              let raw = halfSize "occlusion raw" TextureFormat.RG16Float depth
              occlusionStep "occlusion depth" depth distance (depthStep input)
              occlusionStep "occlusion estimate" distance raw estimate.Value
              occlusionStep "occlusion blur" raw (openShare depth) blur.Value
          for index in 0 .. count - 1 do
              step
                  $"bloom down {index}"
                  (if index = 0 then scene else glow (index - 1))
                  (FrameColor.clear (glow index) 0.0 0.0 0.0 1.0)
                  (if index = 0 then prefilterPipeline else downPipeline)
          for index in count - 1 .. -1 .. 1 do
              step $"bloom up {index}" (glow index) (FrameColor.load (glow (index - 1))) upPipeline ]

    /// The scene with its glow, graded, into `target`. `depth` is the reversed depth of the scene (single or
    /// multisampled), read only while ambient occlusion is on. `over` draws on top in the same pass.
    member _.Present<'Frame>
        (scene: FrameTexture, depth: FrameTexture, target: FrameTexture, over: 'Frame -> RenderPass -> unit)
        : FramePass<'Frame> =
        ensureLive ()

        let input = depthInput depth
        let struct (layout, pipeline) = outputVariant input

        FramePass.draw "output" [ FrameColor.clear target 0.0 0.0 0.0 1.0 ] None (fun frame pass ->
            pass.SetPipeline pipeline
            pass.Draw 3
            over frame pass)
        |> FramePass.binding
            0
            layout
            [ FrameEntry.Texture(0u, scene)
              FrameEntry.Fixed(BindGroups.buffer 1u outputUniform)
              if glows () then
                  FrameEntry.Texture(2u, glowTexture scene 0)
              else
                  FrameEntry.Fixed(BindGroups.texture 2u noGlow)
              FrameEntry.Fixed(BindGroups.sampler 3u sampler)
              if input <> DepthInput.None then
                  FrameEntry.Texture(4u, depth)
                  FrameEntry.Texture(5u, openShare depth) ]

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                (owner :> IDisposable).Dispose()
