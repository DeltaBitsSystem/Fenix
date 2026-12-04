namespace Fenix.Engine.Render.WebGPU

/// All scene pipelines share one WGSL module: the sky, the procedural ground grid
/// and the shaded mesh pass. Entry points are selected per pipeline.
module internal SceneShader =
    let source =
        """
struct FrameUniforms {
    viewProjection: mat4x4<f32>,
    cameraPosition: vec4<f32>,
    sunDirection: vec4<f32>,
    sunColor: vec4<f32>,
    gridColor: vec4<f32>,
    majorGridColor: vec4<f32>,
    accentColor: vec4<f32>,
    backgroundColor: vec4<f32>,
    horizonColor: vec4<f32>,
    gridParams: vec4<f32>,
    fogParams: vec4<f32>,
    lightViewProjection: mat4x4<f32>,
    shadowParams: vec4<f32>,
    inverseViewProjection: mat4x4<f32>,
};

struct ObjectUniforms {
    model: mat4x4<f32>,
    normalMatrix: mat3x3<f32>,
    tint: vec4<f32>,
    params: vec4<f32>,
    params2: vec4<f32>,
};

@group(0) @binding(0) var<uniform> frame: FrameUniforms;
@group(0) @binding(1) var environmentTexture: texture_2d<f32>;
@group(0) @binding(2) var environmentSampler: sampler;
@group(1) @binding(0) var<uniform> object: ObjectUniforms;
@group(2) @binding(0) var baseColorTexture: texture_2d<f32>;
@group(2) @binding(1) var baseColorSampler: sampler;
@group(2) @binding(2) var normalTexture: texture_2d<f32>;
@group(2) @binding(3) var normalSampler: sampler;
@group(2) @binding(4) var metallicRoughnessTexture: texture_2d<f32>;
@group(2) @binding(5) var metallicRoughnessSampler: sampler;
@group(2) @binding(6) var occlusionTexture: texture_2d<f32>;
@group(2) @binding(7) var occlusionSampler: sampler;
@group(2) @binding(8) var emissiveTexture: texture_2d<f32>;
@group(2) @binding(9) var emissiveSampler: sampler;
@group(3) @binding(0) var shadowMap: texture_depth_2d;
@group(3) @binding(1) var shadowSampler: sampler_comparison;

struct VertexInput {
    @location(0) position: vec3<f32>,
    @location(1) normal: vec3<f32>,
    @location(2) uv: vec2<f32>,
};

const PI: f32 = 3.14159265359;

fn equirectUV(direction: vec3<f32>) -> vec2<f32> {
    let d = normalize(direction);
    let u = atan2(d.z, d.x) / (2.0 * PI) + 0.5;
    let v = asin(clamp(d.y, -1.0, 1.0)) / PI + 0.5;
    return vec2<f32>(u, 1.0 - v);
}

// ── Sky ──────────────────────────────────────────────────────────────

struct SkyOutput {
    @builtin(position) clip: vec4<f32>,
    @location(0) uv: vec2<f32>,
};

@vertex
fn sky_vertex(@builtin(vertex_index) index: u32) -> SkyOutput {
    var positions = array<vec2<f32>, 3>(
        vec2<f32>(-1.0, -1.0),
        vec2<f32>(3.0, -1.0),
        vec2<f32>(-1.0, 3.0)
    );

    let position = positions[index];

    var output: SkyOutput;
    output.clip = vec4<f32>(position, 1.0, 1.0);
    output.uv = position * 0.5 + 0.5;
    return output;
}

@fragment
fn sky_fragment(input: SkyOutput) -> @location(0) vec4<f32> {
    if frame.shadowParams.w > 0.5 {
        let ndc = vec2<f32>(input.uv.x * 2.0 - 1.0, input.uv.y * 2.0 - 1.0);
        let farClip = vec4<f32>(ndc, 1.0, 1.0);
        let world = frame.inverseViewProjection * farClip;
        let direction = normalize(world.xyz / world.w - frame.cameraPosition.xyz);
        return vec4<f32>(textureSample(environmentTexture, environmentSampler, equirectUV(direction)).rgb, 1.0);
    }

    let height = clamp(input.uv.y, 0.0, 1.0);
    let gradient = mix(frame.horizonColor.rgb, frame.backgroundColor.rgb, pow(height, 0.75));
    let glow = pow(1.0 - abs(input.uv.x - 0.62), 8.0) * pow(1.0 - height, 3.0) * 0.10;
    let color = gradient + frame.sunColor.rgb * glow;
    return vec4<f32>(color, 1.0);
}

// ── Ground grid ──────────────────────────────────────────────────────

struct GridOutput {
    @builtin(position) clip: vec4<f32>,
    @location(0) world: vec3<f32>,
};

@vertex
fn grid_vertex(input: VertexInput) -> GridOutput {
    var output: GridOutput;
    output.clip = frame.viewProjection * vec4<f32>(input.position, 1.0);
    output.world = input.position;
    return output;
}

fn grid_line(coord: vec2<f32>, spacing: f32) -> f32 {
    let scaled = coord / spacing;
    let derivative = max(fwidth(scaled), vec2<f32>(1e-4));
    let distanceToLine = abs(fract(scaled - 0.5) - 0.5) / derivative;
    let line = min(distanceToLine.x, distanceToLine.y);
    return 1.0 - min(line, 1.0);
}

@fragment
fn grid_fragment(input: GridOutput) -> @location(0) vec4<f32> {
    let world = input.world.xz;
    let distanceToCamera = length(input.world.xz - frame.cameraPosition.xz);
    let fade = 1.0 - smoothstep(frame.gridParams.y, frame.gridParams.z, distanceToCamera);

    let minor = grid_line(world, 1.0) * 0.22;
    let major = grid_line(world, 5.0) * 0.55;

    let xAxis = 1.0 - smoothstep(0.0, fwidth(input.world.z) * 1.5, abs(input.world.z));
    let zAxis = 1.0 - smoothstep(0.0, fwidth(input.world.x) * 1.5, abs(input.world.x));
    let axis = max(xAxis, zAxis) * 0.85;

    let strength = max(max(minor, major), axis);
    let lineAlpha = clamp(strength * fade * frame.gridParams.w, 0.0, 1.0);

    var lineColor = mix(frame.gridColor.rgb, frame.majorGridColor.rgb, clamp(major * 2.0, 0.0, 1.0));
    lineColor = mix(lineColor, frame.accentColor.rgb, clamp(axis / max(strength, 1e-4), 0.0, 1.0));

    // A faint surface tint grounds distant geometry in the floor instead of
    // letting it float over the sky gradient once the grid lines fade out.
    let floorColor = mix(
        frame.gridColor.rgb * 0.45,
        frame.horizonColor.rgb,
        smoothstep(frame.gridParams.y * 0.75, frame.gridParams.z, distanceToCamera)
    );
    let floorAlpha = fade * 0.45;
    let alpha = clamp(floorAlpha + lineAlpha * (1.0 - floorAlpha), 0.0, 1.0);
    let color = (floorColor * floorAlpha + lineColor * lineAlpha * (1.0 - floorAlpha)) / max(alpha, 1e-4);

    return vec4<f32>(color, alpha);
}

// ── Shaded meshes ────────────────────────────────────────────────────

struct CubeOutput {
    @builtin(position) clip: vec4<f32>,
    @location(0) normal: vec3<f32>,
    @location(1) world: vec3<f32>,
    @location(2) uv: vec2<f32>,
};

@vertex
fn shadow_vertex(input: VertexInput) -> @builtin(position) vec4<f32> {
    let world = object.model * vec4<f32>(input.position, 1.0);
    return frame.lightViewProjection * world;
}

@vertex
fn cube_vertex(input: VertexInput) -> CubeOutput {
    let world = object.model * vec4<f32>(input.position, 1.0);

    var output: CubeOutput;
    output.clip = frame.viewProjection * world;
    output.normal = normalize(object.normalMatrix * input.normal);
    output.world = world.xyz;
    output.uv = input.uv;
    return output;
}

fn distributionGGX(N: vec3<f32>, H: vec3<f32>, roughness: f32) -> f32 {
    let a = roughness * roughness;
    let a2 = a * a;
    let NdotH = max(dot(N, H), 0.0);
    let denominator = NdotH * NdotH * (a2 - 1.0) + 1.0;
    return a2 / max(PI * denominator * denominator, 1e-5);
}

fn geometrySchlickGGX(NdotV: f32, roughness: f32) -> f32 {
    let r = roughness + 1.0;
    let k = (r * r) / 8.0;
    return NdotV / max(NdotV * (1.0 - k) + k, 1e-5);
}

fn geometrySmith(N: vec3<f32>, V: vec3<f32>, L: vec3<f32>, roughness: f32) -> f32 {
    let NdotV = max(dot(N, V), 0.0);
    let NdotL = max(dot(N, L), 0.0);
    return geometrySchlickGGX(NdotV, roughness) * geometrySchlickGGX(NdotL, roughness);
}

fn fresnelSchlick(cosTheta: f32, F0: vec3<f32>) -> vec3<f32> {
    return F0 + (vec3<f32>(1.0) - F0) * pow(clamp(1.0 - cosTheta, 0.0, 1.0), 5.0);
}

fn acesFilm(x: vec3<f32>) -> vec3<f32> {
    let a = 2.51;
    let b = 0.03;
    let c = 2.43;
    let d = 0.59;
    let e = 0.14;
    return clamp((x * (a * x + b)) / (x * (c * x + d) + e), vec3<f32>(0.0), vec3<f32>(1.0));
}

fn shadowFactor(world: vec3<f32>, normal: vec3<f32>) -> f32 {
    if frame.shadowParams.z <= 0.0 {
        return 1.0;
    }

    let lightSpace = frame.lightViewProjection * vec4<f32>(world + normal * 0.05, 1.0);
    let ndc = lightSpace.xyz / lightSpace.w;
    let uv = vec2<f32>(ndc.x * 0.5 + 0.5, 0.5 - ndc.y * 0.5);

    if uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0 {
        return 1.0;
    }

    let bias = frame.shadowParams.x;
    let texel = frame.shadowParams.y;
    var sum = 0.0;

    for (var x = -1; x <= 1; x = x + 1) {
        for (var y = -1; y <= 1; y = y + 1) {
            let offset = vec2<f32>(f32(x), f32(y)) * texel;
            sum = sum + textureSampleCompare(shadowMap, shadowSampler, uv + offset, ndc.z - bias);
        }
    }

    return sum / 9.0;
}

@fragment
fn cube_fragment(input: CubeOutput) -> @location(0) vec4<f32> {
    let geometricNormal = normalize(input.normal);
    let sampledBaseColor = textureSample(baseColorTexture, baseColorSampler, input.uv);
    let albedo = object.tint.rgb * sampledBaseColor.rgb;

    let sampledNormal = textureSample(normalTexture, normalSampler, input.uv).rgb * 2.0 - vec3<f32>(1.0);
    let normalScale = object.params2.x;

    let dp1 = dpdx(input.world);
    let dp2 = dpdy(input.world);
    let duv1 = dpdx(input.uv);
    let duv2 = dpdy(input.uv);
    let determinant = duv1.x * duv2.y - duv2.x * duv1.y;

    var N = geometricNormal;
    if abs(determinant) > 1e-6 {
        let tangent = normalize(dp1 * duv2.y - dp2 * duv1.y);
        let bitangent = normalize(-dp1 * duv2.x + dp2 * duv1.x);
        N = normalize(
            tangent * (sampledNormal.x * normalScale)
            + bitangent * (sampledNormal.y * normalScale)
            + geometricNormal * sampledNormal.z
        );
    }

    let sampledMetallicRoughness = textureSample(metallicRoughnessTexture, metallicRoughnessSampler, input.uv);
    let metallic = clamp(object.tint.w * sampledMetallicRoughness.b, 0.0, 1.0);
    let roughness = clamp(object.params.w * sampledMetallicRoughness.g, 0.04, 1.0);
    let occlusion = mix(1.0, textureSample(occlusionTexture, occlusionSampler, input.uv).r, object.params2.y);
    let emissive = object.params.rgb * textureSample(emissiveTexture, emissiveSampler, input.uv).rgb;

    let V = normalize(frame.cameraPosition.xyz - input.world);
    let L = normalize(frame.sunDirection.xyz);
    let H = normalize(V + L);
    let NdotL = max(dot(N, L), 0.0);
    let NdotV = max(dot(N, V), 0.0);
    let F0 = mix(vec3<f32>(0.04), albedo, metallic);
    let F = fresnelSchlick(max(dot(H, V), 0.0), F0);
    let D = distributionGGX(N, H, roughness);
    let G = geometrySmith(N, V, L, roughness);
    let specular = (D * G * F) / max(4.0 * NdotV * NdotL, 1e-5);
    let kd = (vec3<f32>(1.0) - F) * (1.0 - metallic);
    let shadow = shadowFactor(input.world, N);
    let direct = (kd * albedo + specular) * frame.sunColor.rgb * NdotL * shadow;

    let skyAmbient = mix(frame.horizonColor.rgb, frame.backgroundColor.rgb, N.y * 0.5 + 0.5) + vec3<f32>(0.12);
    var ambient =
        (albedo * skyAmbient * occlusion * (1.0 - metallic) + F0 * skyAmbient * occlusion * 0.35)
        * frame.sunDirection.w;

    if frame.shadowParams.w > 0.5 {
        let envDiffuse = textureSampleLevel(environmentTexture, environmentSampler, equirectUV(N), 3.0).rgb;
        let reflected = reflect(-V, N);
        let envSpecular =
            textureSampleLevel(environmentTexture, environmentSampler, equirectUV(reflected), roughness * 6.0).rgb;
        ambient =
            (albedo * envDiffuse * occlusion * (1.0 - metallic)
             + envSpecular * F0 * occlusion * (0.35 + (1.0 - roughness) * 0.5))
            * 1.2;
    }
    let rim = pow(1.0 - NdotV, 3.0) * 0.04 * albedo;
    var color = direct + ambient + emissive + rim;

    return vec4<f32>(color, 1.0);
}

"""

