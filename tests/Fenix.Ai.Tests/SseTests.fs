module Fenix.Ai.Tests.SseTests

open Expecto
open Fenix.Ai

let tests =
    testList
        "Sse"
        [ test "parses a single data event" {
              let events = Sse.parse [ "data: hello"; "" ]

              Expect.equal
                  events
                  [ { Event = None; Data = "hello" } ]
                  "a data line followed by a blank line should dispatch one event"
          }

          test "joins multiple data lines with newlines" {
              let events = Sse.parse [ "data: one"; "data: two"; "" ]

              Expect.equal
                  events
                  [ { Event = None; Data = "one\ntwo" } ]
                  "multiple data lines should be joined with newlines"
          }

          test "keeps event names and strips a single leading space" {
              let events = Sse.parse [ "event: message"; "data:  padded"; "" ]

              Expect.equal
                  events
                  [ { Event = Some "message"
                      Data = " padded" } ]
                  "event names should survive and only one leading space should be stripped"
          }

          test "ignores comments and unrelated fields" {
              let events = Sse.parse [ ": heartbeat"; "id: 7"; "retry: 100"; "data: payload"; "" ]

              Expect.equal
                  events
                  [ { Event = None; Data = "payload" } ]
                  "comments, ids and retry hints should be ignored"
          }

          test "resets state after dispatch" {
              let events = Sse.parse [ "event: first"; "data: a"; ""; "data: b"; "" ]

              Expect.equal
                  events
                  [ { Event = Some "first"; Data = "a" }; { Event = None; Data = "b" } ]
                  "an event name should not leak into the next event"
          }

          test "a blank line without data dispatches nothing" {
              let events = Sse.parse [ ""; "data: kept"; "" ]

              Expect.equal
                  events
                  [ { Event = None; Data = "kept" } ]
                  "a blank line without buffered data should not produce an event"
          } ]
