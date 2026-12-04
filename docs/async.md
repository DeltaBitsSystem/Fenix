# Async commands and subscriptions

## Thread-safe dispatch

The `dispatch` the runtime hands to `view`, commands and subscriptions can be
called from any thread. Off the UI thread it posts to the window's
`IDispatcher`, so background work never touches the model directly.

| Helper | Use |
|---|---|
| `Cmd.perform work ofOk ofError` | Run `Async<'a>` once; dispatch `ofOk value` or `ofError exn` |
| `Cmd.performTask work ofOk ofError` | Same for `unit -> Task<'a>` |

## Subscriptions

A program can declare long-running sources (timers, sockets, device callbacks)
as a function of the model. The runtime diffs the list by id after every model
change: new ids start, missing ids are disposed, ids that stay keep running.

```fsharp
let subscribe model =
    Sub.batch
        [ if model.Streaming then
              Sub.every "meter" (TimeSpan.FromMilliseconds 50.0) (fun () -> MeterTick)
          Sub.ofAsync "discovery" (fun dispatch token -> discoveryLoop dispatch token) ]

Program.mkProgram init update view |> Program.withSubscription subscribe
```

`Sub.create id (fun dispatch -> disposable)` wraps any callback API;
`Sub.map "child" ChildMsg childSubs` nests a child program's subscriptions.
A subscription that dispatches while starting is safe: the runtime queues the
re-entrant diff. All subscriptions stop when the window's loop ends.

## Dispatcher-based helpers

`Cmd<'msg>` stays a plain list of functions, so the runtime and existing
programs are unchanged. Async helpers start work off the UI thread and deliver
their result through `IDispatcher`.

## API

| Helper | Use |
|---|---|
| `Cmd.ofAsync dispatcher work` | Run `Async<'msg>` once and dispatch its result |
| `Cmd.ofTask dispatcher work` | Run a `unit -> Task<'msg>` function once and dispatch its result |
| `Cmd.ofAsyncKeyed registry key dispatcher work` | Keyed work that cancels the previous request with the same key |
| `Cmd.ofTaskKeyed registry key dispatcher work` | Task version of keyed work |
| `Cmd.cancelKey registry key` | Cancel in-flight work for a key |
| `Cmd.cancelAll registry` | Cancel every tracked request |
| `Cmd.createCancellationRegistry()` | Create the registry owned by one program |

The work function receives a `CancellationToken`. Keyed work is cancelled when
a newer request uses the same key, when `Cmd.cancelKey` runs, or when the
registry is disposed. A cancelled request never dispatches, so stale HTTP
responses cannot overwrite newer state.

```fsharp
let registry = Cmd.createCancellationRegistry()

let search dispatcher (query: string) =
    Cmd.ofAsyncKeyed registry "search" dispatcher (fun token ->
        async {
            try
                use client = new HttpClient()
                let! response = client.GetAsync(query, token) |> Async.AwaitTask
                let! body = response.Content.ReadAsStringAsync(token) |> Async.AwaitTask
                return SearchCompleted(Ok body)
            with error ->
                return SearchCompleted(Result.Error error.Message)
        })
```

## Wiring the dispatcher

`update` is pure and does not receive the window. Pass the dispatcher when the
program is built:

```fsharp
let update (dispatcher: IDispatcher) msg model =
    match msg with
    | Search query -> { model with Query = query }, search dispatcher query
    | SearchCompleted(Ok body) -> { model with Result = body }, Cmd.none
    | SearchCompleted(Result.Error message) -> { model with Error = Some message }, Cmd.none

let program = Program.mkProgram init (update host.Dispatcher) view
```

In tests, use `HeadlessApplicationHost` and its dispatcher: posted actions run
on the next `Run`/frame drain, which makes assertions deterministic.

## Cancellation and shutdown

```fsharp
let update dispatcher msg model =
    match msg with
    | Cancel -> { model with Status = Idle }, Cmd.cancelKey registry "search"
    | _ -> ...
```

Dispose the registry when the program exits:

```fsharp
(registry :> IDisposable).Dispose()
```

Disposal cancels in-flight work and releases its cancellation sources. A
registry is cheap; create one per program, not per request.

## Errors

`Cmd.ofAsync` and keyed variants log unexpected failures through
`Logger.warn LogArea.Elmish` and do not dispatch anything. Expected failures
should be modelled as data and returned as `Result` so `update` can show them:

```fsharp
let! response = client.GetAsync(url, token) |> Async.AwaitTask

if response.IsSuccessStatusCode then
    let! body = response.Content.ReadAsStringAsync(token) |> Async.AwaitTask
    return Loaded(Ok body)
else
    return Loaded(Result.Error(sprintf "HTTP %d" (int response.StatusCode)))
```

## Replace Task.Run in views

Do not start work from `view`. Views must stay pure and are called on every
render. Move the effect into a message:

```fsharp
// Before: view starts work and can run it many times per frame.
button "Load" [ onClick (fun () -> Task.Run(fun () -> fetch url) |> ignore) ]

// After: the effect belongs to update and is cancellable.
button "Load" [ onClick (fun () -> dispatch Load) ]

let update dispatcher msg model =
    match msg with
    | Load -> { model with Status = Loading }, fetch dispatcher model.Url
```

## Runnable sample

`Sample.Http` fetches a URL with `HttpClient`, shows the status and body, and
has a Stop button:

```bash
dotnet run --project samples/Sample.Http
```

The request runs off the UI thread, the result is dispatched through
`IWindow.Dispatcher`, and pressing Fetch again cancels the previous request.

## Tests

`tests/Fenix.Elmish.Tests/CmdTests.fs` covers dispatcher delivery, task
results, keyed cancellation, explicit cancellation, failure isolation and
registry disposal. HTTP integration tests should use a local `HttpListener` or
the `FakeServer` pattern from `Fenix.Ai.Tests`; never hit the network in CI.

## Porting from Elmish

Update functions written for Elmish (Fable, Avalonia.FuncUI, Elmish.WPF) use
the same command names in Fenix: `Cmd.none`, `Cmd.ofMsg`, `Cmd.batch`,
`Cmd.map`, `Cmd.ofEffect`, `Cmd.OfAsync.either/perform/attempt` and
`Cmd.OfTask.either/perform/attempt`. Replace `open Elmish` with
`open Fenix.Elmish`. Subscriptions use `Sub.every`/`Sub.create` instead of
Elmish's `(id, start)` tuples.
