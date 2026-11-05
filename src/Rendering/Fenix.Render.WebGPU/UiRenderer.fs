#nowarn "9" "51"

namespace Fenix.Render.WebGPU

open System
open System.Collections.Generic
open System.Numerics
open System.Runtime.InteropServices
open Fenix.Core
open Fenix.Gpu
open Fenix.Render
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

/// Small interop helpers local to this assembly: Fenix.Gpu's own helpers are
/// assembly-internal by design.
module private Native =
    let withUtf8 (text: string) (action: nativeptr<byte> -> 'T) =
        let address = Marshal.StringToCoTaskMemUTF8 text

        try
            action (NativePtr.ofNativeInt<byte> address)
        finally
            Marshal.FreeCoTaskMem address

    let checkPointer (label: string) (pointer: nativeptr<'T>) =
        if NativePtr.toNativeInt pointer = 0n then
            invalidOp $"WebGPU could not create {label}."

[<Struct>]
type private Scissor =
    { MinX: int
      MinY: int
      MaxX: int
      MaxY: int }

    member this.Width = this.MaxX - this.MinX
    member this.Height = this.MaxY - this.MinY

[<Struct>]
type private CanvasState =
    { Transform: Matrix3x2
      Clip: Rect option }

type private Batch =
    { FirstVertex: int
      VertexCount: int
      Scissor: Scissor }

type private AtlasGlyph =
    { U0: float32
      V0: float32
      U1: float32
      V1: float32
      Width: int
      Height: int
      BearingX: int
      BearingY: int
      Advance: float32
      Index: uint32
      Empty: bool }

type private PhysicalMetrics =
    { Width: float32
      Ascent: float32
      Descent: float32 }

/// WebGPU implementation of Fenix's ICanvas contract.
///
/// The first backend is intentionally compact: one instanced-free triangle pipeline,
/// SDF rounded rectangles, FreeType glyph atlases, scissor clips and an affine
/// transform applied on the CPU. Every UI primitive in a frame is uploaded once.
type WebGpuUiRenderer(gpu: GpuContext, targetFormat: TextureFormat) =
    [<Literal>]
    let VertexFloats = 16

    [<Literal>]
    let VertexStride = 64UL

    [<Literal>]
    let AtlasSize = 2048

    [<Literal>]
    let UniformBytes = 32UL

    let fonts = new FontManager()

    let targetIsSrgb =
        targetFormat = TextureFormat.Bgra8UnormSrgb
        || targetFormat = TextureFormat.Rgba8UnormSrgb

    let atlasTexture =
        gpu.CreateTexture(
            AtlasSize,
            AtlasSize,
            TextureFormat.R8Unorm,
            TextureUsage.TextureBinding ||| TextureUsage.CopyDst,
            "text atlas"
        )

    let sampler = gpu.CreateSampler()

    let dummyScene =
        gpu.CreateTexture(
            1,
            1,
            TextureFormat.Rgba8Unorm,
            TextureUsage.TextureBinding ||| TextureUsage.CopyDst,
            "empty scene"
        )

    do gpu.WriteTexture(dummyScene, 0, 0, 1, 1, 4, [| 0uy; 0uy; 0uy; 255uy |])

    let bindGroupLayout =
        let mutable bufferLayout = BufferBindingLayout()
        bufferLayout.Type <- BufferBindingType.Uniform
        bufferLayout.HasDynamicOffset <- Silk.NET.Core.Bool32(0u)
        bufferLayout.MinBindingSize <- UniformBytes

        let mutable bufferEntry = BindGroupLayoutEntry()
        bufferEntry.Binding <- 0u
        bufferEntry.Visibility <- ShaderStage.Vertex ||| ShaderStage.Fragment
        bufferEntry.Buffer <- bufferLayout

        let mutable textureLayout = TextureBindingLayout()
        textureLayout.SampleType <- TextureSampleType.Float
        textureLayout.ViewDimension <- TextureViewDimension.Dimension2D
        textureLayout.Multisampled <- Silk.NET.Core.Bool32(0u)

        let mutable atlasEntry = BindGroupLayoutEntry()
        atlasEntry.Binding <- 1u
        atlasEntry.Visibility <- ShaderStage.Fragment
        atlasEntry.Texture <- textureLayout

        let mutable samplerLayout = SamplerBindingLayout()
        samplerLayout.Type <- SamplerBindingType.Filtering

        let mutable samplerEntry = BindGroupLayoutEntry()
        samplerEntry.Binding <- 2u
        samplerEntry.Visibility <- ShaderStage.Fragment
        samplerEntry.Sampler <- samplerLayout

        let mutable sceneEntry = BindGroupLayoutEntry()
        sceneEntry.Binding <- 3u
        sceneEntry.Visibility <- ShaderStage.Fragment
        sceneEntry.Texture <- textureLayout

        gpu.CreateBindGroupLayout("ui", [| bufferEntry; atlasEntry; samplerEntry; sceneEntry |])

    let pipelineLayout = gpu.CreatePipelineLayout("ui", [| bindGroupLayout |])

    let pipeline =
        let shader = gpu.CreateShader("ui", UiShader.source)

        try
            let attribute format offset location =
                let mutable value = VertexAttribute()
                value.Format <- format
                value.Offset <- uint64 offset
                value.ShaderLocation <- uint32 location
                value

            let attributes =
                [| attribute VertexFormat.Float32x2 0 0
                   attribute VertexFormat.Float32x2 8 1
                   attribute VertexFormat.Float32x2 16 2
                   attribute VertexFormat.Float32x2 24 3
                   attribute VertexFormat.Float32x4 32 4
                   attribute VertexFormat.Float32x4 48 5 |]

            use pinnedAttributes = fixed attributes

            let mutable bufferLayout = VertexBufferLayout()
            bufferLayout.ArrayStride <- VertexStride
            bufferLayout.StepMode <- VertexStepMode.Vertex
            bufferLayout.AttributeCount <- unativeint attributes.Length
            bufferLayout.Attributes <- pinnedAttributes

            let mutable primitive = PrimitiveState()
            primitive.Topology <- PrimitiveTopology.TriangleList
            primitive.StripIndexFormat <- IndexFormat.Undefined
            primitive.FrontFace <- FrontFace.Ccw
            primitive.CullMode <- CullMode.None

            let mutable multsample = MultisampleState()
            multsample.Count <- 1u
            multsample.Mask <- 0xFFFFFFFFu
            multsample.AlphaToCoverageEnabled <- Silk.NET.Core.Bool32(0u)

            let mutable colorBlend = BlendComponent()
            colorBlend.Operation <- BlendOperation.Add
            colorBlend.SrcFactor <- BlendFactor.SrcAlpha
            colorBlend.DstFactor <- BlendFactor.OneMinusSrcAlpha

            let mutable alphaBlend = BlendComponent()
            alphaBlend.Operation <- BlendOperation.Add
            alphaBlend.SrcFactor <- BlendFactor.One
            alphaBlend.DstFactor <- BlendFactor.OneMinusSrcAlpha

            let mutable blend = BlendState()
            blend.Color <- colorBlend
            blend.Alpha <- alphaBlend

            let mutable target = ColorTargetState()
            target.Format <- targetFormat
            target.Blend <- &&blend
            target.WriteMask <- ColorWriteMask.All

            let mutable fragment = FragmentState()
            fragment.Module <- shader.Handle
            fragment.TargetCount <- 1un
            fragment.Targets <- &&target

            Native.withUtf8 "vs_main" (fun vertexEntry ->
                Native.withUtf8 "fs_main" (fun fragmentEntry ->
                    let mutable vertex = VertexState()
                    vertex.Module <- shader.Handle
                    vertex.EntryPoint <- vertexEntry
                    vertex.BufferCount <- 1un
                    vertex.Buffers <- &&bufferLayout

                    fragment.EntryPoint <- fragmentEntry

                    let mutable descriptor = RenderPipelineDescriptor()
                    descriptor.Layout <- pipelineLayout.Handle
                    descriptor.Vertex <- vertex
                    descriptor.Primitive <- primitive
                    descriptor.DepthStencil <- NativePtr.nullPtr<DepthStencilState>
                    descriptor.Multisample <- multsample
                    descriptor.Fragment <- &&fragment
                    gpu.CreateRenderPipeline("ui", descriptor)))
        finally
            (shader :> IDisposable).Dispose()

    let uniformBuffer =
        gpu.CreateBuffer(BufferUsage.Uniform ||| BufferUsage.CopyDst, UniformBytes, "ui globals")

    let mutable vertexBuffer: GpuBuffer option = None
    let mutable vertexBufferBytes = 0
    let mutable bindGroup: GpuBindGroup option = None
    let mutable boundScene = 0n
    let mutable disposed = false

    let glyphs = Dictionary<struct (int * int), AtlasGlyph>()
    let measureCache = Dictionary<struct (int * string), PhysicalMetrics>()
    let mutable atlasX = 0
    let mutable atlasY = 0
    let mutable atlasRowHeight = 0
    let mutable warnedImage = false
    let mutable warnedAtlas = false
    let mutable failedGlyphs = 0

    let vertices = ResizeArray<float32>()
    let batches = ResizeArray<Batch>()
    let states = ResizeArray<CanvasState>()

    let mutable width = 1
    let mutable height = 1
    let mutable scale = 1f
    let mutable sceneView = NativePtr.nullPtr<TextureView>
    let mutable state = Unchecked.defaultof<CanvasState>
    let mutable baseState = Unchecked.defaultof<CanvasState>
    let mutable fullScissor = Unchecked.defaultof<Scissor>
    let mutable batchStart = 0
    let mutable batchScissor = Unchecked.defaultof<Scissor>
    let mutable uniformData = Array.zeroCreate<float32> 8
    let mutable vertexData = Array.empty<float32>

    let colorToVector (color: Fenix.Core.Color) =
        Vector4(float32 color.R / 255f, float32 color.G / 255f, float32 color.B / 255f, float32 color.A / 255f)

    let clampRadius (rect: Rect) (radius: float32) =
        max 0f (min radius (min rect.Width rect.Height / 2f))

    let transformRect (matrix: Matrix3x2) (rect: Rect) : Rect =
        let p0 = Vector2.Transform(Vector2(rect.X, rect.Y), matrix)
        let p1 = Vector2.Transform(Vector2(rect.Right, rect.Y), matrix)
        let p2 = Vector2.Transform(Vector2(rect.Right, rect.Bottom), matrix)
        let p3 = Vector2.Transform(Vector2(rect.X, rect.Bottom), matrix)
        let minX = min (min p0.X p1.X) (min p2.X p3.X)
        let minY = min (min p0.Y p1.Y) (min p2.Y p3.Y)
        let maxX = max (max p0.X p1.X) (max p2.X p3.X)
        let maxY = max (max p0.Y p1.Y) (max p2.Y p3.Y)

        { X = minX
          Y = minY
          Width = maxX - minX
          Height = maxY - minY }

    let intersect (a: Rect) (b: Rect) : Rect option =
        let x0 = max a.X b.X
        let y0 = max a.Y b.Y
        let x1 = min a.Right b.Right
        let y1 = min a.Bottom b.Bottom

        if x1 <= x0 || y1 <= y0 then
            None
        else
            Some
                { X = x0
                  Y = y0
                  Width = x1 - x0
                  Height = y1 - y0 }

    let scissorFor (clip: Rect option) =
        match clip with
        | None ->
            { MinX = 0
              MinY = 0
              MaxX = width
              MaxY = height }
        | Some rect ->
            let x0 = max 0 (int (MathF.Floor(rect.X * scale)))
            let y0 = max 0 (int (MathF.Floor(rect.Y * scale)))
            let x1 = min width (int (MathF.Ceiling(rect.Right * scale)))
            let y1 = min height (int (MathF.Ceiling(rect.Bottom * scale)))

            { MinX = x0
              MinY = y0
              MaxX = max x0 x1
              MaxY = max y0 y1 }

    let currentScissor () = scissorFor state.Clip

    let flushBatch () =
        if vertices.Count / VertexFloats > batchStart then
            batches.Add(
                { FirstVertex = batchStart
                  VertexCount = vertices.Count / VertexFloats - batchStart
                  Scissor = batchScissor }
            )

        batchStart <- vertices.Count / VertexFloats

    let ensureBatch (scissor: Scissor) =
        if scissor.Width <= 0 || scissor.Height <= 0 then
            false
        elif vertices.Count / VertexFloats = batchStart then
            batchScissor <- scissor
            true
        elif scissor <> batchScissor then
            flushBatch ()
            batchScissor <- scissor
            true
        else
            true

    let pushVertex
        (matrix: Matrix3x2)
        (x: float32)
        (y: float32)
        (lx: float32)
        (ly: float32)
        (hx: float32)
        (hy: float32)
        (u: float32)
        (v: float32)
        (color: Vector4)
        (kind: float32)
        (radius: float32)
        (strokeWidth: float32)
        (blur: float32)
        =
        let position = Vector2.Transform(Vector2(x, y), matrix)
        vertices.Add position.X
        vertices.Add position.Y
        vertices.Add lx
        vertices.Add ly
        vertices.Add hx
        vertices.Add hy
        vertices.Add u
        vertices.Add v
        vertices.Add color.X
        vertices.Add color.Y
        vertices.Add color.Z
        vertices.Add color.W
        vertices.Add kind
        vertices.Add radius
        vertices.Add strokeWidth
        vertices.Add blur

    let pushQuad
        (matrix: Matrix3x2)
        (p0: Vector2)
        (p1: Vector2)
        (p2: Vector2)
        (p3: Vector2)
        (local0: Vector2)
        (local1: Vector2)
        (local2: Vector2)
        (local3: Vector2)
        (halfSize: Vector2)
        (uv0: Vector2)
        (uv1: Vector2)
        (uv2: Vector2)
        (uv3: Vector2)
        (c0: Vector4)
        (c1: Vector4)
        (c2: Vector4)
        (c3: Vector4)
        (kind: float32)
        (radius: float32)
        (strokeWidth: float32)
        (blur: float32)
        =
        pushVertex matrix p0.X p0.Y local0.X local0.Y halfSize.X halfSize.Y uv0.X uv0.Y c0 kind radius strokeWidth blur
        pushVertex matrix p1.X p1.Y local1.X local1.Y halfSize.X halfSize.Y uv1.X uv1.Y c1 kind radius strokeWidth blur
        pushVertex matrix p2.X p2.Y local2.X local2.Y halfSize.X halfSize.Y uv2.X uv2.Y c2 kind radius strokeWidth blur

        pushVertex matrix p0.X p0.Y local0.X local0.Y halfSize.X halfSize.Y uv0.X uv0.Y c0 kind radius strokeWidth blur

        pushVertex matrix p2.X p2.Y local2.X local2.Y halfSize.X halfSize.Y uv2.X uv2.Y c2 kind radius strokeWidth blur
        pushVertex matrix p3.X p3.Y local3.X local3.Y halfSize.X halfSize.Y uv3.X uv3.Y c3 kind radius strokeWidth blur

    let pushSolidQuad (matrix: Matrix3x2) (p0: Vector2) (p1: Vector2) (p2: Vector2) (p3: Vector2) (color: Vector4) =
        let zero = Vector2.Zero

        pushQuad matrix p0 p1 p2 p3 zero zero zero zero zero zero zero zero zero color color color color 7f 0f 0f 0f

    let corners (rect: Rect) =
        Vector2(rect.X, rect.Y),
        Vector2(rect.Right, rect.Y),
        Vector2(rect.Right, rect.Bottom),
        Vector2(rect.X, rect.Bottom)

    let addShape
        (rect: Rect)
        (radius: float32)
        (colors: Vector4 * Vector4 * Vector4 * Vector4)
        (kind: float32)
        (strokeWidth: float32)
        (blur: float32)
        =
        let scissor = currentScissor ()

        if ensureBatch scissor then
            let p0, p1, p2, p3 = corners rect
            let center = Vector2(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f)
            let halfSize = Vector2(rect.Width / 2f, rect.Height / 2f)
            let c0, c1, c2, c3 = colors
            let zero = Vector2.Zero

            pushQuad
                state.Transform
                p0
                p1
                p2
                p3
                (p0 - center)
                (p1 - center)
                (p2 - center)
                (p3 - center)
                halfSize
                zero
                zero
                zero
                zero
                c0
                c1
                c2
                c3
                kind
                radius
                strokeWidth
                blur

    let gradientPoints (rect: Rect) (gradient: LinearGradient) =
        let midX = rect.X + rect.Width / 2f
        let midY = rect.Y + rect.Height / 2f

        match gradient.Direction with
        | GradientDirection.ToTop -> Vector2(midX, rect.Y), Vector2(midX, rect.Bottom)
        | GradientDirection.ToBottom -> Vector2(midX, rect.Bottom), Vector2(midX, rect.Y)
        | GradientDirection.ToLeft -> Vector2(rect.X, midY), Vector2(rect.Right, midY)
        | GradientDirection.ToRight -> Vector2(rect.Right, midY), Vector2(rect.X, midY)
        | GradientDirection.ToTopLeft -> Vector2(rect.X, rect.Y), Vector2(rect.Right, rect.Bottom)
        | GradientDirection.ToTopRight -> Vector2(rect.Right, rect.Y), Vector2(rect.X, rect.Bottom)
        | GradientDirection.ToBottomLeft -> Vector2(rect.X, rect.Bottom), Vector2(rect.Right, rect.Y)
        | GradientDirection.ToBottomRight -> Vector2(rect.Right, rect.Bottom), Vector2(rect.X, rect.Y)
        | GradientDirection.Angle degrees ->
            let radians = float degrees * Math.PI / 180.0
            let dx = float32 (cos radians)
            let dy = float32 (sin radians)
            let halfW = rect.Width / 2f
            let halfH = rect.Height / 2f
            Vector2(midX - dx * halfW, midY - dy * halfH), Vector2(midX + dx * halfW, midY + dy * halfH)

    let gradientColorAt (stops: GradientStop[]) (t: float32) =
        if stops.Length = 0 then
            Vector4.Zero
        else
            let sorted = stops |> Array.sortBy (fun stop -> stop.Offset)
            let t = max 0f (min 1f t)

            if t <= sorted[0].Offset then
                colorToVector sorted[0].Color
            elif t >= sorted[sorted.Length - 1].Offset then
                colorToVector sorted[sorted.Length - 1].Color
            else
                let mutable result = colorToVector sorted[sorted.Length - 1].Color

                let mutable segment = 0

                while segment < sorted.Length - 1 && result.W < 0f do
                    segment <- segment + 1

                let mutable found = false
                let mutable index = 0

                while index < sorted.Length - 1 && not found do
                    let left = sorted[index]
                    let right = sorted[index + 1]

                    if t >= left.Offset && t <= right.Offset then
                        let span = right.Offset - left.Offset
                        let localT = if span <= 0f then 0f else (t - left.Offset) / span
                        let a = colorToVector left.Color
                        let b = colorToVector right.Color
                        result <- Vector4.Lerp(a, b, localT)
                        found <- true

                    index <- index + 1

                result

    let gradientAt (start: Vector2) (finish: Vector2) (point: Vector2) =
        let direction = finish - start
        let lengthSquared = direction.LengthSquared()

        if lengthSquared <= 1e-8f then
            0f
        else
            let t = Vector2.Dot(point - start, direction) / lengthSquared
            max 0f (min 1f t)

    let addGradientFill (rect: Rect) (radius: float32) (gradient: LinearGradient) =
        let start, finish = gradientPoints rect gradient
        let scissor = currentScissor ()

        if ensureBatch scissor then
            let center = Vector2(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f)
            let halfSize = Vector2(rect.Width / 2f, rect.Height / 2f)
            let zero = Vector2.Zero

            if gradient.Stops.Length <= 2 || rect.Width <= 1f || rect.Height <= 1f then
                let p0, p1, p2, p3 = corners rect

                let colorAt point =
                    gradientColorAt gradient.Stops (gradientAt start finish point)

                pushQuad
                    state.Transform
                    p0
                    p1
                    p2
                    p3
                    (p0 - center)
                    (p1 - center)
                    (p2 - center)
                    (p3 - center)
                    halfSize
                    zero
                    zero
                    zero
                    zero
                    (colorAt p0)
                    (colorAt p1)
                    (colorAt p2)
                    (colorAt p3)
                    0f
                    radius
                    0f
                    0f
            else
                // Multi-stop gradients are evaluated on a small grid. The SDF still
                // clips every cell against the original rounded rectangle.
                let cells = 8
                let cellWidth = rect.Width / float32 cells
                let cellHeight = rect.Height / float32 cells

                for row in 0 .. cells - 1 do
                    for column in 0 .. cells - 1 do
                        let x0 = rect.X + float32 column * cellWidth
                        let y0 = rect.Y + float32 row * cellHeight
                        let x1 = x0 + cellWidth
                        let y1 = y0 + cellHeight

                        let p0 = Vector2(x0, y0)
                        let p1 = Vector2(x1, y0)
                        let p2 = Vector2(x1, y1)
                        let p3 = Vector2(x0, y1)

                        let colorAt point =
                            gradientColorAt gradient.Stops (gradientAt start finish point)

                        pushQuad
                            state.Transform
                            p0
                            p1
                            p2
                            p3
                            (p0 - center)
                            (p1 - center)
                            (p2 - center)
                            (p3 - center)
                            halfSize
                            zero
                            zero
                            zero
                            zero
                            (colorAt p0)
                            (colorAt p1)
                            (colorAt p2)
                            (colorAt p3)
                            0f
                            radius
                            0f
                            0f

    let addStroke (rect: Rect) (radius: float32) (stroke: StrokeStyle) =
        if stroke.Width > 0f then
            let color = colorToVector stroke.Color
            addShape rect radius (color, color, color, color) 5f stroke.Width 0f

    let addShadow (rect: Rect) (radius: float32) (shadow: Shadow) =
        if shadow.Color.A > 0uy then
            let shadowRect =
                { X = rect.X + shadow.OffsetX - shadow.Spread
                  Y = rect.Y + shadow.OffsetY - shadow.Spread
                  Width = rect.Width + shadow.Spread * 2f
                  Height = rect.Height + shadow.Spread * 2f }

            let padding = max 0.5f (shadow.Blur * 1.5f)

            let paddedRect =
                { X = shadowRect.X - padding
                  Y = shadowRect.Y - padding
                  Width = shadowRect.Width + padding * 2f
                  Height = shadowRect.Height + padding * 2f }

            let scissor = currentScissor ()

            if ensureBatch scissor && paddedRect.Width > 0f && paddedRect.Height > 0f then
                let p0, p1, p2, p3 = corners paddedRect

                let center =
                    Vector2(shadowRect.X + shadowRect.Width / 2f, shadowRect.Y + shadowRect.Height / 2f)

                let halfSize = Vector2(shadowRect.Width / 2f, shadowRect.Height / 2f)
                let color = colorToVector shadow.Color
                let zero = Vector2.Zero

                pushQuad
                    state.Transform
                    p0
                    p1
                    p2
                    p3
                    (p0 - center)
                    (p1 - center)
                    (p2 - center)
                    (p3 - center)
                    halfSize
                    zero
                    zero
                    zero
                    zero
                    color
                    color
                    color
                    color
                    3f
                    (clampRadius shadowRect radius)
                    0f
                    (max 0f shadow.Blur)

    let tryAllocateAtlas (glyphWidth: int) (glyphHeight: int) =
        if
            glyphWidth <= 0
            || glyphHeight <= 0
            || glyphWidth > AtlasSize
            || glyphHeight > AtlasSize
        then
            None
        else
            if atlasX + glyphWidth + 1 > AtlasSize then
                atlasX <- 0
                atlasY <- atlasY + atlasRowHeight + 1
                atlasRowHeight <- 0

            if atlasY + glyphHeight + 1 > AtlasSize then
                None
            else
                let result = Some(atlasX, atlasY)
                atlasX <- atlasX + glyphWidth + 1
                atlasRowHeight <- max atlasRowHeight glyphHeight
                result

    let getGlyph (face: FontFace) (charCode: int) =
        let key = struct (face.Id, charCode)

        match glyphs.TryGetValue key with
        | true, glyph -> glyph
        | _ ->
            let bitmap = face.LoadGlyph charCode

            let glyph =
                if bitmap.Width <= 0 || bitmap.Height <= 0 then
                    { U0 = 0f
                      V0 = 0f
                      U1 = 0f
                      V1 = 0f
                      Width = 0
                      Height = 0
                      BearingX = bitmap.BearingX
                      BearingY = bitmap.BearingY
                      Advance = bitmap.Advance
                      Index = bitmap.Index
                      Empty = true }
                else
                    match tryAllocateAtlas bitmap.Width bitmap.Height with
                    | Some(x, y) ->
                        gpu.WriteTexture(atlasTexture, x, y, bitmap.Width, bitmap.Height, bitmap.Width, bitmap.Pixels)

                        { U0 = float32 x / float32 AtlasSize
                          V0 = float32 y / float32 AtlasSize
                          U1 = float32 (x + bitmap.Width) / float32 AtlasSize
                          V1 = float32 (y + bitmap.Height) / float32 AtlasSize
                          Width = bitmap.Width
                          Height = bitmap.Height
                          BearingX = bitmap.BearingX
                          BearingY = bitmap.BearingY
                          Advance = bitmap.Advance
                          Index = bitmap.Index
                          Empty = false }
                    | None ->
                        if not warnedAtlas then
                            warnedAtlas <- true

                            Logger.warn
                                LogArea.Render
                                (obj ())
                                "The WebGPU glyph atlas is full; new glyphs are skipped."

                        { U0 = 0f
                          V0 = 0f
                          U1 = 0f
                          V1 = 0f
                          Width = 0
                          Height = 0
                          BearingX = bitmap.BearingX
                          BearingY = bitmap.BearingY
                          Advance = bitmap.Advance
                          Index = bitmap.Index
                          Empty = true }

            glyphs[key] <- glyph
            glyph

    let measurePhysical (face: FontFace) (text: string) =
        let key = struct (face.Id, text)

        match measureCache.TryGetValue key with
        | true, metrics -> metrics
        | _ ->
            let mutable advance = 0f
            let mutable previous = 0u

            for rune in text.EnumerateRunes() do
                let glyph = face.LoadGlyph rune.Value

                if previous <> 0u then
                    advance <- advance + face.Kerning(previous, glyph.Index)

                advance <- advance + glyph.Advance
                previous <- glyph.Index

            let metrics =
                { Width = advance
                  Ascent = face.Ascent
                  Descent = face.Descent }

            measureCache[key] <- metrics
            metrics

    let ensureVertexBuffer (requiredBytes: int) =
        match vertexBuffer with
        | Some buffer when vertexBufferBytes >= requiredBytes -> buffer
        | _ ->
            vertexBuffer |> Option.iter (fun buffer -> (buffer :> IDisposable).Dispose())
            let mutable capacity = max 1_048_576 vertexBufferBytes

            while capacity < requiredBytes do
                capacity <- capacity * 2

            let buffer =
                gpu.CreateBuffer(BufferUsage.Vertex ||| BufferUsage.CopyDst, uint64 capacity, "ui vertices")

            vertexBuffer <- Some buffer
            vertexBufferBytes <- capacity
            buffer

    let ensureBindGroup (scene: nativeptr<TextureView>) =
        let sceneAddress = NativePtr.toNativeInt scene
        let chosen = if sceneAddress = 0n then dummyScene.View else scene

        if bindGroup.IsNone || boundScene <> NativePtr.toNativeInt chosen then
            bindGroup |> Option.iter (fun group -> (group :> IDisposable).Dispose())

            let mutable uniformEntry = BindGroupEntry()
            uniformEntry.Binding <- 0u
            uniformEntry.Buffer <- uniformBuffer.Handle
            uniformEntry.Offset <- 0UL
            uniformEntry.Size <- UniformBytes

            let mutable atlasEntry = BindGroupEntry()
            atlasEntry.Binding <- 1u
            atlasEntry.TextureView <- atlasTexture.View

            let mutable samplerEntry = BindGroupEntry()
            samplerEntry.Binding <- 2u
            samplerEntry.Sampler <- sampler.Handle

            let mutable sceneEntry = BindGroupEntry()
            sceneEntry.Binding <- 3u
            sceneEntry.TextureView <- chosen

            bindGroup <-
                Some(
                    gpu.CreateBindGroup("ui", bindGroupLayout, [| uniformEntry; atlasEntry; samplerEntry; sceneEntry |])
                )

            boundScene <- NativePtr.toNativeInt chosen

    member _.BeginFrame(scaleFactor: float32, pixelWidth: int, pixelHeight: int, scene: nativeptr<TextureView>) =
        width <- max 1 pixelWidth
        height <- max 1 pixelHeight
        scale <- if scaleFactor > 0f then scaleFactor else 1f
        sceneView <- scene
        vertices.Clear()
        batches.Clear()
        batchStart <- 0

        baseState <-
            { Transform = Matrix3x2.Identity
              Clip =
                Some
                    { X = 0f
                      Y = 0f
                      Width = float32 width / scale
                      Height = float32 height / scale } }

        state <- baseState
        states.Clear()
        states.Add baseState

        fullScissor <-
            { MinX = 0
              MinY = 0
              MaxX = width
              MaxY = height }

        batchScissor <- fullScissor

    /// Records the UI render pass. Scene rendering must already have been recorded
    /// into the same encoder and the same frame.
    member _.Finish(encoder: nativeptr<CommandEncoder>, targetView: nativeptr<TextureView>) =
        flushBatch ()

        let vertexCount = vertices.Count / VertexFloats

        if vertexCount > 0 then
            let requiredBytes = vertices.Count * sizeof<float32>
            let buffer = ensureVertexBuffer requiredBytes
            let mutable data = vertices.ToArray()
            gpu.WriteBuffer(buffer, data, 0UL)
            uniformData[0] <- float32 width
            uniformData[1] <- float32 height
            uniformData[2] <- scale
            uniformData[3] <- (if targetIsSrgb then 1f else 0f)
            gpu.WriteBuffer(uniformBuffer, uniformData)
            ensureBindGroup sceneView

        let mutable attachment = RenderPassColorAttachment()
        attachment.View <- targetView
        attachment.LoadOp <- LoadOp.Clear
        attachment.StoreOp <- StoreOp.Store

        let mutable clear = Silk.NET.WebGPU.Color()
        clear.R <- 0.0
        clear.G <- 0.0
        clear.B <- 0.0
        clear.A <- 1.0

        attachment.ClearValue <- clear

        let mutable descriptor = RenderPassDescriptor()
        descriptor.ColorAttachmentCount <- 1un
        descriptor.ColorAttachments <- &&attachment

        let pass = gpu.Api.CommandEncoderBeginRenderPass(encoder, &descriptor)
        Native.checkPointer "UI render pass" pass

        try
            gpu.Api.RenderPassEncoderSetPipeline(pass, pipeline.Handle)

            bindGroup
            |> Option.iter (fun group ->
                gpu.Api.RenderPassEncoderSetBindGroup(pass, 0u, group.Handle, 0un, NativePtr.nullPtr<uint32>))

            match vertexBuffer with
            | Some buffer ->
                gpu.Api.RenderPassEncoderSetVertexBuffer(pass, 0u, buffer.Handle, 0UL, uint64 vertexBufferBytes)
            | None -> ()

            for batch in batches do
                let scissor = batch.Scissor

                if scissor.Width > 0 && scissor.Height > 0 then
                    gpu.Api.RenderPassEncoderSetScissorRect(
                        pass,
                        uint32 scissor.MinX,
                        uint32 scissor.MinY,
                        uint32 scissor.Width,
                        uint32 scissor.Height
                    )

                    gpu.Api.RenderPassEncoderDraw(pass, uint32 batch.VertexCount, 1u, uint32 batch.FirstVertex, 0u)

            gpu.Api.RenderPassEncoderEnd pass
        finally
            gpu.Api.RenderPassEncoderRelease pass

    interface ICanvas with
        member this.Clear(color) =
            let scissor = fullScissor

            if ensureBatch scissor then
                let logicalWidth = float32 width / scale
                let logicalHeight = float32 height / scale

                let p0 = Vector2(0f, 0f)
                let p1 = Vector2(logicalWidth, 0f)
                let p2 = Vector2(logicalWidth, logicalHeight)
                let p3 = Vector2(0f, logicalHeight)
                let zero = Vector2.Zero

                if NativePtr.toNativeInt sceneView <> 0n then
                    pushQuad
                        Matrix3x2.Identity
                        p0
                        p1
                        p2
                        p3
                        zero
                        zero
                        zero
                        zero
                        zero
                        (Vector2(0f, 0f))
                        (Vector2(1f, 0f))
                        (Vector2(1f, 1f))
                        (Vector2(0f, 1f))
                        Vector4.One
                        Vector4.One
                        Vector4.One
                        Vector4.One
                        4f
                        0f
                        0f
                        0f
                else
                    pushSolidQuad Matrix3x2.Identity p0 p1 p2 p3 (colorToVector color)

        member _.DrawRect(rect, fill, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                fill
                |> Option.iter (fun style ->
                    let color = colorToVector style.Color
                    addShape rect 0f (color, color, color, color) 0f 0f 0f)

                stroke |> Option.iter (fun style -> addStroke rect 0f style)

        member _.DrawRoundedRect(rect, radius, fill, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                let radius = clampRadius rect radius

                fill
                |> Option.iter (fun style ->
                    let color = colorToVector style.Color
                    addShape rect radius (color, color, color, color) 0f 0f 0f)

                stroke |> Option.iter (fun style -> addStroke rect radius style)

        member _.DrawLine(start, finish, stroke) =
            if stroke.Width > 0f then
                let dx = finish.X - start.X
                let dy = finish.Y - start.Y
                let length = sqrt (dx * dx + dy * dy)

                if length > 1e-5f then
                    let half = stroke.Width / 2f
                    let nx = -dy / length * half
                    let ny = dx / length * half

                    let p0 = Vector2(start.X + nx, start.Y + ny)
                    let p1 = Vector2(finish.X + nx, finish.Y + ny)
                    let p2 = Vector2(finish.X - nx, finish.Y - ny)
                    let p3 = Vector2(start.X - nx, start.Y - ny)

                    let scissor = currentScissor ()

                    if ensureBatch scissor then
                        pushSolidQuad state.Transform p0 p1 p2 p3 (colorToVector stroke.Color)

        member _.DrawText(text, position, style) =
            if not (String.IsNullOrEmpty text) then
                let face = fonts.GetFace(style, scale)
                let color = colorToVector style.Color
                let mutable pen = position.X * scale
                let baseline = position.Y * scale
                let mutable previous = 0u

                for rune in text.EnumerateRunes() do
                    let glyph = getGlyph face rune.Value

                    if previous <> 0u then
                        pen <- pen + face.Kerning(previous, glyph.Index)

                    if not glyph.Empty then
                        let x0 = (pen + float32 glyph.BearingX) / scale
                        let y0 = (baseline - float32 glyph.BearingY) / scale
                        let x1 = x0 + float32 glyph.Width / scale
                        let y1 = y0 + float32 glyph.Height / scale

                        let scissor = currentScissor ()

                        if ensureBatch scissor then
                            let zero = Vector2.Zero

                            pushQuad
                                state.Transform
                                (Vector2(x0, y0))
                                (Vector2(x1, y0))
                                (Vector2(x1, y1))
                                (Vector2(x0, y1))
                                zero
                                zero
                                zero
                                zero
                                zero
                                (Vector2(glyph.U0, glyph.V0))
                                (Vector2(glyph.U1, glyph.V0))
                                (Vector2(glyph.U1, glyph.V1))
                                (Vector2(glyph.U0, glyph.V1))
                                color
                                color
                                color
                                color
                                2f
                                0f
                                0f
                                0f

                    pen <- pen + glyph.Advance
                    previous <- glyph.Index

        member _.MeasureText(text, style) =
            let face = fonts.GetFace(style, scale)
            let metrics = measurePhysical face (if isNull text then "" else text)

            { Width = metrics.Width / scale
              Height = (metrics.Ascent + metrics.Descent) / scale
              Baseline = metrics.Ascent / scale }

        member _.DrawImage(ImageHandle _, destRect) =
            if not warnedImage then
                warnedImage <- true

                Logger.warn
                    LogArea.Render
                    (obj ())
                    "WebGPU DrawImage is not implemented yet; image elements are skipped in this build."

            if destRect.Width > 0f && destRect.Height > 0f then
                // Reserve the space visually with a neutral placeholder until the
                // texture binding path lands. Interactive UI rarely depends on it.
                let color = Vector4(0f, 0f, 0f, 0f)
                addShape destRect 0f (color, color, color, color) 0f 0f 0f

        member _.PushClip(rect) =
            let transformed = transformRect state.Transform rect

            let clip =
                match state.Clip with
                | Some current -> intersect current transformed
                | None -> Some transformed

            states.Add state
            state <- { state with Clip = clip }

        member _.PopClip() =
            if states.Count > 1 then
                state <- states[states.Count - 1]
                states.RemoveAt(states.Count - 1)

        member _.PushTransform(matrix) =
            states.Add state

            state <-
                { state with
                    Transform = Matrix3x2.Multiply(state.Transform, matrix) }

        member _.PopTransform() =
            if states.Count > 1 then
                state <- states[states.Count - 1]
                states.RemoveAt(states.Count - 1)

        member _.Save() =
            let id = states.Count
            states.Add state
            id

        member _.RestoreTo(stateId) =
            while states.Count > stateId && states.Count > 1 do
                states.RemoveAt(states.Count - 1)

            if states.Count > 0 then
                state <- states[states.Count - 1]

        member _.DrawRectGradient(rect, gradient, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                addGradientFill rect 0f gradient
                stroke |> Option.iter (fun style -> addStroke rect 0f style)

        member _.DrawRoundedRectGradient(rect, radius, gradient, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                let radius = clampRadius rect radius
                addGradientFill rect radius gradient
                stroke |> Option.iter (fun style -> addStroke rect radius style)

        member _.DrawRectShadow(rect, shadow, fill, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                addShadow rect 0f shadow

                fill
                |> Option.iter (fun style ->
                    let color = colorToVector style.Color
                    addShape rect 0f (color, color, color, color) 0f 0f 0f)

                stroke |> Option.iter (fun style -> addStroke rect 0f style)

        member _.DrawRoundedRectShadow(rect, radius, shadow, fill, stroke) =
            if rect.Width > 0f && rect.Height > 0f then
                let radius = clampRadius rect radius
                addShadow rect radius shadow

                fill
                |> Option.iter (fun style ->
                    let color = colorToVector style.Color
                    addShape rect radius (color, color, color, color) 0f 0f 0f)

                stroke |> Option.iter (fun style -> addStroke rect radius style)

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                (fonts :> IDisposable).Dispose()
                (atlasTexture :> IDisposable).Dispose()
                (dummyScene :> IDisposable).Dispose()
                (sampler :> IDisposable).Dispose()
                (uniformBuffer :> IDisposable).Dispose()
                vertexBuffer |> Option.iter (fun buffer -> (buffer :> IDisposable).Dispose())
                bindGroup |> Option.iter (fun group -> (group :> IDisposable).Dispose())
                (pipeline :> IDisposable).Dispose()
                (pipelineLayout :> IDisposable).Dispose()
                (bindGroupLayout :> IDisposable).Dispose()

and private UiShader =
    static member source =
        """
struct Globals {
    viewport: vec2<f32>,
    scale: f32,
    srgb: f32,
    padding: vec4<f32>,
};

@group(0) @binding(0) var<uniform> globals: Globals;
@group(0) @binding(1) var atlasTexture: texture_2d<f32>;
@group(0) @binding(2) var atlasSampler: sampler;
@group(0) @binding(3) var sceneTexture: texture_2d<f32>;

struct VertexInput {
    @location(0) position: vec2<f32>,
    @location(1) local: vec2<f32>,
    @location(2) halfSize: vec2<f32>,
    @location(3) uv: vec2<f32>,
    @location(4) color: vec4<f32>,
    @location(5) params: vec4<f32>,
};

struct VertexOutput {
    @builtin(position) clip: vec4<f32>,
    @location(0) local: vec2<f32>,
    @location(1) halfSize: vec2<f32>,
    @location(2) uv: vec2<f32>,
    @location(3) color: vec4<f32>,
    @location(4) params: vec4<f32>,
};

@vertex
fn vs_main(input: VertexInput) -> VertexOutput {
    var output: VertexOutput;
    let pixel = input.position * globals.scale;
    let ndc = vec2<f32>(
        pixel.x / globals.viewport.x * 2.0 - 1.0,
        1.0 - pixel.y / globals.viewport.y * 2.0
    );
    output.clip = vec4<f32>(ndc, 0.0, 1.0);
    output.local = input.local;
    output.halfSize = input.halfSize;
    output.uv = input.uv;
    output.color = input.color;
    output.params = input.params;
    return output;
}

fn sdRoundBox(p: vec2<f32>, b: vec2<f32>, r: f32) -> f32 {
    let q = abs(p) - b + vec2<f32>(r);
    return length(max(q, vec2<f32>(0.0))) + min(max(q.x, q.y), 0.0) - r;
}

fn srgbToLinear(c: vec3<f32>) -> vec3<f32> {
    let low = c / 12.92;
    let high = pow((c + 0.055) / 1.055, vec3<f32>(2.4));
    return select(low, high, c > vec3<f32>(0.04045));
}

@fragment
fn fs_main(input: VertexOutput) -> @location(0) vec4<f32> {
    let kind = i32(round(input.params.x));
    var color = input.color;
    var coverage = 1.0;

    let distance = sdRoundBox(input.local, input.halfSize, input.params.y);
    let aa = max(fwidth(distance), 0.0001);

    if (kind == 2) {
        coverage = textureSampleLevel(atlasTexture, atlasSampler, input.uv, 0.0).r;
    } else if (kind == 4) {
        let sampled = textureSampleLevel(sceneTexture, atlasSampler, input.uv, 0.0);
        color = vec4<f32>(sampled.rgb, 1.0);
        coverage = 1.0;
    } else if (kind == 3) {
        let soft = max(input.params.w, aa);
        coverage = 1.0 - smoothstep(-soft, soft, distance);
    } else if (kind == 5) {
        let strokeDistance = abs(distance) - input.params.z * 0.5;
        coverage = 1.0 - smoothstep(-aa, aa, strokeDistance);
    } else if (kind != 7) {
        coverage = 1.0 - smoothstep(-aa, aa, distance);
    }

    color.a = color.a * coverage;

    if (globals.srgb > 0.5) {
        color = vec4<f32>(srgbToLinear(color.rgb), color.a);
    }

    return color;
}
"""
