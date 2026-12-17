#nowarn "9"

namespace Fenix.Engine.Render.WebGPU

open System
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

type HdrOutputSettings =
    { ToneMapping: ToneMapping
      Grade: ColorGrade
      Bloom: BloomSettings }

    static member Default =
        { ToneMapping = ToneMapping.Aces
          Grade = ColorGrade.Neutral
          Bloom = BloomSettings.Default }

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

    let output =
        fullscreen
        + """
struct OutputSettings {
    // x: exposure stops, y: bloom intensity, z: vignette, w: tone mapping (0 ACES, 1 Reinhard, 2 clamp)
    params: vec4<f32>,
    // x: saturation, y: contrast, z: bloom enabled, w: encode sRGB in the shader
    grade: vec4<f32>,
    // xyz: tint
    tint: vec4<f32>,
}

@group(0) @binding(0) var scene: texture_2d<f32>;
@group(0) @binding(1) var<uniform> settings: OutputSettings;
@group(0) @binding(2) var bloomImage: texture_2d<f32>;
@group(0) @binding(3) var linearClamp: sampler;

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
    let size = vec2<f32>(textureDimensions(scene));
    let pixel = vec2<i32>(in.uv * size);
    var x = max(textureLoad(scene, pixel, 0).rgb, vec3<f32>(0.0)) * exp2(settings.params.x);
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

/// Bloom, grade, tone mapping and display encoding from a scene-linear HDR texture to an output
/// target. `Bind` the single-sample HDR source (for example `RenderTargets.Output`) after each
/// resize, then `Encode` once per frame. The output target must match the source size. On a
/// non-sRGB output format the shader applies the sRGB curve itself.
[<Sealed>]
type HdrOutputPass(gpu: GpuDevice, outputFormat: TextureFormat, initial: HdrOutputSettings) =
    let bloomStepFloats = 8
    let outputFloats = 12
    let owner = new GpuOwner()
    let bloomShader = owner.Own(gpu.CreateShader("hdr bloom", HdrShaders.bloom))
    let outputShader = owner.Own(gpu.CreateShader("hdr output", HdrShaders.output))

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

    let outputLayout =
        owner.Own(
            gpu.CreateBindGroupLayout(
                "hdr output",
                [| BindGroupLayouts.unfilterableTexture2d 0u ShaderStage.Fragment
                   BindGroupLayouts.uniform 1u ShaderStage.Fragment (uint64 (outputFloats * 4))
                   BindGroupLayouts.texture2d 2u ShaderStage.Fragment
                   BindGroupLayouts.sampler 3u ShaderStage.Fragment |]
            )
        )

    let bloomPipelineLayout =
        owner.Own(gpu.CreatePipelineLayout("hdr bloom", [| bloomLayout |]))

    let outputPipelineLayout =
        owner.Own(gpu.CreatePipelineLayout("hdr output", [| outputLayout |]))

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

    let outputPipeline =
        fullscreenPipeline "hdr output" outputPipelineLayout outputShader "fsOutput" outputFormat ColorBlend.Replace

    let outputUniform =
        owner.Own(
            gpu.CreateBuffer(
                "hdr output settings",
                BufferUsage.Uniform ||| BufferUsage.CopyDst,
                uint64 (outputFloats * 4)
            )
        )

    let encodeSrgb = not (TextureFormats.isSrgb outputFormat)
    let mutable settings = initial
    let mutable source: GpuTexture option = None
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

        let toneMapping =
            match settings.ToneMapping with
            | ToneMapping.Aces -> 0f
            | ToneMapping.Reinhard -> 1f
            | ToneMapping.Clamp -> 2f

        let bloomOn = settings.Bloom.Enabled && settings.Bloom.Intensity > 0f

        outputUniform.Write(
            ReadOnlySpan
                [| grade.ExposureStops
                   settings.Bloom.Intensity
                   grade.Vignette
                   toneMapping
                   grade.Saturation
                   grade.Contrast
                   (if bloomOn then 1f else 0f)
                   (if encodeSrgb then 1f else 0f)
                   grade.Tint.X
                   grade.Tint.Y
                   grade.Tint.Z
                   0f |]
        )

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

    let buildChain (scene: GpuTexture) =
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

        outputGroup <-
            Some(
                gpu.CreateBindGroup(
                    "hdr output",
                    outputLayout,
                    [| BindGroups.texture 0u scene
                       BindGroups.buffer 1u outputUniform
                       BindGroups.texture 2u bloomTextures[0]
                       BindGroups.sampler 3u sampler |]
                )
            )

        source <- Some scene
        writeBloomSteps ()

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
            | Some scene when rebuild -> buildChain scene
            | _ -> writeBloomSteps ()

    /// Points the pass at the HDR source. Rebuilds the bloom chain only when the texture changed.
    member _.Bind(scene: GpuTexture) =
        ensureLive ()

        match source with
        | Some current when obj.ReferenceEquals(current, scene) -> ()
        | _ -> buildChain scene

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

        match outputGroup with
        | Some group ->
            pass.SetPipeline outputPipeline
            pass.SetBindGroup(0, group)
            pass.Draw 3
        | None -> invalidOp "Bind an HDR source before drawing the output."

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
