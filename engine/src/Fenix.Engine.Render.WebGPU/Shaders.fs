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
};

struct ObjectUniforms {
    model: mat4x4<f32>,
    normalMatrix: mat3x3<f32>,
    tint: vec4<f32>,
    params: vec4<f32>,
};

@group(0) @binding(0) var<uniform> frame: FrameUniforms;
@group(1) @binding(0) var<uniform> object: ObjectUniforms;

struct VertexInput {
    @location(0) position: vec3<f32>,
    @location(1) normal: vec3<f32>,
};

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
};

@vertex
fn cube_vertex(input: VertexInput) -> CubeOutput {
    let world = object.model * vec4<f32>(input.position, 1.0);

    var output: CubeOutput;
    output.clip = frame.viewProjection * world;
    output.normal = normalize(object.normalMatrix * input.normal);
    output.world = world.xyz;
    return output;
}

@fragment
fn cube_fragment(input: CubeOutput) -> @location(0) vec4<f32> {
    let normal = normalize(input.normal);
    let lightDirection = normalize(frame.sunDirection.xyz);
    let viewDirection = normalize(frame.cameraPosition.xyz - input.world);
    let halfway = normalize(lightDirection + viewDirection);

    let diffuse = max(dot(normal, lightDirection), 0.0);
    let specular = pow(max(dot(normal, halfway), 0.0), 64.0) * 0.45;
    let rim = pow(1.0 - max(dot(normal, viewDirection), 0.0), 3.0) * 0.12;

    let albedo = object.tint.rgb;
    let metallic = object.tint.w;
    let roughness = object.params.w;
    let skyAmbient = mix(frame.horizonColor.rgb, frame.backgroundColor.rgb, normal.y * 0.5 + 0.5) * 0.45;
    let direct = frame.sunColor.rgb * diffuse;

    let diffuseColor = albedo * (direct + vec3<f32>(frame.sunDirection.w) + skyAmbient);
    let specularColor = mix(vec3<f32>(1.0), albedo, metallic) * specular * (1.0 - roughness * 0.75);
    let emissive = object.params.rgb;

    var color = diffuseColor + specularColor + emissive + albedo * rim;

    let distanceToCamera = length(input.world - frame.cameraPosition.xyz);
    let fog = smoothstep(frame.fogParams.x, frame.fogParams.y, distanceToCamera) * frame.fogParams.z;
    color = mix(color, frame.horizonColor.rgb, fog);

    return vec4<f32>(color, 1.0);
}
"""
