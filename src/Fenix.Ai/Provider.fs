namespace Fenix.Ai

open System.Collections.Generic
open System.Threading
open System.Threading.Tasks

type IAiProvider =
    abstract member Info: ProviderInfo
    abstract member StreamChat: ChatRequest * (StreamEvent -> unit) * CancellationToken -> Task<unit>

module AiProvider =
    let collect (provider: IAiProvider) (request: ChatRequest) (ct: CancellationToken) : Task<StreamEvent list> =
        task {
            let events = ResizeArray<StreamEvent>()
            do! provider.StreamChat(request, events.Add, ct)
            return List.ofSeq events
        }
