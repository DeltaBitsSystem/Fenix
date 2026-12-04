module Fenix.Elmish.Tests.SubTests

open System
open System.Threading
open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Elmish
open Fenix.Platform.Headless
open Fenix.Elmish.Tests.Harness

type private Probe() =
    member val Started = 0 with get, set
    member val Stopped = 0 with get, set

    member this.Sub id : Sub<string> =
        Sub.create id (fun _ ->
            this.Started <- this.Started + 1

            { new IDisposable with
                member _.Dispose() = this.Stopped <- this.Stopped + 1 })

type private Model = { Active: bool; Ticks: int }

type private Msg =
    | Tick
    | Deactivate

let tests =
    testList
        "Subscriptions"
        [ test "the manager starts new ids once and stops removed ids" {
              let probe = Probe()
              use manager = new SubscriptionManager<string>(ignore)

              manager.Update(probe.Sub "a")
              manager.Update(probe.Sub "a")
              Expect.equal (probe.Started, probe.Stopped) (1, 0) "An id that stays keeps running"

              manager.Update Sub.none
              Expect.equal (probe.Started, probe.Stopped) (1, 1) "A removed id is disposed"
              Expect.isEmpty manager.Running "Nothing keeps running"
          }

          test "map prefixes ids and maps messages" {
              let received = ResizeArray<string>()

              let sub: Sub<int> =
                  Sub.create "tick" (fun dispatch ->
                      dispatch 7
                      { new IDisposable with
                          member _.Dispose() = () })

              let mapped = Sub.map "child" string sub
              use manager = new SubscriptionManager<string>(received.Add)
              manager.Update mapped
              Expect.equal (fst mapped.Head) [ "child"; "tick" ] "Id is prefixed"
              Expect.equal (List.ofSeq received) [ "7" ] "Messages are mapped"
          }

          test "every dispatches from a timer until disposed" {
              use ticked = new CountdownEvent(3)

              let sub =
                  Sub.every "timer" (TimeSpan.FromMilliseconds 5.0) (fun () -> ())

              use manager =
                  new SubscriptionManager<unit>(fun () ->
                      if ticked.CurrentCount > 0 then
                          ticked.Signal() |> ignore)

              manager.Update sub
              Expect.isTrue (ticked.Wait(TimeSpan.FromSeconds 5.0)) "The timer fired three times"
          }

          test "the runtime follows the model and stops subscriptions when they leave it" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let mutable started = 0
              let mutable stopped = 0

              let subscribe model : Sub<Msg> =
                  if model.Active then
                      Sub.create "ticker" (fun dispatch ->
                          started <- started + 1
                          dispatch Tick
                          dispatch Deactivate

                          { new IDisposable with
                              member _.Dispose() = stopped <- stopped + 1 })
                  else
                      Sub.none

              let update msg model =
                  match msg with
                  | Tick -> { model with Ticks = model.Ticks + 1 }, Cmd.none
                  | Deactivate -> { model with Active = false }, Cmd.none

              let mutable lastModel = { Active = true; Ticks = 0 }

              let view model _ =
                  lastModel <- model
                  Leaves.text (string model.Ticks) []

              let program =
                  Program.mkProgram (fun () -> { Active = true; Ticks = 0 }, Cmd.none) update view
                  |> Program.withSubscription subscribe

              Render.run window presenter Color.Black ExtendedTheme.Default (fun _ -> None) view program
              Expect.equal (started, stopped) (1, 1) "Started once, stopped when the model turned it off"
              Expect.equal lastModel.Ticks 1 "The subscription dispatched into the model"
          } ]
