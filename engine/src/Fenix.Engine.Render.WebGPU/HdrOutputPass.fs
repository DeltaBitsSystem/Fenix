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
    }

    static member Default =
        { Enabled = true
          Intensity = 0.75f
          Radius = 0.5f }

    static member Off =
        { AmbientOcclusionSettings.Default with
            Enabled = false }

type HdrOutputSettings =
    { ToneMapping: ToneMapping
      Grade: ColorGrade
      Bloom: BloomSettings
      AmbientOcclusion: AmbientOcclusionSettings }

    static member Default =
        { ToneMapping = ToneMapping.Aces
          Grade = ColorGrade.Neutral
          Bloom = BloomSettings.Default
          AmbientOcclusion = AmbientOcclusionSettings.Off }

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
    let contribution = max(soft * soft / (4.0 * knee), brightness - step.params.x) / max(brightness, 1e-4);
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

    let private outputHeader =
        """
struct OutputSettings {
    // x: exposure stops, y: bloom intensity, z: vignette, w: tone mapping (0 ACES, 1 Reinhard, 2 clamp)
    params: vec4<f32>,
    // x: saturation, y: contrast, z: bloom enabled, w: encode sRGB in the shader
    grade: vec4<f32>,
    // xyz: tint, w: ambient occlusion enabled
    tint: vec4<f32>,
    // x: occlusion intensity, y: world radius
    occlusion: vec4<f32>,
    // x: near, y: far, z: tan(fovY / 2), w: aspect
    projection: vec4<f32>,
}

@group(0) @binding(0) var scene: texture_2d<f32>;
@group(0) @binding(1) var<uniform> settings: OutputSettings;
@group(0) @binding(2) var bloomImage: texture_2d<f32>;
@group(0) @binding(3) var linearClamp: sampler;
"""

    let private noOcclusion =
        """
fn occlusionFactor(screen: vec2<i32>, uv: vec2<f32>, alpha: f32) -> f32 {
    return 1.0;
}
"""

    let private occlusion depthType =
        $"""
@group(0) @binding(4) var sceneDepth: {depthType};
"""
        + """
fn linearDepth(pixel: vec2<i32>) -> f32 {
    let size = vec2<i32>(textureDimensions(sceneDepth));
    let d = textureLoad(sceneDepth, clamp(pixel, vec2<i32>(0), size - vec2<i32>(1)), 0);
    let n = settings.projection.x;
    let f = settings.projection.y;
    return n * f / (n + d * (f - n));
}

fn viewPosition(pixel: vec2<i32>, depth: f32) -> vec3<f32> {
    let size = vec2<f32>(textureDimensions(sceneDepth));
    let ndc = (vec2<f32>(pixel) + vec2<f32>(0.5)) / size * 2.0 - vec2<f32>(1.0);
    let t = settings.projection.z;
    return vec3<f32>(ndc.x * t * settings.projection.w * depth, -ndc.y * t * depth, -depth);
}

// Rasterised depth is only good to about this share of its distance; a neighbour nearer to the
// surface than this is precision noise, not an occluder.
const AO_PLANE_TOLERANCE: f32 = 0.002;
const AO_CONTACT_FLOOR: f32 = 0.004;

fn surfacePosition(pixel: vec2<i32>) -> vec3<f32> {
    let at = clamp(pixel, vec2<i32>(0), vec2<i32>(textureDimensions(sceneDepth)) - vec2<i32>(1));
    return viewPosition(at, linearDepth(at));
}

// The flatter side stays on this surface at silhouettes and at the screen border.
fn surfaceTangent(pixel: vec2<i32>, p: vec3<f32>, axis: vec2<i32>) -> vec3<f32> {
    let forward = surfacePosition(pixel + axis) - p;
    let backward = p - surfacePosition(pixel - axis);
    if all(forward == vec3<f32>(0.0)) { return backward; }
    if all(backward == vec3<f32>(0.0)) { return forward; }
    return select(backward, forward, abs(forward.z) < abs(backward.z));
}

// A 12-tap disk projected from a world radius, range-checked so silhouettes do not halo the background.
// `screen` picks the quarter: under an enlarged scene several output pixels share one depth pixel.
fn ambientOcclusion(pixel: vec2<i32>, screen: vec2<i32>) -> f32 {
    let raw = textureLoad(sceneDepth, pixel, 0);
    if raw <= 0.0 { return 1.0; }
    let depth = linearDepth(pixel);
    let p = viewPosition(pixel, depth);
    let across = surfaceTangent(pixel, p, vec2<i32>(2, 0));
    let down = surfaceTangent(pixel, p, vec2<i32>(0, 2));
    let normal = normalize(cross(down, across));
    let tolerance = AO_CONTACT_FLOOR + AO_PLANE_TOLERANCE * depth;
    let size = vec2<f32>(textureDimensions(sceneDepth));
    let radius = settings.occlusion.y;
    let pixelsPerUnit = size.y / (2.0 * settings.projection.z * depth);
    let screenRadius = clamp(radius * pixelsPerUnit, 2.0, 64.0);
    // The four pixels of a quad take different quarters of one 48-tap disk; quadAverage joins them.
    let part = f32((screen.x & 1) + 2 * (screen.y & 1));
    let quad = vec2<f32>(screen / 2);
    let noise = fract(52.9829189 * fract(dot(quad, vec2<f32>(0.06711056, 0.00583715))));
    let rotation = (noise + 0.25 * part) * 6.2831853;
    var occluded = 0.0;
    for (var i = 0; i < 12; i += 1) {
        let fi = f32(i);
        let angle = fi * 2.3999632 + rotation;
        let r = screenRadius * sqrt((fi + (part + 0.5) / 4.0) / 12.0);
        let offset = vec2<i32>(vec2<f32>(cos(angle), sin(angle)) * r);
        let v = surfacePosition(pixel + offset) - p;
        let distance = length(v);
        let range = 1.0 - smoothstep(radius * 0.5, radius * 1.5, distance);
        let height = dot(normal, v);
        let above = smoothstep(tolerance, 2.0 * tolerance, height);
        occluded += max(height / max(distance, 1e-4) - 0.08, 0.0) * range * above;
    }
    return clamp(1.0 - occluded / 12.0 * 1.6, 0.0, 1.0);
}

// Mean over the 2x2 quad from its derivatives; a quad across a silhouette keeps its own values.
fn quadAverage(screen: vec2<i32>, value: f32, depth: f32) -> f32 {
    let towards = vec2<f32>(0.5) - vec2<f32>(screen & vec2<i32>(1));
    let row = value + towards.x * dpdxFine(value);
    let mean = row + towards.y * dpdyFine(row);
    return select(mean, value, fwidth(depth) > 0.05 * depth);
}

fn occlusionFactor(screen: vec2<i32>, uv: vec2<f32>, alpha: f32) -> f32 {
    if settings.tint.w < 0.5 { return 1.0; }
    let pixel = vec2<i32>(uv * vec2<f32>(textureDimensions(sceneDepth)));
    let ao = quadAverage(screen, ambientOcclusion(pixel, screen), linearDepth(pixel));
    let emissive = clamp(alpha - 1.0, 0.0, 1.0);
    return mix(mix(1.0, ao, settings.occlusion.x), 1.0, emissive);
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

@fragment fn fsOutput(in: FullscreenOut) -> @location(0) vec4<f32> {
    let loaded = textureSampleLevel(scene, linearClamp, in.uv, 0.0);
    let radiance = max(loaded.rgb, vec3<f32>(0.0)) * occlusionFactor(vec2<i32>(in.position.xy), in.uv, loaded.a);
    var x = radiance * exp2(settings.params.x);
    if settings.grade.z > 0.5 {
        x += textureSampleLevel(bloomImage, linearClamp, in.uv, 0.0).rgb * settings.params.y;
    }
    x *= settings.tint.rgb;
    let luminance = dot(x, vec3<f32>(0.2126, 0.7152, 0.0722));
    x = max(mix(vec3<f32>(luminance), x, settings.grade.x), vec3<f32>(0.0));
    x = 0.18 * pow(x / 0.18, vec3<f32>(settings.grade.y));
    var mapped = toneMap(x);
    let centered = in.uv * 2.0 - vec2<f32>(1.0);
    mapped *= 1.0 - smoothstep(0.65, 1.55, length(centered)) * settings.params.z;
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
            | DepthInput.Single -> occlusion "texture_depth_2d"
            | DepthInput.Multisampled -> occlusion "texture_depth_multisampled_2d"

        fullscreen + outputHeader + occlusionSource + outputBody

/// The settings that decide which passes the output has. Part of the key of the frame it belongs to.
[<Struct>]
type HdrOutputShape =
    { BloomMips: int
      AmbientOcclusion: bool }

/// Bloom, ambient occlusion, grade, tone mapping and display encoding from a scene-linear HDR
/// texture to an output target, as passes of a frame: `Bloom` and then `Present`. The output may be
/// larger than the scene, which is then enlarged smoothly: a scene drawn at a lower resolution under
/// a sharp interface. On a non-sRGB output format the shader applies the sRGB curve itself.
[<Sealed>]
type HdrOutputPass(gpu: GpuDevice, outputFormat: TextureFormat, initial: HdrOutputSettings) =
    let bloomFloats = 4
    let outputFloats = 20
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
                           match depth with
                           | DepthInput.None -> ()
                           | DepthInput.Single -> BindGroupLayouts.depthTexture 4u ShaderStage.Fragment
                           | DepthInput.Multisampled -> BindGroupLayouts.depthMultisampled 4u ShaderStage.Fragment |]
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
        values[11] <- if occludes () then 1f else 0f
        values[12] <- settings.AmbientOcclusion.Intensity
        values[13] <- settings.AmbientOcclusion.Radius
        values[16] <- near
        values[17] <- far
        values[18] <- tanHalfFov
        values[19] <- aspect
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

    /// Prefilter and downsample, then additive tent upsample. No passes when bloom is off.
    member _.Bloom<'Frame>(scene: FrameTexture) : FramePass<'Frame> list =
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

        [ for index in 0 .. count - 1 do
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

        let input =
            if not (occludes ()) then DepthInput.None
            elif depth.Spec.Samples > 1 then DepthInput.Multisampled
            else DepthInput.Single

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
                  FrameEntry.Texture(4u, depth) ]

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                (owner :> IDisposable).Dispose()
