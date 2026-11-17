module Fenix.IDE.Tests.TerminalRuntimeTests

open System
open System.Text
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Platform
open Fenix.Terminal
open Fenix.IDE

type private FakeClipboard() =
    let mutable text: string option = None

    member _.Text
        with get () = text
        and set value = text <- value

    interface IClipboard with
        member _.GetText _ = ValueTask<string option>(text)

        member _.SetText(value, _) =
            text <- Some value
            ValueTask.CompletedTask

type private FakeSession() =
    let events = Event<TerminalEvent>()
    let writes = ResizeArray<byte[]>()
    let sizes = ResizeArray<TerminalSize>()
    let mutable disposed = false

    member _.Writes = writes |> Seq.toList
    member _.Sizes = sizes |> Seq.toList
    member _.Disposed = disposed
    member _.Emit value = events.Trigger value

    interface ITerminalSession with
        member _.Id = "fake"
        member _.ProcessId = Some 42
        member _.Events = events.Publish

        member _.Write payload = writes.Add payload

        member _.Resize size = sizes.Add size

        member _.Terminate() = ()

        member _.Dispose() = disposed <- true

type private FakeHost(session: FakeSession) =
    interface ITerminalHost with
        member _.IsAvailable = true
        member _.Start _ = Ok(session :> ITerminalSession)

let private launch =
    { Program = "/bin/sh"
      Arguments = []
      WorkingDirectory = "/tmp"
      Environment = Map.empty
      Size = { Columns = 40; Rows = 10 } }

let private immediateDispatcher =
    { new IDispatcher with
        member _.CheckAccess() = true
        member _.Post action = action () }

let private lineText (line: TerminalLine) =
    line.Cells |> Array.map (fun cell -> cell.Text) |> String.concat ""

let tests =
    testList
        "Terminal runtime"
        [ test "output feeds the emulator and updates the revision" {
              TerminalRuntime.shutdown ()
              IdeRuntime.setDispatcher immediateDispatcher
              let session = new FakeSession()
              let clipboard = new FakeClipboard()
              TerminalRuntime.initialize (FakeHost(session)) (clipboard :> IClipboard) ignore
              let id = TerminalSessionId 1
              let result = TerminalRuntime.start id launch 100
              Expect.isOk result "The fake host starts"

              session.Emit(Output(Encoding.UTF8.GetBytes "hello\r\n"))

              match TerminalRuntime.snapshot id 0 with
              | Some snapshot ->
                  Expect.stringContains (lineText snapshot.Lines[0]) "hello" "Output reaches the screen"
                  Expect.isGreaterThan snapshot.Revision 0L "The screen revision advances"
              | None -> failtest "The session snapshot is missing"

              TerminalRuntime.close id
          }

          test "write resize exit and close reach the session" {
              TerminalRuntime.shutdown ()
              IdeRuntime.setDispatcher immediateDispatcher
              let session = new FakeSession()
              let clipboard = new FakeClipboard()
              TerminalRuntime.initialize (FakeHost(session)) (clipboard :> IClipboard) ignore
              let id = TerminalSessionId 2
              Expect.isOk (TerminalRuntime.start id launch 100) "The fake host starts"

              TerminalRuntime.write id (Encoding.UTF8.GetBytes "x")
              let size = { Columns = 80; Rows = 24 }
              TerminalRuntime.resize id size

              Expect.equal session.Writes [ Encoding.UTF8.GetBytes "x" ] "Write reaches the PTY"
              Expect.equal session.Sizes [ size ] "Resize reaches the PTY"

              session.Emit(Exited { ExitCode = 7; Signal = None })

              match TerminalRuntime.info id with
              | Some value ->
                  match value.Status with
                  | TerminalSessionExited exit -> Expect.equal exit.ExitCode 7 "Exit code is retained"
                  | other -> failtestf "Unexpected terminal status: %A" other
              | None -> failtest "The session info is missing"

              TerminalRuntime.close id
              Expect.isTrue session.Disposed "Close disposes the PTY"
              Expect.isNone (TerminalRuntime.info id) "Close removes the session"
          }

          test "selection copy and paste use the platform clipboard" {
              TerminalRuntime.shutdown ()
              IdeRuntime.setDispatcher immediateDispatcher
              let session = new FakeSession()
              let clipboard = new FakeClipboard()
              TerminalRuntime.initialize (FakeHost(session)) (clipboard :> IClipboard) ignore
              let id = TerminalSessionId 3
              Expect.isOk (TerminalRuntime.start id launch 100) "The fake host starts"
              session.Emit(Output(Encoding.UTF8.GetBytes "hello\r\n"))

              match TerminalRuntime.snapshot id 0 with
              | Some snapshot ->
                  let line = snapshot.Lines[0]
                  let start = { LineId = line.Id; Column = 0 }
                  let finish = { LineId = line.Id; Column = 4 }
                  TerminalRuntime.setSelection id (Some { Start = start; End = finish })
                  Expect.isOk (TerminalRuntime.copy id) "Copy succeeds"
                  Expect.equal clipboard.Text (Some "hello") "Copy uses the selected text"
              | None -> failtest "The session snapshot is missing"

              clipboard.Text <- Some "pasted"
              Expect.isOk (TerminalRuntime.pasteText id "pasted") "Paste succeeds"

              Expect.isTrue
                  (session.Writes
                   |> List.exists (fun value -> Encoding.UTF8.GetString value = "pasted"))
                  "Paste writes to the PTY"

              TerminalRuntime.close id
          } ]
