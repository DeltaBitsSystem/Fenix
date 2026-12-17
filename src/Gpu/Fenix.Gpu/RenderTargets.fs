#nowarn "9"

namespace Fenix.Gpu

open System
open Silk.NET.WebGPU

/// The attachments of one scene-sized render: color (multisampled when `Samples > 1`), its
/// single-sample resolve, and an optional depth buffer.
type TargetSpec =
    { Label: string
      Width: int
      Height: int
      Samples: int
      ColorFormat: TextureFormat
      DepthFormat: TextureFormat option }

[<Sealed>]
type RenderTargets private (gpu: GpuDevice, initial: TargetSpec) =
    let mutable spec = initial
    let mutable color: GpuTexture option = None
    let mutable resolve: GpuTexture option = None
    let mutable depth: GpuTexture option = None
    let mutable disposed = false

    let release () =
        resolve |> Option.iter (fun value -> (value :> IDisposable).Dispose())
        color |> Option.iter (fun value -> (value :> IDisposable).Dispose())
        depth |> Option.iter (fun value -> (value :> IDisposable).Dispose())
        resolve <- None
        color <- None
        depth <- None

    static member Create(gpu: GpuDevice, spec: TargetSpec) =
        let targets = new RenderTargets(gpu, spec)
        targets.Rebuild spec
        targets

    member private _.Rebuild(next: TargetSpec) =
        let samples = max 1 next.Samples

        let created = ResizeArray<GpuTexture>()

        try
            let colorUsage =
                if samples > 1 then
                    TextureUsage.RenderAttachment
                else
                    TextureUsage.RenderAttachment
                    ||| TextureUsage.TextureBinding
                    ||| TextureUsage.CopySrc

            let nextColor =
                gpu.CreateTexture(
                    TextureSpec.create $"{next.Label} color" next.Width next.Height next.ColorFormat colorUsage
                    |> TextureSpec.withSamples samples
                )

            created.Add nextColor

            let nextResolve =
                if samples > 1 then
                    let value =
                        gpu.CreateTexture(
                            TextureSpec.create
                                $"{next.Label} resolve"
                                next.Width
                                next.Height
                                next.ColorFormat
                                (TextureUsage.RenderAttachment
                                 ||| TextureUsage.TextureBinding
                                 ||| TextureUsage.CopySrc)
                        )

                    created.Add value
                    Some value
                else
                    None

            let nextDepth =
                next.DepthFormat
                |> Option.map (fun format ->
                    let value =
                        gpu.CreateTexture(
                            TextureSpec.create
                                $"{next.Label} depth"
                                next.Width
                                next.Height
                                format
                                (TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding)
                            |> TextureSpec.withSamples samples
                        )

                    created.Add value
                    value)

            release ()
            color <- Some nextColor
            resolve <- nextResolve
            depth <- nextDepth
            spec <- next
        with _ ->
            for texture in created do
                (texture :> IDisposable).Dispose()

            reraise ()

    member _.Spec = spec
    member _.Width = spec.Width
    member _.Height = spec.Height
    member _.Samples = max 1 spec.Samples
    /// The attachment rendered into (multisampled when `Samples > 1`).
    member _.Color = color.Value
    /// The single-sample texture to sample after the pass: the resolve, or the color itself.
    member _.Output = defaultArg resolve color.Value
    member _.Depth = depth

    member this.ColorAttachment(load: ColorLoad) : ColorAttachment =
        match resolve with
        | Some target -> ColorAttachment.resolve this.Color.View target.View load
        | None ->
            { View = this.Color.View
              ResolveTarget = Microsoft.FSharp.NativeInterop.NativePtr.nullPtr<TextureView>
              Load = load
              Store = StoreOp.Store }

    member _.DepthAttachment(load: DepthLoad, store: StoreOp) : DepthAttachment voption =
        match depth with
        | Some texture ->
            ValueSome
                { View = texture.View
                  Load = load
                  Store = store
                  ReadOnly = false
                  Stencil = ValueNone }
        | None -> ValueNone

    /// Rebuilds the attachments when the size changes. Returns true when they were recreated, so
    /// callers can rebuild bind groups that reference them.
    member this.Resize(width: int, height: int) =
        let width = max 1 width
        let height = max 1 height

        if width = spec.Width && height = spec.Height then
            false
        else
            this.Rebuild
                { spec with
                    Width = width
                    Height = height }

            true

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                release ()
