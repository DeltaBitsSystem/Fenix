namespace Fenix.Gpu

open System
open System.Collections.Generic
open System.IO
open System.IO.Compression
open System.Runtime.InteropServices
open System.Text.Json
open System.Text.Json.Nodes
open System.Threading.Tasks

/// How GPU objects are described in a capture, besides the specs they already carry.
type internal CapturedBuffer =
    { Label: string
      Usage: BufferUsage
      Size: uint64 }

type internal CapturedView =
    {
        /// None for the picture of a window, whose size and format stand in for it.
        Texture: GpuTexture
        Window: FrameTextureSpec option
        Spec: TextureViewSpec
    }

type internal CapturedSampler = { Label: string; Spec: SamplerSpec }

type internal CapturedLayout =
    { Label: string
      Entries: BindGroupLayoutEntry[] }

type internal CapturedPipelineLayout =
    { Label: string
      Groups: GpuBindGroupLayout[] }

type internal CapturedGroup =
    { Label: string
      Layout: GpuBindGroupLayout
      Entries: BindGroupEntry[] }

module internal CaptureFile =
    [<Literal>]
    let Version = 1

    let bufferData index = $"data/buffer {index}.bin"

    let textureData index level layer =
        $"data/texture {index} mip {level} layer {layer}.bin"

    /// Depth formats whose contents WebGPU lets out of the GPU, and every colour format.
    let readable format =
        not (TextureFormats.isDepth format)
        || format = TextureFormat.Depth32Float
        || format = TextureFormat.Depth16Unorm

