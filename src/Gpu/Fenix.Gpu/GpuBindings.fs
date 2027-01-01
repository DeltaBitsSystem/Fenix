namespace Fenix.Gpu

open System

/// What a shader expects at one binding.
[<RequireQualifiedAccess>]
type BindingLayout =
    | Uniform of dynamicOffset: bool * minimumSize: uint64
    | Storage of readOnly: bool
    | Texture of sample: TextureSampleType * dimension: TextureViewDimension * multisampled: bool
    | StorageTexture of access: StorageTextureAccess * format: TextureFormat * dimension: TextureViewDimension
    | Sampler of SamplerBindingType

type BindGroupLayoutEntry =
    { Binding: uint32
      Visibility: ShaderStage
      Layout: BindingLayout }

[<Sealed; AllowNullLiteral>]
type GpuBindGroupLayout
    internal (handle: nativeptr<Wgpu.BindGroupLayout>, label: string, entries: BindGroupLayoutEntry[], tracker) =
    inherit GpuResource(label, tracker, "bind group layout:" + label, 0L)

    member internal _.Handle = handle
    member _.Entries = entries
    override _.ReleaseNative() = Wgpu.bindGroupLayoutRelease handle

[<Sealed; AllowNullLiteral>]
type GpuPipelineLayout
    internal (handle: nativeptr<Wgpu.PipelineLayout>, label: string, groups: GpuBindGroupLayout[], tracker) =
    inherit GpuResource(label, tracker, "pipeline layout:" + label, 0L)

    member internal _.Handle = handle
    member _.Groups = groups
    override _.ReleaseNative() = Wgpu.pipelineLayoutRelease handle

/// What a bind group puts at one binding.
[<RequireQualifiedAccess>]
type BindingResource =
    | Buffer of buffer: GpuBuffer * offset: uint64 * size: uint64
    | View of GpuTextureView
    | Sampler of GpuSampler

type BindGroupEntry =
    { Binding: uint32
      Resource: BindingResource }

[<Sealed; AllowNullLiteral>]
type GpuBindGroup
    internal
    (handle: nativeptr<Wgpu.BindGroup>, label: string, layout: GpuBindGroupLayout, entries: BindGroupEntry[], tracker) =
    inherit GpuResource(label, tracker, "bind group:" + label, 0L)

    member internal _.Handle = handle
    member _.Layout = layout
    member _.Entries = entries
    override _.ReleaseNative() = Wgpu.bindGroupRelease handle

/// Constructors for bind-group layout entries.
module BindGroupLayouts =
    let private entry binding visibility layout =
        { Binding = binding
          Visibility = visibility
          Layout = layout }

    let uniform binding visibility minBindingSize =
        entry binding visibility (BindingLayout.Uniform(false, minBindingSize))

    /// A uniform bound with a per-draw dynamic offset (one buffer, many objects).
    let dynamicUniform binding visibility minBindingSize =
        entry binding visibility (BindingLayout.Uniform(true, minBindingSize))

    let storage binding visibility readOnly =
        entry binding visibility (BindingLayout.Storage readOnly)

    let texture binding visibility sampleType dimension multisampled =
        entry binding visibility (BindingLayout.Texture(sampleType, dimension, multisampled))

    let texture2d binding visibility =
        texture binding visibility TextureSampleType.Float TextureViewDimension.D2 false

    let unfilterableTexture2d binding visibility =
        texture binding visibility TextureSampleType.UnfilterableFloat TextureViewDimension.D2 false

    let multisampledTexture2d binding visibility =
        texture binding visibility TextureSampleType.UnfilterableFloat TextureViewDimension.D2 true

    let textureArray binding visibility =
        texture binding visibility TextureSampleType.Float TextureViewDimension.D2Array false

    let volume binding visibility =
        texture binding visibility TextureSampleType.Float TextureViewDimension.D3 false

    let depthTexture binding visibility =
        texture binding visibility TextureSampleType.Depth TextureViewDimension.D2 false

    let depthMultisampled binding visibility =
        texture binding visibility TextureSampleType.Depth TextureViewDimension.D2 true

    let storageTexture binding visibility access format dimension =
        entry binding visibility (BindingLayout.StorageTexture(access, format, dimension))

    let storageTexture2dWrite binding visibility format =
        storageTexture binding visibility StorageTextureAccess.WriteOnly format TextureViewDimension.D2

    let sampler binding visibility =
        entry binding visibility (BindingLayout.Sampler SamplerBindingType.Filtering)

    let nonFilteringSampler binding visibility =
        entry binding visibility (BindingLayout.Sampler SamplerBindingType.NonFiltering)

    let comparisonSampler binding visibility =
        entry binding visibility (BindingLayout.Sampler SamplerBindingType.Comparison)

/// Constructors for bind-group entries.
module BindGroups =
    /// Binds `size` bytes at `offset`. Use for dynamic-offset uniforms, where the bound window is
    /// one object's slot.
    let bufferRange binding (resource: GpuBuffer) offset size =
        { Binding = binding
          Resource = BindingResource.Buffer(resource, offset, size) }

    let buffer binding (resource: GpuBuffer) =
        bufferRange binding resource 0UL resource.Size

    let view binding (resource: GpuTextureView) =
        { Binding = binding
          Resource = BindingResource.View resource }

    let texture binding (resource: GpuTexture) = view binding resource.View

    let sampler binding (resource: GpuSampler) =
        { Binding = binding
          Resource = BindingResource.Sampler resource }

module internal NativeBindings =
    let layoutEntry (entry: BindGroupLayoutEntry) =
        let mutable value = Wgpu.BindGroupLayoutEntry()
        value.Binding <- entry.Binding
        value.Visibility <- entry.Visibility

        match entry.Layout with
        | BindingLayout.Uniform(dynamicOffset, minimumSize) ->
            value.Buffer.Type <- BufferBindingType.Uniform
            value.Buffer.HasDynamicOffset <- Native.bool dynamicOffset
            value.Buffer.MinBindingSize <- minimumSize
        | BindingLayout.Storage readOnly ->
            value.Buffer.Type <-
                if readOnly then
                    BufferBindingType.ReadOnlyStorage
                else
                    BufferBindingType.Storage
        | BindingLayout.Texture(sample, dimension, multisampled) ->
            value.Texture.SampleType <- sample
            value.Texture.ViewDimension <- dimension
            value.Texture.Multisampled <- Native.bool multisampled
        | BindingLayout.StorageTexture(access, format, dimension) ->
            value.StorageTexture.Access <- access
            value.StorageTexture.Format <- format
            value.StorageTexture.ViewDimension <- dimension
        | BindingLayout.Sampler kind -> value.Sampler.Type <- kind

        value

    let groupEntry (entry: BindGroupEntry) =
        let mutable value = Wgpu.BindGroupEntry()
        value.Binding <- entry.Binding

        match entry.Resource with
        | BindingResource.Buffer(buffer, offset, size) ->
            buffer.ThrowIfDisposed()
            value.Buffer <- buffer.Handle
            value.Offset <- offset
            value.Size <- size
        | BindingResource.View view ->
            view.ThrowIfDisposed()
            value.TextureView <- view.Handle
        | BindingResource.Sampler sampler ->
            sampler.ThrowIfDisposed()
            value.Sampler <- sampler.Handle

        value
