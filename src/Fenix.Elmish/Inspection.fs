namespace Fenix.Elmish

open System
open System.Diagnostics
open System.IO
open System.Text.Json
open System.Text.Json.Nodes
open Fenix.Core
open Fenix.Dsl
open Fenix.Layout
open Fenix.Platform
open Fenix.Presentation
open Fenix.Render

type InspectionRequest =
    { Output: string
      Size: Size
      Capture: string option
      Golden: string option }

type InspectionReport =
    { Output: string
      Nodes: int
      Measurement: string
      Capture: string option }

module Inspection =
    let private approximateMeasure (text: string) (style: TextStyle) : TextMetrics =
        { Width = float32 text.Length * style.Size * 0.6f
          Height = style.Size
          Baseline = style.Size * 0.8f }

    let private argumentValue (flag: string) (args: string array) =
        args
        |> Array.tryFindIndex (fun argument -> argument = flag)
        |> Option.bind (fun index ->
            if index + 1 < args.Length then
                Some args.[index + 1]
            else
                None)

    let private parseSize (value: string) =
        match value.Split('x', 'X') with
        | [| width; height |] ->
            match Int32.TryParse width, Int32.TryParse height with
            | (true, width), (true, height) when width > 0 && height > 0 ->
                Some(
                    { Width = float32 width
                      Height = float32 height }
                    : Size
                )
            | _ -> None
        | _ -> None

    let tryRequest () =
        let args = Environment.GetCommandLineArgs()

        match argumentValue "--fenix-inspect" args with
        | None -> None
        | Some output ->
            let size =
                argumentValue "--fenix-inspect-size" args
                |> Option.bind parseSize
                |> Option.defaultValue ({ Width = 1280f; Height = 800f }: Size)

            Some
                { Output = output
                  Size = size
                  Capture = argumentValue "--fenix-inspect-capture" args
                  Golden = argumentValue "--fenix-inspect-golden" args }

    let rec private countNodes (node: SemanticNode) =
        1 + (node.Children |> List.sumBy countNodes)

    let private variantName (theme: Theme) =
        match theme.Variant with
        | Light -> "Light"
        | Dark -> "Dark"

    let private densityName (theme: Theme) =
        match theme.Density with
        | Comfortable -> "Comfortable"
        | Compact -> "Compact"

    type private Ppm =
        { Width: int
          Height: int
          Pixels: byte[] }

    let private readPpm (path: string) =
        try
            let bytes = File.ReadAllBytes path
            let mutable offset = 0

            let token () =
                while offset < bytes.Length
                      && (bytes.[offset] = byte ' '
                          || bytes.[offset] = byte '\n'
                          || bytes.[offset] = byte '\r'
                          || bytes.[offset] = byte '\t') do
                    offset <- offset + 1

                let start = offset

                while offset < bytes.Length
                      && bytes.[offset] <> byte ' '
                      && bytes.[offset] <> byte '\n'
                      && bytes.[offset] <> byte '\r'
                      && bytes.[offset] <> byte '\t' do
                    offset <- offset + 1

                Text.Encoding.ASCII.GetString(bytes, start, offset - start)

            let magic = token ()

            if magic <> "P6" then
                None
            else
                let width = Int32.Parse(token ())
                let height = Int32.Parse(token ())
                let maximum = Int32.Parse(token ())

                if maximum <> 255 || width <= 0 || height <= 0 then
                    None
                else
                    offset <- offset + 1
                    let needed = width * height * 3

                    if bytes.Length - offset < needed then
                        None
                    else
                        Some
                            { Width = width
                              Height = height
                              Pixels = Array.sub bytes offset needed }
        with _ ->
            None

    let private compareGolden (expectedPath: string) (actualPath: string) =
        let status = JsonObject()

        match readPpm expectedPath, readPpm actualPath with
        | None, _ -> status.["status"] <- JsonValue.Create "missing-golden"
        | _, None -> status.["status"] <- JsonValue.Create "missing-capture"
        | Some expected, Some actual when expected.Width <> actual.Width || expected.Height <> actual.Height ->
            status.["status"] <- JsonValue.Create "size-mismatch"
            status.["changedRatio"] <- JsonValue.Create 1.0
            status.["maxChannelDelta"] <- JsonValue.Create 255
        | Some expected, Some actual ->
            let mutable changed = 0
            let mutable maximumDelta = 0
            let pixels = expected.Width * expected.Height

            for index in 0 .. pixels - 1 do
                let offset = index * 3
                let dr = abs (int expected.Pixels.[offset] - int actual.Pixels.[offset])
                let dg = abs (int expected.Pixels.[offset + 1] - int actual.Pixels.[offset + 1])
                let db = abs (int expected.Pixels.[offset + 2] - int actual.Pixels.[offset + 2])
                let delta = max dr (max dg db)
                maximumDelta <- max maximumDelta delta

                if delta > 8 then
                    changed <- changed + 1

            status.["status"] <- JsonValue.Create "compared"
            status.["changedRatio"] <- JsonValue.Create(float changed / float pixels)
            status.["maxChannelDelta"] <- JsonValue.Create maximumDelta

        Some status

    let private reportJson
        (theme: Theme)
        (size: Size)
        (measurement: string)
        (semantic: SemanticNode)
        (capture: string option)
        (golden: JsonObject option)
        =
        let root = JsonObject()
        root.["formatVersion"] <- JsonValue.Create 1

        let app = JsonObject()

        app.["entry"] <-
            JsonValue.Create(
                match Process.GetCurrentProcess().ProcessName with
                | value when String.IsNullOrWhiteSpace value -> "Fenix app"
                | value -> value
            )

        let sizeJson = JsonObject()
        sizeJson.["width"] <- JsonValue.Create size.Width
        sizeJson.["height"] <- JsonValue.Create size.Height
        app.["size"] <- sizeJson

        let themeJson = JsonObject()
        themeJson.["name"] <- JsonValue.Create theme.Name
        themeJson.["variant"] <- JsonValue.Create(variantName theme)
        themeJson.["density"] <- JsonValue.Create(densityName theme)
        app.["theme"] <- themeJson

        root.["app"] <- app
        root.["measurement"] <- JsonValue.Create measurement
        root.["semantic"] <- JsonNode.Parse(SemanticTree.toJson semantic)

        let stats = JsonObject()
        stats.["nodes"] <- JsonValue.Create(countNodes semantic)
        root.["stats"] <- stats

        match capture with
        | Some path -> root.["capture"] <- JsonValue.Create path
        | None -> ()

        match golden with
        | Some value -> root.["golden"] <- value
        | None -> ()

        root.ToJsonString(JsonSerializerOptions(WriteIndented = true))

    let write
        (window: IWindow)
        (presenter: IPresenter)
        (request: InspectionRequest)
        (theme: 'model -> Theme)
        (view: 'model -> ('msg -> unit) -> Element)
        (program: Program<'model, 'msg, Element>)
        : Result<InspectionReport, string> =
        try
            let model, _ = program.Init()
            let activeTheme = theme model

            let semanticElement =
                view model ignore
                |> ElementTree.injectTheme activeTheme
                |> ControlState.resolve (ControlStateStore())

            let metrics = window.Metrics
            let mutable measurement = "approximate"
            let mutable size = request.Size

            let mutable layout =
                ToLayout.toLayoutNode approximateMeasure semanticElement
                |> LayoutCompute.compute request.Size

            let capturePath =
                request.Capture
                |> Option.map (fun path ->
                    let fullPath = Path.GetFullPath path

                    match Path.GetDirectoryName fullPath with
                    | null -> ()
                    | directory -> Directory.CreateDirectory directory |> ignore

                    fullPath)

            try
                let frame =
                    { Timestamp = 0L
                      Elapsed = TimeSpan.Zero
                      Metrics = metrics }

                match presenter.BeginFrame frame with
                | None -> ()
                | Some canvas ->
                    let measure text style = canvas.MeasureText(text, style)
                    size <- metrics.LogicalSize
                    layout <- ToLayout.toLayoutNode measure semanticElement |> LayoutCompute.compute size
                    Paint.paint measure canvas semanticElement layout
                    measurement <- "canvas"

                    match presenter with
                    | :? ICapturePresenter as capturePresenter ->
                        capturePath |> Option.iter capturePresenter.PrepareCapture
                    | _ -> ()

                    presenter.EndFrame()
            with _ ->
                try
                    presenter.EndFrame()
                with _ ->
                    ()

            let semantic = SemanticTree.build semanticElement layout

            let capture = capturePath |> Option.filter (fun path -> File.Exists path)

            let golden =
                match request.Golden with
                | Some expected ->
                    match capture with
                    | Some actual ->
                        let expected = Path.GetFullPath expected
                        let actual = Path.GetFullPath actual

                        if File.Exists expected && File.Exists actual then
                            compareGolden expected actual
                        else
                            let status = JsonObject()
                            status.["status"] <- JsonValue.Create "missing-file"
                            Some status
                    | None ->
                        let status = JsonObject()
                        status.["status"] <- JsonValue.Create "missing-capture"
                        Some status
                | None -> None

            let report =
                { Output = Path.GetFullPath request.Output
                  Nodes = countNodes semantic
                  Measurement = measurement
                  Capture = capture }

            match Path.GetDirectoryName report.Output with
            | null -> ()
            | directory -> Directory.CreateDirectory directory |> ignore

            File.WriteAllText(report.Output, reportJson activeTheme size measurement semantic capture golden)

            Ok report
        with error ->
            Error error.Message
