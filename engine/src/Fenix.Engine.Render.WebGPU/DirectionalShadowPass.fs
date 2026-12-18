namespace Fenix.Engine.Render.WebGPU

open System
open System.Numerics
open Fenix.Gpu
open Silk.NET.WebGPU

/// A second, wider and coarser map for static casters only, sampled where the main map ends. It
/// keeps distant geometry shadowed without spreading the main map's texels over a larger area.
type WideShadowCascade =
    {
        Resolution: int
        /// Vertex entry of the caster shader that projects with the wide light view-projection.
        VertexEntry: string
    }

type DirectionalShadowSettings =
    {
        Resolution: int
        /// Constant raster depth bias, in depth-buffer units.
        DepthBias: int
        /// Raster bias proportional to the caster's depth slope.
        SlopeScale: float32
        /// Keep static casters in a cached map that each frame copies instead of re-rasterizing.
        CacheStatic: bool
        Wide: WideShadowCascade option
    }

    static member Default =
        { Resolution = 2048
          DepthBias = 2
          SlopeScale = 2f
          CacheStatic = true
          Wide = None }

/// Which casters a shadow pass draws.
[<RequireQualifiedAccess>]
type ShadowCasters =
    /// Geometry that does not move: rendered into the cache once, until `InvalidateStatic`.
    | Static
    /// Geometry drawn every frame on top of the restored static depth.
    | Dynamic
    /// Static geometry for the wide cascade: drawn once with the static casters, never per frame.
    | WideStatic

[<RequireQualifiedAccess>]
module DirectionalLight =
    /// Orthographic light view-projection covering a sphere of `radius` around `center`, seen from
    /// `towardLight` (the direction from the scene to the light). Depth is the standard [0, 1].
    let viewProjection (towardLight: Vector3) (center: Vector3) (radius: float32) =
        let direction = Vector3.Normalize towardLight

        let up =
            if abs direction.Y > 0.99f then
                Vector3.UnitZ
            else
                Vector3.UnitY

        let radius = max 1e-3f radius
        let eye = center + direction * (radius * 2f)
        let view = Matrix4x4.CreateLookAt(eye, center, up)

        let projection =
            Matrix4x4.CreateOrthographicOffCenter(-radius, radius, -radius, radius, 0f, radius * 4f)

        Matrix4x4.Multiply(view, projection)

    /// `viewProjection` snapped to whole shadow-map texels, so a moving center does not make shadow
    /// edges shimmer.
    let stableViewProjection (towardLight: Vector3) (center: Vector3) (radius: float32) (resolution: int) =
        let mutable matrix = viewProjection towardLight center radius
        let origin = Vector4.Transform(Vector4(0f, 0f, 0f, 1f), matrix)
        let half = float32 (max 1 resolution) * 0.5f
        let x = origin.X * half
        let y = origin.Y * half
        matrix.M41 <- matrix.M41 + (MathF.Round x - x) / half
        matrix.M42 <- matrix.M42 + (MathF.Round y - y) / half
        matrix

