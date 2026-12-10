module Fenix.IDE.Tests.CommandTests

open System
open System.IO
open System.Text.Json
open System.Text.Json.Nodes
open System.Threading
open Expecto
open Fenix.Designer
open Fenix.IDE

let private temporaryRoot prefix =
    let basePath =
        if Directory.Exists "/tmp/opencode" then
            "/tmp/opencode"
        else
            Path.GetTempPath()

    let path = Path.Combine(basePath, prefix + Guid.NewGuid().ToString("N"))
    Directory.CreateDirectory path |> ignore
    path

let private initialDesignJson () =
    match DesignerSerializer.serialize DesignerState.initial.RootNode with
    | Ok json -> json
    | Error message -> failtest message

let private writeDesign root =
    let path = Path.Combine(root, "Design.fenix.json")
    File.WriteAllText(path, initialDesignJson ())
    path

let private stringNode (value: string) : JsonNode = JsonValue.Create value

let private jsonNode (json: string) : JsonNode = JsonNode.Parse json

let private payload (fields: (string * JsonNode) list) =
    let result = JsonObject()

    for name, value in fields do
        result.[name] <- value

    result.ToJsonString()

let private execute id json =
    match Commands.Registry.execute id json with
    | Ok data -> data
    | Error message -> failtest message

let private errorCode id json =
    match Commands.Registry.executeDetailed id json with
    | Ok _ -> failtest (sprintf "Command '%s' should have failed" id)
    | Error error -> error.Code

let private runCli args =
    use stdout = new StringWriter()
    use stderr = new StringWriter()
    let exitCode = Commands.CommandCli.run args stdout stderr
    exitCode, stdout.ToString(), stderr.ToString()

let private sdkAvailable =
    lazy
        (try
            let request =
                { FileName = "dotnet"
                  Arguments = [ "--version" ]
                  WorkingDirectory = Directory.GetCurrentDirectory()
                  MaxRetainedLines = 10
                  Environment = Map.empty }

            let result = ProcessRunner.run ignore CancellationToken.None request
            result.Error.IsNone && result.ExitCode = 0
         with _ ->
             false)

let private expectedIds =
    [ "project.create"
      "project.createDesktop"
      "project.open"
      "project.saveWorkspace"
      "project.save"
      "export"
      "design.validate"
      "design.schema"
      "design.inspect"
      "design.apply"
      "design.export"
      "inspect.app"
      "search"
      "build"
      "run"
      "stop"
      "project.addDesign"
      "tests"
      "git.status"
      "git.diff"
      "packages.list"
      "packages.search"
      "packages.change" ]

