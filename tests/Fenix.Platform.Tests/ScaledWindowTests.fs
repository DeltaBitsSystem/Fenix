module Fenix.Platform.Tests.ScaledWindowTests

open Expecto
open Fenix.Core
open Fenix.Platform
open Fenix.Platform.Headless

let private pointerAt x y =
    Pointer
        { Id = 0L
          Kind = Mouse
          Position = { X = x; Y = y }
          ChangedButton = None
          Buttons = Set.empty
          Pressure = None
          WheelDelta = { X = 0f; Y = 3f }
          Modifiers =
            { Ctrl = false
              Shift = false
              Alt = false
              Meta = false }
          Timestamp = 0L }

let private window () =
    new HeadlessWindow("scaled", "Scaled", ({ Width = 1200f; Height = 900f }: Size))

let tests =
    testList
        "ScaledWindow"
        [ test "a larger scale lays out in less space and draws over the same pixels" {
              let inner = window ()
              let scaled = ScaledWindow.create (fun () -> 1.5f) inner
              let metrics = scaled.Metrics
              Expect.equal metrics.LogicalSize { Width = 800f; Height = 600f } "logical size shrinks"
              Expect.equal metrics.ScaleFactor 1.5f "content is drawn larger"
              Expect.equal metrics.PixelSize { Width = 1200; Height = 900 } "the surface keeps its pixels"
          }

          test "an icon given to a scaled window reaches the platform's window" {
              let inner = window ()
              let scaled = ScaledWindow.create (fun () -> 1.5f) inner
              let pixels = Array.init 16 byte
              scaled.SetIcon(2, 2, pixels)
              Expect.equal inner.Icon (Some(2, 2, pixels)) "the same picture, unscaled"
          }

          test "pointer positions follow the scale and the wheel does not" {
              let inner = window ()
              let scaled = ScaledWindow.create (fun () -> 1.5f) inner
              let mutable received = []
              use _ = scaled.InputEvents.Subscribe(fun event -> received <- event :: received)
              inner.PublishInput(pointerAt 300f 150f)
              Expect.equal received [ pointerAt 200f 100f ] "the point lands on the element drawn there"
          }

          test "the scale is read live and metrics events agree with the property" {
              let inner = window ()
              let mutable scale = 1f
              let scaled = ScaledWindow.create (fun () -> scale) inner
              let mutable last = None

              use _ =
                  scaled.WindowEvents.Subscribe(fun event ->
                      match event with
                      | MetricsChanged metrics -> last <- Some metrics
                      | _ -> ())

              scale <- 2f
              scaled.Resize { Width = 500f; Height = 400f }
              Expect.equal scaled.Metrics.LogicalSize { Width = 500f; Height = 400f } "resize asks in scaled units"
              Expect.equal last (Some scaled.Metrics) "event and property match"
          }

          test "a scale that is not a usable number falls back to a safe one" {
              Expect.equal (ScaledWindow.clamp nanf) 1f "not a number"
              Expect.equal (ScaledWindow.clamp 0f) ScaledWindow.Minimum "zero would divide by zero"
              Expect.equal (ScaledWindow.clamp 50f) ScaledWindow.Maximum "too large to use"
          } ]
