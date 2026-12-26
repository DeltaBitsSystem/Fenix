#nowarn "9"

namespace Fenix.Engine.Render.WebGPU

open System
open System.Collections.Generic
open System.Numerics
open Fenix.Gpu
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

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
/// It needs the depth bound with `Bind(scene, depth)` and the camera from `SetProjection`. Scene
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
    // xy: texel size of the source
    texel: vec4<f32>,
}

@group(0) @binding(0) var source: texture_2d<f32>;
@group(0) @binding(1) var linearClamp: sampler;
@group(0) @binding(2) var<uniform> step: BloomStep;

// 13-tap downsample (Jimenez 2014): overlapping boxes keep moving highlights from flickering.
fn downsample13(uv: vec2<f32>) -> vec3<f32> {
    let t = step.texel.xy;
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
    let t = step.texel.xy;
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

/// Bloom, ambient occlusion, grade, tone mapping and display encoding from a scene-linear HDR
/// texture to an output target. `Bind` the single-sample HDR source (for example
/// `RenderTargets.Output`), and the depth buffer when ambient occlusion is wanted, after each
/// resize; then `Encode` once per frame. The output target may be larger than the source,
/// which is then enlarged smoothly: a scene drawn at a lower resolution under a sharp interface. On a
/// non-sRGB output format the shader applies the sRGB curve itself.
[<Sealed>]
type HdrOutputPass(gpu: GpuDevice, outputFormat: TextureFormat, initial: HdrOutputSettings) =
    let bloomStepFloats = 8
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
                   BindGroupLayouts.uniform 2u ShaderStage.Fragment (uint64 (bloomStepFloats * 4)) |]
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

    let prefilterPipeline =
        fullscreenPipeline
            "hdr bloom prefilter"
            bloomPipelineLayout
            bloomShader
            "fsPrefilter"
            SceneTargets.hdrFormat
            ColorBlend.Replace

    let downPipeline =
        fullscreenPipeline
            "hdr bloom down"
            bloomPipelineLayout
            bloomShader
            "fsDown"
            SceneTargets.hdrFormat
            ColorBlend.Replace

    let upPipeline =
        fullscreenPipeline
            "hdr bloom up"
            bloomPipelineLayout
            bloomShader
            "fsUp"
            SceneTargets.hdrFormat
            ColorBlend.Additive

    let outputVariants =
        Dictionary<DepthInput, struct (GpuBindGroupLayout * GpuRenderPipeline)>()

    let outputVariant (depth: DepthInput) =
        match outputVariants.TryGetValue depth with
        | true, variant -> variant
        | _ ->
            let depthEntries =
                match depth with
                | DepthInput.None -> [||]
                | DepthInput.Single -> [| BindGroupLayouts.depthTexture 4u ShaderStage.Fragment |]
                | DepthInput.Multisampled -> [| BindGroupLayouts.depthMultisampled 4u ShaderStage.Fragment |]

            let layout =
                owner.Own(
                    gpu.CreateBindGroupLayout(
                        "hdr output",
                        Array.append
                            [| BindGroupLayouts.texture2d 0u ShaderStage.Fragment
                               BindGroupLayouts.uniform 1u ShaderStage.Fragment (uint64 (outputFloats * 4))
                               BindGroupLayouts.texture2d 2u ShaderStage.Fragment
                               BindGroupLayouts.sampler 3u ShaderStage.Fragment |]
                            depthEntries
                    )
                )

            let pipelineLayout = owner.Own(gpu.CreatePipelineLayout("hdr output", [| layout |]))
            let shader = owner.Own(gpu.CreateShader("hdr output", HdrShaders.output depth))

            let pipeline =
                fullscreenPipeline "hdr output" pipelineLayout shader "fsOutput" outputFormat ColorBlend.Replace

            let variant = struct (layout, pipeline)
            outputVariants[depth] <- variant
            variant

    let outputUniform =
        owner.Own(
            gpu.CreateBuffer(
                "hdr output settings",
                BufferUsage.Uniform ||| BufferUsage.CopyDst,
                uint64 (outputFloats * 4)
            )
        )

    let outputValues = Array.zeroCreate<float32> outputFloats
    let encodeSrgb = not (TextureFormats.isSrgb outputFormat)
    let mutable settings = initial
    let mutable source: GpuTexture option = None
    let mutable depthSource: GpuTexture option = None
    let mutable outputPipeline: GpuRenderPipeline option = None
    let mutable near = 0.1f
    let mutable far = 1000f
    let mutable tanHalfFov = 0.5f
    let mutable aspect = 1f
    let mutable bloomSizes: struct (int * int)[] = [||]
    let bloomTextures = ResizeArray<GpuTexture>()
    let downUniforms = ResizeArray<GpuBuffer>()
    let upUniforms = ResizeArray<GpuBuffer>()
    let downGroups = ResizeArray<GpuBindGroup>()
    let upGroups = ResizeArray<GpuBindGroup>()
    let mutable outputGroup: GpuBindGroup option = None
    let mutable disposed = false

    let dispose (value: #IDisposable) = value.Dispose()

    let releaseChain () =
        outputGroup |> Option.iter dispose
        outputGroup <- None

        for collection in [ downGroups; upGroups ] do
            collection |> Seq.iter dispose
            collection.Clear()

        for collection in [ downUniforms; upUniforms ] do
            collection |> Seq.iter dispose
            collection.Clear()

        bloomTextures |> Seq.iter dispose
        bloomTextures.Clear()
        bloomSizes <- [||]

    let mips () = max 1 settings.Bloom.Mips

    let writeOutputSettings () =
        let grade = settings.Grade
        let occlusion = settings.AmbientOcclusion

        let toneMapping =
            match settings.ToneMapping with
            | ToneMapping.Aces -> 0f
            | ToneMapping.Reinhard -> 1f
            | ToneMapping.Clamp -> 2f

        let bloomOn = settings.Bloom.Enabled && settings.Bloom.Intensity > 0f

        let occlusionOn =
            occlusion.Enabled && occlusion.Intensity > 0f && depthSource.IsSome

        let values = outputValues
        values[0] <- grade.ExposureStops
        values[1] <- settings.Bloom.Intensity
        values[2] <- grade.Vignette
        values[3] <- toneMapping
        values[4] <- grade.Saturation
        values[5] <- grade.Contrast
        values[6] <- if bloomOn then 1f else 0f
        values[7] <- if encodeSrgb then 1f else 0f
        values[8] <- grade.Tint.X
        values[9] <- grade.Tint.Y
        values[10] <- grade.Tint.Z
        values[11] <- if occlusionOn then 1f else 0f
        values[12] <- occlusion.Intensity
        values[13] <- occlusion.Radius
        values[16] <- near
        values[17] <- far
        values[18] <- tanHalfFov
        values[19] <- aspect
        outputUniform.Write(ReadOnlySpan values)

    let writeBloomSteps () =
        let bloom = settings.Bloom

        match source with
        | None -> ()
        | Some scene ->
            for index in 0 .. downUniforms.Count - 1 do
                let struct (sourceWidth, sourceHeight) =
                    if index = 0 then
                        struct (scene.Width, scene.Height)
                    else
                        bloomSizes[index - 1]

                downUniforms[index]
                    .Write(
                        ReadOnlySpan
                            [| bloom.Threshold
                               bloom.Knee
                               MathF.Pow(2f, settings.Grade.ExposureStops)
                               1f
                               1f / float32 sourceWidth
                               1f / float32 sourceHeight
                               0f
                               0f |]
                    )

                let struct (width, height) = bloomSizes[index]

                upUniforms[index]
                    .Write(ReadOnlySpan [| 0f; 0f; 0f; bloom.Spread; 1f / float32 width; 1f / float32 height; 0f; 0f |])

    let buildChain (scene: GpuTexture) (depth: GpuTexture option) =
        releaseChain ()
        let count = mips ()

        bloomSizes <-
            Array.init count (fun index ->
                struct (max 1 (scene.Width >>> (index + 1)), max 1 (scene.Height >>> (index + 1))))

        for index in 0 .. count - 1 do
            let struct (width, height) = bloomSizes[index]

            bloomTextures.Add(
                gpu.CreateTexture(
                    TextureSpec.create
                        $"hdr bloom {index}"
                        width
                        height
                        SceneTargets.hdrFormat
                        (TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding)
                )
            )

            let uniform label =
                gpu.CreateBuffer(label, BufferUsage.Uniform ||| BufferUsage.CopyDst, uint64 (bloomStepFloats * 4))

            downUniforms.Add(uniform $"hdr bloom down {index}")
            upUniforms.Add(uniform $"hdr bloom up {index}")

        for index in 0 .. count - 1 do
            let down = if index = 0 then scene else bloomTextures[index - 1]

            downGroups.Add(
                gpu.CreateBindGroup(
                    $"hdr bloom down {index}",
                    bloomLayout,
                    [| BindGroups.texture 0u down
                       BindGroups.sampler 1u sampler
                       BindGroups.buffer 2u downUniforms[index] |]
                )
            )

            upGroups.Add(
                gpu.CreateBindGroup(
                    $"hdr bloom up {index}",
                    bloomLayout,
                    [| BindGroups.texture 0u bloomTextures[index]
                       BindGroups.sampler 1u sampler
                       BindGroups.buffer 2u upUniforms[index] |]
                )
            )

        let depthInput, depthEntries =
            match depth with
            | None -> DepthInput.None, [||]
            | Some texture when texture.Samples > 1 -> DepthInput.Multisampled, [| BindGroups.texture 4u texture |]
            | Some texture -> DepthInput.Single, [| BindGroups.texture 4u texture |]

        let struct (layout, pipeline) = outputVariant depthInput
        outputPipeline <- Some pipeline

        outputGroup <-
            Some(
                gpu.CreateBindGroup(
                    "hdr output",
                    layout,
                    Array.append
                        [| BindGroups.texture 0u scene
                           BindGroups.buffer 1u outputUniform
                           BindGroups.texture 2u bloomTextures[0]
                           BindGroups.sampler 3u sampler |]
                        depthEntries
                )
            )

        source <- Some scene
        depthSource <- depth
        writeBloomSteps ()
        writeOutputSettings ()

    let sameTexture (current: GpuTexture option) (next: GpuTexture option) =
        match current, next with
        | Some a, Some b -> obj.ReferenceEquals(a, b)
        | None, None -> true
        | _ -> false

    let bind (scene: GpuTexture) (depth: GpuTexture option) =
        match source with
        | Some current when obj.ReferenceEquals(current, scene) && sameTexture depthSource depth -> ()
        | _ -> buildChain scene depth

    let ensureLive () =
        if disposed then
            raise (ObjectDisposedException(nameof HdrOutputPass))

    do writeOutputSettings ()

    new(gpu: GpuDevice, outputFormat: TextureFormat) = new HdrOutputPass(gpu, outputFormat, HdrOutputSettings.Default)

    member _.OutputFormat = outputFormat
    member _.BloomMipCount = bloomTextures.Count

    member _.Settings
        with get () = settings
        and set (value: HdrOutputSettings) =
            ensureLive ()
            let rebuild = max 1 value.Bloom.Mips <> mips ()
            settings <- value
            writeOutputSettings ()

            match source with
            | Some scene when rebuild -> buildChain scene depthSource
            | _ -> writeBloomSteps ()

    /// Points the pass at the HDR source. Rebuilds the bloom chain only when the texture changed.
    member _.Bind(scene: GpuTexture) =
        ensureLive ()
        bind scene None

    /// Points the pass at the HDR source and its reversed depth buffer (single or multisampled),
    /// which ambient occlusion reads.
    member _.Bind(scene: GpuTexture, depth: GpuTexture) =
        ensureLive ()
        bind scene (Some depth)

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

    /// Records the bloom chain: prefilter and downsample, then additive tent upsample.
    member _.EncodeBloom(encoder: GpuEncoder) =
        ensureLive ()

        if
            settings.Bloom.Enabled
            && settings.Bloom.Intensity > 0f
            && bloomTextures.Count > 0
        then
            let step (target: GpuTexture) (pipeline: GpuRenderPipeline) (group: GpuBindGroup) (load: ColorLoad) =
                let pass =
                    encoder.BeginRenderPass(
                        { View = target.View
                          ResolveTarget = NativePtr.nullPtr<TextureView>
                          Load = load
                          Store = StoreOp.Store },
                        ValueNone
                    )

                pass.SetPipeline pipeline
                pass.SetBindGroup(0, group)
                pass.Draw 3
                pass.End()

            for index in 0 .. bloomTextures.Count - 1 do
                step
                    bloomTextures[index]
                    (if index = 0 then prefilterPipeline else downPipeline)
                    downGroups[index]
                    (ClearColor(0.0, 0.0, 0.0, 1.0))

            for index in bloomTextures.Count - 1 .. -1 .. 1 do
                step bloomTextures[index - 1] upPipeline upGroups[index] LoadColor

    /// Draws the output triangle into an open pass whose color target has `OutputFormat`.
    member _.Draw(pass: RenderPass) =
        ensureLive ()

        match outputGroup, outputPipeline with
        | Some group, Some pipeline ->
            pass.SetPipeline pipeline
            pass.SetBindGroup(0, group)
            pass.Draw 3
        | _ -> invalidOp "Bind an HDR source before drawing the output."

    /// Bloom plus one output pass into `target`.
    member this.Encode(encoder: GpuEncoder, target: nativeptr<TextureView>) =
        this.EncodeBloom encoder

        let pass =
            encoder.BeginRenderPass(ColorAttachment.clear target 0.0 0.0 0.0 1.0, ValueNone)

        this.Draw pass
        pass.End()

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                releaseChain ()
                (owner :> IDisposable).Dispose()