let tests =
    testList
        "Fenix IDE commands"
        [ testCase "registry lists the command surface with unique ids and summaries"
          <| fun () ->
              let ids = Commands.Registry.all |> List.map (fun command -> command.Id)
              Expect.equal ids expectedIds "The registry must expose the P4.T1 command surface"
              Expect.equal (List.distinct ids |> List.length) ids.Length "Command ids must be unique"

              for command in Commands.Registry.all do
                  Expect.isFalse (String.IsNullOrWhiteSpace command.Summary) (sprintf "%s needs a summary" command.Id)

                  if command.Id <> "stop" then
                      Expect.isFalse command.Parameters.IsEmpty (sprintf "%s needs parameter metadata" command.Id)

                  Expect.isTrue
                      (Commands.Registry.tryFind command.Id |> Option.isSome)
                      "Each listed command must resolve"
          testCase "every command rejects missing required parameters"
          <| fun () ->
              for command in Commands.Registry.all do
                  if command.Parameters |> List.exists (fun parameter -> parameter.Required) then
                      Expect.equal
                          (errorCode command.Id "{}")
                          "invalid_parameters"
                          (sprintf "%s must reject an empty parameter object" command.Id)
          testCase "command errors distinguish malformed JSON unknown commands and bad parameters"
          <| fun () ->
              Expect.equal (errorCode "missing.command" "{}") "unknown_command" "Unknown ids must fail cleanly"
              Expect.equal (errorCode "design.validate" "not json") "invalid_json" "Malformed JSON must be reported"
              Expect.equal (errorCode "design.validate" """{"document":1}""") "invalid_parameters" "Types are checked"

              Expect.equal
                  (errorCode "design.validate" """{"document":"x","extra":true}""")
                  "invalid_parameters"
                  "Unknown parameters are rejected"

              Expect.equal
                  (errorCode "design.validate" """{"document":"x","caseSensitive":true}""")
                  "invalid_parameters"
                  "Parameters from other commands are rejected"
          testCase "design.validate inspects a design file with a stable JSON shape"
          <| fun () ->
              let root = temporaryRoot "fenix-command-validate-"

              try
                  let path = writeDesign root
                  let input = payload [ "document", stringNode path ]
                  let first = execute "design.validate" input
                  let second = execute "design.validate" input

                  Expect.equal (first.GetRawText()) (second.GetRawText()) "Results must be deterministic"
                  Expect.isTrue (first.GetProperty("valid").GetBoolean()) "The fixture design must be valid"

                  Expect.equal
                      (first.GetProperty("path").GetString())
                      (Path.GetFullPath path)
                      "Results use absolute paths"

                  Expect.isTrue (first.GetProperty("nodes").GetInt32() > 0) "The node count must be reported"
              finally
                  Directory.Delete(root, true)
          testCase "design.inspect returns the normalized design document"
          <| fun () ->
              let root = temporaryRoot "fenix-command-inspect-"

              try
                  let path = writeDesign root
                  let data = execute "design.inspect" (payload [ "document", stringNode path ])
                  let document = data.GetProperty("document")

                  Expect.equal (document.GetProperty("formatVersion").GetInt32()) 1 "The format version is stable"

                  Expect.equal
                      (document.GetProperty("root").GetProperty("id").GetString())
                      DesignerState.initial.RootNode.Id
                      "The document root must survive the round trip"

                  Expect.equal (data.GetProperty("path").GetString()) (Path.GetFullPath path) "The path is absolute"
              finally
                  Directory.Delete(root, true)
          testCase "design.apply writes transactions and rejects invalid changes without partial writes"
          <| fun () ->
              let root = temporaryRoot "fenix-command-apply-"

              try
                  let path = writeDesign root

                  let input =
                      payload
                          [ "document", stringNode path
                            "operations", jsonNode """[{"op":"set","id":"btn_1","key":"Text","value":"Command edit"}]""" ]

                  let data = execute "design.apply" input

                  Expect.equal
                      (data.GetProperty("path").GetString())
                      (Path.GetFullPath path)
                      "Apply reports the saved path"

                  Expect.stringContains
                      (File.ReadAllText path)
                      "Command edit"
                      "Apply uses the shared document transactions"

                  let saved = File.ReadAllText path

                  let rejected =
                      payload
                          [ "document", stringNode path
                            "operations", jsonNode """[{"op":"remove","id":"root"}]""" ]

                  Expect.equal (errorCode "design.apply" rejected) "execution_failed" "Invalid transactions must fail"

                  Expect.equal (File.ReadAllText path) saved "A rejected transaction must not write partial changes"
              finally
                  Directory.Delete(root, true)
          testCase "design.export writes a new view and refuses to overwrite it"
          <| fun () ->
              let root = temporaryRoot "fenix-command-export-"

              try
                  let path = writeDesign root
                  let output = Path.Combine(root, "View.fs")
                  let input = payload [ "document", stringNode path; "output", stringNode output ]
                  let data = execute "design.export" input

                  Expect.equal
                      (data.GetProperty("path").GetString())
                      (Path.GetFullPath output)
                      "Export reports the output path"

                  Expect.isTrue (File.Exists output) "Export writes the view"
                  Expect.stringContains (File.ReadAllText output) "MainFormView" "Export generates the F# view"

                  Expect.equal
                      (errorCode "design.export" input)
                      "execution_failed"
                      "Export must not overwrite existing work"
              finally
                  Directory.Delete(root, true)
          testCase "UI export and the export command use the same handler"
          <| fun () ->
              let state = Ide.init () |> fst

              let design =
                  match DesignerSerializer.serialize state.Designer.RootNode with
                  | Ok json -> json
                  | Error message -> failtest message

              let expected =
                  match CodeGenerator.generateViewModule "MainFormView" state.Designer.RootNode with
                  | Ok code -> code
                  | Error message -> failtest message

              let data = execute "export" (payload [ "design", jsonNode design ])
              let code = data.GetProperty("code").GetString()
              Expect.equal (data.GetProperty("moduleName").GetString()) "MainFormView" "The default module is stable"
              Expect.equal code expected "The command reuses the shared code generator"

              let custom =
                  execute "export" (payload [ "design", jsonNode design; "moduleName", stringNode "OtherView" ])

              Expect.stringContains
                  (custom.GetProperty("code").GetString())
                  "OtherView"
                  "The module name is a parameter"

              let updated, _ = Ide.update ExportFSharpCode state

              Expect.equal
                  (Fenix.Controls.CodeEditorState.text updated.Documents.["MainFormView.Generated.fs"])
                  code
                  "The UI export action must call the same registry handler"

              Expect.equal updated.Mode CodeView "The UI export still switches to code view"

              Expect.equal
                  updated.ActiveDocumentId
                  (Some "MainFormView.Generated.fs")
                  "The exported view becomes active"
          testCase "design.schema exposes the typed action space"
          <| fun () ->
              let data = execute "design.schema" "{}"
              Expect.equal (data.GetProperty("formatVersion").GetInt32()) 1 "Schema version is stable"

              let controls =
                  data.GetProperty("controls").EnumerateArray()
                  |> Seq.map (fun item -> item.GetProperty("kind").GetString())
                  |> Set.ofSeq

              Expect.isTrue (controls.Contains "Button") "Button is exposed"
              Expect.isTrue (controls.Contains "Custom(slot)") "Slots are exposed"

              let filtered = execute "design.schema" (payload [ "control", stringNode "Button" ])

              Expect.hasLength
                  (filtered.GetProperty("controls").EnumerateArray() |> Seq.toList)
                  1
                  "The control filter is exact"

          testCase "inspect.app returns the semantic tree of a candidate"
          <| fun () ->
              if not sdkAvailable.Value then
                  Expecto.Tests.skiptest "The dotnet SDK is not available in this environment."

              let project =
                  Path.GetFullPath(
                      Path.Combine(__SOURCE_DIRECTORY__, "../../samples/Sample.Counter/Sample.Counter.fsproj")
                  )

              let data = execute "inspect.app" (payload [ "project", stringNode project ])
              Expect.equal (data.GetProperty("formatVersion").GetInt32()) 1 "The report is versioned"

              let rec containsName name (node: JsonElement) =
                  match node.TryGetProperty "name" with
                  | true, value when value.ValueKind = JsonValueKind.String && value.GetString() = name -> true
                  | _ ->
                      match node.TryGetProperty "children" with
                      | true, children when children.ValueKind = JsonValueKind.Array ->
                          children.EnumerateArray() |> Seq.exists (containsName name)
                      | _ -> false

              Expect.isTrue
                  (containsName "Fenix Counter" (data.GetProperty "semantic"))
                  "The candidate UI is visible through the semantic tree"
          testCase "agent tools are generated from the registry and resolve paths inside the task root"
          <| fun () ->
              let names = Commands.Agent.definitions |> List.map (fun tool -> tool.Name)
              Expect.equal (List.distinct names |> List.length) names.Length "Agent tool names are unique"
              Expect.contains names "fenix_design_apply" "Design apply is exposed"
              Expect.contains names "fenix_inspect_app" "Inspection is exposed"

              for tool in Commands.Agent.definitions do
                  Expect.isTrue (Commands.Registry.tryFind tool.CommandId |> Option.isSome) "The command exists"
                  use _schema = JsonDocument.Parse(tool.ParametersSchema)

                  Expect.equal
                      (_schema.RootElement.GetProperty("type").GetString())
                      "object"
                      "Every tool schema is an object"

              let root = temporaryRoot "fenix-agent-design-"

              try
                  let path = Path.Combine(root, "MainForm.fenix.json")
                  File.WriteAllText(path, initialDesignJson ())

                  let arguments =
                      """{"document":"MainForm.fenix.json","operations":[{"op":"set","id":"btn_1","key":"Text","value":"Guardar"}]}"""

                  let result =
                      Commands.Agent.execute root Map.empty "fenix_design_apply" arguments
                      |> function
                          | Ok value -> JsonDocument.Parse value
                          | Result.Error message -> failtest message

                  let saved =
                      DesignerSerializer.load path
                      |> function
                          | Ok value -> value
                          | Result.Error message -> failtest message

                  let button = DesignerNode.findById "btn_1" saved |> Option.get
                  Expect.equal button.Properties.["Text"] "Guardar" "The agent used the validated design transaction"

                  let escaped = """{"document":"../outside.fenix.json","operations":[]}"""

                  Expect.isError
                      (Commands.Agent.execute root Map.empty "fenix_design_apply" escaped)
                      "Paths cannot leave the task root"
              finally
                  Directory.Delete(root, true)
          testCase "project.save and project.open round-trip the workspace document"
          <| fun () ->
              let root = temporaryRoot "fenix-command-project-"

              try
                  let path = Path.Combine(root, "Workspace.fenix.json")
                  let design = initialDesignJson ()

                  let saved =
                      execute "project.save" (payload [ "path", stringNode path; "document", jsonNode design ])

                  Expect.equal (saved.GetProperty("path").GetString()) (Path.GetFullPath path) "Save reports the path"
                  Expect.isTrue (File.Exists path) "Save writes the document"

                  let opened = execute "project.open" (payload [ "path", stringNode path ])

                  Expect.equal
                      (opened.GetProperty("name").GetString())
                      "Workspace"
                      "The workspace name comes from the file"

                  Expect.equal
                      (opened.GetProperty("document").GetProperty("root").GetProperty("id").GetString())
                      DesignerState.initial.RootNode.Id
                      "Open returns the normalized document"

                  let invalid = payload [ "path", stringNode path; "document", jsonNode "{}" ]

                  Expect.equal (errorCode "project.save" invalid) "invalid_parameters" "Save validates the design"
              finally
                  Directory.Delete(root, true)
          testCase "search reuses the editor match logic"
          <| fun () ->
              let root = temporaryRoot "fenix-command-search-"

              try
                  let path = Path.Combine(root, "Search.fs")
                  File.WriteAllText(path, "one two one\none")

                  let data =
                      execute "search" (payload [ "document", stringNode path; "query", stringNode "one" ])

                  let matches =
                      data.GetProperty("matches").EnumerateArray()
                      |> Seq.map (fun item ->
                          item.GetProperty("line").GetInt32(), item.GetProperty("column").GetInt32())
                      |> Seq.toList

                  Expect.equal (data.GetProperty("count").GetInt32()) 3 "All literal matches are reported"

                  Expect.equal matches [ 0, 0; 0, 8; 1, 0 ] "Matches carry zero based line and column"

                  let caseSensitiveData =
                      execute
                          "search"
                          (payload
                              [ "document", stringNode path
                                "query", stringNode "ONE"
                                "caseSensitive", JsonValue.Create true ])

                  Expect.equal (caseSensitiveData.GetProperty("count").GetInt32()) 0 "Case sensitivity is honored"

                  let state = Ide.init () |> fst

                  let withDocument =
                      { state with
                          Documents =
                              state.Documents
                              |> Map.add "MainForm.fs" (Fenix.Controls.CodeEditorState.ofText "one two one\none")
                          ActiveDocumentId = Some "MainForm.fs" }

                  let found, _ = Ide.update (SearchQueryChanged "one") withDocument

                  Expect.equal
                      (found.SearchState.Matches
                       |> List.map (fun position -> position.Line, position.Column))
                      matches
                      "The editor and the command use one matcher"
              finally
                  Directory.Delete(root, true)
          testCase "build run and stop commands operate on a project with JSON results"
          <| fun () ->
              if not sdkAvailable.Value then
                  Expecto.Tests.skiptest "The dotnet SDK is not available in this environment."

              let root = temporaryRoot "fenix-command-process-"

              try
                  let projectPath = Path.Combine(root, "CliProcess")

                  let opened =
                      match ProjectSystem.createProjectAt projectPath (Some "CliProcess") with
                      | Ok value -> value
                      | Result.Error message -> failtest message

                  let input = payload [ "project", stringNode opened.Snapshot.RootPath ]
                  let build = execute "build" input

                  Expect.equal (build.GetProperty("exitCode").GetInt32()) 0 "Build reports the process exit code"
                  Expect.isTrue (build.GetProperty("success").GetBoolean()) "A successful build is reported"
                  Expect.equal (build.GetProperty("command").GetString()) "build" "The result names the operation"
                  Expect.isTrue (build.GetProperty("output").GetArrayLength() > 0) "Build output is returned"

                  Expect.isFalse
                      (String.IsNullOrWhiteSpace(build.GetProperty("summary").GetString()))
                      "A summary is returned"

                  let outputLines =
                      build.GetProperty("output").EnumerateArray()
                      |> Seq.map (fun item -> item.GetProperty("stream").GetString())
                      |> Seq.toList

                  Expect.isTrue
                      (outputLines
                       |> List.forall (fun stream -> stream = "stdout" || stream = "stderr"))
                      "Every line is marked"

                  Expect.isTrue
                      (File.Exists(Path.Combine(projectPath, "bin", "Debug", "net11.0", "CliProcess.dll")))
                      "Build produces the assembly"

                  let run = execute "run" input
                  Expect.equal (run.GetProperty("exitCode").GetInt32()) 0 "Run reports the process exit code"
                  Expect.equal (run.GetProperty("command").GetString()) "run" "The result names the operation"

                  let runText =
                      run.GetProperty("output").EnumerateArray()
                      |> Seq.map (fun item -> item.GetProperty("text").GetString())
                      |> String.concat "\n"

                  Expect.stringContains runText "Hello from Fenix" "Program output is returned"

                  let stop = execute "stop" "{}"

                  Expect.isFalse
                      (stop.GetProperty("stopped").GetBoolean())
                      "No process is active after a command returns"

                  Expect.equal (stop.GetProperty("state").GetString()) "idle" "Stop reports the idle state"

                  Expect.equal
                      (errorCode "build" """{"project":""}""")
                      "invalid_parameters"
                      "Empty project paths are rejected"
              finally
                  Directory.Delete(root, true)

          testCase "command CLI lists ids with summaries"
          <| fun () ->
              let exitCode, stdout, stderr = runCli [| "commands" |]
              Expect.equal exitCode 0 "Listing succeeds"

              for id in expectedIds do
                  Expect.stringContains stdout id "Every command id is listed"

              Expect.stringContains stdout "design.validate\t" "The summary follows the id"
              Expect.equal stderr "" "Listing writes to stdout only"
          testCase "command CLI prints success JSON to stdout and errors to stderr"
          <| fun () ->
              let root = temporaryRoot "fenix-command-cli-"

              try
                  let path = writeDesign root

                  let input = payload [ "document", stringNode path ]

                  let exitCode, stdout, stderr = runCli [| "command"; "design.validate"; input |]

                  Expect.equal exitCode 0 "Valid commands exit zero"
                  Expect.equal stderr "" "Success writes nothing to stderr"

                  use response = JsonDocument.Parse stdout

                  Expect.isTrue (response.RootElement.GetProperty("ok").GetBoolean()) "Success is machine readable"

                  Expect.equal
                      (response.RootElement.GetProperty("command").GetString())
                      "design.validate"
                      "The response names the command"

                  Expect.equal
                      (response.RootElement.GetProperty("data").GetProperty("valid").GetBoolean())
                      true
                      "The command payload is nested under data"

                  let exitCode, stdout, stderr = runCli [| "command"; "design.validate"; "{}" |]

                  Expect.equal exitCode 1 "Validation errors exit nonzero"
                  Expect.equal stdout "" "Errors do not print to stdout"

                  use failure = JsonDocument.Parse stderr

                  Expect.isFalse (failure.RootElement.GetProperty("ok").GetBoolean()) "Failure is machine readable"

                  Expect.equal
                      (failure.RootElement.GetProperty("error").GetProperty("code").GetString())
                      "invalid_parameters"
                      "Validation failures carry a stable code"

                  let exitCode, _, stderr = runCli [| "command"; "missing.command"; "{}" |]

                  Expect.equal exitCode 1 "Unknown commands exit nonzero"

                  use unknown = JsonDocument.Parse stderr

                  Expect.equal
                      (unknown.RootElement.GetProperty("error").GetProperty("code").GetString())
                      "unknown_command"
                      "Unknown commands are distinguished"

                  let exitCode, _, stderr = runCli [| "command" |]
                  Expect.equal exitCode 2 "Wrong CLI arity is a usage error"
                  Expect.stringContains stderr "Uso:" "Usage goes to stderr"
              finally
                  Directory.Delete(root, true) ]
