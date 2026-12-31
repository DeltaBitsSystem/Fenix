namespace Fenix.Gpu

open System
open System.Collections.Generic

type FrameTextureSpec =
    { Name: string
      Width: int
      Height: int
      Format: TextureFormat
      Samples: int }

/// A texture as the passes of a frame see it. Where its memory comes from is the case it is.
[<RequireQualifiedAccess>]
type FrameTexture =
    /// Made by the frame and gone with it. The frame decides its usage, its memory and what is worth storing.
    | Transient of FrameTextureSpec
    /// Somebody else's texture that this frame draws anew: reading it before a pass wrote it is an error.
    | Redrawn of GpuTexture
    /// Somebody else's texture whose contents outlive the frame: a cache, or a picture redrawn only when it changes.
    | Kept of GpuTexture
    /// The picture the frame is drawn for, handed to `FrameRenderer.Run`.
    | Output of FrameTextureSpec

    member this.Spec =
        match this with
        | Transient spec
        | Output spec -> spec
        | Redrawn texture
        | Kept texture ->
            { Name = texture.Label
              Width = texture.Width
              Height = texture.Height
              Format = texture.Format
              Samples = texture.Samples }

    member this.Name = this.Spec.Name

module FrameTexture =
    let private spec name format width height samples =
        { Name = name
          Width = max 1 width
          Height = max 1 height
          Format = format
          Samples = max 1 samples }

    let transient name format width height =
        FrameTexture.Transient(spec name format width height 1)

    let multisampled name format width height samples =
        FrameTexture.Transient(spec name format width height samples)

    let output format width height =
        FrameTexture.Output(spec "output" format width height 1)

type FrameColor =
    { Texture: FrameTexture
      Resolve: FrameTexture option
      Load: ColorLoad }

module FrameColor =
    let clear texture r g b a =
        { Texture = texture
          Resolve = None
          Load = ClearColor(r, g, b, a) }

    let load texture =
        { Texture = texture
          Resolve = None
          Load = LoadColor }

    let resolvedInto target (color: FrameColor) = { color with Resolve = Some target }

type FrameDepth =
    { Texture: FrameTexture
      Load: DepthLoad }

module FrameDepth =
    let clear texture depth =
        { Texture = texture
          Load = ClearDepth depth }

    let load texture = { Texture = texture; Load = LoadDepth }

/// One entry of a bind group the frame makes, because it holds textures only the frame knows.
[<RequireQualifiedAccess>]
type FrameEntry =
    | Texture of binding: uint32 * texture: FrameTexture
    | Fixed of BindGroupEntry

/// A bind group made with the frame and set before the pass records.
type FrameBindings =
    { Slot: int
      Layout: GpuBindGroupLayout
      Entries: FrameEntry list }

