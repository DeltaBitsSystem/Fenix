namespace Fenix.Gpu

open System
open System.Collections.Generic

[<Struct>]
type VertexAttributeSpec =
    { Format: VertexFormat
      Offset: uint64
      Location: uint32 }

type VertexBufferSpec =
    { Stride: uint64
      StepMode: VertexStepMode
      Attributes: VertexAttributeSpec[] }

module VertexBufferSpec =
    let private size format =
        match format with
        | VertexFormat.Float32
        | VertexFormat.Uint32
        | VertexFormat.Sint32
        | VertexFormat.Unorm8x4
        | VertexFormat.Uint8x4
        | VertexFormat.Snorm8x4
        | VertexFormat.Unorm16x2
        | VertexFormat.Uint16x2
        | VertexFormat.Snorm16x2
        | VertexFormat.Sint16x2
        | VertexFormat.Sint8x4
        | VertexFormat.Float16x2 -> 4UL
        | VertexFormat.Float32x2
        | VertexFormat.Uint32x2
        | VertexFormat.Sint32x2
        | VertexFormat.Unorm16x4
        | VertexFormat.Uint16x4
        | VertexFormat.Snorm16x4
        | VertexFormat.Sint16x4
        | VertexFormat.Float16x4 -> 8UL
        | VertexFormat.Float32x3
        | VertexFormat.Uint32x3
        | VertexFormat.Sint32x3 -> 12UL
        | _ -> 16UL

    /// Tightly packed attributes at locations 0, 1, 2... in the given order.
    let packed stepMode (formats: VertexFormat list) =
        let attributes = ResizeArray<VertexAttributeSpec>()
        let mutable offset = 0UL

        formats
        |> List.iteri (fun location format ->
            attributes.Add
                { Format = format
                  Offset = offset
                  Location = uint32 location }

            offset <- offset + size format)

        { Stride = offset
          StepMode = stepMode
          Attributes = attributes.ToArray() }

    let perVertex formats = packed VertexStepMode.Vertex formats
    let perInstance formats = packed VertexStepMode.Instance formats

type BlendComponent =
    { Operation: BlendOperation
      Source: BlendFactor
      Destination: BlendFactor }

module BlendComponent =
    let add source destination =
        { Operation = BlendOperation.Add
          Source = source
          Destination = destination }

/// How a color target combines fragment output with the attachment.
[<RequireQualifiedAccess>]
type ColorBlend =
    | Replace
    | Alpha
    | Premultiplied
    | Additive
    | Custom of color: BlendComponent * alpha: BlendComponent

    member internal this.Components =
        let overAlpha source =
            BlendComponent.add source BlendFactor.OneMinusSrcAlpha

        match this with
        | Replace -> None
        | Alpha -> Some(overAlpha BlendFactor.SrcAlpha, overAlpha BlendFactor.One)
        | Premultiplied -> Some(overAlpha BlendFactor.One, overAlpha BlendFactor.One)
        | Additive ->
            let sum = BlendComponent.add BlendFactor.One BlendFactor.One
            Some(sum, sum)
        | Custom(color, alpha) -> Some(color, alpha)

[<Struct>]
type ColorTargetSpec =
    { Format: TextureFormat
      Blend: ColorBlend
      WriteMask: ColorWriteMask }

module ColorTargetSpec =
    let opaque format =
        { Format = format
          Blend = ColorBlend.Replace
          WriteMask = ColorWriteMask.All }

    let blended format blend =
        { Format = format
          Blend = blend
          WriteMask = ColorWriteMask.All }

[<Struct>]
type StencilFaceSpec =
    { Compare: CompareFunction
      FailOp: StencilOperation
      DepthFailOp: StencilOperation
      PassOp: StencilOperation }

module StencilFaceSpec =
    let keep =
        { Compare = CompareFunction.Always
          FailOp = StencilOperation.Keep
          DepthFailOp = StencilOperation.Keep
          PassOp = StencilOperation.Keep }

type DepthStencilSpec =
    { Format: TextureFormat
      WriteDepth: bool
      Compare: CompareFunction
      Bias: int
      SlopeScale: float32
      BiasClamp: float32
      StencilFront: StencilFaceSpec
      StencilBack: StencilFaceSpec
      StencilReadMask: uint32
      StencilWriteMask: uint32 }

module DepthStencilSpec =
    let depth format writeDepth compare =
        { Format = format
          WriteDepth = writeDepth
          Compare = compare
          Bias = 0
          SlopeScale = 0f
          BiasClamp = 0f
          StencilFront = StencilFaceSpec.keep
          StencilBack = StencilFaceSpec.keep
          StencilReadMask = 0u
          StencilWriteMask = 0u }

    let withBias bias slopeScale (spec: DepthStencilSpec) =
        { spec with
            Bias = bias
            SlopeScale = slopeScale }

