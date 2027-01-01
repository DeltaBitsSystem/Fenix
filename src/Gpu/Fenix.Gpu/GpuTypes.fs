namespace Fenix.Gpu

/// Why a WebGPU operation could not complete. Creation functions raise it inside `GpuException`;
/// `Gpu.attempt` turns a creation block into a `Result`.
type GpuError =
    | RuntimeMissing of message: string
    | AdapterUnavailable of message: string
    | DeviceRequestFailed of message: string
    | DeviceLost of message: string
    | CreationFailed of label: string * message: string
    | ShaderCompile of label: string * message: string
    | SurfaceLost
    | ReadbackFailed of label: string * message: string

module GpuError =
    let describe error =
        match error with
        | RuntimeMissing message -> $"The WebGPU native runtime is missing: {message}"
        | AdapterUnavailable message -> $"WebGPU could not provide an adapter: {message}"
        | DeviceRequestFailed message -> $"WebGPU device request failed: {message}"
        | DeviceLost message -> $"WebGPU lost the device: {message}"
        | CreationFailed(label, "") -> $"WebGPU could not create {label}."
        | CreationFailed(label, message) -> $"WebGPU could not create {label}: {message}"
        | ShaderCompile(label, message) -> $"WebGPU shader '{label}' failed to compile: {message}"
        | SurfaceLost -> "WebGPU lost the presentation surface."
        | ReadbackFailed(label, message) -> $"WebGPU readback of '{label}' failed: {message}"

exception GpuException of GpuError with
    override this.Message = GpuError.describe this.Data0

