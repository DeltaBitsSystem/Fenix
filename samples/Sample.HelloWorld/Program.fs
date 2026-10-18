module Sample.HelloWorld.Program

open Silk.NET.Windowing
open Silk.NET.Maths
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Platform.Silk

let ts size color bold =
    { FontFamily = "Arial"; Size = size; Color = color; Bold = bold; Italic = false }

let node dir w h children =
    { Layout = { LayoutProps.Default with Direction = dir; Width = Some (Dim.Px w); Height = Some (Dim.Px h) }; Children = children; MeasureContent = None; TextBlockData = None
      Parent = None; CachedConstraint = None; CachedMeasure = None; CachedArrange = None
      IsMeasureValid = true; IsArrangeValid = true }

let box w h =
    { Layout = { LayoutProps.Default with Width = Some (Dim.Px w); Height = Some (Dim.Px h) }; Children = [||]; MeasureContent = None; TextBlockData = None
      Parent = None; CachedConstraint = None; CachedMeasure = None; CachedArrange = None
      IsMeasureValid = true; IsArrangeValid = true }

let root =
    node Direction.Column 800f 600f
        [| node Direction.Column 400f 300f
            [| box 352f 30f
               box 352f 20f
               box 352f 1f
               node Direction.Row 352f 48f
                [| box 100f 40f
                   box 100f 40f |] |] |]

let rec render (c: ICanvas) (r: LayoutResult) =
    let x = r.Rect.X
    let y = r.Rect.Y
    let w = r.Rect.Width
    let h = r.Rect.Height

    // Draw white box with subtle border for every leaf
    if r.Node.Children.Length = 0 then
        c.DrawRect(r.Rect, Some { Color = Color.rgb 255uy 255uy 255uy }, Some { Width = 1f; Color = Color.rgb 200uy 200uy 200uy })

    for child: LayoutResult in r.Children do
        render c child

let draw (c: ICanvas) =
    c.Clear(Color.rgb 30uy 41uy 59uy)
    let result = LayoutCompute.compute { Width = 800f; Height = 600f } root
    render c result

    // Draw text manually at known positions
    c.DrawText("Settings", { X = result.Children.[0].Children.[0].Rect.X + 24f; Y = result.Children.[0].Children.[0].Rect.Y + 8f }, ts 20f { R = 17uy; G = 24uy; B = 39uy; A = 255uy } true)
    c.DrawText("Configure your application preferences", { X = result.Children.[0].Children.[1].Rect.X + 24f; Y = result.Children.[0].Children.[1].Rect.Y + 4f }, ts 14f { R = 75uy; G = 85uy; B = 99uy; A = 255uy } false)

    let btnRow = result.Children.[0].Children.[3]
    let cancelBtn = btnRow.Children.[0]
    let saveBtn = btnRow.Children.[1]

    // Cancel button: white bg with border
    c.DrawRoundedRect(cancelBtn.Rect, 6f, Some { Color = Color.rgb 255uy 255uy 255uy }, Some { Width = 1f; Color = Color.rgb 209uy 213uy 219uy })
    let cancelTw = c.MeasureText("Cancel", ts 14f { R = 17uy; G = 24uy; B = 39uy; A = 255uy } true)
    c.DrawText("Cancel", { X = cancelBtn.Rect.X + (cancelBtn.Rect.Width - cancelTw.Width) / 2f; Y = cancelBtn.Rect.Y + 12f }, ts 14f { R = 17uy; G = 24uy; B = 39uy; A = 255uy } true)

    // Save button: blue bg
    c.DrawRoundedRect(saveBtn.Rect, 6f, Some { Color = Color.rgb 59uy 130uy 246uy }, None)
    let saveTw = c.MeasureText("Save", ts 14f { R = 255uy; G = 255uy; B = 255uy; A = 255uy } true)
    c.DrawText("Save", { X = saveBtn.Rect.X + (saveBtn.Rect.Width - saveTw.Width) / 2f; Y = saveBtn.Rect.Y + 12f }, ts 14f { R = 255uy; G = 255uy; B = 255uy; A = 255uy } true)

[<EntryPoint>]
let main _ =
    let mutable opts = WindowOptions.Default
    opts.Size <- Vector2D<int>(800, 600)
    opts.Title <- "Fenix HelloWorld"
    use host = new SilkWindowHost(opts)
    host.OnRenderFrame(draw)
    (host :> Fenix.Platform.IWindowHost).Run()
    0
