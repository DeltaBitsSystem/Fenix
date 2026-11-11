module Fenix.Ai.Tests.FakeServer

open System
open System.IO
open System.Net
open System.Net.Sockets
open System.Text
open System.Threading.Tasks

let freePort () =
    let probe = new TcpListener(IPAddress.Loopback, 0)
    probe.Start()
    let port = (probe.LocalEndpoint :?> IPEndPoint).Port
    probe.Stop()
    port

let private bindGate = obj ()

type FakeHttpServer(handler: HttpListenerContext -> unit) =
    let port, listener =
        lock bindGate (fun () ->
            let port = freePort ()
            let listener = new HttpListener()
            listener.Prefixes.Add(sprintf "http://127.0.0.1:%d/" port)
            listener.Start()
            port, listener)

    let mutable stopped = false

    do
        task {
            let mutable alive = true

            while alive do
                try
                    let! context = listener.GetContextAsync()

                    try
                        handler context
                    with _ ->
                        ()
                with _ ->
                    alive <- false
        }
        |> ignore

    member _.RootUrl = sprintf "http://127.0.0.1:%d" port

    member this.BaseUrl = sprintf "%s/v1" this.RootUrl

    member _.Stop() =
        if not stopped then
            stopped <- true
            listener.Stop()
            listener.Close()

    interface IDisposable with
        member this.Dispose() = this.Stop()

let readBody (context: HttpListenerContext) =
    use reader = new StreamReader(context.Request.InputStream)
    reader.ReadToEnd()

let writeChunk (context: HttpListenerContext) (chunk: string) =
    let bytes = Encoding.UTF8.GetBytes chunk
    context.Response.OutputStream.Write(bytes, 0, bytes.Length)
    context.Response.OutputStream.Flush()

let respondStream (chunks: string list) (context: HttpListenerContext) =
    context.Response.StatusCode <- 200
    context.Response.ContentType <- "text/event-stream"
    context.Response.SendChunked <- true

    for chunk in chunks do
        writeChunk context chunk

    context.Response.Close()

let respondStatus (status: int) (payload: string) (context: HttpListenerContext) =
    context.Response.StatusCode <- status
    context.Response.ContentType <- "application/json"
    let bytes = Encoding.UTF8.GetBytes payload
    context.Response.OutputStream.Write(bytes, 0, bytes.Length)
    context.Response.Close()

let sseChunk (data: string) = sprintf "data: %s\n\n" data
let sseDone = "data: [DONE]\n\n"
