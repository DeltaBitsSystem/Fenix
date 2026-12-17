namespace Fenix.Engine.Core

open System
open System.Numerics

[<Struct>]
type Camera =
    { Position: Vector3
      Target: Vector3
      Up: Vector3
      FieldOfView: float32
      NearPlane: float32
      FarPlane: float32 }

    static member Default =
        { Position = Vector3(7f, 5f, 9f)
          Target = Vector3(0f, 1f, 0f)
          Up = Vector3.UnitY
          FieldOfView = Math.radians 55f
          NearPlane = 0.1f
          FarPlane = 300f }

    member this.View = Matrix4x4.CreateLookAt(this.Position, this.Target, this.Up)

    member this.Projection(aspect: float32) =
        Matrix4x4.CreatePerspectiveFieldOfView(this.FieldOfView, max 0.01f aspect, this.NearPlane, this.FarPlane)

    member this.ViewProjection(aspect: float32) =
        Matrix4x4.Multiply(this.View, this.Projection aspect)

    /// Perspective projection with reversed depth: near maps to 1, far to 0.
    member this.ReversedProjection(aspect: float32) =
        Projection.reversed (this.Projection aspect)

    member this.ReversedViewProjection(aspect: float32) =
        Matrix4x4.Multiply(this.View, this.ReversedProjection aspect)

[<Struct>]
type Transform =
    { Position: Vector3
      Rotation: Quaternion
      Scale: Vector3 }

    static member Identity =
        { Position = Vector3.Zero
          Rotation = Quaternion.Identity
          Scale = Vector3.One }

    static member At(position: Vector3) =
        { Transform.Identity with
            Position = position }

    member this.Matrix =
        Matrix4x4.CreateScale(this.Scale)
        * Matrix4x4.CreateFromQuaternion(this.Rotation)
        * Matrix4x4.CreateTranslation(this.Position)

[<Struct>]
type Vertex =
    { Position: Vector3
      Normal: Vector3
      Uv: Vector2 }

type Mesh =
    { Vertices: Vertex[]
      Indices: uint32[]
      BoundsRadius: float32 }

type TextureWrap =
    | Repeat
    | MirroredRepeat
    | ClampToEdge

type TextureFilter =
    | Nearest
    | Linear

type TextureColorSpace =
    | Srgb
    | Linear

[<Struct>]
type TextureSampler =
    { WrapU: TextureWrap
      WrapV: TextureWrap
      MinFilter: TextureFilter
      MagFilter: TextureFilter }

    static member Default =
        { WrapU = Repeat
          WrapV = Repeat
          MinFilter = TextureFilter.Linear
          MagFilter = TextureFilter.Linear }

/// RGBA8 pixels, top-down. The renderer uploads this through WebGPU; the engine
/// core never touches the GPU or the filesystem.
type Texture =
    { Id: string
      Width: int
      Height: int
      Mips: byte[] list
      Sampler: TextureSampler
      ColorSpace: TextureColorSpace }

/// One glTF-style PBR material channel set. Missing channels fall back to a
/// neutral texture, so the shader can always sample every channel.
type TextureSet =
    { BaseColor: Texture option
      Normal: Texture option
      MetallicRoughness: Texture option
      Occlusion: Texture option
      Emissive: Texture option }

[<Struct>]
type Material =
    { Albedo: Vector3
      Emissive: Vector3
      Metallic: float32
      Roughness: float32
      NormalScale: float32
      OcclusionStrength: float32
      Textures: TextureSet option }

    static member Diffuse(color: Vector3) =
        { Albedo = color
          Emissive = Vector3.Zero
          Metallic = 0f
          Roughness = 0.6f
          NormalScale = 1f
          OcclusionStrength = 1f
          Textures = None }

[<Struct>]
type SceneObject =
    { Mesh: Mesh
      Transform: Transform
      Material: Material }

[<Struct>]
type GridSettings =
    { MinorColor: Vector3
      MajorColor: Vector3
      AxisColor: Vector3
      Extent: float32
      FadeStart: float32
      FadeEnd: float32
      Strength: float32 }

    static member Default =
        { MinorColor = Vector3(0.22f, 0.27f, 0.34f)
          MajorColor = Vector3(0.35f, 0.42f, 0.52f)
          AxisColor = Vector3(0.20f, 0.75f, 0.85f)
          Extent = 120f
          FadeStart = 18f
          FadeEnd = 75f
          Strength = 1f }

[<Struct>]
type FogSettings =
    { Start: float32
      End: float32
      Strength: float32 }

    static member Default =
        { Start = 25f
          End = 110f
          Strength = 0.55f }

    static member None = { Start = 0f; End = 0f; Strength = 0f }

/// Directional shadow volume. The renderer fits an orthographic projection
/// around Center and Extent; the game decides what matters.
type ShadowSettings =
    { Center: Vector3
      Extent: float32
      Bias: float32 }

type Environment =
    { Texture: Texture option
      Intensity: float32 }

type Scene =
    { Camera: Camera
      Objects: SceneObject[]
      Grid: GridSettings option
      Fog: FogSettings
      Ambient: float32
      SunDirection: Vector3
      SunColor: Vector3
      SkyColor: Vector3
      HorizonColor: Vector3
      Shadow: ShadowSettings option
      Environment: Environment option }

    static member Empty =
        { Camera = Camera.Default
          Objects = [||]
          Grid = Some GridSettings.Default
          Fog = FogSettings.Default
          Ambient = 0.28f
          SunDirection = Vector3.Normalize(Vector3(0.45f, 0.8f, 0.35f))
          SunColor = Vector3(1.0f, 0.94f, 0.82f)
          SkyColor = Vector3(0.035f, 0.055f, 0.10f)
          HorizonColor = Vector3(0.16f, 0.22f, 0.34f)
          Shadow = None
          Environment = None }
