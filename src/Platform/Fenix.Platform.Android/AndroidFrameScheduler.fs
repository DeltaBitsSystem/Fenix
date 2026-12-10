namespace Fenix.Platform.Android

open System
open Android.OS
open Android.Views
open Fenix.Platform

type AndroidFrameScheduler() =
    inherit Java.Lang.Object()

    let frameSubject = new Event<int64 * TimeSpan>()
    let handler = new Handler(Looper.MainLooper)
    let mutable choreographer: Choreographer | null = null
    let mutable pending = false
    let mutable scheduled = false
    let mutable paused = false
    let mutable stopped = false
    let mutable lastFrameNanos = 0L

    let ensureChoreographer () =
        match choreographer with
        | null ->
            let instance = Choreographer.Instance
            choreographer <- instance
            instance
        | instance -> instance

    let postCallback (this: AndroidFrameScheduler) =
        if not scheduled && not paused && not stopped then
            scheduled <- true
            ensureChoreographer().PostFrameCallback(this)

    member this.RequestFrame() =
        if not stopped then
            if Looper.MyLooper() = Looper.MainLooper then
                pending <- true
                postCallback this
            else
                handler.Post(
                    Action(fun () ->
                        if not stopped then
                            pending <- true
                            postCallback this)
                )
                |> ignore

    member this.Pause() =
        paused <- true

        if scheduled then
            scheduled <- false

            match choreographer with
            | null -> ()
            | instance -> instance.RemoveFrameCallback(this)

    member this.Resume() =
        if paused && not stopped then
            paused <- false

            if pending then
                postCallback this

    member this.Stop() =
        stopped <- true
        pending <- false
        scheduled <- false

        match choreographer with
        | null -> ()
        | instance -> instance.RemoveFrameCallback(this)

    interface Choreographer.IFrameCallback with
        member this.DoFrame(frameTimeNanos) =
            scheduled <- false

            if pending && not paused && not stopped then
                pending <- false

                let elapsed =
                    if lastFrameNanos = 0L then
                        TimeSpan.FromMilliseconds 16.667
                    else
                        let deltaNs = max 1L (frameTimeNanos - lastFrameNanos)
                        TimeSpan.FromTicks(deltaNs / 100L)

                lastFrameNanos <- frameTimeNanos
                frameSubject.Trigger(frameTimeNanos, elapsed)

                if pending && not paused && not stopped then
                    postCallback this

    interface IFrameScheduler with
        member _.FrameRequested = frameSubject.Publish
        member this.RequestFrame() = this.RequestFrame()
        member _.Run() = ()
        member this.Stop() = this.Stop()