/// Post-processing module: HDR bloom, ACES tone mapping, color grade and vignette.
module internal PostShader =
    let source =
        """
struct PostUniforms {
    texelSize: vec2<f32>,
    threshold: f32,
    softKnee: f32,
    direction: vec2<f32>,
    intensity: f32,
    exposure: f32,
    vignette: f32,
    saturation: f32,
    contrast: f32,
    padding: f32,
};

@group(0) @binding(0) var<uniform> post: PostUniforms;
@group(0) @binding(1) var sourceTexture: texture_2d<f32>;
@group(0) @binding(2) var sourceSampler: sampler;
@group(0) @binding(3) var bloomTexture: texture_2d<f32>;
@group(0) @binding(4) var bloomSampler: sampler;
@group(0) @binding(5) var aoTexture: texture_2d<f32>;
@group(0) @binding(6) var aoSampler: sampler;

struct FullscreenOutput {
    @builtin(position) clip: vec4<f32>,
    @location(0) uv: vec2<f32>,
};

@vertex
fn fullscreen_vertex(@builtin(vertex_index) index: u32) -> FullscreenOutput {
    var positions = array<vec2<f32>, 3>(
        vec2<f32>(-1.0, -1.0),
        vec2<f32>(3.0, -1.0),
        vec2<f32>(-1.0, 3.0)
    );

    let position = positions[index];
    var output: FullscreenOutput;
    output.clip = vec4<f32>(position, 0.0, 1.0);
    output.uv = vec2<f32>(position.x * 0.5 + 0.5, 0.5 - position.y * 0.5);
    return output;
}

@fragment
fn bloom_bright_fragment(input: FullscreenOutput) -> @location(0) vec4<f32> {
    let color = textureSample(sourceTexture, sourceSampler, input.uv).rgb;
    let luminance = dot(color, vec3<f32>(0.2126, 0.7152, 0.0722));
    let knee = max(post.softKnee, 1e-4);
    let soft = clamp((luminance - post.threshold + knee) / (2.0 * knee), 0.0, 1.0);
    let contribution = max(soft * soft * knee, luminance - post.threshold) / max(luminance, 1e-4);
    return vec4<f32>(color * contribution, 1.0);
}

@fragment
fn blur_fragment(input: FullscreenOutput) -> @location(0) vec4<f32> {
    let step = post.texelSize * post.direction;

    var color = textureSample(sourceTexture, sourceSampler, input.uv).rgb * 0.227027;
    color = color + textureSample(sourceTexture, sourceSampler, input.uv + step * 1.384615).rgb * 0.316216;
    color = color + textureSample(sourceTexture, sourceSampler, input.uv - step * 1.384615).rgb * 0.316216;
    color = color + textureSample(sourceTexture, sourceSampler, input.uv + step * 3.230769).rgb * 0.070270;
    color = color + textureSample(sourceTexture, sourceSampler, input.uv - step * 3.230769).rgb * 0.070270;

    return vec4<f32>(color, 1.0);
}

fn acesFilm(x: vec3<f32>) -> vec3<f32> {
    let a = 2.51;
    let b = 0.03;
    let c = 2.43;
    let d = 0.59;
    let e = 0.14;
    return clamp((x * (a * x + b)) / (x * (c * x + d) + e), vec3<f32>(0.0), vec3<f32>(1.0));
}

@fragment
fn composite_fragment(input: FullscreenOutput) -> @location(0) vec4<f32> {
    let hdr = textureSample(sourceTexture, sourceSampler, input.uv).rgb;
    let bloom = textureSample(bloomTexture, bloomSampler, input.uv).rgb;
    let ao = textureSample(aoTexture, aoSampler, input.uv).r;
    var color = hdr * mix(1.0, ao, 0.85) + bloom * post.intensity;

    color = acesFilm(color * post.exposure);

    let luminance = dot(color, vec3<f32>(0.2126, 0.7152, 0.0722));
    color = mix(vec3<f32>(luminance), color, post.saturation);
    color = (color - vec3<f32>(0.5)) * post.contrast + vec3<f32>(0.5);

    let distance = length(input.uv - vec2<f32>(0.5));
    let vignette = (1.0 - smoothstep(0.30, 0.85, distance)) * post.vignette;
    color = color * (1.0 - vignette);

    return vec4<f32>(clamp(color, vec3<f32>(0.0), vec3<f32>(1.0)), 1.0);
}
"""