type FragmentStageSpec =
    { Entry: string
      Targets: ColorTargetSpec[] }

/// Everything that defines one render pipeline. Fragment and vertex stages come from the same WGSL
/// module. The record has structural equality over its values and reference equality over its
/// GPU objects, so it is a valid `PipelineCache` key.
type RenderPipelineSpec =
    { Label: string
      Layout: GpuPipelineLayout
      Shader: GpuShader
      VertexEntry: string
      VertexBuffers: VertexBufferSpec[]
      Fragment: FragmentStageSpec option
      DepthStencil: DepthStencilSpec option
      Topology: PrimitiveTopology
      FrontFace: FrontFace
      CullMode: CullMode
      Samples: int
      AlphaToCoverage: bool }

module RenderPipelineSpec =
    /// A triangle-list pipeline with no vertex buffers, no depth and one opaque target.
    let create label layout shader vertexEntry fragmentEntry targetFormat =
        { Label = label
          Layout = layout
          Shader = shader
          VertexEntry = vertexEntry
          VertexBuffers = [||]
          Fragment =
            Some
                { Entry = fragmentEntry
                  Targets = [| ColorTargetSpec.opaque targetFormat |] }
          DepthStencil = None
          Topology = PrimitiveTopology.TriangleList
          FrontFace = FrontFace.CCW
          CullMode = CullMode.None
          Samples = 1
          AlphaToCoverage = false }

    /// A depth-only pipeline (shadow casters, depth prepasses).
    let depthOnly label layout shader vertexEntry depth =
        { create label layout shader vertexEntry "" TextureFormat.Undefined with
            Fragment = None
            DepthStencil = Some depth }

    let withVertexBuffers buffers (spec: RenderPipelineSpec) = { spec with VertexBuffers = buffers }
    let withDepth depth (spec: RenderPipelineSpec) = { spec with DepthStencil = Some depth }
    let withCull cullMode (spec: RenderPipelineSpec) = { spec with CullMode = cullMode }
    let withSamples samples (spec: RenderPipelineSpec) = { spec with Samples = max 1 samples }

    let withBlend blend (spec: RenderPipelineSpec) =
        { spec with
            Fragment =
                spec.Fragment
                |> Option.map (fun fragment ->
                    { fragment with
                        Targets = fragment.Targets |> Array.map (fun target -> { target with Blend = blend }) }) }

    let withTargets (targets: ColorTargetSpec[]) (spec: RenderPipelineSpec) =
        { spec with
            Fragment =
                spec.Fragment
                |> Option.map (fun fragment -> { fragment with Targets = targets }) }

type ComputePipelineSpec =
    { Label: string
      Layout: GpuPipelineLayout
      Shader: GpuShader
      Entry: string }

[<Sealed; AllowNullLiteral>]
type GpuRenderPipeline internal (handle: nativeptr<Wgpu.RenderPipeline>, spec: RenderPipelineSpec, tracker) =
    inherit GpuResource(spec.Label, tracker, "render pipeline:" + spec.Label, 0L)

    member internal _.Handle = handle
    member _.Spec = spec
    override _.ReleaseNative() = Wgpu.renderPipelineRelease handle

[<Sealed; AllowNullLiteral>]
type GpuComputePipeline internal (handle: nativeptr<Wgpu.ComputePipeline>, spec: ComputePipelineSpec, tracker) =
    inherit GpuResource(spec.Label, tracker, "compute pipeline:" + spec.Label, 0L)

    member internal _.Handle = handle
    member _.Spec = spec
    override _.ReleaseNative() = Wgpu.computePipelineRelease handle

/// Equal keys share one value. The cache owns every value it returns and disposes each once.
[<Sealed>]
type PipelineCache<'Key, 'Value when 'Key: equality and 'Value :> IDisposable>() =
    let entries = Dictionary<'Key, 'Value>(HashIdentity.Structural)
    let mutable disposed = false

    member _.Count = entries.Count

    member _.GetOrAdd(key: 'Key, create: 'Key -> 'Value) : 'Value =
        if disposed then
            raise (ObjectDisposedException(nameof PipelineCache))

        match entries.TryGetValue key with
        | true, existing -> existing
        | _ ->
            let value = create key
            entries.Add(key, value)
            value

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                for value in entries.Values do
                    value.Dispose()

                entries.Clear()
