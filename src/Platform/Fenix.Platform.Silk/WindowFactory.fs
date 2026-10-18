namespace Fenix.Platform.Silk

open Silk.NET.Windowing

module WindowFactory =
    let createWindow (title: string) (width: int) (height: int) : Fenix.Platform.IWindowHost =
        let mutable options = WindowOptions.Default
        options.Title <- title
        options.Size <- new Silk.NET.Maths.Vector2D<int>(width, height)
        options.API <- GraphicsAPI.Default
        options.WindowBorder <- WindowBorder.Resizable
        new SilkWindowHost(options) :> Fenix.Platform.IWindowHost