module Gpu =
    let fail error = raise (GpuException error)

    /// Runs a creation block and returns its value, or the `GpuError` it raised.
    let attempt (create: unit -> 'T) : Result<'T, GpuError> =
        try
            Ok(create ())
        with GpuException error ->
            Error error

/// A native window surface source understood by wgpu-native.
/// Pointers come from the platform layer, never from managed memory.
type SurfaceSource =
    | Wayland of display: nativeint * surface: nativeint
    | Xlib of display: nativeint * window: uint64
    | Win32 of hwnd: nativeint * hinstance: nativeint
    | Metal of layer: nativeint
    /// An `ANativeWindow*` obtained from `ANativeWindow_fromSurface`.
    | AndroidNativeWindow of window: nativeint

type GpuValidationError = { Kind: string; Message: string }

exception GpuValidationException of errors: GpuValidationError list

type GpuLimits =
    { MaxTextureDimension1D: int
      MaxTextureDimension2D: int
      MaxTextureDimension3D: int
      MaxTextureArrayLayers: int
      MaxBindGroups: int
      MaxVertexBuffers: int
      MaxVertexAttributes: int
      MaxBufferSize: uint64
      MaxUniformBufferBindingSize: uint64
      MaxStorageBufferBindingSize: uint64
      MaxSampledTexturesPerShaderStage: int
      MaxSamplersPerShaderStage: int
      MaxComputeWorkgroupSizeX: int
      MaxComputeWorkgroupSizeY: int
      MaxComputeWorkgroupSizeZ: int
      MaxComputeInvocationsPerWorkgroup: int
      MaxComputeWorkgroupsPerDimension: int }

type GpuCapabilities =
    {
        Backend: string
        AdapterName: string
        DriverDescription: string
        AdapterType: string
        VendorId: uint32
        DeviceId: uint32
        Features: string list
        Timestamps: bool
        /// The device samples BC-compressed textures: every desktop GPU does, most phones do not.
        BlockCompression: bool
        Limits: GpuLimits
    }

    member this.MaxTextureSize = this.Limits.MaxTextureDimension2D

/// Everything needed to allocate one texture. `Layers > 1` makes a 2D array; the default view
/// then covers every layer.
type TextureSpec =
    {
        Label: string
        Format: TextureFormat
        Width: int
        Height: int
        /// How many pictures it has, or how many slices deep a volume is.
        Layers: int
        /// One picture in three dimensions, which a shader filters across its slices too.
        IsVolume: bool
        MipLevels: int
        Samples: int
        Usage: TextureUsage
    }

module TextureSpec =
    let create label width height format usage =
        { Label = label
          Format = format
          Width = width
          Height = height
          Layers = 1
          IsVolume = false
          MipLevels = 1
          Samples = 1
          Usage = usage }

    let withSamples samples (spec: TextureSpec) = { spec with Samples = max 1 samples }

    let withMips mipLevels (spec: TextureSpec) =
        { spec with
            MipLevels = max 1 mipLevels }

    let withLayers layers (spec: TextureSpec) = { spec with Layers = max 1 layers }

    /// A picture `depth` slices deep. Slices are written and read like layers; it has a single mip level.
    let asVolume depth (spec: TextureSpec) =
        { spec with
            Layers = max 1 depth
            IsVolume = true
            MipLevels = 1 }

    /// Full mip chain length for a size: floor(log2(max side)) + 1.
    let mipCount width height =
        let mutable side = max 1 (max width height)
        let mutable count = 1

        while side > 1 do
            side <- side >>> 1
            count <- count + 1

        count

/// A sub-view of a texture: one mip range and one layer range.
type TextureViewSpec =
    { Label: string
      Dimension: TextureViewDimension
      BaseMipLevel: int
      MipLevelCount: int
      BaseLayer: int
      LayerCount: int
      Aspect: TextureAspect }

module TextureViewSpec =
    let layer label index =
        { Label = label
          Dimension = TextureViewDimension.D2
          BaseMipLevel = 0
          MipLevelCount = 1
          BaseLayer = index
          LayerCount = 1
          Aspect = TextureAspect.All }

    let mip label level =
        { layer label 0 with
            BaseMipLevel = level }

/// Destination of a texture upload, in texels of `MipLevel`.
[<Struct>]
type TextureRegion =
    { MipLevel: int
      X: int
      Y: int
      Layer: int
      Width: int
      Height: int
      Layers: int }

module TextureRegion =
    let rect x y width height =
        { MipLevel = 0
          X = x
          Y = y
          Layer = 0
          Width = width
          Height = height
          Layers = 1 }

    let mip level width height =
        { rect 0 0 (max 1 (width >>> level)) (max 1 (height >>> level)) with
            MipLevel = level }

    let layer index width height =
        { rect 0 0 width height with
            Layer = index }

type SamplerSpec =
    { AddressU: AddressMode
      AddressV: AddressMode
      AddressW: AddressMode
      MagFilter: FilterMode
      MinFilter: FilterMode
      MipmapFilter: MipmapFilterMode
      LodMinClamp: float32
      LodMaxClamp: float32
      MaxAnisotropy: uint16
      Compare: CompareFunction option }

module SamplerSpec =
    let linearClamp =
        { AddressU = AddressMode.ClampToEdge
          AddressV = AddressMode.ClampToEdge
          AddressW = AddressMode.ClampToEdge
          MagFilter = FilterMode.Linear
          MinFilter = FilterMode.Linear
          MipmapFilter = MipmapFilterMode.Linear
          LodMinClamp = 0f
          LodMaxClamp = 32f
          MaxAnisotropy = 1us
          Compare = None }

    let linearRepeat =
        { linearClamp with
            AddressU = AddressMode.Repeat
            AddressV = AddressMode.Repeat
            AddressW = AddressMode.Repeat }

    let nearestClamp =
        { linearClamp with
            MagFilter = FilterMode.Nearest
            MinFilter = FilterMode.Nearest
            MipmapFilter = MipmapFilterMode.Nearest }

    /// Depth comparison sampler for shadow maps (`LessEqual`).
    let comparison =
        { linearClamp with
            MipmapFilter = MipmapFilterMode.Nearest
            Compare = Some CompareFunction.LessEqual }

    let withAnisotropy value (spec: SamplerSpec) = { spec with MaxAnisotropy = value }

module TextureFormats =
    /// Bytes per texel of the uncompressed formats Fenix allocates; 4 otherwise.
    let bytesPerPixel format =
        match format with
        | TextureFormat.R8Unorm
        | TextureFormat.R8Snorm
        | TextureFormat.R8Uint
        | TextureFormat.R8Sint
        | TextureFormat.Stencil8 -> 1
        | TextureFormat.R16Uint
        | TextureFormat.R16Sint
        | TextureFormat.R16Float
        | TextureFormat.RG8Unorm
        | TextureFormat.RG8Snorm
        | TextureFormat.RG8Uint
        | TextureFormat.RG8Sint
        | TextureFormat.Depth16Unorm -> 2
        | TextureFormat.RGBA16Uint
        | TextureFormat.RGBA16Sint
        | TextureFormat.RGBA16Float
        | TextureFormat.RG32Uint
        | TextureFormat.RG32Sint
        | TextureFormat.RG32Float -> 8
        | TextureFormat.RGBA32Uint
        | TextureFormat.RGBA32Sint
        | TextureFormat.RGBA32Float -> 16
        | _ -> 4

    /// Side, in texels, of the blocks a format stores: 4 for the BC family, 1 for the rest.
    let blockSize format =
        match format with
        | TextureFormat.BC1RGBAUnorm
        | TextureFormat.BC1RGBAUnormSrgb
        | TextureFormat.BC3RGBAUnorm
        | TextureFormat.BC3RGBAUnormSrgb
        | TextureFormat.BC4RUnorm
        | TextureFormat.BC5RGUnorm
        | TextureFormat.BC7RGBAUnorm
        | TextureFormat.BC7RGBAUnormSrgb -> 4
        | _ -> 1

    let bytesPerBlock format =
        match format with
        | TextureFormat.BC1RGBAUnorm
        | TextureFormat.BC1RGBAUnormSrgb
        | TextureFormat.BC4RUnorm -> 8
        | TextureFormat.BC3RGBAUnorm
        | TextureFormat.BC3RGBAUnormSrgb
        | TextureFormat.BC5RGUnorm
        | TextureFormat.BC7RGBAUnorm
        | TextureFormat.BC7RGBAUnormSrgb -> 16
        | _ -> bytesPerPixel format

    /// Blocks that cover `texels` along one side.
    let blocks format texels =
        let side = blockSize format
        (max 1 texels + side - 1) / side

    /// Bytes of a row of texels, tightly packed.
    let bytesPerRow format width =
        blocks format width * bytesPerBlock format

    /// Bytes of an image, tightly packed.
    let bytesPerImage format width height =
        int64 (bytesPerRow format width) * int64 (blocks format height)

    let isDepth format =
        match format with
        | TextureFormat.Depth16Unorm
        | TextureFormat.Depth24Plus
        | TextureFormat.Depth24PlusStencil8
        | TextureFormat.Depth32Float
        | TextureFormat.Depth32FloatStencil8 -> true
        | _ -> false

    let hasStencil format =
        match format with
        | TextureFormat.Depth24PlusStencil8
        | TextureFormat.Depth32FloatStencil8
        | TextureFormat.Stencil8 -> true
        | _ -> false

    let isSrgb format =
        match format with
        | TextureFormat.RGBA8UnormSrgb
        | TextureFormat.BGRA8UnormSrgb
        | TextureFormat.BC1RGBAUnormSrgb
        | TextureFormat.BC3RGBAUnormSrgb
        | TextureFormat.BC7RGBAUnormSrgb -> true
        | _ -> false
