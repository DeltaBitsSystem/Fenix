namespace Fenix.Engine.Render.WebGPU

open System
open System.Numerics
open Fenix.Gpu

/// A second, wider and coarser map for static casters only, sampled where the main map ends. It
/// keeps distant geometry shadowed without spreading the main map's texels over a larger area.
type WideShadowCascade =
    {
        Resolution: int
        /// Vertex entry of the caster shader that projects with the wide light view-projection.
        VertexEntry: string
    }

/// A map of its own for the casters that move, meant to be fitted to what the camera sees (`DirectionalLight.fit`).
/// The main map then holds static casters alone and is drawn once, so its texels can stay large without blurring the
/// contact shadows of small moving things.
type MovingShadowMap =
    {
        Resolution: int
        /// Vertex entry of the caster shader that projects with the fitted light view-projection.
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
        /// Moving casters go to this map instead of on top of the static depth, which then needs no copy a frame.
        Moving: MovingShadowMap option
    }

    static member Default =
        { Resolution = 2048
          DepthBias = 2
          SlopeScale = 2f
          CacheStatic = true
          Wide = None
          Moving = None }

/// Which casters a shadow pass asks its caller to draw.
[<RequireQualifiedAccess>]
type ShadowCasters =
    /// Geometry that does not move: rendered into the cache once, until `InvalidateStatic`.
    | Static
    /// Geometry drawn every frame: on top of the restored static depth, or in the moving map when there is one.
    | Dynamic
    /// Static geometry for the wide cascade: drawn when the static casters are, never per frame.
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

    /// Size steps of a fitted map. A map that followed the camera's zoom exactly would change its texels every frame,
    /// and shadow edges would crawl.
    [<Literal>]
    let private FitStep = 1.25f

    /// Orthographic light view-projection just wide enough for `points`, the corners of what must receive shadows.
    /// A caster outside them still lands in the map wherever its shadow reaches them; `reach` is how far toward the
    /// light such a caster may stand. Extents grow in steps and the origin moves in whole texels.
    let fit (towardLight: Vector3) (points: ReadOnlySpan<Vector3>) (reach: float32) (resolution: int) =
        let direction = Vector3.Normalize towardLight

        let up =
            if abs direction.Y > 0.99f then
                Vector3.UnitZ
            else
                Vector3.UnitY

        let view = Matrix4x4.CreateLookAt(direction, Vector3.Zero, up)
        let mutable low = Vector3(Single.MaxValue)
        let mutable high = Vector3(Single.MinValue)

        for index = 0 to points.Length - 1 do
            let point = Vector3.Transform(points[index], view)
            low <- Vector3.Min(low, point)
            high <- Vector3.Max(high, point)

        if points.IsEmpty then
            low <- Vector3(-1f)
            high <- Vector3.One

        // Two texels of room for the snap below and the receiver's filter.
        let room = float32 (max 8 resolution) / float32 (max 8 resolution - 4)

        let axis low high =
            let wanted = max 1f ((high - low) * room)
            let size = MathF.Pow(FitStep, MathF.Ceiling(MathF.Log wanted / MathF.Log FitStep))
            let texel = size / float32 (max 1 resolution)
            let centre = MathF.Round((low + high) * 0.5f / texel) * texel
            struct (centre - size * 0.5f, centre + size * 0.5f)

        let struct (left, right) = axis low.X high.X
        let struct (bottom, top) = axis low.Y high.Y

        // The view looks down -z: nearer to the light is a larger z.
        view
        * Matrix4x4.CreateOrthographicOffCenter(left, right, bottom, top, -high.Z - reach, -low.Z + 1f)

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
/// wide cascade's `texture_depth_2d` when `Wide` is set, binding 3: the moving map's when `Moving` is set). Caster attachments and receiver bindings are separate, so
/// the map is never sampled while it is written. `Passes` are the shadow's part of a frame and `Received` what
/// the passes that bind `ReceiverGroup` read.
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
            gpu.CreateTexture(TextureSpec.create "shadow map" resolution resolution TextureFormat.Depth32Float mapUsage)
        )

    let cache =
        if settings.CacheStatic && settings.Moving.IsNone then
            Some(
                owner.Own(
                    gpu.CreateTexture(
                        TextureSpec.create
                            "shadow static cache"
                            resolution
                            resolution
                            TextureFormat.Depth32Float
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
                        TextureFormat.Depth32Float
                        (TextureUsage.RenderAttachment
                         ||| TextureUsage.TextureBinding
                         ||| TextureUsage.CopySrc)
                )
            ))

    let movingMap =
        settings.Moving
        |> Option.map (fun moving ->
            let size = max 16 moving.Resolution

            owner.Own(
                gpu.CreateTexture(TextureSpec.create "shadow moving map" size size TextureFormat.Depth32Float mapUsage)
            ))

    let receiverLayout =
        owner.Own(
            gpu.CreateBindGroupLayout(
                "shadow receiver",
                [| BindGroupLayouts.depthTexture 0u ShaderStage.Fragment
                   BindGroupLayouts.comparisonSampler 1u ShaderStage.Fragment
                   if wideMap.IsSome then
                       BindGroupLayouts.depthTexture 2u ShaderStage.Fragment
                   if movingMap.IsSome then
                       BindGroupLayouts.depthTexture 3u ShaderStage.Fragment |]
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
                   | None -> ()
                   match movingMap with
                   | Some moving -> BindGroups.texture 3u moving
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
                    (DepthStencilSpec.depth TextureFormat.Depth32Float true CompareFunction.Less
                     |> DepthStencilSpec.withBias settings.DepthBias settings.SlopeScale)
                |> RenderPipelineSpec.withVertexBuffers vertexBuffers
            )
        )

    let pipeline = casterPipeline "shadow caster" vertexEntry

    let widePipeline =
        settings.Wide
        |> Option.map (fun wide -> casterPipeline "shadow wide caster" wide.VertexEntry)

    let movingPipeline =
        settings.Moving
        |> Option.map (fun moving -> casterPipeline "shadow moving caster" moving.VertexEntry)

    let mutable staticReady = false
    let mutable wideReady = wideMap.IsNone
    let mutable disposed = false

    let ensureLive () =
        if disposed then
            raise (ObjectDisposedException(nameof DirectionalShadowPass))

    member _.Settings = settings
    member _.Resolution = resolution
    member _.TexelSize = 1f / float32 resolution
    member _.Map = map
    member _.WideMap = wideMap
    member _.MovingMap = movingMap
    member _.ReceiverLayout = receiverLayout
    member _.ReceiverGroup = receiverGroup
    member _.Pipeline = pipeline

    /// Has the static casters drawn again (the static geometry or the light moved).
    member _.InvalidateStatic() =
        staticReady <- false
        wideReady <- wideMap.IsNone

    /// The textures behind `ReceiverGroup`.
    member _.Received =
        [ if movingMap.IsSome then
              FrameTexture.Kept map
          else
              FrameTexture.Redrawn map
          yield! wideMap |> Option.map FrameTexture.Kept |> Option.toList
          yield! movingMap |> Option.map FrameTexture.Redrawn |> Option.toList ]

    /// Every pass the settings call for, in order. `draw` binds its groups and draws the casters it is asked for; the
    /// pipeline is set. Static casters are asked for once, until `InvalidateStatic`.
    member _.Passes<'Frame>(draw: ShadowCasters -> 'Frame -> RenderPass -> unit) : FramePass<'Frame> list =
        ensureLive ()

        let cast name depth (pipeline: GpuRenderPipeline) casters finished =
            FramePass.draw name [] (Some depth) (fun frame pass ->
                pass.SetPipeline pipeline
                draw casters frame pass
                finished ())
            |> FramePass.inStage "shadow"

        let fresh texture = FrameDepth.clear texture 1f

        let still texture =
            cast "shadow static" (fresh (FrameTexture.Kept texture)) pipeline ShadowCasters.Static (fun () ->
                staticReady <- true)
            |> FramePass.onlyWhen (fun _ -> not staticReady)

        [ match movingMap, cache with
          | Some _, _ -> still map
          | None, Some cached -> still cached
          | None, None -> ()

          match wideMap, widePipeline with
          | Some wide, Some widePipeline ->
              cast "shadow wide" (fresh (FrameTexture.Kept wide)) widePipeline ShadowCasters.WideStatic (fun () ->
                  wideReady <- true)
              |> FramePass.onlyWhen (fun _ -> not wideReady)
          | _ -> ()

          match movingMap, movingPipeline, cache with
          | Some moving, Some movingPipeline, _ ->
              cast "shadow moving" (fresh (FrameTexture.Redrawn moving)) movingPipeline ShadowCasters.Dynamic ignore
          | _, _, Some cached ->
              let target = FrameTexture.Redrawn map

              FramePass.copy "shadow restore" (FrameTexture.Kept cached) target
              |> FramePass.inStage "shadow"

              cast "shadow" (FrameDepth.load target) pipeline ShadowCasters.Dynamic ignore
          | _ -> cast "shadow" (fresh (FrameTexture.Redrawn map)) pipeline ShadowCasters.Dynamic ignore ]

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                (owner :> IDisposable).Dispose()
