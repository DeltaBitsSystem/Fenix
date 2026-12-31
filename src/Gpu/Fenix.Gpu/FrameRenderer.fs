namespace Fenix.Gpu

open System
open System.Collections.Generic
open System.Diagnostics

[<Struct>]
type FrameStageTime =
    {
        Name: string
        /// Time spent recording, this frame.
        CpuMs: float
        /// Time on the GPU a few frames ago; none without timestamp queries or before the first answer.
        GpuMs: float voption
    }

/// A pass with everything resolved but the output, which arrives with each frame.
type private ReadyPass<'Frame> =
    { Pass: FramePass<'Frame>
      Stage: int
      Colors: ColorAttachment[]
      OutputColor: bool[]
      OutputResolve: bool[]
      Depth: DepthAttachment voption
      Groups: struct (int * GpuBindGroup)[]
      Source: GpuTexture
      Destination: GpuTexture }

/// Runs a frame described as data. `describe` is asked for the passes only when `Key` changes (the size, a setting
/// that adds or removes passes); in between a frame costs what recording it costs, and allocates no textures or bind
/// groups. Times every stage on its own.
[<Sealed>]
type FrameRenderer<'Key, 'Frame when 'Key: equality>
    (gpu: GpuDevice, describe: 'Key -> Result<FrameGraph<'Frame>, FrameGraphError>) =
    let timer = GpuPassTimer.TryCreate(gpu, 128)
    let groups = ResizeArray<GpuBindGroup>()
    let textures = ResizeArray<GpuTexture>()
    let mutable key = ValueNone
    let mutable graph: FrameGraph<'Frame> option = None
    let mutable passes: ReadyPass<'Frame>[] = [||]
    let mutable stages: FrameStageTime[] = [||]
    let mutable disposed = false

    let dispose (values: ResizeArray<'T> when 'T :> IDisposable) =
        for value in values do
            value.Dispose()

        values.Clear()

    let sameKey (next: 'Key) =
        match key with
        | ValueSome current -> EqualityComparer<'Key>.Default.Equals(current, next)
        | ValueNone -> false

    /// Textures of the previous graph that fit the next one are used again.
    let allocate (graph: FrameGraph<'Frame>) =
        let spare = ResizeArray textures
        textures.Clear()
        let made = Dictionary<int, GpuTexture>()
        let found = Dictionary<FrameTexture, GpuTexture>()

        try
            for texture in graph.Textures do
                let memory =
                    match made.TryGetValue texture.Memory with
                    | true, known -> known
                    | _ ->
                        let spec = texture.Texture

                        let wanted =
                            TextureSpec.create spec.Name spec.Width spec.Height spec.Format texture.Usage
                            |> TextureSpec.withSamples spec.Samples

                        let index =
                            spare.FindIndex(fun old -> { old.Spec with Label = wanted.Label } = wanted)

                        let memory =
                            if index >= 0 then
                                let old = spare[index]
                                spare.RemoveAt index
                                old
                            else
                                gpu.CreateTexture wanted

                        textures.Add memory
                        made[texture.Memory] <- memory
                        memory

                found[FrameTexture.Transient texture.Texture] <- memory
        finally
            dispose spare

        found

    let build (graph: FrameGraph<'Frame>) =
        dispose groups
        let found = allocate graph

        let textureOf texture =
            match texture with
            | FrameTexture.Redrawn value
            | FrameTexture.Kept value -> value
            | FrameTexture.Transient _ -> found[texture]
            | FrameTexture.Output _ -> null

        let viewOf texture =
            match textureOf texture with
            | null -> null
            | value -> value.View

        let names = graph.Passes |> Seq.map _.Stage |> Seq.distinct |> Array.ofSeq

        stages <-
            names
            |> Array.map (fun name ->
                { Name = name
                  CpuMs = 0.0
                  GpuMs = ValueNone })

        let store index (texture: FrameTexture) =
            if graph.IsStored(index, texture.Name) then
                StoreOp.Store
            else
                StoreOp.Discard

        let ready index (pass: FramePass<'Frame>) =
            let colors, depth =
                match pass.Work with
                | Draw(colors, depth, _) -> Array.ofList colors, depth
                | _ -> [||], None

            let source, destination =
                match pass.Work with
                | Copy(source, destination) -> textureOf source, textureOf destination
                | _ -> null, null

            { Pass = pass
              Stage = Array.IndexOf(names, pass.Stage)
              Colors =
                colors
                |> Array.map (fun color ->
                    { View = viewOf color.Texture
                      ResolveTarget =
                        match color.Resolve with
                        | Some target -> ValueSome(viewOf target)
                        | None -> ValueNone
                      Load = color.Load
                      Store = store index color.Texture })
              OutputColor = colors |> Array.map _.Texture.IsOutput
              OutputResolve =
                colors
                |> Array.map (fun color ->
                    match color.Resolve with
                    | Some target -> target.IsOutput
                    | None -> false)
              Depth =
                match depth with
                | Some value ->
                    ValueSome
                        { View = viewOf value.Texture
                          Load = value.Load
                          Store = store index value.Texture
                          ReadOnly = false
                          Stencil = ValueNone }
                | None -> ValueNone
              Groups =
                [| for bindings in pass.Bindings do
                       let entries =
                           [| for entry in bindings.Entries do
                                  match entry with
                                  | FrameEntry.Texture(binding, texture) ->
                                      BindGroups.texture binding (textureOf texture)
                                  | FrameEntry.Fixed entry -> entry |]

                       let group = gpu.CreateBindGroup(pass.Name, bindings.Layout, entries)
                       groups.Add group
                       struct (bindings.Slot, group) |]
              Source = source
              Destination = destination }

        passes <- graph.Passes |> Seq.mapi ready |> Array.ofSeq

    let ensure next =
        if disposed then
            raise (ObjectDisposedException "FrameRenderer")

        if not (sameKey next) then
            match describe next with
            | Error error -> invalidOp (FrameGraphError.describe error)
            | Ok described ->
                // A failure below leaves no graph, so the next frame tries again instead of drawing half of one.
                key <- ValueNone
                graph <- None
                build described
                graph <- Some described
                key <- ValueSome next

    let aim (pass: ReadyPass<'Frame>) (output: GpuTextureView) =
        for index in 0 .. pass.Colors.Length - 1 do
            if pass.OutputColor[index] then
                pass.Colors[index] <-
                    { pass.Colors[index] with
                        View = output }

            if pass.OutputResolve[index] then
                pass.Colors[index] <-
                    { pass.Colors[index] with
                        ResolveTarget = ValueSome output }

    let record (encoder: GpuEncoder) (output: GpuTextureView) (frame: 'Frame) (ready: ReadyPass<'Frame>) =
        match ready.Pass.Work with
        | Draw(_, _, work) ->
            aim ready output
            let pass = encoder.BeginRenderPass(ready.Pass.Name, ready.Colors, ready.Depth)

            try
                for struct (slot, group) in ready.Groups do
                    pass.SetBindGroup(slot, group)

                work frame pass
            finally
                pass.End()
        | Compute work ->
            let pass = encoder.BeginComputePass ready.Pass.Name

            try
                for struct (slot, group) in ready.Groups do
                    pass.SetBindGroup(slot, group)

                work frame pass
            finally
                pass.End()
        | Copy _ -> encoder.CopyTexture(ready.Source, ready.Destination)
        | Encode work -> work frame encoder

    let run (encoder: GpuEncoder) (output: GpuTextureView) (frame: 'Frame) =
        timer |> Option.iter _.BeginFrame()

        for index in 0 .. stages.Length - 1 do
            stages[index] <-
                { stages[index] with
                    CpuMs = 0.0
                    GpuMs =
                        match timer with
                        | Some timer -> timer.Latest stages[index].Name
                        | None -> ValueNone }

        for ready in passes do
            let wanted =
                match ready.Pass.When with
                | Some condition -> condition frame
                | None -> true

            if wanted then
                let started = Stopwatch.GetTimestamp()

                match timer with
                | Some timer -> encoder.TimeAs(timer, ready.Pass.Stage)
                | None -> ()

                try
                    record encoder output frame ready
                finally
                    encoder.StopTiming()

                let stage = stages[ready.Stage]

                stages[ready.Stage] <-
                    { stage with
                        CpuMs = stage.CpuMs + Stopwatch.GetElapsedTime(started).TotalMilliseconds }

        timer |> Option.iter _.Resolve(encoder)

    /// The graph in use, once a frame ran.
    member _.Graph = graph

    /// The stages in order with their latest times. The array is reused by the next frame.
    member _.Stages: IReadOnlyList<FrameStageTime> = stages

    /// GPU milliseconds of all stages, a few frames ago.
    member _.GpuMs =
        match timer with
        | Some timer -> timer.LatestTotal
        | None -> ValueNone

    /// Records one frame into `output`, whose size and format must be the ones the graph was described for.
    member _.Run(encoder: GpuEncoder, next: 'Key, output: GpuTextureView, frame: 'Frame) =
        ensure next

        match graph.Value.Output with
        | Some spec when
            spec.Width <> output.Width
            || spec.Height <> output.Height
            || spec.Format <> output.Format
            ->
            invalidArg
                (nameof output)
                $"The frame was described for {spec.Width}x{spec.Height} {spec.Format} and got {output.Width}x{output.Height} {output.Format}."
        | _ -> run encoder output frame

    /// Records one frame that draws only into textures it was given.
    member _.Run(encoder: GpuEncoder, next: 'Key, frame: 'Frame) =
        ensure next

        if graph.Value.Output.IsSome then
            invalidOp "The frame has an output; pass its view to Run."

        run encoder null frame

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                passes <- [||]
                dispose groups
                dispose textures
                timer |> Option.iter (fun timer -> (timer :> IDisposable).Dispose())
