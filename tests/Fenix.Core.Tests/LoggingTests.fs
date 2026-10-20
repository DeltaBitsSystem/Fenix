module Fenix.Core.Tests.LoggingTests

open System.Collections.Generic
open Expecto
open Fenix.Core

type CollectSink() =
    let events = ResizeArray<LogEvent>()
    member _.Events = events |> Seq.toList
    member _.Count = events.Count

    interface ILogSink with
        member _.IsEnabled(_level, _area) = true
        member _.Log(evt) = events.Add(evt)

let tests =
    testList
        "Fenix.Core.Logging"
        [ test "CollectSink receives log events directly" {
              let sink = CollectSink()

              let evt =
                  { Level = LogLevel.Information
                    Area = LogArea.Layout
                    Source = None
                    Message = "direct"
                    Timestamp = System.DateTime.UtcNow
                    Properties = Map.empty }

              (sink :> ILogSink).Log(evt)
              Expect.equal sink.Count 1 "Should have 1 event"
              Expect.equal sink.Events.[0].Message "direct" "Message should match"
          }

          test "StdErrSink filters by level" {
              let sink = StdErrSink(LogLevel.Warning, []) :> ILogSink
              Expect.isFalse (sink.IsEnabled(LogLevel.Verbose, LogArea.Layout)) "Verbose should be disabled"
              Expect.isFalse (sink.IsEnabled(LogLevel.Debug, LogArea.Layout)) "Debug should be disabled"
              Expect.isFalse (sink.IsEnabled(LogLevel.Information, LogArea.Layout)) "Info should be disabled"
              Expect.isTrue (sink.IsEnabled(LogLevel.Warning, LogArea.Layout)) "Warning should be enabled"
              Expect.isTrue (sink.IsEnabled(LogLevel.Error, LogArea.Layout)) "Error should be enabled"
              Expect.isTrue (sink.IsEnabled(LogLevel.Fatal, LogArea.Layout)) "Fatal should be enabled"
          }

          test "StdErrSink filters by area" {
              let sink = StdErrSink(LogLevel.Verbose, [ LogArea.Layout ]) :> ILogSink
              Expect.isTrue (sink.IsEnabled(LogLevel.Verbose, LogArea.Layout)) "Layout should be enabled"
              Expect.isFalse (sink.IsEnabled(LogLevel.Verbose, LogArea.Paint)) "Paint should be disabled"
          }

          test "StdErrSink with empty areas allows all" {
              let sink = StdErrSink(LogLevel.Verbose, []) :> ILogSink
              Expect.isTrue (sink.IsEnabled(LogLevel.Verbose, "anything")) "Empty areas should allow all"
          }

          test "DelegateSink calls handler" {
              let mutable received: LogEvent option = None

              let sink =
                  DelegateSink((fun _ -> true), (fun evt -> received <- Some evt)) :> ILogSink

              let evt =
                  { Level = LogLevel.Information
                    Area = LogArea.Layout
                    Source = None
                    Message = "test"
                    Timestamp = System.DateTime.UtcNow
                    Properties = Map.empty }

              sink.Log(evt)
              Expect.isSome received "Should have received event"
              Expect.equal received.Value.Message "test" "Message should match"
          }

          test "CompositeSink forwards to all sinks" {
              let s1 = CollectSink()
              let s2 = CollectSink()
              let composite = CompositeSink([ s1 :> ILogSink; s2 :> ILogSink ]) :> ILogSink

              let evt =
                  { Level = LogLevel.Error
                    Area = LogArea.Render
                    Source = None
                    Message = "render error"
                    Timestamp = System.DateTime.UtcNow
                    Properties = Map.empty }

              composite.Log(evt)
              Expect.equal s1.Count 1 "Sink 1 should have 1 event"
              Expect.equal s2.Count 1 "Sink 2 should have 1 event"
          }

          test "Logger sends event to set sink" {
              Logger.clearSink ()
              let sink = CollectSink()
              Logger.setSink (sink :> ILogSink)
              Logger.info LogArea.Layout (obj ()) "hello"
              let count = sink.Count
              Logger.clearSink ()
              Expect.equal count 1 "Should have 1 event"
          }

          test "Logger without sink does not throw" {
              Logger.clearSink ()
              Logger.info LogArea.Layout (obj ()) "no sink"
              Logger.error LogArea.Layout (obj ()) "no sink"
          }

          test "Logger isEnabled respects filter" {
              Logger.clearSink ()
              let counts = Dictionary<string, int>()

              let sink =
                  { new ILogSink with
                      member _.IsEnabled(level, _area) = int level >= int LogLevel.Warning

                      member _.Log(evt) =
                          let key = string evt.Level

                          if counts.ContainsKey(key) then
                              counts.[key] <- counts.[key] + 1
                          else
                              counts.[key] <- 1 }

              Logger.setSink (sink)
              Logger.verbose LogArea.Layout (obj ()) "v"
              Logger.debug LogArea.Layout (obj ()) "d"
              Logger.info LogArea.Layout (obj ()) "i"
              Logger.warn LogArea.Layout (obj ()) "w"
              Logger.error LogArea.Layout (obj ()) "e"
              Logger.clearSink ()

              let warnCount =
                  if counts.ContainsKey("Warning") then
                      counts.["Warning"]
                  else
                      0

              let errorCount = if counts.ContainsKey("Error") then counts.["Error"] else 0
              Expect.equal warnCount 1 "Warning should pass"
              Expect.equal errorCount 1 "Error should pass"
          }

          test "LogEvent properties are preserved" {
              Logger.clearSink ()
              let sink = CollectSink()
              Logger.setSink (sink :> ILogSink)
              let props = Map [ "key1", box "val1"; "key2", box 42 ]
              Logger.log LogLevel.Warning LogArea.Layout (Some(obj ())) "msg" props
              let count = sink.Count
              let evtOpt = if count > 0 then Some sink.Events.[0] else None
              Logger.clearSink ()
              Expect.isSome evtOpt "Should have events"
              let evt = evtOpt.Value
              Expect.equal evt.Properties.["key1"] (box "val1") "key1 should match"
              Expect.equal evt.Properties.["key2"] (box 42) "key2 should match"
          } ]
