namespace Fenix.Gpu

open System
open System.Collections.Generic

[<Struct>]
type ColorLoad =
    | ClearColor of r: float * g: float * b: float * a: float
    | LoadColor

[<Struct>]
type DepthLoad =
    | ClearDepth of depth: float32
    | LoadDepth

[<Struct>]
type ColorAttachment =
    { View: GpuTextureView
      ResolveTarget: GpuTextureView voption
      Load: ColorLoad
      Store: StoreOp }

module ColorAttachment =
    let clear view r g b a =
        { View = view
          ResolveTarget = ValueNone
          Load = ClearColor(r, g, b, a)
          Store = StoreOp.Store }

    let load view =
        { View = view
          ResolveTarget = ValueNone
          Load = LoadColor
          Store = StoreOp.Store }

    /// Renders into a multisampled `view`, resolves into `resolveTarget` and discards the samples.
    let resolve view resolveTarget load =
        { View = view
          ResolveTarget = ValueSome resolveTarget
          Load = load
          Store = StoreOp.Discard }

[<Struct>]
type StencilAttachment =
    { Load: LoadOp
      Store: StoreOp
      Clear: uint32 }

[<Struct>]
type DepthAttachment =
    { View: GpuTextureView
      Load: DepthLoad
      Store: StoreOp
      ReadOnly: bool
      Stencil: StencilAttachment voption }

module DepthAttachment =
    let clear view depth store =
        { View = view
          Load = ClearDepth depth
          Store = store
          ReadOnly = false
          Stencil = ValueNone }

    let load view store =
        { View = view
          Load = LoadDepth
          Store = store
          ReadOnly = false
          Stencil = ValueNone }

    let readOnly view =
        { View = view
          Load = LoadDepth
          Store = StoreOp.Store
          ReadOnly = true
          Stencil = ValueNone }

type GpuCommandKind =
    | SetPipeline = 0uy
    | SetBindGroup = 1uy
    | SetVertexBuffer = 2uy
    | SetIndexBuffer = 3uy
    | SetViewport = 4uy
    | SetScissor = 5uy
    | SetStencilReference = 6uy
    | Draw = 7uy
    | DrawIndexed = 8uy
    | DrawIndirect = 9uy
    | DrawIndexedIndirect = 10uy
    | Dispatch = 11uy
    | DispatchIndirect = 12uy
    | SetBlendConstant = 13uy

/// One command of a pass, as plain data. `GpuCommand` in the encoder says what each number means for each kind.
[<Struct>]
type GpuCommand =
    { Kind: GpuCommandKind
      Slot: int
      Resource: GpuResource
      Offset: uint64
      Size: uint64
      A: int
      B: int
      C: int
      D: int }

module GpuCommand =
    let inline private make kind slot resource offset size a b c d =
        { Kind = kind
          Slot = slot
          Resource = resource
          Offset = offset
          Size = size
          A = a
          B = b
          C = c
          D = d }

    let pipeline (value: GpuResource) =
        make GpuCommandKind.SetPipeline 0 value 0UL 0UL 0 0 0 0

    /// `A` is 1 when `Offset` holds a dynamic offset.
    let bindGroup slot (group: GpuBindGroup) (dynamicOffset: uint32 voption) =
        match dynamicOffset with
        | ValueSome offset -> make GpuCommandKind.SetBindGroup slot group (uint64 offset) 0UL 1 0 0 0
        | ValueNone -> make GpuCommandKind.SetBindGroup slot group 0UL 0UL 0 0 0 0

    let vertexBuffer slot (buffer: GpuBuffer) offset size =
        make GpuCommandKind.SetVertexBuffer slot buffer offset size 0 0 0 0

    /// `A` is the `IndexFormat`.
    let indexBuffer (buffer: GpuBuffer) (format: IndexFormat) offset size =
        make GpuCommandKind.SetIndexBuffer 0 buffer offset size (int format) 0 0 0

    /// The four numbers are float32 bits.
    let viewport (x: float32) (y: float32) (width: float32) (height: float32) =
        let bits = BitConverter.SingleToInt32Bits
        make GpuCommandKind.SetViewport 0 null 0UL 0UL (bits x) (bits y) (bits width) (bits height)

    let scissor x y width height =
        make GpuCommandKind.SetScissor 0 null 0UL 0UL x y width height

    let stencilReference (reference: uint32) =
        make GpuCommandKind.SetStencilReference 0 null (uint64 reference) 0UL 0 0 0 0

    /// The four numbers are float32 bits.
    let blendConstant (red: float32) (green: float32) (blue: float32) (alpha: float32) =
        let bits = BitConverter.SingleToInt32Bits
        make GpuCommandKind.SetBlendConstant 0 null 0UL 0UL (bits red) (bits green) (bits blue) (bits alpha)

    let draw vertexCount instanceCount firstVertex firstInstance =
        make GpuCommandKind.Draw 0 null 0UL 0UL vertexCount instanceCount firstVertex firstInstance

    /// The base vertex travels in `Slot`.
    let drawIndexed indexCount instanceCount firstIndex baseVertex firstInstance =
        make GpuCommandKind.DrawIndexed baseVertex null 0UL 0UL indexCount instanceCount firstIndex firstInstance

    let indirect kind (buffer: GpuBuffer) offset = make kind 0 buffer offset 0UL 0 0 0 0

    let dispatch x y z =
        make GpuCommandKind.Dispatch 0 null 0UL 0UL x y z 0

