namespace Fenix.Engine.Core

/// What one pass of a frame reads and writes. `'Pass` and `'Target` are the caller's own vocabulary,
/// usually two DUs, so the plan reads like the renderer it describes.
type PassIo<'Pass, 'Target> =
    { Pass: 'Pass
      Reads: 'Target list
      Writes: 'Target list }

type FramePlanError<'Pass, 'Target> =
    | ReadBeforeWrite of pass: 'Pass * target: 'Target
    | DuplicateWriter of pass: 'Pass * target: 'Target
    | DuplicatePass of pass: 'Pass
    | MissingOutput of target: 'Target

/// An ordered list of passes proven consistent: every read has an earlier writer (or is external),
/// every target has one writer, and every declared output is produced.
type FramePlan<'Pass, 'Target> =
    private
        { passes: PassIo<'Pass, 'Target> list
          external: 'Target list
          outputs: 'Target list }

    member this.Passes = this.passes
    member this.External = this.external
    member this.Outputs = this.outputs

module FramePlan =
    let private check external outputs (plan: PassIo<'Pass, 'Target> list) =
        let rec walk (written: Set<'Target>) (seen: Set<'Pass>) remaining =
            match remaining with
            | [] ->
                match outputs |> List.tryFind (fun target -> not (written.Contains target)) with
                | Some target -> Error(MissingOutput target)
                | None -> Ok()
            | step :: rest ->
                if seen.Contains step.Pass then
                    Error(DuplicatePass step.Pass)
                else
                    match step.Reads |> List.tryFind (fun target -> not (written.Contains target)) with
                    | Some target -> Error(ReadBeforeWrite(step.Pass, target))
                    | None ->
                        match step.Writes |> List.tryFind written.Contains with
                        | Some target -> Error(DuplicateWriter(step.Pass, target))
                        | None -> walk (Set.union written (Set.ofList step.Writes)) (seen.Add step.Pass) rest

        walk (Set.ofList external) Set.empty plan

    /// Validates `plan`. `external` targets exist before the frame (persistent caches, CPU uploads);
    /// `outputs` must be written by some pass.
    let create
        (external: 'Target list)
        (outputs: 'Target list)
        (plan: PassIo<'Pass, 'Target> list)
        : Result<FramePlan<'Pass, 'Target>, FramePlanError<'Pass, 'Target>> =
        check external outputs plan
        |> Result.map (fun () ->
            { passes = plan
              external = external
              outputs = outputs })

    /// Targets some pass writes that no later pass reads and that are not outputs: dead work.
    let unusedWrites (plan: FramePlan<'Pass, 'Target>) =
        let read = plan.Passes |> List.collect (fun step -> step.Reads) |> Set.ofList
        let outputs = Set.ofList plan.Outputs

        plan.Passes
        |> List.collect (fun step -> step.Writes)
        |> List.filter (fun target -> not (read.Contains target || outputs.Contains target))

    /// The passes that contribute to the outputs, in order. Passes whose writes nobody needs drop out.
    let live (plan: FramePlan<'Pass, 'Target>) =
        let rec back
            (needed: Set<'Target>)
            (remaining: PassIo<'Pass, 'Target> list)
            (kept: PassIo<'Pass, 'Target> list)
            =
            match remaining with
            | [] -> kept
            | step :: rest ->
                if step.Writes |> List.exists needed.Contains then
                    back (Set.union needed (Set.ofList step.Reads)) rest (step :: kept)
                else
                    back needed rest kept

        back (Set.ofList plan.Outputs) (List.rev plan.Passes) []

    let describe (error: FramePlanError<'Pass, 'Target>) =
        match error with
        | ReadBeforeWrite(pass, target) -> $"%A{pass} reads %A{target} before any pass writes it"
        | DuplicateWriter(pass, target) -> $"%A{pass} writes %A{target}, which an earlier pass already produced"
        | DuplicatePass pass -> $"%A{pass} appears twice in the plan"
        | MissingOutput target -> $"no pass writes the output %A{target}"
