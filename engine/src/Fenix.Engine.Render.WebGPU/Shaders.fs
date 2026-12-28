namespace Fenix.Engine.Render.WebGPU

/// All scene pipelines share one WGSL module: the sky, the procedural ground grid, the shadow
/// casters and the shaded mesh pass. Entry points are selected per pipeline. The camera uses
/// reversed depth (near 1, far 0); color output is scene-linear HDR for `HdrOutputPass`.
module internal SceneShader =
    let source =
        SpecularAa.wgsl
        + """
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
    // Reversed depth: the far plane is 0, so the sky only fills pixels no geometry covered.
    output.clip = vec4<f32>(position, 0.0, 1.0);
    output.uv = position * 0.5 + 0.5;
    return output;
}

@fragment
fn sky_fragment(input: SkyOutput) -> @location(0) vec4<f32> {
    if frame.shadowParams.w > 0.5 {
        let ndc = vec2<f32>(input.uv.x * 2.0 - 1.0, input.uv.y * 2.0 - 1.0);
        let farClip = vec4<f32>(ndc, 0.5, 1.0);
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
    // The floor receives the sun's shadow, so floating geometry reads grounded.
    let shade = 1.0 - shadowFactor(input.world, vec3<f32>(0.0, 1.0, 0.0));
    let floorAlpha = fade * (0.45 + 0.4 * shade);
    let alpha = clamp(floorAlpha + lineAlpha * (1.0 - floorAlpha), 0.0, 1.0);
    let shadedFloor = floorColor * (1.0 - 0.75 * shade);
    let color = (shadedFloor * floorAlpha + lineColor * lineAlpha * (1.0 - floorAlpha)) / max(alpha, 1e-4);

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
    let roughness = specularRoughness(clamp(object.params.w * sampledMetallicRoughness.g, 0.04, 1.0), N);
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
    let lit = direct + ambient + emissive + rim;
    let fogAmount = smoothstep(frame.fogParams.x, max(frame.fogParams.y, frame.fogParams.x + 1e-3), length(input.world - frame.cameraPosition.xyz)) * frame.fogParams.z;
    let color = mix(lit, frame.horizonColor.rgb, clamp(fogAmount, 0.0, 1.0));

    return vec4<f32>(color, 1.0);
}

"""
