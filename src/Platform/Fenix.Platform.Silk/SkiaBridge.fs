module Fenix.Platform.Silk.SkiaBridge

open Silk.NET.OpenGL
open SkiaSharp

let createGrContext (glGetProcAddress: string -> nativeint) : GRContext =
    let callback = GRGlGetProcedureAddressDelegate(fun name -> glGetProcAddress name)
    let glInterface = GRGlInterface.Create(callback)
    if not (glInterface.Validate()) then
        failwith "GRGlInterface.Validate() failed: Silk<->Skia integration is not valid in this environment."
    let ctx = GRContext.CreateGl(glInterface)
    ctx.SetResourceCacheLimit(16L * 1024L * 1024L)
    ctx

let createSurfaceForWindow (grContext: GRContext) (width: int) (height: int) : SKSurface =
    let glFormat = SKColorType.Rgba8888.ToGlSizedFormat()
    let fbInfo = GRGlFramebufferInfo(0u, uint32 glFormat)
    let renderTarget = new GRBackendRenderTarget(width, height, 0, 8, fbInfo)
    let surface =
        SKSurface.Create(grContext, renderTarget, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888)
    match box surface with
    | null -> failwith "SKSurface.Create devolvio null: revisar fbInfo/renderTarget."
    | _ -> surface