type FrameWork<'Frame> =
    | Draw of colors: FrameColor list * depth: FrameDepth option * record: ('Frame -> RenderPass -> unit)
    | Compute of record: ('Frame -> ComputePass -> unit)
    | Copy of source: FrameTexture * destination: FrameTexture
    /// Work that begins passes of its own, such as a canvas. What it writes must be declared in `Writes`.
    | Encode of record: ('Frame -> GpuEncoder -> unit)

type FramePass<'Frame> =
    {
        Name: string
        /// Passes of one stage are timed as one number.
        Stage: string
        /// Asked every frame. A pass that may be skipped can only write `Kept` textures or draw over what is already
        /// there: nothing else would have contents when it is.
        When: ('Frame -> bool) option
        /// Textures read through bind groups the pass sets itself; those in `Bindings` count on their own.
        Reads: FrameTexture list
        /// Textures written other than as attachments or through `Bindings`.
        Writes: FrameTexture list
        Bindings: FrameBindings list
        Work: FrameWork<'Frame>
    }

module FramePass =
    let private make name work =
        { Name = name
          Stage = name
          When = None
          Reads = []
          Writes = []
          Bindings = []
          Work = work }

    let draw name colors depth record = make name (Draw(colors, depth, record))
    let compute name record = make name (Compute record)
    let copy name source destination = make name (Copy(source, destination))
    let encode name record = make name (Encode record)

    let inStage stage (pass: FramePass<'Frame>) = { pass with Stage = stage }
    let onlyWhen condition (pass: FramePass<'Frame>) = { pass with When = Some condition }

    let reading textures (pass: FramePass<'Frame>) =
        { pass with
            Reads = pass.Reads @ textures }

    let writing textures (pass: FramePass<'Frame>) =
        { pass with
            Writes = pass.Writes @ textures }

    let binding slot layout entries (pass: FramePass<'Frame>) =
        { pass with
            Bindings =
                pass.Bindings
                @ [ { Slot = slot
                      Layout = layout
                      Entries = entries } ] }

type FrameGraphError =
    | DuplicatePass of pass: string
    | DuplicateTexture of texture: string
    | ReadBeforeWrite of pass: string * texture: string
    | ReadWhileWritten of pass: string * texture: string
    /// A pass that may be skipped writes a texture that later passes would find empty.
    | SkippableWrite of pass: string * texture: string
    /// Nothing the pass writes is ever read, kept or shown.
    | DeadPass of pass: string
    | AttachmentMismatch of pass: string * texture: string * other: string
    | UnknownBinding of pass: string * binding: uint32
    | OutputRead of pass: string
    | SeveralOutputs

module FrameGraphError =
    let describe error =
        match error with
        | DuplicatePass pass -> $"Two passes are called '{pass}'."
        | DuplicateTexture texture -> $"Two different textures of the frame are called '{texture}'."
        | ReadBeforeWrite(pass, texture) -> $"Pass '{pass}' reads '{texture}' before any pass wrote it."
        | ReadWhileWritten(pass, texture) -> $"Pass '{pass}' reads '{texture}' while it writes it."
        | SkippableWrite(pass, texture) ->
            $"Pass '{pass}' may be skipped, and then '{texture}' would hold nothing. Only a Kept texture can wait."
        | DeadPass pass -> $"Pass '{pass}' writes nothing that is read, kept or shown."
        | AttachmentMismatch(pass, texture, other) ->
            $"In pass '{pass}', '{texture}' and '{other}' do not fit together: their sizes, samples or formats differ."
        | UnknownBinding(pass, binding) ->
            $"Pass '{pass}' binds a texture at {binding}, which its layout does not have."
        | OutputRead pass -> $"Pass '{pass}' reads the output, which may be the picture of a window."
        | SeveralOutputs -> "The frame has more than one output."

/// What the frame needs of one transient texture: worked out from the passes, never declared.
type FrameTextureUse =
    {
        Texture: FrameTextureSpec
        Usage: TextureUsage
        First: int
        Last: int
        /// Textures with the same number share one allocation, because their lives do not overlap.
        Memory: int
    }

module private FramePasses =
    let storage pass (bindings: FrameBindings) binding =
        match bindings.Layout.Entries |> Array.tryFind (fun entry -> entry.Binding = binding) with
        | Some { Layout = BindingLayout.StorageTexture _ } -> Ok true
        | Some _ -> Ok false
        | None -> Error(UnknownBinding(pass, binding))

    /// Textures in bind groups the frame makes: true for the ones the shader writes.
    let bound (pass: FramePass<'Frame>) =
        [ for bindings in pass.Bindings do
              for entry in bindings.Entries do
                  match entry with
                  | FrameEntry.Texture(binding, texture) ->
                      match storage pass.Name bindings binding with
                      | Ok written -> struct (texture, written)
                      | Error _ -> ()
                  | FrameEntry.Fixed _ -> () ]

    let sampled (pass: FramePass<'Frame>) =
        [ for struct (texture, written) in bound pass do
              if not written then
                  texture
          yield! pass.Reads ]

    let stored (pass: FramePass<'Frame>) =
        [ for struct (texture, written) in bound pass do
              if written then
                  texture
          yield! pass.Writes ]

    /// Textures whose earlier contents the pass builds on.
    let continued (pass: FramePass<'Frame>) =
        match pass.Work with
        | Draw(colors, depth, _) ->
            [ for color in colors do
                  if color.Load = LoadColor then
                      color.Texture
              match depth with
              | Some value when value.Load = LoadDepth -> value.Texture
              | _ -> () ]
        | _ -> []

    let attachments (pass: FramePass<'Frame>) =
        match pass.Work with
        | Draw(colors, depth, _) ->
            [ for color in colors do
                  color.Texture
                  yield! Option.toList color.Resolve
              match depth with
              | Some value -> value.Texture
              | None -> () ]
        | _ -> []

    let copied (pass: FramePass<'Frame>) =
        match pass.Work with
        | Copy(source, destination) -> struct ([ source ], [ destination ])
        | _ -> struct ([], [])

    let reads pass =
        let struct (sources, _) = copied pass
        sampled pass @ sources

    let writes pass =
        let struct (_, destinations) = copied pass
        attachments pass @ destinations @ stored pass

    let uses pass =
        [ for texture in attachments pass do
              struct (texture, TextureUsage.RenderAttachment)
          for struct (texture, written) in bound pass do
              struct (texture,
                      (if written then
                           TextureUsage.StorageBinding
                       else
                           TextureUsage.TextureBinding))
          let struct (sources, destinations) = copied pass

          for texture in sources do
              struct (texture, TextureUsage.CopySrc)

          for texture in destinations do
              struct (texture, TextureUsage.CopyDst)

          for texture in pass.Reads @ pass.Writes do
              struct (texture, TextureUsage.TextureBinding) ]

module private FrameChecks =
    let private outlives texture =
        match texture with
        | FrameTexture.Kept _
        | FrameTexture.Output _ -> true
        | FrameTexture.Transient _
        | FrameTexture.Redrawn _ -> false

    let private fits pass (work: FrameWork<'Frame>) =
        match work with
        | Draw(colors, depth, _) ->
            let extent (texture: FrameTexture) =
                let spec = texture.Spec
                struct (spec.Width, spec.Height, spec.Samples)

            let targets =
                [ for color in colors do
                      color.Texture
                  match depth with
                  | Some value -> value.Texture
                  | None -> () ]

            let odd =
                match targets with
                | [] -> None
                | first :: rest ->
                    rest
                    |> List.tryFind (fun texture -> extent texture <> extent first)
                    |> Option.map (fun other -> AttachmentMismatch(pass, first.Name, other.Name))

            let unresolved =
                colors
                |> List.tryPick (fun color ->
                    match color.Resolve with
                    | Some target when
                        target.Spec.Samples <> 1
                        || color.Texture.Spec.Samples = 1
                        || target.Spec.Width <> color.Texture.Spec.Width
                        || target.Spec.Height <> color.Texture.Spec.Height
                        || target.Spec.Format <> color.Texture.Spec.Format
                        ->
                        Some(AttachmentMismatch(pass, color.Texture.Name, target.Name))
                    | _ -> None)

            Option.orElse unresolved odd
        | Copy(source, destination) when
            { source.Spec with
                Name = destination.Name }
            <> destination.Spec
            ->
            Some(AttachmentMismatch(pass, source.Name, destination.Name))
        | _ -> None

    let private names (passes: FramePass<'Frame> list) =
        let repeated =
            passes
            |> List.countBy _.Name
            |> List.tryPick (fun (name, count) -> if count > 1 then Some(DuplicatePass name) else None)

        let textures =
            passes
            |> List.collect (fun pass -> FramePasses.reads pass @ FramePasses.writes pass)
            |> List.distinct

        let clash =
            textures
            |> List.countBy _.Name
            |> List.tryPick (fun (name, count) -> if count > 1 then Some(DuplicateTexture name) else None)

        let outputs = textures |> List.filter _.IsOutput

        repeated
        |> Option.orElse (if outputs.Length > 1 then Some SeveralOutputs else None)
        |> Option.orElse clash

    /// Walks the frame forward: what each pass reads must hold something by then.
    let private order (passes: FramePass<'Frame> list) =
        let written = HashSet<FrameTexture>()

        let check (pass: FramePass<'Frame>) =
            let reads = FramePasses.reads pass
            let writes = FramePasses.writes pass

            let missing (texture: FrameTexture) =
                not texture.IsKept && not (written.Contains texture)

            let error =
                pass.Bindings
                |> List.tryPick (fun bindings ->
                    bindings.Entries
                    |> List.tryPick (function
                        | FrameEntry.Texture(binding, _) ->
                            match FramePasses.storage pass.Name bindings binding with
                            | Error error -> Some error
                            | Ok _ -> None
                        | FrameEntry.Fixed _ -> None))
                |> Option.orElseWith (fun () ->
                    if reads |> List.exists _.IsOutput then
                        Some(OutputRead pass.Name)
                    else
                        None)
                |> Option.orElseWith (fun () ->
                    reads @ FramePasses.continued pass
                    |> List.tryFind missing
                    |> Option.map (fun texture -> ReadBeforeWrite(pass.Name, texture.Name)))
                |> Option.orElseWith (fun () ->
                    reads
                    |> List.tryFind (fun texture -> List.contains texture writes)
                    |> Option.map (fun texture -> ReadWhileWritten(pass.Name, texture.Name)))
                |> Option.orElseWith (fun () ->
                    match pass.When with
                    | Some _ ->
                        writes
                        |> List.except (FramePasses.continued pass)
                        |> List.tryFind (fun texture -> not texture.IsKept)
                        |> Option.map (fun texture -> SkippableWrite(pass.Name, texture.Name))
                    | None -> None)
                |> Option.orElseWith (fun () -> fits pass.Name pass.Work)

            for texture in writes do
                written.Add texture |> ignore

            error

        passes |> List.tryPick check

    /// Walks the frame backward: what a pass writes must be wanted by something after it. Answers which attachments
    /// of each pass have to be stored.
    let private wanted (passes: FramePass<'Frame>[]) =
        let needed = HashSet<FrameTexture>()
        let stores = Array.create passes.Length Set.empty<string>
        let mutable error = None

        for index in passes.Length - 1 .. -1 .. 0 do
            let pass = passes[index]
            let writes = FramePasses.writes pass

            let live =
                writes
                |> List.filter (fun texture -> outlives texture || needed.Contains texture)

            // Work that declares no texture writes buffers, which the frame does not follow.
            if live.IsEmpty && not writes.IsEmpty then
                error <- Some(DeadPass pass.Name)

            stores[index] <- live |> List.map _.Name |> Set.ofList

            // A pass that may be skipped does not end the life of what was there.
            if pass.When.IsNone then
                for texture in writes do
                    needed.Remove texture |> ignore

            for texture in FramePasses.reads pass @ FramePasses.continued pass do
                needed.Add texture |> ignore

        match error with
        | Some error -> Error error
        | None -> Ok stores

    let run (passes: FramePass<'Frame> list) =
        match names passes |> Option.orElseWith (fun () -> order passes) with
        | Some error -> Error error
        | None -> wanted (Array.ofList passes)

module private FrameMemory =
    let private shape (spec: FrameTextureSpec) = { spec with Name = "" }

    /// Gives every transient texture a number; equal textures whose lives do not overlap get the same one.
    let assign (passes: FramePass<'Frame>[]) =
        let found = Dictionary<FrameTextureSpec, struct (TextureUsage * int * int)>()

        passes
        |> Array.iteri (fun index pass ->
            for struct (texture, usage) in FramePasses.uses pass do
                match texture with
                | FrameTexture.Transient spec ->
                    found[spec] <-
                        match found.TryGetValue spec with
                        | true, struct (known, first, _) -> struct (known ||| usage, first, index)
                        | _ -> struct (usage, index, index)
                | _ -> ())

        let memory = ResizeArray<struct (FrameTextureSpec * TextureUsage * int)>()

        [| for pair in found |> Seq.sortBy (fun pair -> let struct (_, first, _) = pair.Value in first) do
               let struct (usage, first, last) = pair.Value

               let free =
                   memory.FindIndex(fun struct (kept, keptUsage, until) ->
                       kept = shape pair.Key && keptUsage = usage && until < first)

               let slot =
                   if free >= 0 then
                       memory[free] <- struct (shape pair.Key, usage, last)
                       free
                   else
                       memory.Add(struct (shape pair.Key, usage, last))
                       memory.Count - 1

               { Texture = pair.Key
                 Usage = usage
                 First = first
                 Last = last
                 Memory = slot } |]

/// The passes of a frame in the order they run, proven consistent: every texture is written before it is read, every
/// pass matters, and attachments fit together. A value: make it, test it, print it. `FrameRenderer` runs it.
[<Sealed>]
type FrameGraph<'Frame>
    private (passes: FramePass<'Frame>[], stores: Set<string>[], textures: FrameTextureUse[], output) =
    member _.Passes: IReadOnlyList<FramePass<'Frame>> = passes
    member _.Textures: IReadOnlyList<FrameTextureUse> = textures
    member _.Output: FrameTextureSpec option = output
    /// Whether what pass number `pass` leaves in `texture` is needed afterwards.
    member _.IsStored(pass: int, texture: string) = stores[pass].Contains texture

    static member Create(passes: FramePass<'Frame> list) : Result<FrameGraph<'Frame>, FrameGraphError> =
        FrameChecks.run passes
        |> Result.map (fun stores ->
            let passes = Array.ofList passes

            let output =
                passes
                |> Seq.collect FramePasses.writes
                |> Seq.tryPick (function
                    | FrameTexture.Output spec -> Some spec
                    | _ -> None)

            FrameGraph(passes, stores, FrameMemory.assign passes, output))

    /// The frame as text: each pass with what it reads and writes, and the memory behind every texture.
    member this.Explain() =
        let list (textures: FrameTexture list) =
            textures |> List.map _.Name |> List.distinct |> String.concat ", "

        let kept index (textures: FrameTexture list) =
            textures
            |> List.distinct
            |> List.map (fun texture ->
                if this.IsStored(index, texture.Name) then
                    texture.Name
                else
                    $"({texture.Name})")
            |> String.concat ", "

        [ for index in 0 .. passes.Length - 1 do
              let pass = passes[index]
              let condition = if pass.When.IsSome then "?" else ""

              $"{index}. {pass.Name}{condition}: {list (FramePasses.reads pass)} -> {kept index (FramePasses.writes pass)}"
          for texture in textures do
              let spec = texture.Texture

              $"{spec.Name}: {spec.Width}x{spec.Height} {spec.Format} x{spec.Samples}, "
              + $"passes {texture.First}-{texture.Last}, memory {texture.Memory}" ]
        |> String.concat "\n"
