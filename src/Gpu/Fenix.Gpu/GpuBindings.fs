namespace Fenix.Gpu

open Silk.NET.WebGPU

/// Typed constructors for bind-group layout entries.
module BindGroupLayouts =
    let private entry binding visibility =
        let mutable value = BindGroupLayoutEntry()
        value.Binding <- binding
        value.Visibility <- visibility
        value

    let private buffer binding visibility kind dynamicOffset minBindingSize =
        let mutable value = entry binding visibility
        value.Buffer.Type <- kind
        value.Buffer.HasDynamicOffset <- Silk.NET.Core.Bool32(dynamicOffset: bool)
        value.Buffer.MinBindingSize <- minBindingSize
        value

    let uniform binding visibility minBindingSize =
        buffer binding visibility BufferBindingType.Uniform false minBindingSize

    /// A uniform bound with a per-draw dynamic offset (one buffer, many objects).
    let dynamicUniform binding visibility minBindingSize =
        buffer binding visibility BufferBindingType.Uniform true minBindingSize

    let storage binding visibility readOnly =
        buffer
            binding
            visibility
            (if readOnly then
                 BufferBindingType.ReadOnlyStorage
             else
                 BufferBindingType.Storage)
            false
            0UL

    let texture binding visibility sampleType dimension multisampled =
        let mutable value = entry binding visibility
        value.Texture.SampleType <- sampleType
        value.Texture.ViewDimension <- dimension
        value.Texture.Multisampled <- Silk.NET.Core.Bool32(multisampled: bool)
        value

    let texture2d binding visibility =
        texture binding visibility TextureSampleType.Float TextureViewDimension.Dimension2D false

    let unfilterableTexture2d binding visibility =
        texture binding visibility TextureSampleType.UnfilterableFloat TextureViewDimension.Dimension2D false

    let textureArray binding visibility =
        texture binding visibility TextureSampleType.Float TextureViewDimension.Dimension2DArray false

    let depthTexture binding visibility =
        texture binding visibility TextureSampleType.Depth TextureViewDimension.Dimension2D false

    let depthMultisampled binding visibility =
        texture binding visibility TextureSampleType.Depth TextureViewDimension.Dimension2D true

    let storageTexture binding visibility access format dimension =
        let mutable value = entry binding visibility
        value.StorageTexture.Access <- access
        value.StorageTexture.Format <- format
        value.StorageTexture.ViewDimension <- dimension
        value

    let storageTexture2dWrite binding visibility format =
        storageTexture binding visibility StorageTextureAccess.WriteOnly format TextureViewDimension.Dimension2D

    let sampler binding visibility =
        let mutable value = entry binding visibility
        value.Sampler.Type <- SamplerBindingType.Filtering
        value

    let nonFilteringSampler binding visibility =
        let mutable value = entry binding visibility
        value.Sampler.Type <- SamplerBindingType.NonFiltering
        value

    let comparisonSampler binding visibility =
        let mutable value = entry binding visibility
        value.Sampler.Type <- SamplerBindingType.Comparison
        value

/// Typed constructors for bind-group entries over Fenix resources.
module BindGroups =
    let buffer binding (resource: GpuBuffer) =
        let mutable value = BindGroupEntry()
        value.Binding <- binding
        value.Buffer <- resource.Handle
        value.Offset <- 0UL
        value.Size <- resource.Size
        value

    /// Binds `size` bytes at `offset`. Use for dynamic-offset uniforms, where the bound window is
    /// one object's slot.
    let bufferRange binding (resource: GpuBuffer) offset size =
        let mutable value = BindGroupEntry()
        value.Binding <- binding
        value.Buffer <- resource.Handle
        value.Offset <- offset
        value.Size <- size
        value

    let texture binding (resource: GpuTexture) =
        let mutable value = BindGroupEntry()
        value.Binding <- binding
        value.TextureView <- resource.View
        value

    let view binding (resource: GpuTextureView) =
        let mutable value = BindGroupEntry()
        value.Binding <- binding
        value.TextureView <- resource.Handle
        value

    let sampler binding (resource: GpuSampler) =
        let mutable value = BindGroupEntry()
        value.Binding <- binding
        value.Sampler <- resource.Handle
        value
