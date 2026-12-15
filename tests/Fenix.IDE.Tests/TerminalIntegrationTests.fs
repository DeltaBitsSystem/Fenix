module Fenix.IDE.Tests.TerminalIntegrationTests

open System
open System.Text
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Platform
open Fenix.Terminal
open Fenix.Terminal.Pty
open Fenix.IDE

type private RecordingClipboard() =
    let mutable text: string option = None

    member _.Text
        with get () = text
        and set value = text <- value

    interface IClipboard with
        member _.GetText _ = ValueTask<string option>(text)

        member _.SetText(value, _) =
            text <- Some value
            ValueTask.CompletedTask

let private immediateDispatcher =
    { new IDispatcher with
        member _.CheckAccess() = true
        member _.Post action = action () }

let private waitFor (timeout: TimeSpan) (predicate: unit -> bool) =
    let deadline = DateTime.UtcNow + timeout
    let mutable found = false

    while not found && DateTime.UtcNow < deadline do
        if predicate () then found <- true else Thread.Sleep 25

    found

let tests =
    testList
        "Terminal integration"
        [ test "Studio starts a real shell and renders its output" {
              if OperatingSystem.IsWindows() then
                  Expecto.Tests.skiptest "Unix PTY integration is validated on Linux and macOS"
              else
                  TerminalRuntime.shutdown ()
                  IdeRuntime.setDispatcher immediateDispatcher
                  let clipboard = new RecordingClipboard()
                  TerminalRuntime.initialize (PtyHost(ignore)) (clipboard :> IClipboard) ignore

                  let previousShell = Environment.GetEnvironmentVariable "FENIX_SHELL"
                  Environment.SetEnvironmentVariable("FENIX_SHELL", "/bin/sh")

                  try
                      let gate = obj ()
                      let mutable state = Ide.init () |> fst

                      let rec dispatch message =
                          lock gate (fun () ->
                              let next, commands = Ide.update message state
                              state <- next

                              for command in commands do
                                  command dispatch)

                      let next, commands = Ide.update NewTerminal state
                      state <- next

                      for command in commands do
                          command dispatch

                      let started =
                          waitFor (TimeSpan.FromSeconds 5.0) (fun () ->
                              state.Terminal.Sessions
                              |> List.exists (fun session -> session.Status = TerminalSessionRunning))

                      Expect.isTrue started "The terminal reaches the running state"

                      match state.Terminal.Active with
                      | None -> failtest "A terminal session is active"
                      | Some id ->
                          let writeEcho () =
                              let payload = Keys.encodeText "echo terminal-ok\n"
                              dispatch (TerminalInput(id, payload))

                          writeEcho ()

                          let sawOutput =
                              waitFor (TimeSpan.FromSeconds 5.0) (fun () ->
                                  match TerminalRuntime.snapshot id 0 with
                                  | Some snapshot ->
                                      snapshot.Lines
                                      |> Array.exists (fun line ->
                                          line.Cells
                                          |> Array.map (fun cell -> cell.Text)
                                          |> String.concat ""
                                          |> fun text -> text.Contains("terminal-ok"))
                                  | None -> false)

                          Expect.isTrue sawOutput "The shell output reaches the screen"

                          match state.Terminal.Sessions |> List.find (fun session -> session.Id = id) with
                          | session -> Expect.equal session.Status TerminalSessionRunning "The shell stays running"

                          let closeNext, closeCommands = Ide.update (TerminalClose id) state
                          state <- closeNext

                          for command in closeCommands do
                              command dispatch

                          let closed =
                              waitFor (TimeSpan.FromSeconds 5.0) (fun () -> (TerminalRuntime.info id).IsNone)

                          Expect.isTrue closed "Closing removes the session"
                  finally
                      Environment.SetEnvironmentVariable("FENIX_SHELL", previousShell)
                      TerminalRuntime.shutdown ()
          } ]
