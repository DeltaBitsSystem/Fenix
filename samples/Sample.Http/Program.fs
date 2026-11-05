module Sample.Http.Program

open System
open System.Diagnostics
open System.Net.Http
open Fenix.Core
open Fenix.Render
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation.WebGPU.Sdl
open Fenix.Layout
open Fenix.Elmish
open Fenix.Controls
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

let theme = ExtendedTheme.Default
let registry = Cmd.createCancellationRegistry ()

let titleStyle =
    { toTextStyle theme.Text.Primary with
        Size = 26f
        Bold = true }

let bodyStyle = toTextStyle theme.Text.Primary

let mutedStyle =
    { toTextStyle theme.Text.Secondary with
        Size = 14f }

let monoStyle =
    { toTextStyle theme.Text.Primary with
        FontFamily = "Consolas, Courier New, monospace"
        Size = 13f }

let accentBtnTextStyle =
    { toTextStyle theme.Text.OnAccent with
        Size = 15f
        Bold = true }

type FetchOutcome =
    { StatusCode: int
      Body: string
      ElapsedMs: int64 }

type FetchState =
    | Idle
    | Loading
    | Loaded of FetchOutcome
    | Failed of string

type Model = { Url: string; State: FetchState }

type Msg =
    | SetUrl of string
    | Fetch
    | CancelFetch
    | Fetched of Result<FetchOutcome, string>

let init () =
    { Url = "https://example.com"
      State = Idle },
    Cmd.none

let fetch (dispatcher: IDispatcher) (url: string) : Cmd<Msg> =
    Cmd.ofAsyncKeyed registry "http.fetch" dispatcher (fun token ->
        async {
            let started = Stopwatch.StartNew()

            try
                use client = new HttpClient()
                client.Timeout <- TimeSpan.FromSeconds 20.0
                let! response = client.GetAsync(url, token) |> Async.AwaitTask
                let! body = response.Content.ReadAsStringAsync(token) |> Async.AwaitTask

                return
                    Fetched(
                        Ok
                            { StatusCode = int response.StatusCode
                              Body = body
                              ElapsedMs = started.ElapsedMilliseconds }
                    )
            with error ->
                return Fetched(Result.Error error.Message)
        })

let update (dispatcher: IDispatcher) msg model =
    match msg with
    | SetUrl url -> { model with Url = url }, Cmd.none
    | Fetch -> { model with State = Loading }, fetch dispatcher model.Url
    | CancelFetch -> { model with State = Idle }, Cmd.cancelKey registry "http.fetch"
    | Fetched(Ok outcome) -> { model with State = Loaded outcome }, Cmd.none
    | Fetched(Result.Error error) -> { model with State = Failed error }, Cmd.none

let statusText state =
    match state with
    | Idle -> "Ready"
    | Loading -> "Loading..."
    | Loaded outcome ->
        sprintf "HTTP %d in %d ms, %d characters" outcome.StatusCode outcome.ElapsedMs outcome.Body.Length
    | Failed error -> sprintf "Error: %s" error

let responseBody state =
    let body =
        match state with
        | Loaded outcome -> outcome.Body
        | Failed error -> error
        | Loading -> "Waiting for the response..."
        | Idle -> "Enter a URL and press Fetch. The request runs off the UI thread and can be cancelled."

    if body.Length > 200000 then
        body.Substring(0, 200000) + "\n\n[response truncated]"
    else
        body

let view (model: Model) (dispatch: Msg -> unit) : Element =
    let statusColor =
        match model.State with
        | Failed _ -> theme.Danger
        | _ -> theme.Text.Secondary.Color

    vstack
        [ gap 12f; padding 24f; background { Color = theme.Background } ]
        [ text "Fenix HTTP" [ textStyle titleStyle ]
          text "Async commands run on the thread pool and dispatch through IWindow.Dispatcher." [ textStyle mutedStyle ]

          hstack
              [ gap 8f; align Align.Center; width 672f ]
              [ TextInput.create
                    theme
                    model.Url
                    "https://example.com"
                    [ key "http-url"
                      width 540f
                      height 38f
                      cornerRadius theme.CornerRadius
                      textStyle bodyStyle ]
                    (fun value -> dispatch (SetUrl value))

                button
                    "Fetch"
                    [ textStyle accentBtnTextStyle
                      gradient (LinearGradient.Vertical(theme.Accent.Primary, theme.Accent.Hover))
                      cornerRadius theme.CornerRadius
                      width 60f
                      height 38f
                      onClick (fun () -> dispatch Fetch) ]

                button
                    "Stop"
                    [ textStyle accentBtnTextStyle
                      background { Color = theme.SurfaceRaised }
                      cornerRadius theme.CornerRadius
                      width 56f
                      height 38f
                      onClick (fun () -> dispatch CancelFetch) ] ]

          text (statusText model.State) [ textStyle { mutedStyle with Color = statusColor } ]

          ScrollContainer.create
              theme
              [ key "http-response"
                width 672f
                height 420f
                padding 12f
                background { Color = theme.SurfaceRaised }
                cornerRadius theme.CornerRadius
                border
                    { Color = theme.Border.Default
                      Width = theme.Border.Width } ]
              [ text
                    (responseBody model.State)
                    [ textStyle monoStyle; textWrap true; textAlign TextAlign.Left; width 640f ] ] ]

let mapInputToMsg (_: InputEvent) : Msg option = None

[<EntryPoint>]
let main _ =
    Logger.setSink (StdErrSink(LogLevel.Debug, []) :> ILogSink)
    Logger.info LogArea.Platform (obj ()) "HTTP sample starting"
    use application = new SdlApplicationHost()

    let host =
        (application :> IApplicationHost)
            .CreateWindow("Fenix HTTP", { Width = 720f; Height = 620f })

    use presenter = new WebGpuSdlPresenter(host, None)
    let program = Program.mkProgram init (update host.Dispatcher) view
    Render.run host presenter (Color.rgb 15uy 23uy 42uy) theme mapInputToMsg view program
    (registry :> IDisposable).Dispose()
    0
