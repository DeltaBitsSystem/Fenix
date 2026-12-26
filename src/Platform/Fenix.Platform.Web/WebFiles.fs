namespace Fenix.Platform.Web

open System
open System.Collections.Generic
open System.IO

/// Notices files that changed and then stayed still, by looking at them now and then: a page has no other way to know.
/// It takes what to do as functions, so it is tested without a browser.
[<Sealed>]
type internal FileWatch(find: unit -> string seq, changed: string -> unit, removed: string -> unit) =
    let known = Dictionary<string, struct (DateTime * int64)>(StringComparer.Ordinal)
    let moving = Dictionary<string, struct (DateTime * int64)>(StringComparer.Ordinal)

    let stamp path =
        let file = FileInfo path
        struct (file.LastWriteTimeUtc, file.Length)

    /// Takes a file as it is now as already known.
    member _.Know(path: string) = known[path] <- stamp path

    member _.Look() =
        let found = find () |> Seq.filter File.Exists |> HashSet

        for path in found do
            let now = stamp path

            match known.TryGetValue path with
            | true, before when before = now -> moving.Remove path |> ignore
            | _ ->
                match moving.TryGetValue path with
                | true, before when before = now ->
                    moving.Remove path |> ignore
                    known[path] <- now
                    changed path
                | _ -> moving[path] <- now

        for path in Seq.toArray known.Keys do
            if not (found.Contains path) then
                known.Remove path |> ignore
                removed path
