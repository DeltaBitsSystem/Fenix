#nowarn "44"

namespace Fenix.Platform.Android

open System
open Android.App
open Android.OS
open Android.Views
open Fenix.Platform

[<AbstractClass>]
type FenixActivity() =
    inherit Activity()

    let mutable window: AndroidWindow option = None
    let mutable session: IDisposable option = None

    abstract member StartApp: AndroidWindow -> IDisposable

    override this.OnCreate(savedInstanceState) =
        base.OnCreate(savedInstanceState)

        match this.Window with
        | null -> ()
        | androidWindow ->
            if OperatingSystem.IsAndroidVersionAtLeast(30) then
                androidWindow.SetDecorFitsSystemWindows(false)
                androidWindow.SetStatusBarColor(Android.Graphics.Color.Transparent)
                androidWindow.SetNavigationBarColor(Android.Graphics.Color.Transparent)
            else
                androidWindow.AddFlags(
                    WindowManagerFlags.TranslucentStatus
                    ||| WindowManagerFlags.TranslucentNavigation
                )

        let fenixWindow = new AndroidWindow(this, this.Title)
        window <- Some fenixWindow
        this.SetContentView(fenixWindow.SurfaceView)

        session <- Some(this.StartApp fenixWindow)
        fenixWindow.PublishApplicationEvent Started

    override _.OnStart() =
        base.OnStart()
        window |> Option.iter (fun w -> w.PublishApplicationEvent Activated)

    override _.OnResume() =
        base.OnResume()

        window
        |> Option.iter (fun w ->
            w.Resume()
            w.PublishApplicationEvent Resumed
            (w :> IWindow).RequestFrame())

    override _.OnPause() =
        base.OnPause()

        window
        |> Option.iter (fun w ->
            w.PublishApplicationEvent Deactivated
            w.Pause())

    override _.OnStop() =
        base.OnStop()
        window |> Option.iter (fun w -> w.PublishApplicationEvent Suspended)

    override _.OnActivityResult(requestCode, resultCode, data) =
        base.OnActivityResult(requestCode, resultCode, data)

        window
        |> Option.iter (fun w -> w.FileDialogs.Complete(requestCode, resultCode, data) |> ignore)

    override _.OnTrimMemory(level) =
        base.OnTrimMemory(level)
        window |> Option.iter (fun w -> w.PublishApplicationEvent LowMemory)

    override _.OnDestroy() =
        window |> Option.iter (fun w -> w.PublishApplicationEvent ShuttingDown)
        session |> Option.iter (fun s -> s.Dispose())
        session <- None

        window
        |> Option.iter (fun w ->
            w.PublishApplicationEvent Shutdown
            (w :> IDisposable).Dispose())

        window <- None
        base.OnDestroy()
