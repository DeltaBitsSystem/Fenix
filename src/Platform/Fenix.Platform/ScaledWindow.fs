namespace Fenix.Platform

open System
open Fenix.Core

/// A window seen through an interface scale: at 1.25 the UI lays out in a logical size a
/// quarter smaller and the presenter draws it larger, so text, spacing and hit areas grow
/// together and stay sharp. Pointer positions arrive in the same scaled units.
module ScaledWindow =
    let Minimum = 0.5f
    let Maximum = 3f

    let clamp (scale: float32) =
        if Single.IsFinite scale then
            Math.Clamp(scale, Minimum, Maximum)
        else
            1f

    let metrics (scale: float32) (metrics: WindowMetrics) =
        if scale = 1f then
            metrics
        else
            { metrics with
                LogicalSize =
                    { Width = metrics.LogicalSize.Width / scale
                      Height = metrics.LogicalSize.Height / scale }
                ScaleFactor = metrics.ScaleFactor * scale
                SafeArea =
                    { Top = metrics.SafeArea.Top / scale
                      Right = metrics.SafeArea.Right / scale
                      Bottom = metrics.SafeArea.Bottom / scale
                      Left = metrics.SafeArea.Left / scale } }

    let input (scale: float32) (event: InputEvent) =
        match event with
        | Pointer pointer when scale <> 1f ->
            Pointer
                { pointer with
                    Position =
                        { X = pointer.Position.X / scale
                          Y = pointer.Position.Y / scale } }
        | _ -> event

    /// Wraps `window`. `scale` is read for every frame and event, so it may follow the model;
    /// disposing the wrapper leaves the inner window alone.
    let create (scale: unit -> float32) (window: IWindow) : IWindow =
        let current () = clamp (scale ())

        let windowEvents =
            window.WindowEvents
            |> Observable.map (fun event ->
                match event with
                | MetricsChanged value -> MetricsChanged(metrics (current ()) value)
                | _ -> event)

        let inputEvents =
            window.InputEvents |> Observable.map (fun event -> input (current ()) event)

        { new IWindow with
            member _.Id = window.Id

            member _.Title
                with get () = window.Title
                and set value = window.Title <- value

            member _.Metrics = metrics (current ()) window.Metrics
            member _.ApplicationEvents = window.ApplicationEvents
            member _.WindowEvents = windowEvents
            member _.InputEvents = inputEvents
            member _.Clipboard = window.Clipboard
            member _.FileDialogs = window.FileDialogs
            member _.Cursor = window.Cursor

            member _.TextInput =
                { new ITextInputService with
                    member _.Start hint = window.TextInput.Start hint
                    member _.Update composition = window.TextInput.Update composition
                    member _.Stop() = window.TextInput.Stop()

                    member _.Place area =
                        let scale = current ()

                        window.TextInput.Place
                            { X = area.X * scale
                              Y = area.Y * scale
                              Width = area.Width * scale
                              Height = area.Height * scale } }

            member _.Dispatcher = window.Dispatcher
            member _.Scheduler = window.Scheduler
            member _.Show() = window.Show()
            member _.Hide() = window.Hide()
            member _.RequestFrame() = window.RequestFrame()

            member _.Resize size =
                let scale = current ()

                window.Resize
                    { Width = size.Width * scale
                      Height = size.Height * scale }

            member _.SetFullscreen value = window.SetFullscreen value
            member _.SetIcon(width, height, rgba) = window.SetIcon(width, height, rgba)
            member _.Close() = window.Close()
            member _.Dispose() = () }
