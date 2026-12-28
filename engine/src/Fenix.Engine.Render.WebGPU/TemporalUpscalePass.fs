namespace Fenix.Engine.Render.WebGPU

open System
open System.Collections.Generic
open System.Numerics
open Fenix.Engine.Core
open Fenix.Gpu

type TemporalUpscaleSettings =
    {
        /// Nominal weight given to reprojected history on static pixels, 0 to 0.96.
        HistoryWeight: float32
        /// Number of Halton(2, 3) sub-pixel phases before the jitter cycle repeats.
        JitterPhases: int
    }

    static member Default =
        { HistoryWeight = 0.90f
          JitterPhases = 16 }

[<Struct>]
type internal MotionVariant =
    { MultisampledDepth: bool
      HasVelocity: bool }

module internal TemporalShaders =
    let private paramsStruct =
        """
struct TemporalParams {
    reprojection: mat4x4<f32>,
    // xy: jitter in scene UV, z: reset (1 = discard history), w: nominal history weight
    jitterAndFlags: vec4<f32>,
    // xy: scene dims, zw: output dims
    sizes: vec4<f32>,
    // x: near, y: far, z: static velocity sentinel threshold, w: unused
    clipRange: vec4<f32>,
}
"""

    let motion (variant: MotionVariant) =
        let depthType =
            if variant.MultisampledDepth then
                "texture_depth_multisampled_2d"
            else
                "texture_depth_2d"

        let depthFetch =
            if variant.MultisampledDepth then
                """
fn closestAt(p: vec2<i32>) -> vec2<f32> {
    var bestD = textureLoad(sceneDepth, p, 0);
    var bestS = 0.0;
    for (var s = 1; s < 4; s += 1) {
        let d = textureLoad(sceneDepth, p, s);
        if d > bestD {
            bestD = d;
            bestS = f32(s);
        }
    }
    return vec2<f32>(bestD, bestS);
}
"""
            else
                """
fn closestAt(p: vec2<i32>) -> vec2<f32> {
    return vec2<f32>(textureLoad(sceneDepth, p, 0), 0.0);
}
"""

        let velocityBinding, velocityLookup =
            if variant.HasVelocity then
                let velType =
                    if variant.MultisampledDepth then
                        "texture_multisampled_2d<f32>"
                    else
                        "texture_2d<f32>"

                let velSample =
                    if variant.MultisampledDepth then
                        "textureLoad(sceneVelocity, bestP, bestSample).xy"
                    else
                        "textureLoad(sceneVelocity, bestP, 0).xy"

                $"@group(0) @binding(3) var sceneVelocity: {velType};\n",
                "    let dynVel = "
                + velSample
                + ";\n"
                + "    if abs(dynVel.x) < params.clipRange.z && abs(dynVel.y) < params.clipRange.z {\n"
                + "        vel = dynVel;\n"
                + "        dynamicFactor = 1.0;\n"
                + "    }\n"
            else
                "", ""

        paramsStruct
        + $"@group(0) @binding(0) var sceneDepth: {depthType};\n"
        + "@group(0) @binding(1) var<uniform> params: TemporalParams;\n"
        + "@group(0) @binding(2) var motionOut: texture_storage_2d<rgba16float, write>;\n"
        + velocityBinding
        + depthFetch
        + """
@compute @workgroup_size(8, 8, 1)
fn csMotion(@builtin(global_invocation_id) id: vec3<u32>) {
    let dims = textureDimensions(motionOut);
    if id.x >= dims.x || id.y >= dims.y {
        return;
    }

    let p = vec2<i32>(id.xy);
    let last = vec2<i32>(dims) - vec2<i32>(1);

    // Closest-depth 3x3 dilation: silhouettes inherit foreground velocity so moving edges do not smear.
    var bestD = -1.0;
    var minD = 2.0;
    var bestP = p;
    var bestSample = 0;

    for (var dy = -1; dy <= 1; dy += 1) {
        for (var dx = -1; dx <= 1; dx += 1) {
            let np = clamp(p + vec2<i32>(dx, dy), vec2<i32>(0), last);
            let sample = closestAt(np);
            if sample.x > bestD {
                bestD = sample.x;
                bestP = np;
                bestSample = i32(sample.y);
            }
            if sample.x < minD {
                minD = sample.x;
            }
        }
    }

    let uv = (vec2<f32>(bestP) + vec2<f32>(0.5)) / vec2<f32>(dims) - params.jitterAndFlags.xy;
    let ndc = vec2<f32>(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0);
    let prevClip = params.reprojection * vec4<f32>(ndc.x, ndc.y, bestD, 1.0);
    let invW = select(1.0 / prevClip.w, 0.0, abs(prevClip.w) < 1e-6);
    let prevNdc = prevClip.xy * invW;
    let prevUv = vec2<f32>(prevNdc.x * 0.5 + 0.5, 0.5 - prevNdc.y * 0.5);
    var vel = prevUv - uv;
    var dynamicFactor = 0.0;
"""
        + velocityLookup
        + """
    let depthEdge = clamp((bestD - minD) * 32.0, 0.0, 1.0);
    let reactivity = clamp(max(depthEdge, dynamicFactor * 0.45), 0.0, 1.0);
    textureStore(motionOut, p, vec4<f32>(vel.x, vel.y, bestD, reactivity));
}
"""

    let resolve =
        paramsStruct
        + """
@group(0) @binding(0) var currentColor: texture_2d<f32>;
@group(0) @binding(1) var historyColor: texture_2d<f32>;
@group(0) @binding(2) var motionTex: texture_2d<f32>;
@group(0) @binding(3) var linearClamp: sampler;
@group(0) @binding(4) var<uniform> params: TemporalParams;
@group(0) @binding(5) var outputColor: texture_storage_2d<rgba16float, write>;

fn rgbToYcocg(c: vec3<f32>) -> vec3<f32> {
    let co = c.r - c.b;
    let t = c.b + 0.5 * co;
    let cg = c.g - t;
    let y = t + 0.5 * cg;
    return vec3<f32>(y, co, cg);
}

fn ycocgToRgb(c: vec3<f32>) -> vec3<f32> {
    let t = c.x - 0.5 * c.z;
    let g = c.z + t;
    let b = t - 0.5 * c.y;
    let r = b + c.y;
    return max(vec3<f32>(r, g, b), vec3<f32>(0.0));
}

fn luma(rgb: vec3<f32>) -> f32 {
    return max(dot(max(rgb, vec3<f32>(0.0)), vec3<f32>(0.2126, 0.7152, 0.0722)), 0.0);
}

fn compressHdr(rgb: vec3<f32>) -> vec3<f32> {
    let c = max(rgb, vec3<f32>(0.0));
    return c / (1.0 + luma(c));
}

fn expandHdr(rgb: vec3<f32>) -> vec3<f32> {
    let c = max(rgb, vec3<f32>(0.0));
    return c / max(1.0 - luma(c), 1e-4);
}

fn sampleCatmullRom(tex: texture_2d<f32>, uv: vec2<f32>, texSize: vec2<f32>) -> vec4<f32> {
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
    result += textureSampleLevel(tex, linearClamp, vec2<f32>(tc12.x, tc0.y), 0.0) * (w12.x * w0.y);
    result += textureSampleLevel(tex, linearClamp, vec2<f32>(tc0.x, tc12.y), 0.0) * (w0.x * w12.y);
    result += textureSampleLevel(tex, linearClamp, vec2<f32>(tc12.x, tc12.y), 0.0) * (w12.x * w12.y);
    result += textureSampleLevel(tex, linearClamp, vec2<f32>(tc3.x, tc12.y), 0.0) * (w3.x * w12.y);
    result += textureSampleLevel(tex, linearClamp, vec2<f32>(tc12.x, tc3.y), 0.0) * (w12.x * w3.y);
    let norm = (w12.x * w0.y) + (w0.x * w12.y) + (w12.x * w12.y) + (w3.x * w12.y) + (w12.x * w3.y);
    return max(result / max(norm, 1e-5), vec4<f32>(0.0));
}

// Analytical ray-to-AABB clip in YCoCg space: pulls outlier history smoothly onto the local color box.
fn clipAabb(aabbMin: vec3<f32>, aabbMax: vec3<f32>, center: vec3<f32>, history: vec3<f32>) -> vec3<f32> {
    let pClip = 0.5 * (aabbMax + aabbMin);
    let eClip = max(0.5 * (aabbMax - aabbMin), vec3<f32>(1e-5));
    let vClip = history - pClip;
    let vUnit = vClip / eClip;
    let aUnit = abs(vUnit);
    let maUnit = max(aUnit.x, max(aUnit.y, aUnit.z));
    if maUnit > 1.0 {
        return pClip + vClip / maUnit;
    }
    return history;
}

@compute @workgroup_size(8, 8, 1)
fn csResolve(@builtin(global_invocation_id) id: vec3<u32>) {
    let outDims = textureDimensions(outputColor);
    if id.x >= outDims.x || id.y >= outDims.y {
        return;
    }

    let outP = vec2<i32>(id.xy);
    let outSize = vec2<f32>(outDims);
    let sceneSize = vec2<f32>(textureDimensions(currentColor));
    let uv = (vec2<f32>(outP) + vec2<f32>(0.5)) / outSize;

    // Un-jitter current-frame lookup: a world point at unjittered `uv` was rasterized at `uv + jitter`.
    let currUv = clamp(uv + params.jitterAndFlags.xy, vec2<f32>(0.0), vec2<f32>(1.0));
    let currTap = sampleCatmullRom(currentColor, currUv, sceneSize);
    let centerPx = clamp(vec2<i32>(floor(currUv * sceneSize)), vec2<i32>(0), vec2<i32>(sceneSize) - vec2<i32>(1));
    let lastScene = vec2<i32>(sceneSize) - vec2<i32>(1);

    // 3x3 neighborhood moments in perceptually compressed YCoCg space for variance clipping.
    var m1 = vec3<f32>(0.0);
    var m2 = vec3<f32>(0.0);
    var minY = vec3<f32>(1e6);
    var maxY = vec3<f32>(-1e6);
    for (var dy = -1; dy <= 1; dy += 1) {
        for (var dx = -1; dx <= 1; dx += 1) {
            let np = clamp(centerPx + vec2<i32>(dx, dy), vec2<i32>(0), lastScene);
            let ycc = rgbToYcocg(compressHdr(textureLoad(currentColor, np, 0).rgb));
            m1 += ycc;
            m2 += ycc * ycc;
            minY = min(minY, ycc);
            maxY = max(maxY, ycc);
        }
    }
    m1 /= 9.0;
    let sigma = sqrt(max(m2 / 9.0 - m1 * m1, vec3<f32>(0.0)));

    // Clamp Catmull-Rom reconstruction inside the local 3x3 box to prevent ringing.
    let currYcc = clamp(rgbToYcocg(compressHdr(currTap.rgb)), minY, maxY);

    let motion = textureSampleLevel(motionTex, linearClamp, currUv, 0.0);
    let prevUv = uv + motion.xy;
    let reactivity = motion.w;
    let reset = params.jitterAndFlags.z > 0.5;
    let offscreen = prevUv.x < 0.0 || prevUv.x > 1.0 || prevUv.y < 0.0 || prevUv.y > 1.0;

    if reset || offscreen {
        textureStore(outputColor, outP, vec4<f32>(expandHdr(ycocgToRgb(currYcc)), currTap.a));
        return;
    }

    let histTap = sampleCatmullRom(historyColor, prevUv, outSize);
    let histYcc = rgbToYcocg(compressHdr(histTap.rgb));

    let gamma = mix(1.25, 0.75, reactivity);
    let boxMin = max(minY, m1 - gamma * sigma);
    let boxMax = min(maxY, m1 + gamma * sigma);
    let clippedHist = clipAabb(boxMin, boxMax, currYcc, histYcc);

    let speedPx = length(motion.xy * outSize);
    let motionDrop = clamp(speedPx / 32.0, 0.0, 0.5);
    let nominal = clamp(params.jitterAndFlags.w, 0.0, 0.96);
    let keep = nominal * (1.0 - 0.45 * reactivity) * (1.0 - motionDrop);
    let blended = mix(currYcc, clippedHist, keep);

    textureStore(outputColor, outP, vec4<f32>(expandHdr(ycocgToRgb(blended)), currTap.a));
}
"""

