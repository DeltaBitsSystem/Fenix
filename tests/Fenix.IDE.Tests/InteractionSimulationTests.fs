module Fenix.IDE.Tests.InteractionSimulationTests

open System
open System.IO
open System.Threading
open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Platform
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

[<Tests>]
let tests =
    testList
        "Fenix IDE interaction simulations"
        [ testCase "typing in the agent composer and pressing Enter creates a live session"
          <| fun () ->
              let root = temporaryRoot "fenix-chat-sim-"

              try
                  File.WriteAllText(
                      Path.Combine(root, "App.fsproj"),
                      "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup><ItemGroup><Compile Include=\"Main.fs\" /></ItemGroup></Project>"
                  )

                  File.WriteAllText(Path.Combine(root, "Main.fs"), "module Main\n\nlet value = 1\n")

                  let initial = Ide.init () |> fst

                  let initial =
                      { initial with
                          Project =
                              { initial.Project with
                                  RootPath = root
                                  ProjectFilePath = Some(Path.Combine(root, "App.fsproj"))
                                  Files =
                                      [ { RelativePath = "Main.fs"
                                          Kind = FSharp
                                          IsOpen = true
                                          IsDirty = false } ] }
                          StudioPanel = TasksPanel
                          SelectedTaskId = None
                          TaskDraft =
                              { initial.TaskDraft with
                                  Objective = "" } }

                  let mutable current = initial
                  let completed = new ManualResetEventSlim(false)

                  let rec dispatch message =
                      let next, commands = Ide.update message current
                      current <- next

                      match message with
                      | TaskCreated(_, _) -> completed.Set()
                      | _ -> commands |> List.iter (fun command -> command dispatch)

                  let render () = IdeView.view current dispatch

                  let rec findByKey key (element: Element) =
                      if element.Key = Some key then
                          Some element
                      else
                          element.Children |> List.tryPick (findByKey key)

                  let input =
                      render ()
                      |> findByKey "task.quick"
                      |> Option.defaultWith (fun () -> failtest "The agent composer is missing")

                  match input.OnTextChanged with
                  | Some handler -> handler "Mejorar la pantalla de inicio"
                  | None -> failtest "The agent composer does not accept text"

                  let input =
                      render ()
                      |> findByKey "task.quick"
                      |> Option.defaultWith (fun () -> failtest "The agent composer disappeared")

                  match input.OnKeyDown with
                  | Some handler ->
                      handler
                          Key.Enter
                          { Ctrl = false
                            Shift = false
                            Alt = false
                            Meta = false }
                  | None -> failtest "The agent composer does not handle Enter"

                  Expect.isTrue (completed.Wait 15000) "The task creation must finish"

                  match current.TaskError with
                  | Some error -> failtest ("Task creation failed: " + error)
                  | None -> ()

                  Expect.hasLength current.Tasks 1 "Enter creates one session"
                  Expect.equal current.Tasks.Head.Mode LiveTask "The session is live"
                  Expect.equal current.SelectedTaskId (Some current.Tasks.Head.Id) "The session is selected"
                  Expect.equal current.TaskDraft.Objective "" "The composer is cleared after sending"
              finally
                  try
                      Directory.Delete(root, true)
                  with _ ->
                      () ]
