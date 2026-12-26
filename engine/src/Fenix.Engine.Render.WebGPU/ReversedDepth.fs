namespace Fenix.Engine.Render.WebGPU

open Fenix.Engine.Core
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

/// What a scene is drawn into: HDR color, the single-sample picture later passes read, and reversed depth.
/// Without multisampling `Color` and `Resolved` are the same texture.
type SceneTargets =
    { Color: FrameTexture
      Resolved: FrameTexture
      Depth: FrameTexture }

[<RequireQualifiedAccess>]
module SceneTargets =
    let hdrFormat = TextureFormat.RGBA16Float

    let create width height samples =
        let resolved = FrameTexture.transient "scene" hdrFormat width height

        { Color =
            if samples > 1 then
                FrameTexture.multisampled "scene samples" hdrFormat width height samples
            else
                resolved
          Resolved = resolved
          Depth = FrameTexture.multisampled "scene depth" ReversedDepth.format width height samples }

    /// The pass that draws the scene, both attachments cleared.
    let draw name (targets: SceneTargets) (r, g, b) record =
        let color = FrameColor.clear targets.Color r g b 1.0

        let color =
            if targets.Color = targets.Resolved then
                color
            else
                FrameColor.resolvedInto targets.Resolved color

        FramePass.draw name [ color ] (Some(FrameDepth.clear targets.Depth ReversedDepth.clear)) record