/// A directional shadow map with an optional static cache and an optional wide static cascade.
/// Casters render with the caller's shader and bind group layouts; receivers bind `ReceiverGroup`
/// (binding 0: `texture_depth_2d`, binding 1: `sampler_comparison` with `LessEqual`, binding 2: the
/// wide cascade's `texture_depth_2d` when `Wide` is set). Caster attachments and receiver bindings are separate, so
/// the map is never sampled while it is written.
[<Sealed>]
type DirectionalShadowPass
    (
        gpu: GpuDevice,
        settings: DirectionalShadowSettings,
        shader: GpuShader,
        vertexEntry: string,
        vertexBuffers: VertexBufferSpec[],
        casterLayouts: GpuBindGroupLayout[]
    ) =
    let resolution = max 16 settings.Resolution
    let owner = new GpuOwner()

    let mapUsage =
        TextureUsage.RenderAttachment
        ||| TextureUsage.TextureBinding
        ||| TextureUsage.CopyDst
        ||| TextureUsage.CopySrc

    let map =
        owner.Own(
            gpu.CreateTexture(TextureSpec.create "shadow map" resolution resolution TextureFormat.Depth32float mapUsage)
        )

    let cache =
        if settings.CacheStatic then
            Some(
                owner.Own(
                    gpu.CreateTexture(
                        TextureSpec.create
                            "shadow static cache"
                            resolution
                            resolution
                            TextureFormat.Depth32float
                            (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
                    )
                )
            )
        else
            None

    let sampler =
        owner.Own(gpu.CreateSampler("shadow comparison", SamplerSpec.comparison))

    let wideMap =
        settings.Wide
        |> Option.map (fun wide ->
            let size = max 16 wide.Resolution

            owner.Own(
                gpu.CreateTexture(
                    TextureSpec.create
                        "shadow wide cascade"
                        size
                        size
                        TextureFormat.Depth32float
                        (TextureUsage.RenderAttachment
                         ||| TextureUsage.TextureBinding
                         ||| TextureUsage.CopySrc)
                )
            ))

    let receiverLayout =
        owner.Own(
            gpu.CreateBindGroupLayout(
                "shadow receiver",
                [| BindGroupLayouts.depthTexture 0u ShaderStage.Fragment
                   BindGroupLayouts.comparisonSampler 1u ShaderStage.Fragment
                   if wideMap.IsSome then
                       BindGroupLayouts.depthTexture 2u ShaderStage.Fragment |]
            )
        )

    let receiverGroup =
        owner.Own(
            gpu.CreateBindGroup(
                "shadow receiver",
                receiverLayout,
                [| BindGroups.texture 0u map
                   BindGroups.sampler 1u sampler
                   match wideMap with
                   | Some wide -> BindGroups.texture 2u wide
                   | None -> () |]
            )
        )

    let pipelineLayout =
        owner.Own(gpu.CreatePipelineLayout("shadow caster", casterLayouts))

    let casterPipeline label entry =
        owner.Own(
            gpu.CreateRenderPipeline(
                RenderPipelineSpec.depthOnly
                    label
                    pipelineLayout
                    shader
                    entry
                    (DepthStencilSpec.depth TextureFormat.Depth32float true CompareFunction.Less
                     |> DepthStencilSpec.withBias settings.DepthBias settings.SlopeScale)
                |> RenderPipelineSpec.withVertexBuffers vertexBuffers
            )
        )

    let pipeline = casterPipeline "shadow caster" vertexEntry

    let widePipeline =
        settings.Wide
        |> Option.map (fun wide -> casterPipeline "shadow wide caster" wide.VertexEntry)

    let mutable staticReady = false
    let mutable disposed = false

    let ensureLive () =
        if disposed then
            raise (ObjectDisposedException(nameof DirectionalShadowPass))

    member _.Settings = settings
    member _.Resolution = resolution
    member _.TexelSize = 1f / float32 resolution
    member _.Map = map
    member _.WideMap = wideMap
    member _.ReceiverLayout = receiverLayout
    member _.ReceiverGroup = receiverGroup
    member _.Pipeline = pipeline

    /// True once static casters are cached and still valid.
    member _.StaticReady = settings.CacheStatic && staticReady

    /// Forces the static casters to be drawn again (the static geometry or the light moved).
    member _.InvalidateStatic() = staticReady <- false

    /// Begins a caster pass with the pipeline set. `Static` clears and fills the cache; `Dynamic`
    /// restores the cache into the map (or clears it when there is no cache) and draws on top.
    /// `WideStatic` clears and fills the wide cascade. The caller binds its groups, draws and calls `End`.
    member _.Begin(encoder: GpuEncoder, casters: ShadowCasters) : RenderPass =
        ensureLive ()

        match casters, cache, wideMap, widePipeline with
        | ShadowCasters.Static, Some cached, _, _ ->
            staticReady <- true

            let pass =
                encoder.BeginDepthPass(DepthAttachment.clear cached.View 1f StoreOp.Store)

            pass.SetPipeline pipeline
            pass
        | ShadowCasters.Static, None, _, _ -> invalidOp "Static shadow casters need CacheStatic = true."
        | ShadowCasters.Dynamic, Some cached, _, _ when staticReady ->
            encoder.CopyTexture(cached, map)
            let pass = encoder.BeginDepthPass(DepthAttachment.load map.View StoreOp.Store)
            pass.SetPipeline pipeline
            pass
        | ShadowCasters.Dynamic, _, _, _ ->
            let pass = encoder.BeginDepthPass(DepthAttachment.clear map.View 1f StoreOp.Store)
            pass.SetPipeline pipeline
            pass
        | ShadowCasters.WideStatic, _, Some wide, Some widePass ->
            let pass = encoder.BeginDepthPass(DepthAttachment.clear wide.View 1f StoreOp.Store)
            pass.SetPipeline widePass
            pass
        | ShadowCasters.WideStatic, _, _, _ -> invalidOp "Wide shadow casters need a Wide cascade in the settings."

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                (owner :> IDisposable).Dispose()
