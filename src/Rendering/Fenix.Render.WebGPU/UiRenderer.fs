#nowarn "9" "51"

namespace Fenix.Render.WebGPU

open System
open System.Collections.Generic
open System.Diagnostics
open System.Numerics
open System.Runtime.InteropServices
open Fenix.Core
open Fenix.Gpu
open Fenix.Render
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

module private Native =
    let checkPointer (label: string) (pointer: nativeptr<'T>) =
        if NativePtr.toNativeInt pointer = 0n then
            invalidOp $"WebGPU could not create {label}."

module private Shaders =
    let ui =
        """
struct Globals {
    viewport: vec2<f32>,
    scale: f32,
    srgb: f32,
    padding: vec4<f32>,
};

@group(0) @binding(0) var<uniform> globals: Globals;
@group(0) @binding(1) var atlasTexture: texture_2d<f32>;
@group(0) @binding(2) var atlasSampler: sampler;
@group(0) @binding(3) var sceneTexture: texture_2d<f32>;

struct Instance {
    @location(0) rect: vec4<f32>,
    @location(1) uv: vec4<f32>,
    @location(2) color: vec4<f32>,
    @location(3) params: vec4<f32>,
    @location(4) extra: vec4<f32>,
};

struct VertexOutput {
    @builtin(position) clip: vec4<f32>,
    @location(0) local: vec2<f32>,
    @location(1) halfSize: vec2<f32>,
    @location(2) uv: vec2<f32>,
    @location(3) color: vec4<f32>,
    @location(4) @interpolate(flat) params: vec4<f32>,
    @location(5) @interpolate(flat) rawUv: vec4<f32>,
    @location(6) @interpolate(flat) extra: vec4<f32>,
};

@vertex
fn vs_main(@builtin(vertex_index) vertexIndex: u32, instance: Instance) -> VertexOutput {
    var corners = array<vec2<f32>, 6>(
        vec2<f32>(0.0, 0.0),
        vec2<f32>(1.0, 0.0),
        vec2<f32>(1.0, 1.0),
        vec2<f32>(0.0, 0.0),
        vec2<f32>(1.0, 1.0),
        vec2<f32>(0.0, 1.0)
    );

    let corner = corners[vertexIndex];
    let halfSize = instance.rect.zw * 0.5;
    let local = (corner * 2.0 - 1.0) * halfSize;
    let pixel = instance.rect.xy + corner * instance.rect.zw;
    let ndc = vec2<f32>(
        pixel.x * globals.scale / globals.viewport.x * 2.0 - 1.0,
        1.0 - pixel.y * globals.scale / globals.viewport.y * 2.0
    );

    var output: VertexOutput;
    output.clip = vec4<f32>(ndc, 0.0, 1.0);
    output.local = local;
    output.halfSize = halfSize;
    output.uv = mix(instance.uv.xy, instance.uv.zw, corner);
    output.color = instance.color;
    output.params = instance.params;
    output.rawUv = instance.uv;
    output.extra = instance.extra;
    return output;
}

fn sdRoundBox(p: vec2<f32>, b: vec2<f32>, r: f32) -> f32 {
    let q = abs(p) - b + vec2<f32>(r);
    return length(max(q, vec2<f32>(0.0))) + min(max(q.x, q.y), 0.0) - r;
}

fn srgbToLinear(c: vec3<f32>) -> vec3<f32> {
    let low = c / 12.92;
    let high = pow((c + 0.055) / 1.055, vec3<f32>(2.4));
    return select(low, high, c > vec3<f32>(0.04045));
}

fn linearToSrgb(c: vec3<f32>) -> vec3<f32> {
    let low = c * 12.92;
    let high = 1.055 * pow(c, vec3<f32>(1.0 / 2.4)) - 0.055;
    return select(low, high, c > vec3<f32>(0.0031308));
}

fn erfApprox(x: vec2<f32>) -> vec2<f32> {
    let s = sign(x);
    let a = abs(x);
    var t = 1.0 + (0.278393 + (0.230389 + 0.078108 * (a * a)) * a) * a;
    t = t * t;
    return s - s / (t * t);
}

fn gaussian(x: f32, sigma: f32) -> f32 {
    return exp(-(x * x) / (2.0 * sigma * sigma)) / (2.5066282746 * sigma);
}

fn shadowRow(x: f32, y: f32, sigma: f32, corner: f32, halfSize: vec2<f32>) -> f32 {
    let delta = min(halfSize.y - corner - abs(y), 0.0);
    let curved = halfSize.x - corner + sqrt(max(0.0, corner * corner - delta * delta));
    let integral = 0.5 + 0.5 * erfApprox((vec2<f32>(x) + vec2<f32>(-curved, curved)) * (0.70710678 / sigma));
    return integral.y - integral.x;
}

fn roundedBoxShadow(halfSize: vec2<f32>, point: vec2<f32>, sigma: f32, corner: f32) -> f32 {
    let low = point.y - halfSize.y;
    let high = point.y + halfSize.y;
    let start = clamp(-3.0 * sigma, low, high);
    let finish = clamp(3.0 * sigma, low, high);
    let step = (finish - start) / 6.0;
    var y = start + step * 0.5;
    var value = 0.0;

    for (var i = 0; i < 6; i = i + 1) {
        value = value + shadowRow(point.x, point.y - y, sigma, corner, halfSize) * gaussian(y, sigma) * step;
        y = y + step;
    }

    return value;
}

fn texel(source: texture_2d<f32>, uv: vec2<f32>) -> vec4<f32> {
    let size = vec2<f32>(textureDimensions(source));
    return textureLoad(source, vec2<i32>(clamp(floor(uv * size), vec2<f32>(0.0), size - 1.0)), 0);
}

// True when every scene pixel covers a whole number of target pixels. The UI may be
// drawn at twice the surface's size and averaged down; filtering the scene on the way
// up would leave it soft, while repeating its pixels gives back the picture it drew.
fn sceneIsWhole() -> bool {
    let size = textureDimensions(sceneTexture);
    let viewport = vec2<u32>(round(globals.viewport));
    return all(viewport >= size) && all(viewport % size == vec2<u32>(0u));
}

@fragment
fn fs_main(input: VertexOutput) -> @location(0) vec4<f32> {
    let kind = i32(round(input.params.x));
    var color = input.color;
    var coverage = 1.0;

    let distance = sdRoundBox(input.local, input.halfSize, input.params.y);
    let aa = max(fwidth(distance), 0.0001);
    let across = dpdx(input.uv);
    let down = dpdy(input.uv);

    if (kind == 2) {
        coverage = textureSampleLevel(atlasTexture, atlasSampler, input.uv, 0.0).r;
    } else if (kind == 4) {
        var sampled = textureSampleLevel(sceneTexture, atlasSampler, input.uv, 0.0);

        if (sceneIsWhole()) {
            sampled = texel(sceneTexture, input.uv);
        }

        color = vec4<f32>(sampled.rgb, 1.0);
        coverage = 1.0;
    } else if (kind == 6) {
        var sampled = textureSampleGrad(atlasTexture, atlasSampler, input.uv, across, down);

        if (input.params.z > 0.0) {
            sampled = texel(atlasTexture, input.uv);
        }

        color = sampled * input.color;

        if (input.params.y > 0.0) {
            coverage = 1.0 - smoothstep(-aa, aa, distance);
        }
    } else if (kind == 3) {
        let shadowHalf = input.rawUv.xy;
        let sigma = input.params.w;

        if (sigma < 0.3) {
            coverage = 1.0 - smoothstep(-aa, aa, sdRoundBox(input.local, shadowHalf, input.params.y));
        } else {
            coverage = roundedBoxShadow(shadowHalf, input.local, sigma, input.params.y);
        }
    } else if (kind == 5) {
        let strokeDistance = abs(distance) - input.params.z * 0.5;
        coverage = 1.0 - smoothstep(-aa, aa, strokeDistance);
    } else if (kind >= 8) {
        let unit = input.local / input.halfSize * 0.5 + vec2<f32>(0.5);
        let t = dot(unit, input.rawUv.xy) + input.rawUv.z;
        let start = input.rawUv.w;
        let finish = input.params.w;
        let lowOpen = kind == 9 || kind == 11;
        let highOpen = kind == 10 || kind == 11;
        let inside = (lowOpen || t >= start) && (highOpen || t < finish);
        let span = max(finish - start, 0.000001);
        color = mix(input.color, input.extra, clamp((t - start) / span, 0.0, 1.0));
        coverage = select(0.0, 1.0 - smoothstep(-aa, aa, distance), inside);
    } else if (kind != 7) {
        coverage = 1.0 - smoothstep(-aa, aa, distance);
    }

    coverage = select(0.0, coverage, coverage > 0.002);
    color.a = color.a * coverage;

    // An sRGB scene texture is decoded to linear light by the sampler, so it must
    // not be decoded a second time like the sRGB-authored UI colours; on a linear
    // target it is encoded instead, so both targets show the same picture.
    if (kind == 4 && globals.padding.x > 0.5) {
        if (globals.srgb < 0.5) {
            color = vec4<f32>(linearToSrgb(color.rgb), color.a);
        }
    } else if (globals.srgb > 0.5) {
        color = vec4<f32>(srgbToLinear(color.rgb), color.a);
    }

    return color;
}
"""

    let path =
        """
struct Globals {
    viewport: vec2<f32>,
    scale: f32,
    srgb: f32,
    padding: vec4<f32>,
};

@group(0) @binding(0) var<uniform> globals: Globals;

struct VertexInput {
    @location(0) position: vec2<f32>,
    @location(1) color: vec4<f32>,
};

struct VertexOutput {
    @builtin(position) clip: vec4<f32>,
    @location(0) color: vec4<f32>,
};

@vertex
fn vs_main(input: VertexInput) -> VertexOutput {
    let pixel = input.position * globals.scale;
    let ndc = vec2<f32>(
        pixel.x / globals.viewport.x * 2.0 - 1.0,
        1.0 - pixel.y / globals.viewport.y * 2.0
    );

    var output: VertexOutput;
    output.clip = vec4<f32>(ndc, 0.0, 1.0);
    output.color = input.color;
    return output;
}

fn srgbToLinear(c: vec3<f32>) -> vec3<f32> {
    let low = c / 12.92;
    let high = pow((c + 0.055) / 1.055, vec3<f32>(2.4));
    return select(low, high, c > vec3<f32>(0.04045));
}

@fragment
fn fs_main(input: VertexOutput) -> @location(0) vec4<f32> {
    var color = input.color;

    if (globals.srgb > 0.5) {
        color = vec4<f32>(srgbToLinear(color.rgb), color.a);
    }

    return color;
}
"""

    let composite =
        """
struct Params {
    opacity: f32,
    // 0: none, 1: decode an sRGB-authored scene for a linear target, 2: encode a linear scene.
    conversion: f32,
    padding: vec2<f32>,
};

@group(0) @binding(0) var<uniform> params: Params;
@group(0) @binding(1) var sourceTexture: texture_2d<f32>;
@group(0) @binding(2) var sourceSampler: sampler;

struct VertexOutput {
    @builtin(position) clip: vec4<f32>,
    @location(0) uv: vec2<f32>,
};

@vertex
fn vs_main(@builtin(vertex_index) vertexIndex: u32) -> VertexOutput {
    var positions = array<vec2<f32>, 3>(
        vec2<f32>(-1.0, -1.0),
        vec2<f32>(3.0, -1.0),
        vec2<f32>(-1.0, 3.0)
    );

    let position = positions[vertexIndex];

    var output: VertexOutput;
    output.clip = vec4<f32>(position, 0.0, 1.0);
    output.uv = vec2<f32>((position.x + 1.0) * 0.5, (1.0 - position.y) * 0.5);
    return output;
}

@fragment
fn fs_main(input: VertexOutput) -> @location(0) vec4<f32> {
    let value = textureSampleLevel(sourceTexture, sourceSampler, input.uv, 0.0);

    if (params.conversion > 1.5) {
        let low = value.rgb * 12.92;
        let high = 1.055 * pow(value.rgb, vec3<f32>(1.0 / 2.4)) - 0.055;
        return vec4<f32>(select(low, high, value.rgb > vec3<f32>(0.0031308)), 1.0);
    }

    if (params.conversion > 0.5) {
        let low = value.rgb / 12.92;
        let high = pow((value.rgb + 0.055) / 1.055, vec3<f32>(2.4));
        return vec4<f32>(select(low, high, value.rgb > vec3<f32>(0.04045)), 1.0);
    }

    return value * params.opacity;
}
"""

    let blur =
        """
struct Params {
    texel: vec2<f32>,
    direction: vec2<f32>,
};

@group(0) @binding(0) var<uniform> params: Params;
@group(0) @binding(1) var sourceTexture: texture_2d<f32>;
@group(0) @binding(2) var sourceSampler: sampler;

struct VertexOutput {
    @builtin(position) clip: vec4<f32>,
    @location(0) uv: vec2<f32>,
};

@vertex
fn vs_main(@builtin(vertex_index) vertexIndex: u32) -> VertexOutput {
    var positions = array<vec2<f32>, 3>(
        vec2<f32>(-1.0, -1.0),
        vec2<f32>(3.0, -1.0),
        vec2<f32>(-1.0, 3.0)
    );

    let position = positions[vertexIndex];

    var output: VertexOutput;
    output.clip = vec4<f32>(position, 0.0, 1.0);
    output.uv = vec2<f32>((position.x + 1.0) * 0.5, (1.0 - position.y) * 0.5);
    return output;
}

@fragment
fn fs_main(input: VertexOutput) -> @location(0) vec4<f32> {
    let step = params.texel * params.direction;
    var color = textureSampleLevel(sourceTexture, sourceSampler, input.uv, 0.0) * 0.2270270270;
    color += textureSampleLevel(sourceTexture, sourceSampler, input.uv + step * 1.3846153846, 0.0) * 0.3162162162;
    color += textureSampleLevel(sourceTexture, sourceSampler, input.uv - step * 1.3846153846, 0.0) * 0.3162162162;
    color += textureSampleLevel(sourceTexture, sourceSampler, input.uv + step * 3.2307692308, 0.0) * 0.0702702703;
    color += textureSampleLevel(sourceTexture, sourceSampler, input.uv - step * 3.2307692308, 0.0) * 0.0702702703;
    return color;
}
"""

[<Struct>]
type private Scissor =
    { MinX: int
      MinY: int
      MaxX: int
      MaxY: int }

    member this.Width = this.MaxX - this.MinX
    member this.Height = this.MaxY - this.MinY

type private QuadBatch =
    { FirstInstance: int
      InstanceCount: int
      Scissor: Scissor
      Group: GpuBindGroup
      ClipDepth: int }

type private PathBatch =
    { FirstVertex: int
      VertexCount: int
      Scissor: Scissor
      ClipDepth: int }

[<Struct>]
type private CanvasState =
    {
        Transform: Matrix3x2
        Clip: Rect option
        /// Number of path clips open; each one owns a stencil bit.
        ClipDepth: int
        /// The clip path written at each level, or None where no path clip is open.
        Clips: PathBatch option[]
    }

type private LayerItem =
    | DrawQuads of QuadBatch
    | DrawPath of PathBatch
    /// Writes a clip path into the stencil bit `Depth`.
    | ClipPush of PathBatch * Depth: int
    | ChildLayer of int * Depth: int * Clips: PathBatch option[]

type private LayerTarget =
    { Items: ResizeArray<LayerItem>
      Options: LayerOptions option
      Parent: int option
      Clip: Rect option }

type private AtlasGlyph =
    { Page: int
      U0: float32
      V0: float32
      U1: float32
      V1: float32
      Width: int
      Height: int
      BearingX: int
      BearingY: int
      Advance: float32
      Index: uint32
      Empty: bool }

type private AtlasPage =
    { Texture: GpuTexture
      BindGroup: GpuBindGroup
      mutable X: int
      mutable Y: int
      mutable RowHeight: int
      mutable LastUsed: int64
      mutable Entries: int }

type private ImageEntry =
    { Texture: GpuTexture
      BindGroup: GpuBindGroup
      Bytes: int64
      mutable LastUsed: int64 }

type private TextRun =
    { Positions: float32[]
      Advances: float32[]
      Width: float32
      Ascent: float32
      Descent: float32
      mutable LastUsed: int64 }

type private PhysicalMetrics =
    { Width: float32
      Ascent: float32
      Descent: float32 }

/// WebGPU implementation of Fenix's ICanvas contract.
///
/// Primitives are recorded as 16-float quad instances and replayed once per frame.
/// Glyphs live in bounded atlas pages, images in a bounded texture cache, paths are
/// tessellated on the CPU and layers are composited from offscreen targets.
type WebGpuUiRenderer
    (device: GpuDevice, targetFormat: TextureFormat, ?missingGlyphPolicy: MissingGlyphPolicy, ?imageCacheBytes: int64) =
    [<Literal>]
    let InstanceFloats = 20

    [<Literal>]
    let PathVertexFloats = 6

    [<Literal>]
    let AtlasPageSize = 1024

    [<Literal>]
    let MaxAtlasPages = 8

    [<Literal>]
    let MaxTextRuns = 2048

    [<Literal>]
    let MaxTransientTextures = 8

    let policy = defaultArg missingGlyphPolicy ToFu
    let gpuImageBudget = defaultArg imageCacheBytes (64L * 1024L * 1024L)
    let fonts = new FontManager()
    let pathCache = new TessellationCache(256, 16L * 1024L * 1024L)

    let targetIsSrgb =
        targetFormat = TextureFormat.Bgra8UnormSrgb
        || targetFormat = TextureFormat.Rgba8UnormSrgb

    let sampler =
        device.CreateSampler("ui sampler", SamplerSpec.linearClamp |> SamplerSpec.withAnisotropy 8us)

    let dummyScene =
        device.CreateTexture(
            TextureSpec.create
                "empty scene"
                1
                1
                TextureFormat.Rgba8Unorm
                (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
        )

    do dummyScene.Write(TextureRegion.rect 0 0 1 1, 4, ReadOnlySpan([| 0uy; 0uy; 0uy; 255uy |]))

    let dummyAtlas =
        device.CreateTexture(
            TextureSpec.create
                "empty atlas"
                1
                1
                TextureFormat.R8Unorm
                (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
        )

    do dummyAtlas.Write(TextureRegion.rect 0 0 1 1, 1, ReadOnlySpan([| 255uy |]))

    let quadLayout =
        let mutable bufferLayout = BufferBindingLayout()
        bufferLayout.Type <- BufferBindingType.Uniform
        bufferLayout.HasDynamicOffset <- Silk.NET.Core.Bool32(0u)
        bufferLayout.MinBindingSize <- 32UL

        let mutable bufferEntry = BindGroupLayoutEntry()
        bufferEntry.Binding <- 0u
        bufferEntry.Visibility <- ShaderStage.Vertex ||| ShaderStage.Fragment
        bufferEntry.Buffer <- bufferLayout

        let mutable textureLayout = TextureBindingLayout()
        textureLayout.SampleType <- TextureSampleType.Float
        textureLayout.ViewDimension <- TextureViewDimension.Dimension2D
        textureLayout.Multisampled <- Silk.NET.Core.Bool32(0u)

        let mutable atlasEntry = BindGroupLayoutEntry()
        atlasEntry.Binding <- 1u
        atlasEntry.Visibility <- ShaderStage.Fragment
        atlasEntry.Texture <- textureLayout

        let mutable samplerLayout = SamplerBindingLayout()
        samplerLayout.Type <- SamplerBindingType.Filtering

        let mutable samplerEntry = BindGroupLayoutEntry()
        samplerEntry.Binding <- 2u
        samplerEntry.Visibility <- ShaderStage.Fragment
        samplerEntry.Sampler <- samplerLayout

        let mutable sceneEntry = BindGroupLayoutEntry()
        sceneEntry.Binding <- 3u
        sceneEntry.Visibility <- ShaderStage.Fragment
        sceneEntry.Texture <- textureLayout

        device.CreateBindGroupLayout("ui", [| bufferEntry; atlasEntry; samplerEntry; sceneEntry |])

    let pathLayout =
        let mutable bufferLayout = BufferBindingLayout()
        bufferLayout.Type <- BufferBindingType.Uniform
        bufferLayout.HasDynamicOffset <- Silk.NET.Core.Bool32(0u)
        bufferLayout.MinBindingSize <- 32UL

        let mutable bufferEntry = BindGroupLayoutEntry()
        bufferEntry.Binding <- 0u
        bufferEntry.Visibility <- ShaderStage.Vertex ||| ShaderStage.Fragment
        bufferEntry.Buffer <- bufferLayout
        device.CreateBindGroupLayout("path", [| bufferEntry |])

    let compositeLayout =
        let mutable bufferLayout = BufferBindingLayout()
        bufferLayout.Type <- BufferBindingType.Uniform
        bufferLayout.HasDynamicOffset <- Silk.NET.Core.Bool32(0u)
        bufferLayout.MinBindingSize <- 32UL

        let mutable bufferEntry = BindGroupLayoutEntry()
        bufferEntry.Binding <- 0u
        bufferEntry.Visibility <- ShaderStage.Fragment
        bufferEntry.Buffer <- bufferLayout

        let mutable textureLayout = TextureBindingLayout()
        textureLayout.SampleType <- TextureSampleType.Float
        textureLayout.ViewDimension <- TextureViewDimension.Dimension2D
        textureLayout.Multisampled <- Silk.NET.Core.Bool32(0u)

        let mutable textureEntry = BindGroupLayoutEntry()
        textureEntry.Binding <- 1u
        textureEntry.Visibility <- ShaderStage.Fragment
        textureEntry.Texture <- textureLayout

        let mutable samplerLayout = SamplerBindingLayout()
        samplerLayout.Type <- SamplerBindingType.Filtering

        let mutable samplerEntry = BindGroupLayoutEntry()
        samplerEntry.Binding <- 2u
        samplerEntry.Visibility <- ShaderStage.Fragment
        samplerEntry.Sampler <- samplerLayout

        device.CreateBindGroupLayout("composite", [| bufferEntry; textureEntry; samplerEntry |])

    let quadPipelineLayout = device.CreatePipelineLayout("ui", [| quadLayout |])
    let pathPipelineLayout = device.CreatePipelineLayout("path", [| pathLayout |])

    let compositePipelineLayout =
        device.CreatePipelineLayout("composite", [| compositeLayout |])

    let blendState
        (sourceColor: BlendFactor)
        (destinationColor: BlendFactor)
        (sourceAlpha: BlendFactor)
        (destinationAlpha: BlendFactor)
        =
        let mutable color = BlendComponent()
        color.Operation <- BlendOperation.Add
        color.SrcFactor <- sourceColor
        color.DstFactor <- destinationColor

        let mutable alpha = BlendComponent()
        alpha.Operation <- BlendOperation.Add
        alpha.SrcFactor <- sourceAlpha
        alpha.DstFactor <- destinationAlpha

        ColorBlend.Custom(color, alpha)

    let stencilFace compare passOp : StencilFaceSpec =
        { Compare = compare
          FailOp = StencilOperation.Keep
          DepthFailOp = StencilOperation.Keep
          PassOp = passOp }

    let stencilFormat = TextureFormat.Depth24PlusStencil8

    /// Every UI pipeline shares the same stencil attachment. Content keeps the bits it entered
    /// with (`PassOp.Keep`) and compares them with the reference the replay sets per batch.
    let contentDepthStencil =
        let keep = stencilFace CompareFunction.Equal StencilOperation.Keep

        { DepthStencilSpec.depth stencilFormat false CompareFunction.Always with
            StencilFront = keep
            StencilBack = keep
            StencilReadMask = 0xFFu
            StencilWriteMask = 0u }

    /// A clip pass replaces the bit at `level` where the path covers, so nested clips own one bit
    /// each and a content draw passes only where every open clip is inside.
    let clipDepthStencil (level: int) =
        let replace = stencilFace CompareFunction.Always StencilOperation.Replace

        { DepthStencilSpec.depth stencilFormat false CompareFunction.Always with
            StencilFront = replace
            StencilBack = replace
            StencilReadMask = uint32 (1 <<< level)
            StencilWriteMask = uint32 (1 <<< level) }

    let instanceLayout =
        VertexBufferSpec.perInstance
            [ VertexFormat.Float32x4
              VertexFormat.Float32x4
              VertexFormat.Float32x4
              VertexFormat.Float32x4
              VertexFormat.Float32x4 ]

    let pathVertexLayout =
        VertexBufferSpec.perVertex [ VertexFormat.Float32x2; VertexFormat.Float32x4 ]

    let createPipeline
        (label: string)
        (shaderSource: string)
        (pipelineLayout: GpuPipelineLayout)
        (vertexBuffers: VertexBufferSpec[])
        (blend: ColorBlend)
        (targetWriteMask: ColorWriteMask)
        (depthStencil: DepthStencilSpec option)
        =
        use shader = device.CreateShader(label, shaderSource)

        device.CreateRenderPipeline
            { RenderPipelineSpec.create label pipelineLayout shader "vs_main" "fs_main" targetFormat with
                VertexBuffers = vertexBuffers
                Fragment =
                    Some
                        { Entry = "fs_main"
                          Targets =
                            [| { Format = targetFormat
                                 Blend = blend
                                 WriteMask = targetWriteMask } |] }
                DepthStencil = depthStencil }

    let normalBlend =
        blendState BlendFactor.SrcAlpha BlendFactor.OneMinusSrcAlpha BlendFactor.One BlendFactor.OneMinusSrcAlpha

    let premultipliedBlend =
        blendState BlendFactor.One BlendFactor.OneMinusSrcAlpha BlendFactor.One BlendFactor.OneMinusSrcAlpha

    let replaceBlend =
        blendState BlendFactor.One BlendFactor.Zero BlendFactor.One BlendFactor.Zero

    let quadPipeline =
        createPipeline
            "ui instanced"
            Shaders.ui
            quadPipelineLayout
            [| instanceLayout |]
            normalBlend
            ColorWriteMask.All
            (Some contentDepthStencil)

    let pathPipeline =
        createPipeline
            "ui path"
            Shaders.path
            pathPipelineLayout
            [| pathVertexLayout |]
            normalBlend
            ColorWriteMask.All
            (Some contentDepthStencil)

    let clipPipelines = Array.create 8 None

    let clipPipeline (level: int) =
        match clipPipelines[level] with
        | Some pipeline -> pipeline
        | None ->
            let pipeline =
                createPipeline
                    $"ui clip {level}"
                    Shaders.path
                    pathPipelineLayout
                    [| pathVertexLayout |]
                    normalBlend
                    ColorWriteMask.None
                    (Some(clipDepthStencil level))

            clipPipelines[level] <- Some pipeline
            pipeline

    let compositePipelines =
        Dictionary<struct (BlendMode * bool * bool), GpuRenderPipeline>()

    let getCompositePipeline (mode: BlendMode) (replace: bool) (stencil: bool) =
        let key = struct (mode, replace, stencil)

        match compositePipelines.TryGetValue key with
        | true, pipeline -> pipeline
        | _ ->
            let blend =
                if replace then
                    replaceBlend
                else
                    match mode with
                    | Normal -> premultipliedBlend
                    | Additive -> blendState BlendFactor.One BlendFactor.One BlendFactor.One BlendFactor.One
                    | Multiply ->
                        blendState
                            BlendFactor.Dst
                            BlendFactor.OneMinusSrcAlpha
                            BlendFactor.One
                            BlendFactor.OneMinusSrcAlpha
                    | Screen ->
                        blendState BlendFactor.One BlendFactor.OneMinusSrc BlendFactor.One BlendFactor.OneMinusSrcAlpha

            let pipeline =
                createPipeline
                    "ui composite"
                    Shaders.composite
                    compositePipelineLayout
                    [||]
                    blend
                    ColorWriteMask.All
                    (if stencil then Some contentDepthStencil else None)

            compositePipelines[key] <- pipeline
            pipeline

    let blurPipeline =
        createPipeline "ui blur" Shaders.blur compositePipelineLayout [||] replaceBlend ColorWriteMask.All None

    let globalsBuffer =
        device.CreateBuffer("ui globals", BufferUsage.Uniform ||| BufferUsage.CopyDst, 32UL)

    let deferredBuffers = ResizeArray<GpuBuffer>()

    let makePassBuffer (data: float32[]) =
        let buffer =
            device.CreateBuffer(
                "ui pass params",
                BufferUsage.Uniform ||| BufferUsage.CopyDst,
                uint64 (data.Length * sizeof<float32>)
            )

        buffer.Write(ReadOnlySpan(data))
        deferredBuffers.Add buffer
        buffer

    let pathBindGroup =
        let mutable entry = BindGroupEntry()
        entry.Binding <- 0u
        entry.Buffer <- globalsBuffer.Handle
        entry.Offset <- 0UL
        entry.Size <- 32UL
        device.CreateBindGroup("path", pathLayout, [| entry |])

    let makeQuadBindGroup (label: string) (texture: nativeptr<TextureView>) (scene: nativeptr<TextureView>) =
        let mutable uniformEntry = BindGroupEntry()
        uniformEntry.Binding <- 0u
        uniformEntry.Buffer <- globalsBuffer.Handle
        uniformEntry.Offset <- 0UL
        uniformEntry.Size <- 32UL

        let mutable textureEntry = BindGroupEntry()
        textureEntry.Binding <- 1u
        textureEntry.TextureView <- texture

        let mutable samplerEntry = BindGroupEntry()
        samplerEntry.Binding <- 2u
        samplerEntry.Sampler <- sampler.Handle

        let mutable sceneEntry = BindGroupEntry()
        sceneEntry.Binding <- 3u
        sceneEntry.TextureView <- scene

        device.CreateBindGroup(label, quadLayout, [| uniformEntry; textureEntry; samplerEntry; sceneEntry |])

    let defaultQuadGroup =
        makeQuadBindGroup "ui default" dummyAtlas.View dummyScene.View

    let mutable sceneGroup: GpuBindGroup option = None
    let mutable boundSceneAddress = 0n

    let viewportTextures =
        Dictionary<string, struct (nativeint * GpuBindGroup * int * int)>()

    let makeCompositeGroup (label: string) (buffer: GpuBuffer) (texture: nativeptr<TextureView>) =
        let mutable uniformEntry = BindGroupEntry()
        uniformEntry.Binding <- 0u
        uniformEntry.Buffer <- buffer.Handle
        uniformEntry.Offset <- 0UL
        uniformEntry.Size <- 32UL

        let mutable textureEntry = BindGroupEntry()
        textureEntry.Binding <- 1u
        textureEntry.TextureView <- texture

        let mutable samplerEntry = BindGroupEntry()
        samplerEntry.Binding <- 2u
        samplerEntry.Sampler <- sampler.Handle

        device.CreateBindGroup(label, compositeLayout, [| uniformEntry; textureEntry; samplerEntry |])

    let makeBlurGroup (buffer: GpuBuffer) (texture: nativeptr<TextureView>) =
        let mutable uniformEntry = BindGroupEntry()
        uniformEntry.Binding <- 0u
        uniformEntry.Buffer <- buffer.Handle
        uniformEntry.Offset <- 0UL
        uniformEntry.Size <- 32UL

        let mutable textureEntry = BindGroupEntry()
        textureEntry.Binding <- 1u
        textureEntry.TextureView <- texture

        let mutable samplerEntry = BindGroupEntry()
        samplerEntry.Binding <- 2u
        samplerEntry.Sampler <- sampler.Handle

        device.CreateBindGroup("ui blur source", compositeLayout, [| uniformEntry; textureEntry; samplerEntry |])

    let mutable instanceBuffer: GpuBuffer option = None
    let mutable instanceBufferBytes = 0
    let mutable pathVertexBuffer: GpuBuffer option = None
    let mutable pathVertexBufferBytes = 0
    let mutable uniformData = Array.zeroCreate<float32> 8
    let mutable sceneIsSrgb = false
    let mutable clearColor = Vector4(0f, 0f, 0f, 1f)

    let atlasPages = ResizeArray<AtlasPage>()
    let glyphs = Dictionary<struct (int * int), AtlasGlyph>()
    let textRuns = Dictionary<struct (int * string), TextRun>()
    let imageEntries = Dictionary<ImageData, ImageEntry>(HashIdentity.Reference)
    let instances = ResizeArray<float32>()
    let pathVertices = ResizeArray<float32>()
    let layers = ResizeArray<LayerTarget>()
    let states = ResizeArray<CanvasState>()

    let transientPool =
        Dictionary<struct (int * int * TextureFormat), ResizeArray<GpuTexture>>()

    let mutable transientAcquired = 0

    let mutable width = 1
    let mutable height = 1
    let mutable surfaceWidth = 1
    let mutable surfaceHeight = 1
    let mutable scale = 1f
    let mutable supersample = 1f
    let mutable sceneView = NativePtr.nullPtr<TextureView>
    let mutable stencilTarget: GpuTexture option = None
    let mutable state = Unchecked.defaultof<CanvasState>

    let mutable baseState =
        { Transform = Matrix3x2.Identity
          Clip = None
          ClipDepth = 0
          Clips = Array.create 8 None }

    let mutable fullScissor = Unchecked.defaultof<Scissor>
    let mutable activeQuad: (int * Scissor * GpuBindGroup * int) option = None
    let mutable currentLayer = 0
    let mutable disposed = false
    let mutable warnedImage = false
    let mutable warnedAtlas = false
    let mutable frameNumber = 0L
    let mutable frameStart = 0L
    let mutable instanceCount = 0
    let mutable pathVertexCount = 0
    let mutable drawCalls = 0
    let mutable pipelineSwitches = 0
    let mutable bindGroupSwitches = 0
    let mutable uploadBytes = 0L
    let mutable batchCount = 0
    let mutable passCount = 0
    let mutable transientCreated = 0
    let mutable glyphHits = 0L
    let mutable glyphMisses = 0L
    let mutable textRunHits = 0L
    let mutable textRunMisses = 0L
    let mutable missingGlyphs = 0L
    let mutable imageHits = 0L
    let mutable imageMisses = 0L
    let mutable imageEvictions = 0L
    let mutable gpuImageBytes = 0L
    let mutable lastPipeline = 0n
    let mutable lastBindGroup = 0n
    let mutable frameEncoder = NativePtr.nullPtr<CommandEncoder>
    let mutable uiTarget: GpuTexture option = None
    // The scene is composed straight into the surface unless a layer blends with what is behind it.
    let mutable sceneIsFirstItem = false
    let mutable layerReadsBackdrop = false
    let mutable retained = false
    let mutable sceneSource: (nativeint * GpuBindGroup) option = None
    let mutable uiSource: (nativeint * GpuBindGroup) option = None

    let colorToVector (color: Fenix.Core.Color) =
        Vector4(float32 color.R / 255f, float32 color.G / 255f, float32 color.B / 255f, float32 color.A / 255f)

    let clampRadius (rect: Rect) (radius: float32) =
        max 0f (min radius (min rect.Width rect.Height / 2f))

    let transformRect (matrix: Matrix3x2) (rect: Rect) : Rect =
        let p0 = Vector2.Transform(Vector2(rect.X, rect.Y), matrix)
        let p1 = Vector2.Transform(Vector2(rect.Right, rect.Y), matrix)
        let p2 = Vector2.Transform(Vector2(rect.Right, rect.Bottom), matrix)
        let p3 = Vector2.Transform(Vector2(rect.X, rect.Bottom), matrix)
        let minX = min (min p0.X p1.X) (min p2.X p3.X)
        let minY = min (min p0.Y p1.Y) (min p2.Y p3.Y)
        let maxX = max (max p0.X p1.X) (max p2.X p3.X)
        let maxY = max (max p0.Y p1.Y) (max p2.Y p3.Y)

        { X = minX
          Y = minY
          Width = maxX - minX
          Height = maxY - minY }

    let intersect (a: Rect) (b: Rect) : Rect option =
        let x0 = max a.X b.X
        let y0 = max a.Y b.Y
        let x1 = min a.Right b.Right
        let y1 = min a.Bottom b.Bottom

        if x1 <= x0 || y1 <= y0 then
            None
        else
            Some
                { X = x0
                  Y = y0
                  Width = x1 - x0
                  Height = y1 - y0 }

    let scissorFor (clip: Rect option) =
        match clip with
        | None ->
            { MinX = 0
              MinY = 0
              MaxX = width
              MaxY = height }
        | Some rect ->
            let x0 = max 0 (int (MathF.Floor(rect.X * scale)))
            let y0 = max 0 (int (MathF.Floor(rect.Y * scale)))
            let x1 = min width (int (MathF.Ceiling(rect.Right * scale)))
            let y1 = min height (int (MathF.Ceiling(rect.Bottom * scale)))

            { MinX = x0
              MinY = y0
              MaxX = max x0 x1
              MaxY = max y0 y1 }

    let currentScissor () = scissorFor state.Clip

    let currentLayerItems () = layers[currentLayer].Items

    let setPipeline (pass: nativeptr<RenderPassEncoder>) (pipeline: GpuRenderPipeline) =
        let address = NativePtr.toNativeInt pipeline.Handle

        if address <> lastPipeline then
            device.Api.RenderPassEncoderSetPipeline(pass, pipeline.Handle)
            pipelineSwitches <- pipelineSwitches + 1
            lastPipeline <- address

    let flushQuads () =
        match activeQuad with
        | Some(first, scissor, group, clipDepth) ->
            let count = instances.Count / InstanceFloats - first

            if count > 0 then
                batchCount <- batchCount + 1

                currentLayerItems()
                    .Add(
                        DrawQuads
                            { FirstInstance = first
                              InstanceCount = count
                              Scissor = scissor
                              Group = group
                              ClipDepth = clipDepth }
                    )

            activeQuad <- None
        | None -> ()

    let ensureQuadBatch (group: GpuBindGroup) (scissor: Scissor) =
        if scissor.Width <= 0 || scissor.Height <= 0 then
            false
        else
            match activeQuad with
            | Some(_, activeScissor, activeGroup, activeDepth) when
                activeScissor = scissor
                && activeDepth = state.ClipDepth
                && obj.ReferenceEquals(activeGroup, group)
                ->
                true
            | Some _ ->
                flushQuads ()
                activeQuad <- Some(instances.Count / InstanceFloats, scissor, group, state.ClipDepth)
                true
            | None ->
                activeQuad <- Some(instances.Count / InstanceFloats, scissor, group, state.ClipDepth)
                true

    let addInstanceExtra
        (matrix: Matrix3x2)
        (rect: Rect)
        (u0: float32)
        (v0: float32)
        (u1: float32)
        (v1: float32)
        (color: Vector4)
        (kind: float32)
        (radius: float32)
        (strokeWidth: float32)
        (blur: float32)
        (extra: Vector4)
        (group: GpuBindGroup)
        =
        if rect.Width > 0f && rect.Height > 0f then
            let transformed = transformRect matrix rect

            if transformed.Width > 0f && transformed.Height > 0f then
                let scissor = currentScissor ()

                if ensureQuadBatch group scissor then
                    let determinant = abs (matrix.M11 * matrix.M22 - matrix.M12 * matrix.M21)
                    let transformScale = if determinant <= 1e-6f then 1f else sqrt determinant
                    instances.Add transformed.X
                    instances.Add transformed.Y
                    instances.Add transformed.Width
                    instances.Add transformed.Height
                    instances.Add u0
                    instances.Add v0
                    instances.Add u1
                    instances.Add v1
                    instances.Add color.X
                    instances.Add color.Y
                    instances.Add color.Z
                    instances.Add color.W
                    instances.Add kind
                    instances.Add(radius * transformScale)
                    instances.Add(strokeWidth * transformScale)
                    instances.Add blur
                    instances.Add extra.X
                    instances.Add extra.Y
                    instances.Add extra.Z
                    instances.Add extra.W

    let addInstance
        (matrix: Matrix3x2)
        (rect: Rect)
        (u0: float32)
        (v0: float32)
        (u1: float32)
        (v1: float32)
        (color: Vector4)
        (kind: float32)
        (radius: float32)
        (strokeWidth: float32)
        (blur: float32)
        (group: GpuBindGroup)
        =
        addInstanceExtra matrix rect u0 v0 u1 v1 color kind radius strokeWidth blur Vector4.Zero group

    let addQuad
        (rect: Rect)
        (u0: float32)
        (v0: float32)
        (u1: float32)
        (v1: float32)
        (color: Vector4)
        (kind: float32)
        (radius: float32)
        (strokeWidth: float32)
        (blur: float32)
        =
        addInstance state.Transform rect u0 v0 u1 v1 color kind radius strokeWidth blur defaultQuadGroup

    let addGradientFill (rect: Rect) (radius: float32) (gradient: LinearGradient) =
        let midX = rect.X + rect.Width / 2f
        let midY = rect.Y + rect.Height / 2f

        let start, finish =
            match gradient.Direction with
            | GradientDirection.ToTop -> Vector2(midX, rect.Bottom), Vector2(midX, rect.Y)
            | GradientDirection.ToBottom -> Vector2(midX, rect.Y), Vector2(midX, rect.Bottom)
            | GradientDirection.ToLeft -> Vector2(rect.Right, midY), Vector2(rect.X, midY)
            | GradientDirection.ToRight -> Vector2(rect.X, midY), Vector2(rect.Right, midY)
            | GradientDirection.ToTopLeft -> Vector2(rect.Right, rect.Bottom), Vector2(rect.X, rect.Y)
            | GradientDirection.ToTopRight -> Vector2(rect.X, rect.Bottom), Vector2(rect.Right, rect.Y)
            | GradientDirection.ToBottomLeft -> Vector2(rect.Right, rect.Y), Vector2(rect.X, rect.Bottom)
            | GradientDirection.ToBottomRight -> Vector2(rect.X, rect.Y), Vector2(rect.Right, rect.Bottom)
            | GradientDirection.Angle degrees ->
                let radians = float degrees * Math.PI / 180.0
                let dx = float32 (cos radians)
                let dy = float32 (sin radians)
                let reach = abs dx * rect.Width / 2f + abs dy * rect.Height / 2f
                Vector2(midX - dx * reach, midY - dy * reach), Vector2(midX + dx * reach, midY + dy * reach)

        let stops = gradient.Stops |> Array.sortBy (fun stop -> stop.Offset)
        let direction = finish - start
        let lengthSquared = Vector2.Dot(direction, direction)

        let spans =
            Array.init (max 0 (stops.Length - 1)) id
            |> Array.filter (fun index -> stops[index + 1].Offset - stops[index].Offset > 1e-6f)

        if stops.Length = 0 then
            ()
        elif spans.Length = 0 || lengthSquared <= 1e-8f then
            addQuad rect 0f 0f 0f 0f (colorToVector stops[stops.Length - 1].Color) 0f radius 0f 0f
        else
            let gx = rect.Width * direction.X / lengthSquared
            let gy = rect.Height * direction.Y / lengthSquared
            let offset = Vector2.Dot(Vector2(rect.X, rect.Y) - start, direction) / lengthSquared

            spans
            |> Array.iteri (fun position index ->
                let left = stops[index]
                let right = stops[index + 1]
                let openLow = position = 0
                let openHigh = position = spans.Length - 1

                let kind =
                    match openLow, openHigh with
                    | false, false -> 8f
                    | true, false -> 9f
                    | false, true -> 10f
                    | true, true -> 11f

                addInstanceExtra
                    state.Transform
                    rect
                    gx
                    gy
                    offset
                    left.Offset
                    (colorToVector left.Color)
                    kind
                    radius
                    0f
                    right.Offset
                    (colorToVector right.Color)
                    defaultQuadGroup)

    let appendPathTriangles (positions: (float32 * float32)[]) (color: Vector4) =
        if positions.Length > 0 then
            flushQuads ()
            let first = pathVertices.Count / PathVertexFloats

            for (x, y) in positions do
                let position = Vector2.Transform(Vector2(x, y), state.Transform)
                pathVertices.Add position.X
                pathVertices.Add position.Y
                pathVertices.Add color.X
                pathVertices.Add color.Y
                pathVertices.Add color.Z
                pathVertices.Add color.W

            batchCount <- batchCount + 1

            currentLayerItems()
                .Add(
                    DrawPath
                        { FirstVertex = first
                          VertexCount = positions.Length
                          Scissor = currentScissor ()
                          ClipDepth = state.ClipDepth }
                )

    let addStroke (rect: Rect) (radius: float32) (stroke: StrokeStyle) =
        if stroke.Width > 0f then
            addQuad rect 0f 0f 0f 0f (colorToVector stroke.Color) 5f radius stroke.Width 0f

    let addShape
        (rect: Rect)
        (radius: float32)
        (color: Vector4)
        (kind: float32)
        (strokeWidth: float32)
        (blur: float32)
        =
        addQuad rect 0f 0f 0f 0f color kind radius strokeWidth blur

    let addShadow (rect: Rect) (radius: float32) (shadow: Shadow) =
        if shadow.Color.A > 0uy then
            let shadowRect =
                { X = rect.X + shadow.OffsetX - shadow.Spread
                  Y = rect.Y + shadow.OffsetY - shadow.Spread
                  Width = rect.Width + shadow.Spread * 2f
                  Height = rect.Height + shadow.Spread * 2f }

            if shadowRect.Width > 0f && shadowRect.Height > 0f then
                let blur = max 0f shadow.Blur
                let padding = max 0.5f (blur * 1.5f)

                let paddedRect =
                    { X = shadowRect.X - padding
                      Y = shadowRect.Y - padding
                      Width = shadowRect.Width + padding * 2f
                      Height = shadowRect.Height + padding * 2f }

                let m = state.Transform
                let determinant = abs (m.M11 * m.M22 - m.M12 * m.M21)
                let transformScale = if determinant <= 1e-6f then 1f else sqrt determinant
                let corner = clampRadius shadowRect (radius + max shadow.Spread 0f)

                addInstanceExtra
                    state.Transform
                    paddedRect
                    (shadowRect.Width * 0.5f * transformScale)
                    (shadowRect.Height * 0.5f * transformScale)
                    0f
                    0f
                    (colorToVector shadow.Color)
                    3f
                    corner
                    0f
                    (blur * 0.5f * transformScale)
                    Vector4.Zero
                    defaultQuadGroup

    let trimTransientPool () =
        let mutable total = transientPool.Values |> Seq.sumBy (fun pool -> pool.Count)

        for pool in transientPool.Values do
            while total > MaxTransientTextures && pool.Count > 0 do
                let texture = pool[pool.Count - 1]
                pool.RemoveAt(pool.Count - 1)
                (texture :> IDisposable).Dispose()
                total <- total - 1

    let acquireTransient () =
        let key = struct (width, height, targetFormat)

        let pool =
            match transientPool.TryGetValue key with
            | true, value -> Some value
            | _ -> None

        match pool with
        | Some value when value.Count > 0 ->
            let texture = value[value.Count - 1]
            value.RemoveAt(value.Count - 1)
            transientAcquired <- transientAcquired + 1
            texture
        | _ ->
            let texture =
                device.CreateTexture(
                    TextureSpec.create
                        "ui layer"
                        width
                        height
                        targetFormat
                        (TextureUsage.RenderAttachment
                         ||| TextureUsage.TextureBinding
                         ||| TextureUsage.CopySrc
                         ||| TextureUsage.CopyDst)
                )

            transientAcquired <- transientAcquired + 1
            transientCreated <- transientCreated + 1
            texture

    let releaseTransient (texture: GpuTexture) =
        transientAcquired <- max 0 (transientAcquired - 1)
        let key = struct (texture.Width, texture.Height, texture.Format)

        let pool =
            match transientPool.TryGetValue key with
            | true, value -> value
            | _ ->
                let value = ResizeArray<GpuTexture>()
                transientPool[key] <- value
                value

        pool.Add texture

    let ensureUiTarget () =
        match uiTarget with
        | Some texture when texture.Width = width && texture.Height = height -> texture
        | current ->
            current |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())

            let texture =
                device.CreateTexture(
                    TextureSpec.create
                        "ui target"
                        width
                        height
                        targetFormat
                        (TextureUsage.RenderAttachment
                         ||| TextureUsage.TextureBinding
                         ||| TextureUsage.CopySrc)
                )

            uiTarget <- Some texture
            texture

    let ensureStencilTarget () =
        match stencilTarget with
        | Some texture when texture.Width = width && texture.Height = height -> texture
        | current ->
            current |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())

            let texture =
                device.CreateTexture(
                    TextureSpec.create "ui stencil" width height stencilFormat (TextureUsage.RenderAttachment)
                )

            stencilTarget <- Some texture
            texture

    let mutable atlasClock = 0L

    let tryAllocateAtlas (glyphWidth: int) (glyphHeight: int) : (int * int * int) option =
        atlasClock <- atlasClock + 1L

        if
            glyphWidth <= 0
            || glyphHeight <= 0
            || glyphWidth > AtlasPageSize
            || glyphHeight > AtlasPageSize
        then
            None
        else
            let allocateIn (page: AtlasPage) (index: int) =
                if page.X + glyphWidth + 1 > AtlasPageSize then
                    page.X <- 0
                    page.Y <- page.Y + page.RowHeight + 1
                    page.RowHeight <- 0

                if page.Y + glyphHeight + 1 <= AtlasPageSize then
                    let result = Some(index, page.X, page.Y)
                    page.X <- page.X + glyphWidth + 1
                    page.RowHeight <- max page.RowHeight glyphHeight
                    page.LastUsed <- atlasClock
                    result
                else
                    None

            let mutable result = None
            let mutable index = 0

            while result.IsNone && index < atlasPages.Count do
                result <- allocateIn atlasPages[index] index
                index <- index + 1

            match result with
            | Some _ -> result
            | None ->
                let page =
                    if atlasPages.Count < MaxAtlasPages then
                        let texture =
                            device.CreateTexture(
                                TextureSpec.create
                                    "text atlas page"
                                    AtlasPageSize
                                    AtlasPageSize
                                    TextureFormat.R8Unorm
                                    (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                            )

                        let group = makeQuadBindGroup "text atlas page" texture.View dummyScene.View

                        let page =
                            { Texture = texture
                              BindGroup = group
                              X = 0
                              Y = 0
                              RowHeight = 0
                              LastUsed = 0L
                              Entries = 0 }

                        atlasPages.Add page
                        page
                    else
                        let mutable victimIndex = 0

                        for index in 1 .. atlasPages.Count - 1 do
                            if atlasPages[index].LastUsed < atlasPages[victimIndex].LastUsed then
                                victimIndex <- index

                        let victim = atlasPages[victimIndex]
                        (victim.BindGroup :> IDisposable).Dispose()
                        (victim.Texture :> IDisposable).Dispose()
                        atlasPages.RemoveAt victimIndex

                        let texture =
                            device.CreateTexture(
                                TextureSpec.create
                                    "text atlas page"
                                    AtlasPageSize
                                    AtlasPageSize
                                    TextureFormat.R8Unorm
                                    (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                            )

                        let group = makeQuadBindGroup "text atlas page" texture.View dummyScene.View

                        let page =
                            { Texture = texture
                              BindGroup = group
                              X = 0
                              Y = 0
                              RowHeight = 0
                              LastUsed = 0L
                              Entries = 0 }

                        let kept = ResizeArray<struct (int * int) * AtlasGlyph>()

                        for pair in glyphs do
                            if pair.Value.Page < victimIndex then
                                kept.Add(pair.Key, pair.Value)
                            elif pair.Value.Page > victimIndex then
                                kept.Add(
                                    pair.Key,
                                    { pair.Value with
                                        Page = pair.Value.Page - 1 }
                                )

                        glyphs.Clear()

                        for (key, glyph) in kept do
                            glyphs[key] <- glyph

                        atlasPages.Add page
                        page

                let value = allocateIn page (atlasPages.Count - 1)
                value

    let getGlyph (face: FontFace) (charCode: int) =
        let key = struct (face.Id, charCode)

        match glyphs.TryGetValue key with
        | true, glyph ->
            glyphHits <- glyphHits + 1L

            if glyph.Page >= 0 then
                atlasClock <- atlasClock + 1L
                atlasPages[glyph.Page].LastUsed <- atlasClock

            glyph
        | _ ->
            glyphMisses <- glyphMisses + 1L
            let bitmap = face.LoadGlyph charCode

            if bitmap.Index = 0u || bitmap.Width <= 0 || bitmap.Height <= 0 then
                let glyph =
                    { Page = -1
                      U0 = 0f
                      V0 = 0f
                      U1 = 0f
                      V1 = 0f
                      Width = 0
                      Height = 0
                      BearingX = bitmap.BearingX
                      BearingY = bitmap.BearingY
                      Advance = bitmap.Advance
                      Index = bitmap.Index
                      Empty = true }

                glyphs[key] <- glyph
                glyph
            else
                match tryAllocateAtlas bitmap.Width bitmap.Height with
                | Some(page, x, y) ->
                    atlasPages[page]
                        .Texture.Write(
                            TextureRegion.rect x y bitmap.Width bitmap.Height,
                            bitmap.Width,
                            ReadOnlySpan(bitmap.Pixels)
                        )

                    uploadBytes <- uploadBytes + int64 bitmap.Pixels.Length
                    atlasPages[page].Entries <- atlasPages[page].Entries + 1

                    let glyph =
                        { Page = page
                          U0 = float32 x / float32 AtlasPageSize
                          V0 = float32 y / float32 AtlasPageSize
                          U1 = float32 (x + bitmap.Width) / float32 AtlasPageSize
                          V1 = float32 (y + bitmap.Height) / float32 AtlasPageSize
                          Width = bitmap.Width
                          Height = bitmap.Height
                          BearingX = bitmap.BearingX
                          BearingY = bitmap.BearingY
                          Advance = bitmap.Advance
                          Index = bitmap.Index
                          Empty = false }

                    glyphs[key] <- glyph
                    glyph
                | None ->
                    if not warnedAtlas then
                        warnedAtlas <- true

                        Logger.warn
                            LogArea.Render
                            (obj ())
                            "The WebGPU glyph atlas budget is exhausted; new glyphs are skipped."

                    { Page = -1
                      U0 = 0f
                      V0 = 0f
                      U1 = 0f
                      V1 = 0f
                      Width = 0
                      Height = 0
                      BearingX = bitmap.BearingX
                      BearingY = bitmap.BearingY
                      Advance = bitmap.Advance
                      Index = bitmap.Index
                      Empty = true }
                    |> fun glyph ->
                        glyphs[key] <- glyph
                        glyph

    let layoutRun (face: FontFace) (text: string) =
        let key = struct (face.Id, text)

        match textRuns.TryGetValue key with
        | true, run ->
            textRunHits <- textRunHits + 1L
            run.LastUsed <- frameNumber
            run
        | _ ->
            textRunMisses <- textRunMisses + 1L
            let positions = ResizeArray<float32>()
            let advances = ResizeArray<float32>()
            let mutable pen = 0f
            let mutable previous = 0u

            for rune in text.EnumerateRunes() do
                let glyph = face.LoadGlyph rune.Value

                if previous <> 0u then
                    pen <- pen + face.Kerning(previous, glyph.Index)

                positions.Add pen
                advances.Add glyph.Advance
                pen <- pen + glyph.Advance
                previous <- glyph.Index

            let run =
                { Positions = positions.ToArray()
                  Advances = advances.ToArray()
                  Width = pen
                  Ascent = face.Ascent
                  Descent = face.Descent
                  LastUsed = frameNumber }

            if textRuns.Count >= MaxTextRuns then
                let mutable oldestKey = struct (0, "")
                let mutable oldest = Int64.MaxValue

                for pair in textRuns do
                    if pair.Value.LastUsed < oldest then
                        oldest <- pair.Value.LastUsed
                        oldestKey <- pair.Key

                textRuns.Remove oldestKey |> ignore

            textRuns[key] <- run
            run

    let ensureInstanceBuffer (requiredBytes: int) =
        match instanceBuffer with
        | Some buffer when instanceBufferBytes >= requiredBytes -> buffer
        | _ ->
            instanceBuffer |> Option.iter (fun buffer -> (buffer :> IDisposable).Dispose())
            let mutable capacity = max 1_048_576 instanceBufferBytes

            while capacity < requiredBytes do
                capacity <- capacity * 2

            let buffer =
                device.CreateBuffer("ui instances", BufferUsage.Vertex ||| BufferUsage.CopyDst, uint64 capacity)

            instanceBuffer <- Some buffer
            instanceBufferBytes <- capacity
            buffer

    let ensurePathBuffer (requiredBytes: int) =
        match pathVertexBuffer with
        | Some buffer when pathVertexBufferBytes >= requiredBytes -> buffer
        | _ ->
            pathVertexBuffer
            |> Option.iter (fun buffer -> (buffer :> IDisposable).Dispose())

            let mutable capacity = max 262_144 pathVertexBufferBytes

            while capacity < requiredBytes do
                capacity <- capacity * 2

            let buffer =
                device.CreateBuffer("ui path vertices", BufferUsage.Vertex ||| BufferUsage.CopyDst, uint64 capacity)

            pathVertexBuffer <- Some buffer
            pathVertexBufferBytes <- capacity
            buffer

    let evictOldestImage () =
        let mutable candidate: (ImageData * ImageEntry) option = None

        for pair in imageEntries do
            if pair.Value.LastUsed < frameNumber then
                match candidate with
                | None -> candidate <- Some(pair.Key, pair.Value)
                | Some(_, current) when pair.Value.LastUsed < current.LastUsed ->
                    candidate <- Some(pair.Key, pair.Value)
                | _ -> ()

        match candidate with
        | Some(key, entry) ->
            imageEntries.Remove key |> ignore
            gpuImageBytes <- gpuImageBytes - entry.Bytes
            imageEvictions <- imageEvictions + 1L
            (entry.BindGroup :> IDisposable).Dispose()
            (entry.Texture :> IDisposable).Dispose()
            true
        | None -> false

    let trimImageCache () =
        while gpuImageBytes > gpuImageBudget && evictOldestImage () do
            ()

    let tryImageEntry (image: ImageData) =
        if
            image.Width <= 0
            || image.Height <= 0
            || isNull image.Pixels
            || int64 image.Pixels.Length <> int64 image.Width * int64 image.Height * 4L
        then
            None
        else
            match imageEntries.TryGetValue image with
            | true, entry ->
                imageHits <- imageHits + 1L
                entry.LastUsed <- frameNumber
                Some entry
            | _ ->
                imageMisses <- imageMisses + 1L
                let levels = ImageLevels.build image
                let bytes = levels |> Array.sumBy (fun level -> level.Pixels.LongLength)

                while gpuImageBytes + bytes > gpuImageBudget && evictOldestImage () do
                    ()

                let texture =
                    device.CreateTexture(
                        TextureSpec.create
                            "ui image"
                            image.Width
                            image.Height
                            TextureFormat.Rgba8Unorm
                            (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                        |> TextureSpec.withMips levels.Length
                    )

                try
                    levels
                    |> Array.iteri (fun index level ->
                        texture.Write(
                            { TextureRegion.rect 0 0 level.Width level.Height with
                                MipLevel = index },
                            level.Width * 4,
                            ReadOnlySpan level.Pixels
                        ))

                    uploadBytes <- uploadBytes + bytes
                    let group = makeQuadBindGroup "ui image" texture.View dummyScene.View

                    let entry =
                        { Texture = texture
                          BindGroup = group
                          Bytes = bytes
                          LastUsed = frameNumber }

                    imageEntries[image] <- entry
                    gpuImageBytes <- gpuImageBytes + bytes
                    Some entry
                with _ ->
                    (texture :> IDisposable).Dispose()
                    reraise ()

    let stencilReference (depth: int) =
        if depth <= 0 then 0u
        elif depth >= 8 then 0xFFu
        else (1u <<< depth) - 1u

    let drawQuadsInPass (pass: nativeptr<RenderPassEncoder>) (buffer: GpuBuffer) (batches: QuadBatch list) =
        setPipeline pass quadPipeline
        device.Api.RenderPassEncoderSetVertexBuffer(pass, 0u, buffer.Handle, 0UL, uint64 instanceBufferBytes)

        for batch in batches do
            let scissor = batch.Scissor

            if scissor.Width > 0 && scissor.Height > 0 then
                device.Api.RenderPassEncoderSetStencilReference(pass, stencilReference batch.ClipDepth)
                let groupAddress = NativePtr.toNativeInt batch.Group.Handle

                if groupAddress <> lastBindGroup then
                    device.Api.RenderPassEncoderSetBindGroup(
                        pass,
                        0u,
                        batch.Group.Handle,
                        0un,
                        NativePtr.nullPtr<uint32>
                    )

                    lastBindGroup <- groupAddress
                    bindGroupSwitches <- bindGroupSwitches + 1

                device.Api.RenderPassEncoderSetScissorRect(
                    pass,
                    uint32 scissor.MinX,
                    uint32 scissor.MinY,
                    uint32 scissor.Width,
                    uint32 scissor.Height
                )

                device.Api.RenderPassEncoderDraw(pass, 6u, uint32 batch.InstanceCount, 0u, uint32 batch.FirstInstance)
                drawCalls <- drawCalls + 1
                instanceCount <- instanceCount + batch.InstanceCount

    let drawPathsInPass (pass: nativeptr<RenderPassEncoder>) (buffer: GpuBuffer) (batches: PathBatch list) =
        setPipeline pass pathPipeline
        device.Api.RenderPassEncoderSetBindGroup(pass, 0u, pathBindGroup.Handle, 0un, NativePtr.nullPtr<uint32>)
        lastBindGroup <- NativePtr.toNativeInt pathBindGroup.Handle
        bindGroupSwitches <- bindGroupSwitches + 1
        device.Api.RenderPassEncoderSetVertexBuffer(pass, 0u, buffer.Handle, 0UL, uint64 pathVertexBufferBytes)

        for batch in batches do
            let scissor = batch.Scissor

            if scissor.Width > 0 && scissor.Height > 0 then
                device.Api.RenderPassEncoderSetStencilReference(pass, stencilReference batch.ClipDepth)

                device.Api.RenderPassEncoderSetScissorRect(
                    pass,
                    uint32 scissor.MinX,
                    uint32 scissor.MinY,
                    uint32 scissor.Width,
                    uint32 scissor.Height
                )

                device.Api.RenderPassEncoderDraw(pass, uint32 batch.VertexCount, 1u, uint32 batch.FirstVertex, 0u)
                drawCalls <- drawCalls + 1
                pathVertexCount <- pathVertexCount + batch.VertexCount

    let beginPass (view: nativeptr<TextureView>) (clear: bool) (clearColor: Vector4) (stencil: bool) =
        let mutable attachment = RenderPassColorAttachment()
        attachment.View <- view
        attachment.LoadOp <- (if clear then LoadOp.Clear else LoadOp.Load)
        attachment.StoreOp <- StoreOp.Store

        let mutable color = Silk.NET.WebGPU.Color()
        color.R <- float clearColor.X
        color.G <- float clearColor.Y
        color.B <- float clearColor.Z
        color.A <- float clearColor.W
        attachment.ClearValue <- color

        let mutable depthStencilAttachment = RenderPassDepthStencilAttachment()

        if stencil then
            let target = ensureStencilTarget ()
            depthStencilAttachment.View <- target.View
            depthStencilAttachment.DepthLoadOp <- LoadOp.Clear
            depthStencilAttachment.DepthStoreOp <- StoreOp.Discard
            depthStencilAttachment.DepthClearValue <- 1f
            depthStencilAttachment.DepthReadOnly <- Silk.NET.Core.Bool32(0u)
            depthStencilAttachment.StencilLoadOp <- LoadOp.Clear
            depthStencilAttachment.StencilStoreOp <- StoreOp.Discard
            depthStencilAttachment.StencilClearValue <- 0u
            depthStencilAttachment.StencilReadOnly <- Silk.NET.Core.Bool32(0u)

        let mutable descriptor = RenderPassDescriptor()
        descriptor.ColorAttachmentCount <- 1un
        descriptor.ColorAttachments <- &&attachment

        descriptor.DepthStencilAttachment <-
            if stencil then
                &&depthStencilAttachment
            else
                NativePtr.nullPtr<RenderPassDepthStencilAttachment>

        let pass = device.Api.CommandEncoderBeginRenderPass(frameEncoder, &descriptor)
        Native.checkPointer "render pass" pass
        passCount <- passCount + 1
        lastPipeline <- 0n
        lastBindGroup <- 0n
        pass

    let endPass (pass: nativeptr<RenderPassEncoder>) =
        device.Api.RenderPassEncoderEnd pass
        device.Api.RenderPassEncoderRelease pass

    let drawClipInPass (pass: nativeptr<RenderPassEncoder>) (buffer: GpuBuffer) (batch: PathBatch) (level: int) =
        if batch.VertexCount > 0 && batch.Scissor.Width > 0 && batch.Scissor.Height > 0 then
            setPipeline pass (clipPipeline level)
            device.Api.RenderPassEncoderSetBindGroup(pass, 0u, pathBindGroup.Handle, 0un, NativePtr.nullPtr<uint32>)
            lastBindGroup <- NativePtr.toNativeInt pathBindGroup.Handle
            bindGroupSwitches <- bindGroupSwitches + 1
            device.Api.RenderPassEncoderSetVertexBuffer(pass, 0u, buffer.Handle, 0UL, uint64 pathVertexBufferBytes)
            device.Api.RenderPassEncoderSetStencilReference(pass, uint32 (1 <<< level))

            device.Api.RenderPassEncoderSetScissorRect(
                pass,
                uint32 batch.Scissor.MinX,
                uint32 batch.Scissor.MinY,
                uint32 batch.Scissor.Width,
                uint32 batch.Scissor.Height
            )

            device.Api.RenderPassEncoderDraw(pass, uint32 batch.VertexCount, 1u, uint32 batch.FirstVertex, 0u)
            drawCalls <- drawCalls + 1

    let compositeTextureWithScissor
        (source: GpuTexture)
        (targetView: nativeptr<TextureView>)
        (clear: bool)
        (clearColor: Vector4)
        (scissor: Scissor)
        (opacity: float32)
        (mode: BlendMode)
        (replace: bool)
        (stencilDepth: int)
        (activeClips: PathBatch option[])
        (stencil: bool)
        =
        let data = [| opacity; 0f; 0f; 0f; 0f; 0f; 0f; 0f |]
        let buffer = makePassBuffer data
        let group = makeCompositeGroup "ui composite" buffer source.View

        try
            let pass = beginPass targetView clear clearColor stencil

            try
                if stencil then
                    match pathVertexBuffer with
                    | Some vertexBuffer ->
                        for level in 0 .. stencilDepth - 1 do
                            activeClips[level]
                            |> Option.iter (fun batch -> drawClipInPass pass vertexBuffer batch level)
                    | None -> ()

                    device.Api.RenderPassEncoderSetStencilReference(pass, stencilReference stencilDepth)

                let pipeline = getCompositePipeline mode replace stencil
                setPipeline pass pipeline
                device.Api.RenderPassEncoderSetBindGroup(pass, 0u, group.Handle, 0un, NativePtr.nullPtr<uint32>)

                device.Api.RenderPassEncoderSetScissorRect(
                    pass,
                    uint32 scissor.MinX,
                    uint32 scissor.MinY,
                    uint32 (max 1 scissor.Width),
                    uint32 (max 1 scissor.Height)
                )

                device.Api.RenderPassEncoderDraw(pass, 3u, 1u, 0u, 0u)
                drawCalls <- drawCalls + 1
            finally
                endPass pass
        finally
            (group :> IDisposable).Dispose()

    let sceneParams =
        device.CreateBuffer("ui scene params", BufferUsage.Uniform ||| BufferUsage.CopyDst, 32UL)

    let uiParams =
        device.CreateBuffer("ui surface params", BufferUsage.Uniform ||| BufferUsage.CopyDst, 32UL)

    do uiParams.Write(ReadOnlySpan([| 1f; 0f; 0f; 0f; 0f; 0f; 0f; 0f |]))
    let sceneParamsData = [| 1f; 0f; 0f; 0f; 0f; 0f; 0f; 0f |]
    do sceneParams.Write(ReadOnlySpan sceneParamsData)

    let sourceGroup cached label buffer (view: nativeptr<TextureView>) =
        let address = NativePtr.toNativeInt view

        match cached with
        | Some(cachedAddress, group) when cachedAddress = address -> cached, group
        | _ ->
            cached
            |> Option.iter (fun (_, group: GpuBindGroup) -> (group :> IDisposable).Dispose())

            let group = makeCompositeGroup label buffer view
            Some(address, group), group

    /// The groups are cached by view address, which a new texture may reuse, so every painted
    /// frame starts without them.
    let releaseSources () =
        sceneSource |> Option.iter (fun (_, group) -> (group :> IDisposable).Dispose())
        uiSource |> Option.iter (fun (_, group) -> (group :> IDisposable).Dispose())
        sceneSource <- None
        uiSource <- None

    /// Draws the scene and the retained UI over it in one pass on the surface.
    let compose (targetView: nativeptr<TextureView>) (scene: nativeptr<TextureView>) (ui: GpuTexture) =
        let conversion =
            match sceneIsSrgb, targetIsSrgb with
            | true, false -> 2f
            | false, true -> 1f
            | _ -> 0f

        if sceneParamsData[1] <> conversion then
            sceneParamsData[1] <- conversion
            sceneParams.Write(ReadOnlySpan sceneParamsData)

        let nextScene, sceneGroup =
            sourceGroup sceneSource "ui scene source" sceneParams scene

        sceneSource <- nextScene
        let nextUi, uiGroup = sourceGroup uiSource "ui surface source" uiParams ui.View
        uiSource <- nextUi
        let pass = beginPass targetView true clearColor false

        try
            let draw (pipeline: GpuRenderPipeline) (group: GpuBindGroup) =
                setPipeline pass pipeline
                device.Api.RenderPassEncoderSetBindGroup(pass, 0u, group.Handle, 0un, NativePtr.nullPtr<uint32>)
                device.Api.RenderPassEncoderDraw(pass, 3u, 1u, 0u, 0u)
                drawCalls <- drawCalls + 1

            draw (getCompositePipeline Normal true false) sceneGroup
            draw (getCompositePipeline Normal false false) uiGroup
        finally
            endPass pass

    let compositeTexture
        (source: GpuTexture)
        (targetView: nativeptr<TextureView>)
        (clear: bool)
        (clearColor: Vector4)
        (clip: Rect option)
        (opacity: float32)
        (mode: BlendMode)
        (replace: bool)
        (stencilDepth: int)
        (activeClips: PathBatch option[])
        =
        compositeTextureWithScissor
            source
            targetView
            clear
            clearColor
            (scissorFor clip)
            opacity
            mode
            replace
            stencilDepth
            activeClips
            true

    let noClips: PathBatch option[] = Array.create 8 None

    let recordBlur (source: GpuTexture) (destination: GpuTexture) (directionX: float32) (directionY: float32) =
        let data =
            [| 1f / float32 source.Width
               1f / float32 source.Height
               directionX
               directionY
               0f
               0f
               0f
               0f |]

        let buffer = makePassBuffer data
        let group = makeBlurGroup buffer source.View

        try
            let pass = beginPass destination.View true Vector4.Zero false

            try
                setPipeline pass blurPipeline
                device.Api.RenderPassEncoderSetBindGroup(pass, 0u, group.Handle, 0un, NativePtr.nullPtr<uint32>)
                device.Api.RenderPassEncoderSetScissorRect(pass, 0u, 0u, uint32 width, uint32 height)
                device.Api.RenderPassEncoderDraw(pass, 3u, 1u, 0u, 0u)
                drawCalls <- drawCalls + 1
            finally
                endPass pass
        finally
            (group :> IDisposable).Dispose()

    let blurTexture (source: GpuTexture) (radius: float32) : GpuTexture =
        if radius <= 0f then
            source
        else
            let horizontal = acquireTransient ()
            let vertical = acquireTransient ()
            recordBlur source horizontal 1f 0f
            recordBlur horizontal vertical 0f 1f
            releaseTransient horizontal
            vertical

    let copyTexture (source: GpuTexture) (destination: GpuTexture) =
        let mutable sourceImage = ImageCopyTexture()
        sourceImage.Texture <- source.Handle
        sourceImage.MipLevel <- 0u
        sourceImage.Origin <- Origin3D()
        sourceImage.Aspect <- TextureAspect.All

        let mutable destinationImage = ImageCopyTexture()
        destinationImage.Texture <- destination.Handle
        destinationImage.MipLevel <- 0u
        destinationImage.Origin <- Origin3D()
        destinationImage.Aspect <- TextureAspect.All

        let mutable extent = Extent3D()
        extent.Width <- uint32 width
        extent.Height <- uint32 height
        extent.DepthOrArrayLayers <- 1u

        device.Api.CommandEncoderCopyTextureToTexture(frameEncoder, &sourceImage, &destinationImage, &extent)

    let rec renderLayer (layerId: int) (inherited: PathBatch option[]) (target: GpuTexture option) : GpuTexture =
        let layer = layers[layerId]

        let target =
            match target with
            | Some value -> value
            | None -> acquireTransient ()

        let mutable pass = None
        let mutable clear = true
        let mutable preparedDepth = 0
        let activeClips: PathBatch option[] = Array.copy inherited

        let layerClearColor =
            if layer.Options.IsNone && not retained then
                clearColor
            else
                Vector4.Zero

        let quadBatches = ResizeArray<QuadBatch>()
        let pathBatches = ResizeArray<PathBatch>()

        let flushBatches () =
            if quadBatches.Count > 0 || pathBatches.Count > 0 then
                match pass with
                | Some currentPass ->
                    if quadBatches.Count > 0 then
                        match instanceBuffer with
                        | Some buffer -> drawQuadsInPass currentPass buffer (List.ofSeq quadBatches)
                        | None -> ()

                    if pathBatches.Count > 0 then
                        match pathVertexBuffer with
                        | Some buffer -> drawPathsInPass currentPass buffer (List.ofSeq pathBatches)
                        | None -> ()
                | None -> ()

                quadBatches.Clear()
                pathBatches.Clear()

        let startPass (depth: int) =
            match pass with
            | Some value ->
                flushBatches ()
                endPass value
            | None -> ()

            let value = beginPass target.View clear layerClearColor true
            pass <- Some value
            clear <- false
            preparedDepth <- depth

            match pathVertexBuffer with
            | Some buffer ->
                for level in 0 .. depth - 1 do
                    activeClips[level]
                    |> Option.iter (fun batch -> drawClipInPass value buffer batch level)
            | None -> ()

            value

        let ensurePass (depth: int) =
            match pass with
            | Some value when preparedDepth = depth -> value
            | _ -> startPass depth

        let ensureDepth (depth: int) =
            if pass.IsSome && preparedDepth <> depth then
                flushBatches ()

            ensurePass depth |> ignore

        let finishPass () =
            flushBatches ()

            match pass with
            | Some value ->
                endPass value
                pass <- None
            | None -> ()

        if layer.Items.Count = 0 then
            startPass 0 |> ignore

        for item in layer.Items do
            match item with
            | DrawQuads batch ->
                ensureDepth batch.ClipDepth

                // Quads and paths go to separate draws; flushing on every switch keeps paint
                // order, so a quad painted after a path lands on top of it.
                if pathBatches.Count > 0 then
                    flushBatches ()

                quadBatches.Add batch

                if quadBatches.Count >= 64 then
                    flushBatches ()
            | DrawPath batch ->
                ensureDepth batch.ClipDepth

                if quadBatches.Count > 0 then
                    flushBatches ()

                pathBatches.Add batch

                if pathBatches.Count >= 64 then
                    flushBatches ()
            | ClipPush(batch, level) ->
                flushBatches ()
                finishPass ()
                activeClips[level] <- Some batch
            | ChildLayer(childId, childDepth, childClips) ->
                flushBatches ()
                finishPass ()
                let options = layers[childId].Options |> Option.defaultValue LayerOptions.Default
                let child = renderLayer childId childClips None

                let mutable compositeSource = child
                let mutable blurred: GpuTexture option = None

                if options.BlurRadius > 0f then
                    let value = blurTexture child options.BlurRadius
                    compositeSource <- value

                    blurred <-
                        if obj.ReferenceEquals(value, child) then
                            None
                        else
                            Some value

                if options.BackdropBlur > 0f then
                    let backdrop = acquireTransient ()
                    let blurredBackdrop = acquireTransient ()
                    copyTexture target backdrop
                    recordBlur backdrop blurredBackdrop 1f 0f
                    recordBlur blurredBackdrop backdrop 0f 1f

                    compositeTexture
                        backdrop
                        target.View
                        false
                        Vector4.Zero
                        options.Clip
                        1f
                        options.BlendMode
                        true
                        childDepth
                        childClips

                    releaseTransient backdrop
                    releaseTransient blurredBackdrop

                compositeTexture
                    compositeSource
                    target.View
                    false
                    Vector4.Zero
                    options.Clip
                    (max 0f (min 1f options.Opacity))
                    options.BlendMode
                    false
                    childDepth
                    childClips

                blurred |> Option.iter releaseTransient

                if not (obj.ReferenceEquals(child, target)) then
                    releaseTransient child

        finishPass ()
        target

    member _.TargetFormat = targetFormat

    member _.Supersample
        with get () = supersample
        and set value = supersample <- max 1f (min 2f value)

    member val PresentMode: string option = None with get, set

    member this.Stats: RenderStats =
        let images = imageEntries.Values |> Seq.sumBy (fun entry -> entry.Bytes)

        { RenderStats.Empty with
            FrameNumber = frameNumber
            CpuFrameMilliseconds =
                if frameStart = 0L then
                    0.0
                else
                    float (Stopwatch.GetTimestamp() - frameStart) * 1000.0
                    / float Stopwatch.Frequency
            SurfaceWidth = width
            SurfaceHeight = height
            Scale = scale
            TargetFormat = string targetFormat
            PresentMode = this.PresentMode
            DrawCalls = drawCalls
            Instances = instanceCount
            Vertices = instanceCount * 6 + pathVertexCount
            Batches = batchCount
            PipelineSwitches = pipelineSwitches
            BindGroupSwitches = bindGroupSwitches
            UploadBytes = uploadBytes
            TransientTextures = transientAcquired + transientPool.Values.Count
            Passes = passCount
            GlyphAtlasPages = atlasPages.Count
            GlyphEntries = glyphs.Count
            GlyphCacheHits = glyphHits
            GlyphCacheMisses = glyphMisses
            TextRunCacheHits = textRunHits
            TextRunCacheMisses = textRunMisses
            MissingGlyphs = missingGlyphs
            ImageCacheEntries = imageEntries.Count
            ImageCacheBytes = images
            ImageCacheHits = imageHits
            ImageCacheMisses = imageMisses
            ImageCacheEvictions = imageEvictions
            ResourceCount = device.ResourceCount
            EstimatedGpuBytes = device.EstimatedGpuBytes }

    /// Whether the scene texture passed to BeginFrame has an sRGB format, so its
    /// samples are already linear. The presenter sets it from the scene's format.
    member _.SceneIsSrgb
        with get () = sceneIsSrgb
        and set value = sceneIsSrgb <- value

    /// Background color cleared before drawing the root layer and before compositing onto the target.
    /// Defaults to opaque black (0, 0, 0, 1); set to Vector4.Zero for transparent overlays.
    member _.ClearColor
        with get () = clearColor
        and set value = clearColor <- value

    member _.SetSceneViewportTexture(key: string, texture: GpuTexture option) =
        match texture with
        | Some tex ->
            let viewAddr = NativePtr.toNativeInt tex.View

            match viewportTextures.TryGetValue key with
            | true, struct (cachedAddr, _, _, _) when cachedAddr = viewAddr -> ()
            | true, struct (_, existingGroup, _, _) ->
                (existingGroup :> IDisposable).Dispose()
                let group = makeQuadBindGroup ("scene:" + key) tex.View dummyScene.View
                viewportTextures[key] <- struct (viewAddr, group, tex.Width, tex.Height)
            | false, _ ->
                let group = makeQuadBindGroup ("scene:" + key) tex.View dummyScene.View
                viewportTextures[key] <- struct (viewAddr, group, tex.Width, tex.Height)
        | None ->
            match viewportTextures.TryGetValue key with
            | true, struct (_, existingGroup, _, _) ->
                (existingGroup :> IDisposable).Dispose()
                viewportTextures.Remove key |> ignore
            | false, _ -> ()

    member _.BeginFrame(scaleFactor: float32, pixelWidth: int, pixelHeight: int, scene: nativeptr<TextureView>) =
        let factor = max 1f supersample
        surfaceWidth <- max 1 pixelWidth
        surfaceHeight <- max 1 pixelHeight
        width <- max 1 (int (MathF.Round(float32 surfaceWidth * factor)))
        height <- max 1 (int (MathF.Round(float32 surfaceHeight * factor)))
        scale <- (if scaleFactor > 0f then scaleFactor else 1f) * factor
        sceneView <- scene
        frameNumber <- frameNumber + 1L
        frameStart <- Stopwatch.GetTimestamp()
        instances.Clear()
        pathVertices.Clear()
        layers.Clear()
        states.Clear()
        atlasPages |> Seq.iter (fun page -> page.LastUsed <- frameNumber)
        activeQuad <- None
        currentLayer <- 0
        instanceCount <- 0
        pathVertexCount <- 0
        drawCalls <- 0
        batchCount <- 0
        pipelineSwitches <- 0
        bindGroupSwitches <- 0
        uploadBytes <- 0L
        passCount <- 0
        transientCreated <- 0
        sceneIsFirstItem <- false
        layerReadsBackdrop <- false
        retained <- false
        releaseSources ()

        layers.Add(
            { Items = ResizeArray<LayerItem>()
              Options = None
              Parent = None
              Clip = None }
        )

        baseState <-
            { Transform = Matrix3x2.Identity
              Clip =
                Some
                    { X = 0f
                      Y = 0f
                      Width = float32 width / scale
                      Height = float32 height / scale }
              ClipDepth = 0
              Clips = Array.create 8 None }

        state <- baseState
        states.Add baseState

        fullScissor <-
            { MinX = 0
              MinY = 0
              MaxX = width
              MaxY = height }

        sceneGroup |> Option.iter (fun group -> (group :> IDisposable).Dispose())

        sceneGroup <-
            if NativePtr.toNativeInt scene = 0n then
                None
            else
                Some(makeQuadBindGroup "ui scene" dummyAtlas.View scene)

        boundSceneAddress <- NativePtr.toNativeInt scene

        for buffer in deferredBuffers do
            (buffer :> IDisposable).Dispose()

        deferredBuffers.Clear()
        trimTransientPool ()
        trimImageCache ()

    /// Records the UI display list into the target view. Scene rendering must already
    /// have been recorded into the same encoder and frame.
    member _.Finish(encoder: GpuEncoder, targetView: nativeptr<TextureView>) =
        flushQuads ()
        frameEncoder <- encoder.Handle

        if instances.Count > 0 then
            let requiredBytes = instances.Count * sizeof<float32>
            let buffer = ensureInstanceBuffer requiredBytes
            buffer.Write(Span<float32>.op_Implicit (CollectionsMarshal.AsSpan instances): ReadOnlySpan<float32>)
            uploadBytes <- uploadBytes + int64 requiredBytes

        if pathVertices.Count > 0 then
            let requiredBytes = pathVertices.Count * sizeof<float32>
            let buffer = ensurePathBuffer requiredBytes
            buffer.Write(Span<float32>.op_Implicit (CollectionsMarshal.AsSpan pathVertices): ReadOnlySpan<float32>)
            uploadBytes <- uploadBytes + int64 requiredBytes

        uniformData[0] <- float32 width
        uniformData[1] <- float32 height
        uniformData[2] <- scale
        uniformData[3] <- (if targetIsSrgb then 1f else 0f)
        uniformData[4] <- (if sceneIsSrgb then 1f else 0f)
        globalsBuffer.Write(ReadOnlySpan(uniformData))

        if sceneIsFirstItem && not layerReadsBackdrop then
            layers[0].Items.RemoveAt 0
            sceneIsFirstItem <- false
            retained <- true

        let target = ensureUiTarget ()
        let baseLayer = renderLayer 0 noClips (Some target)

        if retained then
            compose targetView sceneView baseLayer
        else
            // The base layer is rendered into the (possibly supersampled) UI target; the
            // final composite downsamples it into the surface with a surface-sized scissor.
            compositeTextureWithScissor
                baseLayer
                targetView
                true
                clearColor
                { MinX = 0
                  MinY = 0
                  MaxX = max 1 surfaceWidth
                  MaxY = max 1 surfaceHeight }
                1f
                Normal
                false
                0
                noClips
                false

        // Release transients acquired by this frame but keep the pool bounded.
        trimTransientPool ()

    /// True when the last `Finish` left a UI that can be composed over a newer scene: it was
    /// painted over a scene and no layer blended with it.
    member _.CanCompose = retained && uiTarget.IsSome

    /// Composes `scene` and the UI of the last `Finish` into the target, without painting it again.
    member _.Compose(encoder: GpuEncoder, targetView: nativeptr<TextureView>, scene: nativeptr<TextureView>) =
        match uiTarget with
        | Some ui when retained ->
            frameEncoder <- encoder.Handle
            compose targetView scene ui
        | _ -> invalidOp "There is no retained UI to compose; check CanCompose first."

    member private _.DrawPathWith
        (path: Path, fill: FillStyle option, stroke: StrokeStyle option, options: PathStrokeOptions)
        =
        let emit (mesh: PathMesh) (color: Vector4) =
            if not mesh.IsEmpty then
                flushQuads ()
                let first = pathVertices.Count / PathVertexFloats

                for index in mesh.Indices do
                    let vertex = mesh.Vertices[index]
                    let position = Vector2.Transform(Vector2(vertex.Px, vertex.Py), state.Transform)
                    pathVertices.Add position.X
                    pathVertices.Add position.Y
                    pathVertices.Add color.X
                    pathVertices.Add color.Y
                    pathVertices.Add color.Z
                    pathVertices.Add color.W

                batchCount <- batchCount + 1

                currentLayerItems()
                    .Add(
                        DrawPath
                            { FirstVertex = first
                              VertexCount = mesh.Indices.Length
                              Scissor = currentScissor ()
                              ClipDepth = state.ClipDepth }
                    )

        fill
        |> Option.iter (fun style ->
            let mesh = pathCache.GetOrAdd(path, true, 0f, options, scale, 0.35f)
            emit mesh (colorToVector style.Color))

        stroke
        |> Option.iter (fun style ->
            if style.Width > 0f then
                let mesh = pathCache.GetOrAdd(path, false, style.Width, options, scale, 0.35f)
                emit mesh (colorToVector style.Color))

    member private _.PushClipPathWith(path: Path) =
        let level = state.ClipDepth

        if level >= 8 then
            // The stencil has one bit per nesting level; deeper clips fall back to bounds.
            let bounds = transformRect state.Transform path.Bounds

            let clip =
                match state.Clip with
                | Some current -> intersect current bounds
                | None -> Some bounds

            states.Add state
            state <- { state with Clip = clip }
        else
            let mesh =
                pathCache.GetOrAdd(path, true, 0f, PathStrokeOptions.Default, scale, 0.35f)

            if mesh.IsEmpty then
                states.Add state

                state <-
                    { state with
                        Clip =
                            Some
                                { X = 0f
                                  Y = 0f
                                  Width = 0f
                                  Height = 0f } }
            else
                flushQuads ()
                let first = pathVertices.Count / PathVertexFloats

                for index in mesh.Indices do
                    let vertex = mesh.Vertices[index]
                    let position = Vector2.Transform(Vector2(vertex.Px, vertex.Py), state.Transform)
                    pathVertices.Add position.X
                    pathVertices.Add position.Y
                    pathVertices.Add 1f
                    pathVertices.Add 1f
                    pathVertices.Add 1f
                    pathVertices.Add 1f

                batchCount <- batchCount + 1

                let batch =
                    { FirstVertex = first
                      VertexCount = mesh.Indices.Length
                      Scissor = currentScissor ()
                      ClipDepth = level }

                currentLayerItems().Add(ClipPush(batch, level))

                let clips = Array.copy state.Clips
                clips[level] <- Some batch
                states.Add state

                state <-
                    { state with
                        ClipDepth = level + 1
                        Clips = clips }

    member private _.DrawPathGradientWith(path: Path, gradient: LinearGradient) =
        let mesh =
            pathCache.GetOrAdd(path, true, 0f, PathStrokeOptions.Default, scale, 0.35f)

        if not mesh.IsEmpty then
            // Shaded in path space, so the gradient follows the shape under any transform.
            let shaded = PathGradient.shade mesh path.Bounds gradient

            if shaded.Length > 0 then
                flushQuads ()
                let first = pathVertices.Count / PathVertexFloats

                for struct (point, color) in shaded do
                    let position = Vector2.Transform(point, state.Transform)
                    pathVertices.Add position.X
                    pathVertices.Add position.Y
                    pathVertices.Add color.X
                    pathVertices.Add color.Y
                    pathVertices.Add color.Z
                    pathVertices.Add color.W

                batchCount <- batchCount + 1

                currentLayerItems()
                    .Add(
                        DrawPath
                            { FirstVertex = first
                              VertexCount = shaded.Length
                              Scissor = currentScissor ()
                              ClipDepth = state.ClipDepth }
                    )

    interface IGradientPathCanvas with
        member this.DrawPathGradient(path, gradient, stroke) =
            this.DrawPathGradientWith(path, gradient)

            stroke
            |> Option.iter (fun style -> this.DrawPathWith(path, None, Some style, PathStrokeOptions.Default))

    interface IPathClipCanvas with
        member this.PushClipPath(path) = this.PushClipPathWith(path)

    interface IStyledPathCanvas with
        member this.DrawPathStroked(path, fill, stroke, options) =
            this.DrawPathWith(path, fill, Some stroke, options)

    interface IRenderStatsSource with
        member this.Stats = this.Stats

    interface ICanvas with
        member this.Clear(color) =
            let logicalWidth = float32 width / scale
            let logicalHeight = float32 height / scale
            let group = sceneGroup |> Option.defaultValue defaultQuadGroup

            if NativePtr.toNativeInt sceneView <> 0n then
                let isFirst = currentLayer = 0 && layers[0].Items.Count = 0 && instances.Count = 0

                addInstance
                    Matrix3x2.Identity
                    { X = 0f
                      Y = 0f
                      Width = logicalWidth
                      Height = logicalHeight }
                    0f
                    0f
                    1f
                    1f
                    Vector4.One
                    4f
                    0f
                    0f
                    0f
                    group

                if isFirst then
                    flushQuads ()
                    sceneIsFirstItem <- true
            else
                addQuad
                    { X = 0f
                      Y = 0f
                      Width = logicalWidth
                      Height = logicalHeight }
                    0f
                    0f
                    0f
                    0f
                    (colorToVector color)
                    7f
                    0f
                    0f
                    0f

        member _.DrawRect(rect, fill, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                fill
                |> Option.iter (fun style -> addShape rect 0f (colorToVector style.Color) 0f 0f 0f)

                stroke |> Option.iter (fun style -> addStroke rect 0f style)

        member _.DrawRoundedRect(rect, radius, fill, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                let radius = clampRadius rect radius

                fill
                |> Option.iter (fun style -> addShape rect radius (colorToVector style.Color) 0f 0f 0f)

                stroke |> Option.iter (fun style -> addStroke rect radius style)

        member _.DrawLine(start, finish, stroke) =
            if stroke.Width > 0f then
                let dx = finish.X - start.X
                let dy = finish.Y - start.Y
                let length = sqrt (dx * dx + dy * dy)

                if length > 1e-5f then
                    let half = stroke.Width / 2f
                    let nx = -dy / length * half
                    let ny = dx / length * half

                    let p0 = (start.X + nx, start.Y + ny)
                    let p1 = (finish.X + nx, finish.Y + ny)
                    let p2 = (finish.X - nx, finish.Y - ny)
                    let p3 = (start.X - nx, start.Y - ny)

                    appendPathTriangles [| p0; p1; p2; p0; p2; p3 |] (colorToVector stroke.Color)

        member _.DrawText(text, position, style) =
            if not (String.IsNullOrEmpty text) then
                let face = fonts.GetFace(style, scale)
                let color = colorToVector style.Color
                let run = layoutRun face text

                let pixelAligned =
                    state.Transform.M11 = 1f
                    && state.Transform.M12 = 0f
                    && state.Transform.M21 = 0f
                    && state.Transform.M22 = 1f

                let textTransform, origin =
                    if pixelAligned then
                        Matrix3x2.Identity, Vector2.Transform(Vector2(position.X, position.Y), state.Transform)
                    else
                        state.Transform, Vector2(position.X, position.Y)

                let alignPixel value =
                    if pixelAligned then
                        MathF.Round(value, MidpointRounding.AwayFromZero)
                    else
                        value

                let alignedOrigin =
                    if pixelAligned then
                        Vector2(alignPixel (origin.X * scale) / scale, alignPixel (origin.Y * scale) / scale)
                    else
                        origin

                let baseline = alignPixel (alignedOrigin.Y * scale)
                let mutable index = 0

                for rune in text.EnumerateRunes() do
                    let glyph = getGlyph face rune.Value
                    let pen = alignedOrigin.X * scale + run.Positions[index]

                    if glyph.Empty && rune.Value <> 32 then
                        missingGlyphs <- missingGlyphs + 1L

                    if not glyph.Empty then
                        let x0 = alignPixel (pen + float32 glyph.BearingX) / scale
                        let y0 = (baseline - float32 glyph.BearingY) / scale
                        let x1 = x0 + float32 glyph.Width / scale
                        let y1 = y0 + float32 glyph.Height / scale
                        let group = atlasPages[glyph.Page].BindGroup

                        addInstance
                            textTransform
                            { X = x0
                              Y = y0
                              Width = x1 - x0
                              Height = y1 - y0 }
                            glyph.U0
                            glyph.V0
                            glyph.U1
                            glyph.V1
                            color
                            2f
                            0f
                            0f
                            0f
                            group
                    elif policy = ToFu && rune.Value <> 32 then
                        let width = max 2f (glyph.Advance / scale * 0.6f)
                        let height = max 2f (face.Ascent / scale * 0.7f)

                        addInstance
                            textTransform
                            { X = pen / scale
                              Y = (baseline - height * scale) / scale
                              Width = width
                              Height = height }
                            0f
                            0f
                            0f
                            0f
                            color
                            5f
                            0f
                            1.5f
                            0f
                            defaultQuadGroup

                    index <- index + 1

        member _.MeasureText(text, style) =
            let face = fonts.GetFace(style, scale)
            let run = layoutRun face (if isNull text then "" else text)

            { Width = run.Width / scale
              Height = (run.Ascent + run.Descent) / scale
              Baseline = run.Ascent / scale }

        member this.DrawImage(ImageHandle image, destRect) =
            (this :> ICanvas).DrawImage(ImageHandle image, destRect, ImageOptions.Default)

        member _.DrawImage(ImageHandle image, destRect, options) =
            if destRect.Width > 0f && destRect.Height > 0f then
                match tryImageEntry image with
                | Some entry ->
                    let source =
                        options.Source
                        |> Option.defaultValue
                            { X = 0f
                              Y = 0f
                              Width = float32 image.Width
                              Height = float32 image.Height }

                    let source =
                        { X = max 0f (min source.X (float32 image.Width - 1f))
                          Y = max 0f (min source.Y (float32 image.Height - 1f))
                          Width = max 1f (min source.Width (float32 image.Width - max 0f source.X))
                          Height = max 1f (min source.Height (float32 image.Height - max 0f source.Y)) }

                    let mutable targetRect = destRect
                    let mutable sourceRect = source

                    if
                        options.Fit = ImageFit.Contain
                        || options.Fit = ImageFit.Cover
                        || options.Fit = ImageFit.ScaleDown
                    then
                        let sourceAspect = source.Width / source.Height
                        let targetAspect = destRect.Width / destRect.Height

                        if options.Fit = ImageFit.Contain || options.Fit = ImageFit.ScaleDown then
                            let containScale =
                                min (destRect.Width / source.Width) (destRect.Height / source.Height)

                            let fitScale =
                                if options.Fit = ImageFit.ScaleDown then
                                    min 1f containScale
                                else
                                    containScale

                            let fittedWidth = source.Width * fitScale
                            let fittedHeight = source.Height * fitScale

                            targetRect <-
                                { X = destRect.X + (destRect.Width - fittedWidth) / 2f
                                  Y = destRect.Y + (destRect.Height - fittedHeight) / 2f
                                  Width = fittedWidth
                                  Height = fittedHeight }
                        elif sourceAspect > targetAspect then
                            let height = source.Width / targetAspect

                            sourceRect <-
                                { source with
                                    Y = source.Y + (source.Height - height) / 2f
                                    Height = height }
                        else
                            let width = source.Height * targetAspect

                            sourceRect <-
                                { source with
                                    X = source.X + (source.Width - width) / 2f
                                    Width = width }

                    let tint = colorToVector options.Tint
                    let opacity = max 0f (min 1f options.Opacity)

                    addInstance
                        state.Transform
                        targetRect
                        (sourceRect.X / float32 image.Width)
                        (sourceRect.Y / float32 image.Height)
                        ((sourceRect.X + sourceRect.Width) / float32 image.Width)
                        ((sourceRect.Y + sourceRect.Height) / float32 image.Height)
                        (Vector4(tint.X, tint.Y, tint.Z, tint.W * opacity))
                        6f
                        (max 0f options.CornerRadius)
                        0f
                        0f
                        entry.BindGroup
                | None ->
                    if not warnedImage then
                        warnedImage <- true

                        Logger.warn
                            LogArea.Render
                            (obj ())
                            "A WebGPU image had invalid dimensions or pixel data and was skipped."

        member _.PushClip(rect) =
            let transformed = transformRect state.Transform rect

            let clip =
                match state.Clip with
                | Some current -> intersect current transformed
                | None -> Some transformed

            states.Add state
            state <- { state with Clip = clip }

        member _.PopClip() =
            if states.Count > 1 then
                state <- states[states.Count - 1]
                states.RemoveAt(states.Count - 1)

        member _.PushTransform(matrix) =
            states.Add state

            state <-
                { state with
                    Transform = Matrix3x2.Multiply(state.Transform, matrix) }

        member _.PopTransform() =
            if states.Count > 1 then
                state <- states[states.Count - 1]
                states.RemoveAt(states.Count - 1)

        member _.Save() =
            let id = states.Count
            states.Add state
            id

        member _.RestoreTo(stateId) =
            while states.Count > stateId && states.Count > 1 do
                states.RemoveAt(states.Count - 1)

            if states.Count > 0 then
                state <- states[states.Count - 1]

        member _.DrawRectGradient(rect, gradient, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                addGradientFill rect 0f gradient
                stroke |> Option.iter (fun style -> addStroke rect 0f style)

        member _.DrawRoundedRectGradient(rect, radius, gradient, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                let radius = clampRadius rect radius
                addGradientFill rect radius gradient
                stroke |> Option.iter (fun style -> addStroke rect radius style)

        member _.DrawRectShadow(rect, shadow, fill, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                addShadow rect 0f shadow

                fill
                |> Option.iter (fun style -> addShape rect 0f (colorToVector style.Color) 0f 0f 0f)

                stroke |> Option.iter (fun style -> addStroke rect 0f style)

        member _.DrawRoundedRectShadow(rect, radius, shadow, fill, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                let radius = clampRadius rect radius
                addShadow rect radius shadow

                fill
                |> Option.iter (fun style -> addShape rect radius (colorToVector style.Color) 0f 0f 0f)

                stroke |> Option.iter (fun style -> addStroke rect radius style)

        member this.DrawPath(path, fill, stroke) =
            this.DrawPathWith(path, fill, stroke, PathStrokeOptions.Default)

        member _.PushLayer(options) =
            flushQuads ()
            let parent = currentLayer

            if options.BackdropBlur > 0f || options.BlendMode <> Normal then
                layerReadsBackdrop <- true

            let clip =
                match options.Clip with
                | Some rect ->
                    let transformed = transformRect state.Transform rect

                    (match state.Clip with
                     | Some current -> intersect current transformed
                     | None -> Some transformed)
                | None -> state.Clip

            let layer =
                { Items = ResizeArray<LayerItem>()
                  Options = Some { options with Clip = clip }
                  Parent = Some parent
                  Clip = clip }

            layers.Add layer
            layers[parent].Items.Add(ChildLayer(layers.Count - 1, state.ClipDepth, Array.copy state.Clips))
            currentLayer <- layers.Count - 1

        member _.PopLayer() =
            if currentLayer > 0 then
                flushQuads ()
                currentLayer <- layers[currentLayer].Parent |> Option.defaultValue 0

    interface ISceneViewportCanvas with
        member _.DrawSceneViewport(key, destRect, cornerRadius) =
            if destRect.Width > 0f && destRect.Height > 0f then
                match viewportTextures.TryGetValue key with
                | true, struct (_, group, textureWidth, textureHeight) ->
                    let placed = transformRect state.Transform destRect
                    let surfaceScale = scale * float32 surfaceWidth / float32 width

                    let covers length texels =
                        abs (length * surfaceScale - float32 texels) < 1f

                    let turned = state.Transform.M12 <> 0f || state.Transform.M21 <> 0f

                    // A scene drawn at the size it is shown goes pixel for pixel: the layout may
                    // place it between two pixels, which would smear the whole picture.
                    let matrix, rect, exact =
                        if
                            not turned
                            && covers placed.Width textureWidth
                            && covers placed.Height textureHeight
                        then
                            let snapped =
                                { X = MathF.Round(placed.X * surfaceScale) / surfaceScale
                                  Y = MathF.Round(placed.Y * surfaceScale) / surfaceScale
                                  Width = float32 textureWidth / surfaceScale
                                  Height = float32 textureHeight / surfaceScale }

                            Matrix3x2.Identity, snapped, 1f
                        else
                            state.Transform, destRect, 0f

                    addInstance matrix rect 0f 0f 1f 1f Vector4.One 6f (max 0f cornerRadius) exact 0f group
                | false, _ -> ()

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                (fonts :> IDisposable).Dispose()

                for entry in imageEntries.Values do
                    (entry.BindGroup :> IDisposable).Dispose()
                    (entry.Texture :> IDisposable).Dispose()

                imageEntries.Clear()
                glyphs.Clear()
                textRuns.Clear()

                for page in atlasPages do
                    (page.BindGroup :> IDisposable).Dispose()
                    (page.Texture :> IDisposable).Dispose()

                atlasPages.Clear()

                for pool in transientPool.Values do
                    for texture in pool do
                        (texture :> IDisposable).Dispose()

                transientPool.Clear()
                stencilTarget |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
                stencilTarget <- None
                uiTarget |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
                sceneGroup |> Option.iter (fun group -> (group :> IDisposable).Dispose())

                for struct (_, group, _, _) in viewportTextures.Values do
                    (group :> IDisposable).Dispose()

                viewportTextures.Clear()
                (defaultQuadGroup :> IDisposable).Dispose()
                (dummyAtlas :> IDisposable).Dispose()
                (dummyScene :> IDisposable).Dispose()
                (sampler :> IDisposable).Dispose()
                (globalsBuffer :> IDisposable).Dispose()
                releaseSources ()
                (sceneParams :> IDisposable).Dispose()
                (uiParams :> IDisposable).Dispose()

                for buffer in deferredBuffers do
                    (buffer :> IDisposable).Dispose()

                deferredBuffers.Clear()
                (pathBindGroup :> IDisposable).Dispose()
                instanceBuffer |> Option.iter (fun buffer -> (buffer :> IDisposable).Dispose())

                pathVertexBuffer
                |> Option.iter (fun buffer -> (buffer :> IDisposable).Dispose())

                for pipeline in compositePipelines.Values do
                    (pipeline :> IDisposable).Dispose()

                compositePipelines.Clear()

                for pipeline in clipPipelines do
                    pipeline |> Option.iter (fun value -> (value :> IDisposable).Dispose())

                (blurPipeline :> IDisposable).Dispose()
                (pathPipeline :> IDisposable).Dispose()
                (quadPipeline :> IDisposable).Dispose()
                (compositePipelineLayout :> IDisposable).Dispose()
                (pathPipelineLayout :> IDisposable).Dispose()
                (quadPipelineLayout :> IDisposable).Dispose()
                (compositeLayout :> IDisposable).Dispose()
                (pathLayout :> IDisposable).Dispose()
                (quadLayout :> IDisposable).Dispose()