/// Screen-space ambient occlusion sampled from the MSAA depth buffer.
module internal SsaoShader =
    let source =
        """
struct SsaoUniforms {
    inverseViewProjection: mat4x4<f32>,
    viewProjection: mat4x4<f32>,
    resolution: vec2<f32>,
    radius: f32,
    bias: f32,
    intensity: f32,
};

@group(0) @binding(0) var<uniform> ssao: SsaoUniforms;
@group(0) @binding(1) var depthTexture: texture_depth_multisampled_2d;

struct FullscreenOutput {
    @builtin(position) clip: vec4<f32>,
    @location(0) uv: vec2<f32>,
};

@vertex
fn fullscreen_vertex(@builtin(vertex_index) index: u32) -> FullscreenOutput {
    var positions = array<vec2<f32>, 3>(
        vec2<f32>(-1.0, -1.0),
        vec2<f32>(3.0, -1.0),
        vec2<f32>(-1.0, 3.0)
    );

    let position = positions[index];
    var output: FullscreenOutput;
    output.clip = vec4<f32>(position, 0.0, 1.0);
    output.uv = vec2<f32>(position.x * 0.5 + 0.5, 0.5 - position.y * 0.5);
    return output;
}

fn worldFromDepth(uv: vec2<f32>, depth: f32) -> vec3<f32> {
    let clip = vec4<f32>(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0, depth, 1.0);
    let world = ssao.inverseViewProjection * clip;
    return world.xyz / world.w;
}

fn hash(p: vec2<f32>) -> f32 {
    return fract(sin(dot(p, vec2<f32>(12.9898, 78.233))) * 43758.5453);
}

@fragment
fn ssao_fragment(input: FullscreenOutput) -> @location(0) vec4<f32> {
    let coords = vec2<i32>(input.uv * ssao.resolution);
    let depth = textureLoad(depthTexture, coords, 0);

    if depth >= 1.0 {
        return vec4<f32>(1.0);
    }

    let p = worldFromDepth(input.uv, depth);
    let texel = 1.0 / ssao.resolution;
    let depthR = textureLoad(depthTexture, vec2<i32>((input.uv + vec2<f32>(texel.x, 0.0)) * ssao.resolution), 0);
    let depthU = textureLoad(depthTexture, vec2<i32>((input.uv + vec2<f32>(0.0, texel.y)) * ssao.resolution), 0);
    let pr = worldFromDepth(input.uv + vec2<f32>(texel.x, 0.0), depthR);
    let pu = worldFromDepth(input.uv + vec2<f32>(0.0, texel.y), depthU);
    let n = normalize(cross(pr - p, pu - p));

    let up = select(vec3<f32>(0.0, 1.0, 0.0), vec3<f32>(1.0, 0.0, 0.0), abs(n.y) > 0.9);
    let tangent = normalize(cross(up, n));
    let bitangent = cross(n, tangent);
    let angle = hash(input.uv) * 6.283185;
    let rotation = mat2x2<f32>(cos(angle), -sin(angle), sin(angle), cos(angle));

    var kernel = array<vec3<f32>, 12>(
        vec3<f32>(0.12, 0.08, 0.92),
        vec3<f32>(-0.18, 0.24, 0.78),
        vec3<f32>(0.31, -0.14, 0.72),
        vec3<f32>(-0.42, -0.30, 0.58),
        vec3<f32>(0.56, 0.12, 0.48),
        vec3<f32>(-0.08, 0.61, 0.52),
        vec3<f32>(0.22, -0.58, 0.44),
        vec3<f32>(-0.63, 0.18, 0.34),
        vec3<f32>(0.73, -0.36, 0.28),
        vec3<f32>(-0.28, -0.74, 0.30),
        vec3<f32>(0.44, 0.52, 0.22),
        vec3<f32>(-0.71, -0.10, 0.20)
    );

    var occlusion = 0.0;

    for (var i = 0; i < 12; i = i + 1) {
        let sample = kernel[i];
        let sampleDir = vec3<f32>(rotation * sample.xy, sample.z);
        let samplePos = p + (tangent * sampleDir.x + bitangent * sampleDir.y + n * sampleDir.z) * ssao.radius;
        let clip = ssao.viewProjection * vec4<f32>(samplePos, 1.0);

        if clip.w > 0.0 {
            let ndc = clip.xyz / clip.w;
            let suv = vec2<f32>(ndc.x * 0.5 + 0.5, 0.5 - ndc.y * 0.5);

            if suv.x > 0.0 && suv.x < 1.0 && suv.y > 0.0 && suv.y < 1.0 {
                let sampleDepth = textureLoad(depthTexture, vec2<i32>(suv * ssao.resolution), 0);
                let sampleWorld = worldFromDepth(suv, sampleDepth);
                let rangeCheck = smoothstep(0.0, 1.0, ssao.radius / max(distance(p, sampleWorld), 1e-4));

                if sampleWorld.z < samplePos.z - ssao.bias {
                    occlusion = occlusion + rangeCheck;
                }
            }
        }
    }

    let ao = clamp(1.0 - (occlusion / 12.0) * ssao.intensity, 0.0, 1.0);
    return vec4<f32>(ao, ao, ao, 1.0);
}
"""
