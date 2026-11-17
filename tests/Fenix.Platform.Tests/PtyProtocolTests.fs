module Fenix.Platform.Tests.PtyProtocolTests

open System
open System.IO
open Expecto
open Fenix.Terminal
open Fenix.Terminal.Pty

let private payloadOf (frame: Frame) = frame.Payload

let tests =
    testList
        "Pty protocol"
        [ test "frame headers carry the type and a little-endian length" {
              let frame = Protocol.encode FrameType.ClientData [| 1uy; 2uy; 3uy |]
              Expect.equal frame.Length (Protocol.HeaderLength + 3) "Frame length includes the header"
              Expect.equal frame[0] 0x11uy "ClientData has type 0x11"
              Expect.equal frame[1] 3uy "Length byte 0"
              Expect.equal frame[2] 0uy "Length byte 1"
              Expect.equal frame[3] 0uy "Length byte 2"
              Expect.equal frame[4] 0uy "Length byte 3"
          }

          test "every frame type round-trips through encode and decode" {
              let frameTypes =
                  [ FrameType.Ready
                    FrameType.Data
                    FrameType.Exit
                    FrameType.Error
                    FrameType.ClientData
                    FrameType.Resize
                    FrameType.Terminate ]

              for frameType in frameTypes do
                  let payload = [| 0x41uy; 0x42uy |]
                  let frame = Protocol.encode frameType payload

                  match Protocol.tryDecode frame with
                  | Ok(decoded, consumed) ->
                      Expect.equal decoded.Type frameType "Frame type survives the round trip"
                      Expect.equal (payloadOf decoded) payload "Payload survives the round trip"
                      Expect.equal consumed frame.Length "Decoder reports the consumed length"
                  | Error message -> failtestf "Frame %A did not decode: %s" frameType message
          }

          test "unknown frame types are rejected" {
              let header = [| 0x7Fuy; 0uy; 0uy; 0uy; 0uy |]

              match Protocol.decodeHeader header with
              | Ok _ -> failtest "An unknown frame type must be rejected"
              | Error message -> Expect.stringContains message "unknown frame type" "The error names the problem"
          }

          test "frame lengths above one mebibyte are rejected" {
              let header = Array.zeroCreate Protocol.HeaderLength
              header[0] <- 0x11uy
              header[1] <- 1uy
              header[2] <- 0uy
              header[3] <- 0x10uy
              header[4] <- 0uy

              match Protocol.decodeHeader header with
              | Ok _ -> failtest "Oversized frames must be rejected"
              | Error message -> Expect.stringContains message "exceeds" "The error names the limit"
          }

          test "data payloads above sixty-four kibibytes are rejected" {
              let payload = Array.zeroCreate (Protocol.MaxDataLength + 1)

              match Protocol.tryEncode FrameType.Data payload with
              | Ok _ -> failtest "Oversized data must be rejected"
              | Error message -> Expect.stringContains message "exceeds" "The error names the limit"

              match Protocol.tryEncode FrameType.ClientData payload with
              | Ok _ -> failtest "Oversized client data must be rejected"
              | Error message -> Expect.stringContains message "exceeds" "The error names the limit"
          }

          test "empty payloads round-trip" {
              let frame = Protocol.encode FrameType.Terminate [||]

              match Protocol.tryDecode frame with
              | Ok(decoded, consumed) ->
                  Expect.equal decoded.Type FrameType.Terminate "The frame type is preserved"
                  Expect.isEmpty decoded.Payload "The payload is empty"
                  Expect.equal consumed Protocol.HeaderLength "Only the header is consumed"
              | Error message -> failtestf "An empty frame did not decode: %s" message
          }

          test "truncated frames are rejected" {
              let frame = Protocol.encode FrameType.Data [| 1uy; 2uy; 3uy; 4uy |]
              let truncated = frame[0 .. frame.Length - 2]

              match Protocol.tryDecode truncated with
              | Ok _ -> failtest "A truncated frame must not decode"
              | Error message -> Expect.stringContains message "expected" "The error reports the missing bytes"
          }

          test "Ready payloads carry the version and both process ids" {
              let payload = Protocol.encodeReady 1234 5678

              match Protocol.parseReady payload with
              | Ok info ->
                  Expect.equal info.ProtocolVersion Protocol.Version "Version is encoded"
                  Expect.equal info.ChildPid 1234 "Child pid is encoded"
                  Expect.equal info.HelperPid 5678 "Helper pid is encoded"
              | Error message -> failtestf "Ready payload did not parse: %s" message
          }

          test "Ready payloads reject unknown versions and wrong lengths" {
              let payload = Protocol.encodeReady 10 20
              payload[0] <- 9uy

              match Protocol.parseReady payload with
              | Ok _ -> failtest "An unknown protocol version must be rejected"
              | Error message -> Expect.stringContains message "version" "The error names the version"

              match Protocol.parseReady [| 1uy; 0uy |] with
              | Ok _ -> failtest "A short Ready payload must be rejected"
              | Error message -> Expect.stringContains message "10 bytes" "The error names the expected size"
          }

          test "Exit payloads carry the code and optional signal" {
              match Protocol.parseExit (Protocol.encodeExit 7 None) with
              | Ok exit ->
                  Expect.equal exit.ExitCode 7 "Exit code is preserved"
                  Expect.equal exit.Signal None "A normal exit has no signal"
              | Error message -> failtestf "Exit payload did not parse: %s" message

              match Protocol.parseExit (Protocol.encodeExit 143 (Some 15)) with
              | Ok exit ->
                  Expect.equal exit.ExitCode 143 "Signalled exit code is preserved"
                  Expect.equal exit.Signal (Some 15) "Signal is preserved"
              | Error message -> failtestf "Signalled exit payload did not parse: %s" message
          }

          test "Resize payloads carry both dimensions" {
              let size = { Columns = 120; Rows = 40 }

              match Protocol.parseResize (Protocol.encodeResize size) with
              | Ok parsed ->
                  Expect.equal parsed.Columns 120 "Columns are preserved"
                  Expect.equal parsed.Rows 40 "Rows are preserved"
              | Error message -> failtestf "Resize payload did not parse: %s" message

              match Protocol.parseResize [| 0uy; 0uy; 30uy; 0uy |] with
              | Ok _ -> failtest "A zero column count must be rejected"
              | Error message -> Expect.stringContains message "positive" "The error explains the range"
          }

          test "the helper locator prefers FENIX_PTY_PATH" {
              let directory =
                  Path.Combine(Path.GetTempPath(), "fenix-pty-locator-" + Guid.NewGuid().ToString("N"))

              Directory.CreateDirectory directory |> ignore

              try
                  let overridePath = Path.Combine(directory, "custom-helper")
                  File.WriteAllText(overridePath, "")

                  match HelperLocator.locateIn directory "linux-x64" (Some overridePath) with
                  | Ok path -> Expect.equal path overridePath "The override wins"
                  | Error message -> failtestf "The override was not found: %s" message
              finally
                  Directory.Delete(directory, true)
          }

          test "the helper locator falls back to runtimes and then the base directory" {
              let directory =
                  Path.Combine(Path.GetTempPath(), "fenix-pty-locator-" + Guid.NewGuid().ToString("N"))

              let rid = "linux-x64"
              let runtimeDirectory = Path.Combine(directory, "runtimes", rid, "native")
              Directory.CreateDirectory runtimeDirectory |> ignore

              try
                  let runtimePath = Path.Combine(runtimeDirectory, HelperLocator.executableName)
                  File.WriteAllText(runtimePath, "")

                  match HelperLocator.locateIn directory rid None with
                  | Ok path -> Expect.equal path runtimePath "The runtime directory is preferred"
                  | Error message -> failtestf "The runtime helper was not found: %s" message

                  File.Delete runtimePath
                  let basePath = Path.Combine(directory, HelperLocator.executableName)
                  File.WriteAllText(basePath, "")

                  match HelperLocator.locateIn directory rid None with
                  | Ok path -> Expect.equal path basePath "The base directory is the last resort"
                  | Error message -> failtestf "The base helper was not found: %s" message

                  File.Delete basePath

                  match HelperLocator.locateIn directory rid None with
                  | Ok _ -> failtest "A missing helper must be reported"
                  | Error message -> Expect.stringContains message "Searched" "The error lists the searched paths"
              finally
                  Directory.Delete(directory, true)
          }

          test "the host reports the packaged helper as available" {
              let host = new PtyHost(ignore)

              Expect.isTrue ((host :> ITerminalHost).IsAvailable) "The helper is copied next to the test assembly"
          } ]