/// One step of a frame. A pass names its commands as a range of the list they were recorded in.
[<Struct>]
type FrameStep =
    | RenderStep of label: string * colors: ColorAttachment[] * depth: DepthAttachment voption * first: int * count: int
    | ComputeStep of label: string * first: int * count: int
    | CopyBufferStep of
        fromBuffer: GpuBuffer *
        fromOffset: uint64 *
        intoBuffer: GpuBuffer *
        intoOffset: uint64 *
        size: uint64
    | CopyTextureStep of fromTexture: GpuTexture * intoTexture: GpuTexture

    member this.Label =
        match this with
        | RenderStep(label, _, _, _, _)
        | ComputeStep(label, _, _) -> label
        | CopyBufferStep(source, _, destination, _, _) -> $"{source.Label} -> {destination.Label}"
        | CopyTextureStep(source, destination) -> $"{source.Label} -> {destination.Label}"

/// Everything an encoder was asked to do, as data: what tests read, what a capture writes and what the
/// native encoder is fed from.
[<Sealed>]
type FrameCommands internal () =
    let mutable commands = Array.zeroCreate<GpuCommand> 256
    let mutable count = 0
    let steps = ResizeArray<FrameStep>()
    let singles = ResizeArray<ColorAttachment[]>()
    let mutable single = 0
    let groups = Array.zeroCreate<GpuBindGroup> 8
    let vertexBuffers = Array.zeroCreate<GpuBuffer> 8
    let vertexOffsets = Array.zeroCreate<uint64> 8
    let vertexSizes = Array.zeroCreate<uint64> 8
    let mutable pipeline: GpuResource = null
    let mutable indexed = false
    let mutable openPass = 0
    let mutable passes = 0
    let mutable passFirst = 0
    let mutable passLabel = ""

    let add (command: GpuCommand) =
        if count = commands.Length then
            Array.Resize(&commands, count * 2)

        commands[count] <- command
        count <- count + 1

    let reject reason =
        invalidOp $"Pass '{passLabel}', command {count - passFirst}: {reason}"

    let check pass =
        if pass <> openPass then
            invalidOp "The pass already ended."

    let slot index limit =
        if index < 0 || index >= limit then
            reject $"slot {index} does not exist."

    member _.Steps: IReadOnlyList<FrameStep> = steps
    member _.CommandCount = count
    member _.Commands(first: int, count: int) = ReadOnlySpan(commands, first, count)
    member internal _.PassFirst = passFirst
    member internal _.PassLabel = passLabel

    /// `color` as the only one of a pass, in an array that the next frame reuses.
    member internal _.Single(color: ColorAttachment) =
        if single = singles.Count then
            singles.Add(Array.zeroCreate 1)

        let colors = singles[single]
        single <- single + 1
        colors[0] <- color
        colors

    /// Opens a pass and returns its number, which every command of the pass carries.
    member internal _.Open label =
        if openPass <> 0 then
            invalidOp $"Pass '{label}' cannot begin before '{passLabel}' ends."

        passes <- passes + 1
        openPass <- passes
        passFirst <- count
        passLabel <- label
        pipeline <- null
        indexed <- false
        Array.Clear groups
        Array.Clear vertexBuffers
        openPass

    member internal _.Close pass =
        check pass
        openPass <- 0

    member internal _.Add(step: FrameStep) =
        if openPass <> 0 then
            invalidOp $"A copy cannot be recorded inside pass '{passLabel}'."

        steps.Add step

    member internal _.AddPass(step: FrameStep) = steps.Add step

    /// Setting the state a pass already has records nothing.
    member internal _.SetPipeline(pass, value: GpuResource) =
        check pass

        if not (obj.ReferenceEquals(pipeline, value)) then
            value.ThrowIfDisposed()
            pipeline <- value
            add (GpuCommand.pipeline value)

    member internal _.SetBindGroup(pass, index, group: GpuBindGroup, offset: uint32 voption) =
        check pass
        slot index groups.Length

        if offset.IsSome || not (obj.ReferenceEquals(groups[index], group)) then
            group.ThrowIfDisposed()
            groups[index] <- if offset.IsSome then null else group
            add (GpuCommand.bindGroup index group offset)

    member internal _.SetVertexBuffer(pass, index, buffer: GpuBuffer, offset, size) =
        check pass
        slot index vertexBuffers.Length

        if
            not (obj.ReferenceEquals(vertexBuffers[index], buffer))
            || vertexOffsets[index] <> offset
            || vertexSizes[index] <> size
        then
            buffer.ThrowIfDisposed()
            vertexBuffers[index] <- buffer
            vertexOffsets[index] <- offset
            vertexSizes[index] <- size
            add (GpuCommand.vertexBuffer index buffer offset size)

    member internal _.SetIndexBuffer(pass, buffer: GpuBuffer, format, offset, size) =
        check pass
        buffer.ThrowIfDisposed()
        indexed <- true
        add (GpuCommand.indexBuffer buffer format offset size)

    member internal _.SetState(pass, command: GpuCommand) =
        check pass
        add command

    member internal _.Work(pass, command: GpuCommand) =
        check pass

        if isNull pipeline then
            reject "no pipeline is set."

        match command.Kind with
        | GpuCommandKind.DrawIndexed
        | GpuCommandKind.DrawIndexedIndirect when not indexed -> reject "no index buffer is set."
        | _ -> ()

        if not (isNull command.Resource) then
            command.Resource.ThrowIfDisposed()

        add command

    /// Records a command that came out of another list, checked like the original.
    member internal this.Repeat(pass, command: GpuCommand) =
        match command.Kind with
        | GpuCommandKind.SetPipeline -> this.SetPipeline(pass, command.Resource)
        | GpuCommandKind.SetBindGroup ->
            let offset =
                if command.A = 1 then
                    ValueSome(uint32 command.Offset)
                else
                    ValueNone

            this.SetBindGroup(pass, command.Slot, (command.Resource :?> GpuBindGroup), offset)
        | GpuCommandKind.SetVertexBuffer ->
            this.SetVertexBuffer(pass, command.Slot, (command.Resource :?> GpuBuffer), command.Offset, command.Size)
        | GpuCommandKind.SetIndexBuffer ->
            this.SetIndexBuffer(
                pass,
                (command.Resource :?> GpuBuffer),
                enum<IndexFormat> command.A,
                command.Offset,
                command.Size
            )
        | GpuCommandKind.SetViewport
        | GpuCommandKind.SetScissor
        | GpuCommandKind.SetStencilReference
        | GpuCommandKind.SetBlendConstant -> this.SetState(pass, command)
        | _ -> this.Work(pass, command)

    member internal _.Clear() =
        Array.Clear(commands, 0, count)
        count <- 0
        steps.Clear()

        for index in 0 .. single - 1 do
            Array.Clear singles[index]

        single <- 0
        Array.Clear groups
        Array.Clear vertexBuffers
        pipeline <- null
        openPass <- 0