/// Two-pass SGSR 2-style WGSL compute temporal anti-aliasing and upscaling pass.
/// Reconstructs `SceneWidth x SceneHeight` HDR into `OutputWidth x OutputHeight` HDR using
/// Halton sub-pixel jitter, reversed-depth camera reprojection (plus optional dynamic-actor
/// velocity overrides), Catmull-Rom history resampling and YCoCg variance clipping.
[<Sealed>]
type TemporalUpscalePass(gpu: GpuDevice, initial: TemporalUpscaleSettings) =
    let paramFloats = 28
    let owner = new GpuOwner()

    let uniform =
        owner.Own(
            gpu.CreateBuffer(
                "temporal upscale params",
                BufferUsage.Uniform ||| BufferUsage.CopyDst,
                uint64 (paramFloats * 4)
            )
        )

    let linearClamp =
        owner.Own(gpu.CreateSampler("temporal linear", SamplerSpec.linearClamp))

    let motionVariants =
        Dictionary<MotionVariant, struct (GpuBindGroupLayout * GpuComputePipeline)>()

    let motionVariant (variant: MotionVariant) =
        match motionVariants.TryGetValue variant with
        | true, existing -> existing
        | _ ->
            let depthEntry =
                if variant.MultisampledDepth then
                    BindGroupLayouts.depthMultisampled 0u ShaderStage.Compute
                else
                    BindGroupLayouts.depthTexture 0u ShaderStage.Compute

            let entries =
                [| depthEntry
                   BindGroupLayouts.uniform 1u ShaderStage.Compute (uint64 (paramFloats * 4))
                   BindGroupLayouts.storageTexture2dWrite 2u ShaderStage.Compute SceneTargets.hdrFormat
                   if variant.HasVelocity then
                       if variant.MultisampledDepth then
                           BindGroupLayouts.multisampledTexture2d 3u ShaderStage.Compute
                       else
                           BindGroupLayouts.unfilterableTexture2d 3u ShaderStage.Compute |]

            let layout = owner.Own(gpu.CreateBindGroupLayout("temporal motion", entries))

            let pipelineLayout =
                owner.Own(gpu.CreatePipelineLayout("temporal motion", [| layout |]))

            let shader =
                owner.Own(gpu.CreateShader("temporal motion", TemporalShaders.motion variant))

            let pipeline =
                owner.Own(
                    gpu.CreateComputePipeline
                        { Label = "temporal motion"
                          Layout = pipelineLayout
                          Shader = shader
                          Entry = "csMotion" }
                )

            let created = struct (layout, pipeline)
            motionVariants[variant] <- created
            created

    let resolveLayout =
        owner.Own(
            gpu.CreateBindGroupLayout(
                "temporal resolve",
                [| BindGroupLayouts.texture2d 0u ShaderStage.Compute
                   BindGroupLayouts.texture2d 1u ShaderStage.Compute
                   BindGroupLayouts.texture2d 2u ShaderStage.Compute
                   BindGroupLayouts.sampler 3u ShaderStage.Compute
                   BindGroupLayouts.uniform 4u ShaderStage.Compute (uint64 (paramFloats * 4))
                   BindGroupLayouts.storageTexture2dWrite 5u ShaderStage.Compute SceneTargets.hdrFormat |]
            )
        )

    let resolvePipelineLayout =
        owner.Own(gpu.CreatePipelineLayout("temporal resolve", [| resolveLayout |]))

    let resolveShader =
        owner.Own(gpu.CreateShader("temporal resolve", TemporalShaders.resolve))

    let resolvePipeline =
        owner.Own(
            gpu.CreateComputePipeline
                { Label = "temporal resolve"
                  Layout = resolvePipelineLayout
                  Shader = resolveShader
                  Entry = "csResolve" }
        )

    let paramData = Array.zeroCreate<float32> paramFloats
    let mutable settings = initial
    let mutable history: GpuTexture option = None
    let mutable historyWidth = 0
    let mutable historyHeight = 0
    let mutable needsReset = true
    let mutable frameIndex = 0L
    let mutable previousViewProjection = Matrix4x4.Identity
    let mutable hasPreviousCamera = false
    let mutable disposed = false

    let ensureHistory width height =
        match history with
        | Some existing when historyWidth = width && historyHeight = height -> existing
        | existing ->
            existing |> Option.iter (fun tex -> (tex :> IDisposable).Dispose())

            let created =
                gpu.CreateTexture(
                    TextureSpec.create
                        "temporal history"
                        width
                        height
                        SceneTargets.hdrFormat
                        (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                )

            history <- Some created
            historyWidth <- width
            historyHeight <- height
            needsReset <- true
            created

    let ensureLive () =
        if disposed then
            raise (ObjectDisposedException(nameof TemporalUpscalePass))

    new(gpu: GpuDevice) = new TemporalUpscalePass(gpu, TemporalUpscaleSettings.Default)

    member _.Settings
        with get () = settings
        and set value =
            ensureLive ()
            settings <- value

    /// Discards accumulated history on the next resolved frame (e.g. after a camera cut or seek).
    member _.Reset() =
        ensureLive ()
        needsReset <- true
        hasPreviousCamera <- false

    /// Sub-pixel jitter for the upcoming frame in screen-down pixels.
    member _.NextJitter() : Vector2 =
        ensureLive ()
        TemporalJitter.offset settings.JitterPhases frameIndex

    /// Updates camera reprojection and jitter uniforms for the current frame.
    /// Both `currentViewProjection` and `currentInverseViewProjection` must be unjittered.
    member _.PrepareFrame
        (
            currentViewProjection: Matrix4x4,
            currentInverseViewProjection: Matrix4x4,
            jitterPixels: Vector2,
            sceneWidth: int,
            sceneHeight: int,
            outputWidth: int,
            outputHeight: int,
            nearPlane: float32,
            farPlane: float32
        ) =
        ensureLive ()
        let reset = needsReset || not hasPreviousCamera

        let reprojection =
            if reset then
                Matrix4x4.Identity
            else
                Matrix4x4.Multiply(currentInverseViewProjection, previousViewProjection)

        Math.writeGpu paramData 0 reprojection
        paramData[16] <- jitterPixels.X / float32 (max 1 sceneWidth)
        paramData[17] <- jitterPixels.Y / float32 (max 1 sceneHeight)
        paramData[18] <- if reset then 1f else 0f
        paramData[19] <- Math.Clamp(settings.HistoryWeight, 0f, 0.96f)
        paramData[20] <- float32 (max 1 sceneWidth)
        paramData[21] <- float32 (max 1 sceneHeight)
        paramData[22] <- float32 (max 1 outputWidth)
        paramData[23] <- float32 (max 1 outputHeight)
        paramData[24] <- nearPlane
        paramData[25] <- farPlane
        paramData[26] <- 10f
        paramData[27] <- 0f
        uniform.Write(ReadOnlySpan paramData)

        previousViewProjection <- currentViewProjection
        hasPreviousCamera <- true
        needsReset <- false
        frameIndex <- frameIndex + 1L

    /// Emits the motion, resolve and history-update passes, returning the upscaled HDR `FrameTexture`.
    member _.Resolve<'Frame>
        (scene: FrameTexture, depth: FrameTexture, velocity: FrameTexture option, outputWidth: int, outputHeight: int)
        : FrameTexture * FramePass<'Frame> list =
        ensureLive ()
        let outW = max 1 outputWidth
        let outH = max 1 outputHeight
        let keptHistory = FrameTexture.Kept(ensureHistory outW outH)
        let sceneSpec = scene.Spec

        let motion =
            FrameTexture.transient "temporal motion" SceneTargets.hdrFormat sceneSpec.Width sceneSpec.Height

        let upscaled =
            FrameTexture.transient "temporal upscaled" SceneTargets.hdrFormat outW outH

        let variant =
            { MultisampledDepth = depth.Spec.Samples > 1
              HasVelocity = velocity.IsSome }

        let struct (motionLayout, motionPipeline) = motionVariant variant

        let motionPass =
            FramePass.compute "temporal motion" (fun _ pass ->
                pass.SetPipeline motionPipeline
                pass.Dispatch((sceneSpec.Width + 7) / 8, (sceneSpec.Height + 7) / 8, 1))
            |> FramePass.binding
                0
                motionLayout
                [ FrameEntry.Texture(0u, depth)
                  FrameEntry.Fixed(BindGroups.buffer 1u uniform)
                  FrameEntry.Texture(2u, motion)
                  match velocity with
                  | Some vel -> FrameEntry.Texture(3u, vel)
                  | None -> () ]
            |> FramePass.inStage "temporal"

        let resolvePass =
            FramePass.compute "temporal resolve" (fun _ pass ->
                pass.SetPipeline resolvePipeline
                pass.Dispatch((outW + 7) / 8, (outH + 7) / 8, 1))
            |> FramePass.binding
                0
                resolveLayout
                [ FrameEntry.Texture(0u, scene)
                  FrameEntry.Texture(1u, keptHistory)
                  FrameEntry.Texture(2u, motion)
                  FrameEntry.Fixed(BindGroups.sampler 3u linearClamp)
                  FrameEntry.Fixed(BindGroups.buffer 4u uniform)
                  FrameEntry.Texture(5u, upscaled) ]
            |> FramePass.inStage "temporal"

        let copyHistoryPass =
            FramePass.copy "temporal history" upscaled keptHistory
            |> FramePass.inStage "temporal"

        upscaled, [ motionPass; resolvePass; copyHistoryPass ]

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                history |> Option.iter (fun tex -> (tex :> IDisposable).Dispose())
                history <- None
                (owner :> IDisposable).Dispose()
