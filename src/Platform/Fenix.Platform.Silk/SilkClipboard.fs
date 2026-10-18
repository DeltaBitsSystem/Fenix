namespace Fenix.Platform.Silk

open Fenix.Core
open Fenix.Platform

type SilkClipboard() =

    let mutable store: string option = None

    interface IClipboard with
        member _.GetText() = store
        member _.SetText(text) = store <- Some text
        member _.ContainsText() = store.IsSome
