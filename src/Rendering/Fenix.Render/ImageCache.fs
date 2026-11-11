namespace Fenix.Render

open System
open System.Collections.Generic
open Fenix.Core

type ImageCacheStats =
    { Entries: int
      Bytes: int64
      Hits: int64
      Misses: int64
      Evictions: int64 }

type internal ImageCacheEntry =
    { Image: ImageData
      Version: int64
      mutable LastUsed: int64
      mutable Pins: int
      Bytes: int64 }

/// Bounded CPU image cache keyed by asset path and a version stamp (usually the
/// file modification time). Pinning protects the images used by the current
/// frame from LRU eviction.
type ImageCache(maxBytes: int64) =
    let entries = Dictionary<string, ImageCacheEntry>(StringComparer.Ordinal)
    let mutable totalBytes = 0L
    let mutable hits = 0L
    let mutable misses = 0L
    let mutable evictions = 0L
    let mutable clock = 0L

    let imageBytes (image: ImageData) =
        int64 image.Width * int64 image.Height * 4L

    let touch (entry: ImageCacheEntry) =
        clock <- clock + 1L
        entry.LastUsed <- clock

    let remove (key: string) =
        match entries.TryGetValue key with
        | true, entry ->
            totalBytes <- totalBytes - entry.Bytes
            entries.Remove key |> ignore
            true
        | _ -> false

    let evictOne () =
        let mutable candidate: (string * ImageCacheEntry) option = None

        for pair in entries do
            let entry = pair.Value

            if entry.Pins = 0 then
                match candidate with
                | None -> candidate <- Some(pair.Key, entry)
                | Some(_, current) when entry.LastUsed < current.LastUsed -> candidate <- Some(pair.Key, entry)
                | _ -> ()

        match candidate with
        | Some(key, _) ->
            remove key |> ignore
            evictions <- evictions + 1L
            true
        | None -> false

    let trim () =
        while totalBytes > maxBytes && evictOne () do
            ()

    member _.MaxBytes = maxBytes

    member _.TryGet(key: string, version: int64) : ImageData option =
        match entries.TryGetValue key with
        | true, entry when entry.Version = version ->
            hits <- hits + 1L
            touch entry
            Some entry.Image
        | _ ->
            misses <- misses + 1L
            None

    member this.GetOrAdd(key: string, version: int64, load: unit -> ImageData option) : ImageData option =
        match this.TryGet(key, version) with
        | Some image -> Some image
        | None ->
            match load () with
            | None -> None
            | Some image -> if this.Add(key, version, image) then Some image else None

    member _.Add(key: string, version: int64, image: ImageData) : bool =
        let bytes = imageBytes image

        if image.Width <= 0 || image.Height <= 0 || isNull image.Pixels then
            false
        elif bytes > maxBytes then
            false
        else
            remove key |> ignore

            let entry =
                { Image = image
                  Version = version
                  LastUsed = 0L
                  Pins = 0
                  Bytes = bytes }

            touch entry
            entries[key] <- entry
            totalBytes <- totalBytes + bytes
            trim ()
            entries.ContainsKey key

    member _.Pin(key: string) =
        match entries.TryGetValue key with
        | true, entry ->
            entry.Pins <- entry.Pins + 1
            touch entry
        | _ -> ()

    member _.Release(key: string) =
        match entries.TryGetValue key with
        | true, entry when entry.Pins > 0 -> entry.Pins <- entry.Pins - 1
        | _ -> ()

    member _.Trim() = trim ()

    member _.Clear() =
        entries.Clear()
        totalBytes <- 0L

    member _.Stats =
        { Entries = entries.Count
          Bytes = totalBytes
          Hits = hits
          Misses = misses
          Evictions = evictions }
