namespace Fenix.Platform

open System
open System.Threading
open System.Threading.Tasks

type IClipboard =
    abstract member GetText: CancellationToken -> ValueTask<string option>
    abstract member SetText: string * CancellationToken -> ValueTask