/// Gives every GPU object a capture mentions a name, in the order they are met.
type private CaptureNames() =
    let names = Dictionary<GpuResource, string>(HashIdentity.Reference)
    let kinds = Dictionary<string, ResizeArray<GpuResource>>()

    let kindOf (resource: GpuResource) =
        match resource with
        | :? GpuBuffer -> "buffer"
        | :? GpuTexture -> "texture"
        | :? GpuTextureView -> "view"
        | :? GpuSampler -> "sampler"
        | :? GpuShader -> "shader"
        | :? GpuBindGroupLayout -> "layout"
        | :? GpuPipelineLayout -> "pipeline layout"
        | :? GpuBindGroup -> "group"
        | :? GpuRenderPipeline -> "render pipeline"
        | :? GpuComputePipeline -> "compute pipeline"
        | other -> invalidOp $"A capture cannot hold '{other.Label}'."

    member _.Of(resource: GpuResource) =
        match names.TryGetValue resource with
        | true, name -> name
        | _ ->
            let kind = kindOf resource

            let known =
                match kinds.TryGetValue kind with
                | true, known -> known
                | _ ->
                    let known = ResizeArray()
                    kinds[kind] <- known
                    known

            let name = $"{kind} {known.Count}"
            known.Add resource
            names[resource] <- name
            name

    member _.All<'T when 'T :> GpuResource>(kind: string) : 'T[] =
        match kinds.TryGetValue kind with
        | true, known -> known |> Seq.map (fun resource -> resource :> obj :?> 'T) |> Array.ofSeq
        | _ -> [||]

/// Writes everything a frame needs to a file, from which `FrameReplay` draws it again without the game: passes,
/// pipelines, shaders as text, and the contents buffers and textures had before the frame.
module FrameCapture =
    /// Textures whose earlier contents the frame uses. The rest are drawn whole before anything reads them.
    let private usedContents (commands: FrameCommands) =
        let whole = HashSet<GpuTexture>(HashIdentity.Reference)
        let used = HashSet<GpuTexture>(HashIdentity.Reference)

        let reads (texture: GpuTexture) =
            if not (whole.Contains texture) then
                used.Add texture |> ignore

        let draws (view: GpuTextureView) cleared =
            match view.Texture with
            | None -> ()
            | Some texture when cleared && texture.Layers = 1 && texture.MipLevels = 1 ->
                if not (used.Contains texture) then
                    whole.Add texture |> ignore
            | Some texture -> reads texture

        let bound first count =
            for command in commands.Commands(first, count) do
                match command.Resource with
                | :? GpuBindGroup as group ->
                    for entry in group.Entries do
                        match entry.Resource with
                        | BindingResource.View view -> Option.iter reads view.Texture
                        | _ -> ()
                | _ -> ()

        for step in commands.Steps do
            match step with
            | RenderStep(_, colors, depth, first, count) ->
                bound first count

                for color in colors do
                    draws color.View (color.Load <> LoadColor)

                    match color.ResolveTarget with
                    | ValueSome target -> draws target true
                    | ValueNone -> ()

                match depth with
                | ValueSome depth -> draws depth.View (depth.Load <> LoadDepth)
                | ValueNone -> ()
            | ComputeStep(_, first, count) -> bound first count
            | CopyTextureStep(source, destination) ->
                reads source

                if destination.Layers = 1 && destination.MipLevels = 1 then
                    draws destination.View true
                else
                    reads destination
            | CopyBufferStep _ -> ()

        used

    let private fileName (label: string) =
        String.map
            (fun letter ->
                if Char.IsLetterOrDigit letter || letter = '-' then
                    letter
                else
                    ' ')
            label

    let private write (gpu: GpuDevice) (path: string) (commands: FrameCommands) =
        let names = CaptureNames()

        let describe (value: 'T) =
            StructuralJson.write names.Of typeof<'T> (box value)

        // From what uses to what is used, so each list is complete by the time it is written.
        let steps = describe (Array.ofSeq commands.Steps)
        let list = describe (commands.Commands(0, commands.CommandCount).ToArray())

        let renderPipelines =
            names.All<GpuRenderPipeline> "render pipeline" |> Array.map _.Spec |> describe

        let computePipelines =
            names.All<GpuComputePipeline> "compute pipeline" |> Array.map _.Spec |> describe

        let groups =
            names.All<GpuBindGroup> "group"
            |> Array.map (fun group ->
                { CapturedGroup.Label = group.Label
                  Layout = group.Layout
                  Entries = group.Entries })
            |> describe

        let pipelineLayouts =
            names.All<GpuPipelineLayout> "pipeline layout"
            |> Array.map (fun layout ->
                { CapturedPipelineLayout.Label = layout.Label
                  Groups = layout.Groups })
            |> describe

        let layouts =
            names.All<GpuBindGroupLayout> "layout"
            |> Array.map (fun layout ->
                { CapturedLayout.Label = layout.Label
                  Entries = layout.Entries })
            |> describe

        let views =
            names.All<GpuTextureView> "view"
            |> Array.map (fun view ->
                { Texture = Option.toObj view.Texture
                  Window =
                    (match view.Texture with
                     | Some _ -> None
                     | None ->
                         Some
                             { Name = view.Label
                               Width = view.Width
                               Height = view.Height
                               Format = view.Format
                               Samples = 1 })
                  Spec = view.Spec })
            |> describe

        let samplers =
            names.All<GpuSampler> "sampler"
            |> Array.map (fun sampler ->
                { CapturedSampler.Label = sampler.Label
                  Spec = sampler.Spec })
            |> describe

        let buffers = names.All<GpuBuffer> "buffer"
        let textures = names.All<GpuTexture> "texture"
        let shaders = names.All<GpuShader> "shader"

        let shaderFiles =
            shaders
            |> Array.mapi (fun index shader -> $"shaders/{index} {fileName shader.Label}.wgsl")

        let used = usedContents commands

        let missing =
            textures
            |> Array.filter (fun texture ->
                used.Contains texture
                && (texture.Samples > 1 || not (CaptureFile.readable texture.Format)))

        use file = File.Create path
        use archive = new ZipArchive(file, ZipArchiveMode.Create)

        let entry (name: string) (data: byte[]) =
            use stream = archive.CreateEntry(name, CompressionLevel.Fastest).Open()
            stream.Write(ReadOnlySpan data)

        buffers
        |> Array.iteri (fun index buffer ->
            let data = Array.zeroCreate<byte> (int buffer.Size)
            gpu.ReadBuffer(buffer, 0UL, Span data)
            entry (CaptureFile.bufferData index) data)

        textures
        |> Array.iteri (fun index texture ->
            if used.Contains texture && not (Array.contains texture missing) then
                for level in 0 .. texture.MipLevels - 1 do
                    for layer in 0 .. texture.Layers - 1 do
                        let data = gpu.ReadTexture(texture, level, layer)
                        entry (CaptureFile.textureData index level layer) data)

        for index in 0 .. shaders.Length - 1 do
            entry shaderFiles[index] (Text.Encoding.UTF8.GetBytes shaders[index].Wgsl)

        let manifest = JsonObject()
        let set (name: string) (value: JsonNode) = manifest[name] <- value
        set "version" (JsonValue.Create CaptureFile.Version)
        set "adapter" (JsonValue.Create gpu.Capabilities.AdapterName)
        set "missing" (missing |> Array.map _.Label |> describe)
        set "steps" steps
        set "shaders" (describe shaderFiles)

        set
            "buffers"
            (buffers
             |> Array.map (fun buffer ->
                 { CapturedBuffer.Label = buffer.Label
                   Usage = buffer.Usage
                   Size = buffer.Size })
             |> describe)

        set "textures" (textures |> Array.map _.Spec |> describe)
        set "views" views
        set "samplers" samplers
        set "layouts" layouts
        set "pipelineLayouts" pipelineLayouts
        set "groups" groups
        set "renderPipelines" renderPipelines
        set "computePipelines" computePipelines
        set "commands" list

        let text = manifest.ToJsonString(JsonSerializerOptions(WriteIndented = true))
        entry "frame.json" (Text.Encoding.UTF8.GetBytes text)

    /// Writes what `encoder` recorded so far. Call it before the encoder is submitted: the contents saved are the ones
    /// its passes are about to see. Waits for the GPU.
    let save (path: string) (encoder: GpuEncoder) =
        write encoder.Device path encoder.Commands

    /// Writes the next frame shown in a window. The task ends when the file is complete, or with what went wrong; the
    /// frame is shown either way.
    let next (gpu: GpuDevice) (path: string) : Task =
        let finished =
            TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)

        gpu.NextFrame <-
            ValueSome(fun commands ->
                try
                    write gpu path commands
                    finished.SetResult()
                with error ->
                    finished.SetException error)

        finished.Task

/// A captured frame made again on this device. Its shaders are the text files of the capture: edit one, and the
/// replay shows the change.
[<Sealed>]
type FrameReplay
    private (gpu: GpuDevice, owner: GpuOwner, steps: FrameStep[], commands: GpuCommand[], missing: string[]) =
    let mutable disposed = false

    static let restoreShader =
        """
@group(0) @binding(0) var saved: texture_2d<f32>;

@vertex fn vs(@builtin(vertex_index) index: u32) -> @builtin(position) vec4<f32> {
    return vec4<f32>(f32((index << 1u) & 2u) * 2.0 - 1.0, f32(index & 2u) * 2.0 - 1.0, 0.0, 1.0);
}

@fragment fn fs(@builtin(position) at: vec4<f32>) -> @builtin(frag_depth) f32 {
    return textureLoad(saved, vec2<i32>(at.xy), 0).r;
}
"""

    /// Depth cannot be written from memory, so it is drawn.
    static let restoreDepth (gpu: GpuDevice) (texture: GpuTexture) level layer (data: byte[]) =
        use owner = new GpuOwner()
        let width = max 1 (texture.Width >>> level)
        let height = max 1 (texture.Height >>> level)

        let depths =
            if texture.Format = TextureFormat.Depth16Unorm then
                MemoryMarshal.Cast<byte, uint16>(ReadOnlySpan data).ToArray()
                |> Array.map (fun value -> float32 value / 65535f)
            else
                MemoryMarshal.Cast<byte, float32>(ReadOnlySpan data).ToArray()

        let saved =
            owner.Own(
                gpu.CreateTexture(
                    TextureSpec.create
                        "saved depth"
                        width
                        height
                        TextureFormat.R32Float
                        (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
                )
            )

        saved.WriteMip(0, MemoryMarshal.AsBytes(ReadOnlySpan depths))

        let layout =
            owner.Own(
                gpu.CreateBindGroupLayout(
                    "saved depth",
                    [| BindGroupLayouts.unfilterableTexture2d 0u ShaderStage.Fragment |]
                )
            )

        let group =
            owner.Own(gpu.CreateBindGroup("saved depth", layout, [| BindGroups.texture 0u saved |]))

        let pipelineLayout =
            owner.Own(gpu.CreatePipelineLayout("saved depth", [| layout |]))

        let shader = owner.Own(gpu.CreateShader("saved depth", restoreShader))

        let pipeline =
            owner.Own(
                gpu.CreateRenderPipeline
                    { RenderPipelineSpec.depthOnly
                          "saved depth"
                          pipelineLayout
                          shader
                          "vs"
                          (DepthStencilSpec.depth texture.Format true CompareFunction.Always) with
                        Fragment = Some { Entry = "fs"; Targets = [||] } }
            )

        let view =
            owner.Own(
                texture.CreateView
                    { TextureViewSpec.layer "saved depth" layer with
                        BaseMipLevel = level }
            )

        use encoder = GpuEncoder.Create(gpu, "saved depth")

        let pass =
            encoder.BeginDepthPass("saved depth", DepthAttachment.clear view 0f StoreOp.Store)

        pass.SetPipeline pipeline
        pass.SetBindGroup(0, group)
        pass.Draw 3
        pass.End()
        encoder.Submit()

    /// What a step drew that can be looked at: its first colour, or its depth when it has none.
    static let pictureOf step =
        match step with
        | RenderStep(_, colors, _, _, _) when colors.Length > 0 ->
            match colors[0].ResolveTarget with
            | ValueSome target -> Some target
            | ValueNone -> Some colors[0].View
        | RenderStep(_, _, ValueSome depth, _, _) -> Some depth.View
        | CopyTextureStep(_, destination) -> Some destination.View
        | _ -> None

    /// Makes every object of the capture again. Files in the folder `changes`, named as in the capture, are read in place
    /// of the captured ones: an edited shader, for example.
    static member Open(gpu: GpuDevice, path: string, ?changes: string) : FrameReplay =
        use archive = ZipFile.OpenRead path

        let changed (name: string) =
            changes
            |> Option.map (fun folder -> Path.Combine(folder, name))
            |> Option.filter File.Exists

        let bytes (name: string) =
            match changed name, archive.GetEntry name with
            | Some file, _ -> Some(File.ReadAllBytes file)
            | None, null -> None
            | None, entry ->
                use stream = entry.Open()
                let data = Array.zeroCreate<byte> (int entry.Length)
                stream.ReadExactly(Span data)
                Some data

        let manifest =
            match bytes "frame.json" with
            | Some data -> JsonNode.Parse(ReadOnlySpan data)
            | None -> invalidArg (nameof path) $"'{path}' is not a frame capture."

        let version = manifest["version"].GetValue<int>()

        if version <> CaptureFile.Version then
            invalidArg
                (nameof path)
                $"'{path}' is a capture of version {version}; this Fenix reads version {CaptureFile.Version}."

        let owner = new GpuOwner()

        try
            let found = Dictionary<string, GpuResource>()

            let load (name: string) : 'T[] =
                StructuralJson.read (fun key -> found[key]) typeof<'T[]> manifest[name] :?> 'T[]

            let make kind name (create: int -> 'T -> #GpuResource) =
                load name
                |> Array.iteri (fun index spec -> found[$"{kind} {index}"] <- owner.Own(create index spec))

            make "buffer" "buffers" (fun index (spec: CapturedBuffer) ->
                let buffer =
                    gpu.CreateBuffer(spec.Label, spec.Usage ||| BufferUsage.CopyDst, spec.Size)

                bytes (CaptureFile.bufferData index)
                |> Option.iter (fun data -> buffer.Write(ReadOnlySpan data))

                buffer)

            make "texture" "textures" (fun index (spec: TextureSpec) ->
                let depth = TextureFormats.isDepth spec.Format

                let usage =
                    if spec.Samples > 1 then TextureUsage.None
                    elif depth then TextureUsage.RenderAttachment
                    else TextureUsage.CopyDst

                let texture =
                    gpu.CreateTexture
                        { spec with
                            Usage = spec.Usage ||| usage }

                for level in 0 .. texture.MipLevels - 1 do
                    for layer in 0 .. texture.Layers - 1 do
                        match bytes (CaptureFile.textureData index level layer) with
                        | None -> ()
                        | Some data when depth -> restoreDepth gpu texture level layer data
                        | Some data ->
                            let region =
                                { TextureRegion.mip level spec.Width spec.Height with
                                    Layer = layer }

                            texture.Write(
                                region,
                                TextureFormats.bytesPerRow spec.Format region.Width,
                                ReadOnlySpan data
                            )

                texture)

            make "view" "views" (fun _ (view: CapturedView) ->
                match view.Window with
                | None -> view.Texture.CreateView view.Spec
                | Some window ->
                    let texture =
                        owner.Own(
                            gpu.CreateTexture(
                                TextureSpec.create
                                    window.Name
                                    window.Width
                                    window.Height
                                    window.Format
                                    TextureUsage.RenderAttachment
                            )
                        )

                    texture.CreateView view.Spec)

            make "sampler" "samplers" (fun _ (sampler: CapturedSampler) ->
                gpu.CreateSampler(sampler.Label, sampler.Spec))

            make "shader" "shaders" (fun _ (name: string) ->
                match bytes name with
                | Some wgsl -> gpu.CreateShader(name, Text.Encoding.UTF8.GetString wgsl)
                | None -> invalidArg (nameof path) $"'{path}' lacks {name}.")

            make "layout" "layouts" (fun _ (layout: CapturedLayout) ->
                gpu.CreateBindGroupLayout(layout.Label, layout.Entries))

            make "pipeline layout" "pipelineLayouts" (fun _ (layout: CapturedPipelineLayout) ->
                gpu.CreatePipelineLayout(layout.Label, layout.Groups))

            make "group" "groups" (fun _ (group: CapturedGroup) ->
                gpu.CreateBindGroup(group.Label, group.Layout, group.Entries))

            make "render pipeline" "renderPipelines" (fun _ (spec: RenderPipelineSpec) -> gpu.CreateRenderPipeline spec)

            make "compute pipeline" "computePipelines" (fun _ (spec: ComputePipelineSpec) ->
                gpu.CreateComputePipeline spec)

            new FrameReplay(gpu, owner, load "steps", load "commands", load "missing")
        with _ ->
            (owner :> IDisposable).Dispose()
            reraise ()

    member _.Steps: IReadOnlyList<FrameStep> = steps
    member _.CommandCount = commands.Length

    /// Textures the frame reads whose contents could not be saved, multisampled ones among them; the replay starts
    /// them empty.
    member _.Missing: IReadOnlyList<string> = missing

    /// Records steps 0 to `last` into `encoder`. What the last one draws is stored even if the frame would drop it.
    member _.Record(encoder: GpuEncoder, last: int, timer: GpuPassTimer option) =
        if disposed then
            raise (ObjectDisposedException(nameof FrameReplay))

        let last = min last (steps.Length - 1)

        for index in 0..last do
            match timer with
            | Some timer -> encoder.TimeAs(timer, $"{index} {steps[index].Label}")
            | None -> ()

            match steps[index] with
            | RenderStep(label, colors, depth, first, count) ->
                let colors, depth =
                    if index = last then
                        colors |> Array.map (fun color -> { color with Store = StoreOp.Store }),
                        depth |> ValueOption.map (fun depth -> { depth with Store = StoreOp.Store })
                    else
                        colors, depth

                let pass = encoder.BeginRenderPass(label, colors, depth)

                for command in ReadOnlySpan(commands, first, count) do
                    pass.Repeat command

                pass.End()
            | ComputeStep(label, first, count) ->
                let pass = encoder.BeginComputePass label

                for command in ReadOnlySpan(commands, first, count) do
                    pass.Repeat command

                pass.End()
            | CopyBufferStep(source, sourceOffset, destination, destinationOffset, size) ->
                encoder.CopyBuffer(source, sourceOffset, destination, destinationOffset, size)
            | CopyTextureStep(source, destination) -> encoder.CopyTexture(source, destination)

        encoder.StopTiming()

    /// Draws steps 0 to `last` and answers what the last of them that draws a picture left; none when none does.
    member this.Draw(last: int) : GpuTextureView option =
        use encoder = GpuEncoder.Create(gpu, "replay")
        this.Record(encoder, last, None)
        encoder.Submit()

        steps
        |> Array.truncate (min last steps.Length + 1)
        |> Array.rev
        |> Array.tryPick pictureOf

    /// The whole frame.
    member this.Draw() = this.Draw steps.Length

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                (owner :> IDisposable).Dispose()
