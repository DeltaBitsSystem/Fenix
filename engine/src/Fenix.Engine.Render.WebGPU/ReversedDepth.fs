namespace Fenix.Engine.Render.WebGPU

open Fenix.Gpu

/// GPU side of reversed depth (see `Projection.reverseDepth`): a float buffer cleared to 0 where
/// nearer fragments have greater depth.
[<RequireQualifiedAccess>]
module ReversedDepth =
    let format = TextureFormat.Depth32Float
    let clear = 0f
    let nearer = CompareFunction.Greater
    let nearerOrEqual = CompareFunction.GreaterEqual

    /// Opaque geometry: writes depth, passes when nearer.
    let opaque = DepthStencilSpec.depth format true nearer

    /// Transparent or overlay geometry: tests against opaque depth without writing.
    let testOnly = DepthStencilSpec.depth format false nearerOrEqual

    /// Full-screen backgrounds drawn at the far plane (depth 0) after opaque geometry.
    let background = DepthStencilSpec.depth format false nearerOrEqual

/// What a scene is drawn into: HDR color, the single-sample picture later passes read, reversed
/// depth, and an optional dynamic-actor screen velocity attachment. Without multisampling `Color`
/// and `Resolved` are the same texture.
type SceneTargets =
    { Color: FrameTexture
      Resolved: FrameTexture
      Depth: FrameTexture
      Velocity: FrameTexture option }

[<RequireQualifiedAccess>]
module SceneTargets =
    let hdrFormat = TextureFormat.RGBA16Float
    let velocityFormat = TextureFormat.RG16Float

    /// Sentinel stored in velocity targets for pixels whose motion should come from camera depth reprojection.
    let staticVelocity = 100.0

    /// For smoke and the like, premultiplied and drawn over the finished scene: it also covers the occlusion of
    /// what stands behind, which the output would otherwise draw on top (see `AmbientOcclusionSettings`).
    /// A pass that uses it calls `beginVeil` first.
    let veil =
        ColorBlend.Custom(
            BlendComponent.add BlendFactor.One BlendFactor.OneMinusSrcAlpha,
            BlendComponent.add BlendFactor.Constant BlendFactor.OneMinusSrcAlpha
        )

    let beginVeil (pass: RenderPass) = pass.SetBlendConstant(0f, 0f, 0f, 2f)

    let create width height samples =
        let resolved = FrameTexture.transient "scene" hdrFormat width height

        { Color =
            if samples > 1 then
                FrameTexture.multisampled "scene samples" hdrFormat width height samples
            else
                resolved
          Resolved = resolved
          Depth = FrameTexture.multisampled "scene depth" ReversedDepth.format width height samples
          Velocity = None }

    let createWithVelocity width height samples =
        let targets = create width height samples

        { targets with
            Velocity = Some(FrameTexture.multisampled "scene velocity" velocityFormat width height samples) }

    /// The pass that draws the scene, clearing all attachments. When `samples > 1`, `Color` stays
    /// multisampled so `MsaaResolvePass` resolves it with perceptual Karis + Blackman-Harris filtering
    /// rather than a linear-HDR hardware box resolve.
    let draw name (targets: SceneTargets) (r, g, b) record =
        let colors =
            [ FrameColor.clear targets.Color r g b 1.0
              match targets.Velocity with
              | Some velocity -> FrameColor.clear velocity staticVelocity staticVelocity 0.0 0.0
              | None -> () ]

        FramePass.draw name colors (Some(FrameDepth.clear targets.Depth ReversedDepth.clear)) record
