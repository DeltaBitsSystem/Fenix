namespace Fenix.Engine.Render.WebGPU

open Fenix.Engine.Core
open Fenix.Gpu
open Silk.NET.WebGPU

/// GPU side of reversed depth (see `Projection.reverseDepth`): a float buffer cleared to 0 where
/// nearer fragments have greater depth.
[<RequireQualifiedAccess>]
module ReversedDepth =
    let format = TextureFormat.Depth32float
    let clear = 0f
    let nearer = CompareFunction.Greater
    let nearerOrEqual = CompareFunction.GreaterEqual

    /// Opaque geometry: writes depth, passes when nearer.
    let opaque = DepthStencilSpec.depth format true nearer

    /// Transparent or overlay geometry: tests against opaque depth without writing.
    let testOnly = DepthStencilSpec.depth format false nearerOrEqual

    /// Full-screen backgrounds drawn at the far plane (depth 0) after opaque geometry.
    let background = DepthStencilSpec.depth format false nearerOrEqual

    let clearAttachment (targets: RenderTargets) (store: StoreOp) =
        targets.DepthAttachment(ClearDepth clear, store)

/// Standard scene attachments: HDR color (multisampled when `samples > 1`), its resolve, and a
/// reversed float depth buffer.
[<RequireQualifiedAccess>]
module SceneTargets =
    let hdrFormat = TextureFormat.Rgba16float

    let spec label width height samples : TargetSpec =
        { Label = label
          Width = max 1 width
          Height = max 1 height
          Samples = max 1 samples
          ColorFormat = hdrFormat
          DepthFormat = Some ReversedDepth.format }

    let create (gpu: GpuDevice) label width height samples =
        RenderTargets.Create(gpu, spec label width height samples)
