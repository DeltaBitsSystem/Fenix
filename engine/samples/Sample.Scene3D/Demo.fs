module Sample.Scene3D.Demo

open System
open System.Numerics
open Fenix.Core
open Fenix.Platform
open Fenix.Elmish
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Engine.Core

// ── Theme ────────────────────────────────────────────────────────────

let theme = ExtendedTheme.Default

let private accent = Color.rgb 64uy 196uy 214uy
let private textPrimary = Color.rgb 234uy 241uy 250uy
let private textSecondary = Color.rgb 132uy 150uy 176uy

// ── Scene ────────────────────────────────────────────────────────────

/// The demo scene is a pure function of time: no simulation state lives in the
/// renderer, so the same call produces the window frame and the headless capture.
let sceneAt (time: TimeSpan) : Scene =
    let t = float32 time.TotalSeconds
    let radians (degrees: float32) = degrees * MathF.PI / 180f
    let fullTurn = MathF.PI * 2f

    let material albedo metallic roughness emissive =
        { Albedo = albedo
          Emissive = emissive
          Metallic = metallic
          Roughness = roughness
          NormalScale = 1f
          OcclusionStrength = 1f
          Textures = None }

    let cube position rotation scale cubeMaterial =
        { Mesh = Meshes.cube
          Transform =
            { Position = position
              Rotation = rotation
              Scale = scale }
          Material = cubeMaterial }

    let monolithMaterial =
        material (Vector3(0.16f, 0.62f, 0.68f)) 0.55f 0.26f (Vector3(0.01f, 0.055f, 0.075f))

    let innerMaterial =
        material (Vector3(1.0f, 0.51f, 0.16f)) 0.35f 0.38f (Vector3(0.055f, 0.018f, 0.0f))

    let outerMaterial =
        material (Vector3(0.48f, 0.35f, 0.96f)) 0.3f 0.42f (Vector3(0.018f, 0.012f, 0.05f))

    let pillarMaterial = material (Vector3(0.15f, 0.19f, 0.29f)) 0.15f 0.7f Vector3.Zero

    let objects = ResizeArray<SceneObject>()

    // Tall central monolith, always turning slowly.
    objects.Add(
        cube
            (Vector3(0f, 1.75f, 0f))
            (Quaternion.CreateFromYawPitchRoll(t * 0.18f, 0f, sin (t * 0.35f) * 0.04f))
            (Vector3(1.15f, 3.5f, 1.15f))
            monolithMaterial
    )

    // Inner ring: eight warm cubes bobbing around the monolith.
    for index in 0..7 do
        let i = float32 index
        let angle = i / 8f * fullTurn + t * 0.5f
        let radius = 4.3f
        let height = 0.85f + sin (t * 1.3f + i * 1.7f) * 0.32f
        let size = 0.58f + 0.11f * sin (i * 2.3f + 0.7f)

        objects.Add(
            cube
                (Vector3(cos angle * radius, height, sin angle * radius))
                (Quaternion.CreateFromYawPitchRoll(angle * 0.8f + t * 0.4f, angle * 0.35f, t * 0.25f))
                (Vector3(size, size, size))
                innerMaterial
        )

    // Outer ring: twelve small violet cubes, counter-rotating and higher.
    for index in 0..11 do
        let i = float32 index
        let angle = i / 12f * fullTurn - t * 0.31f + 0.18f
        let radius = 7.3f + sin (i * 1.9f) * 0.25f
        let height = 1.85f + sin (t * 0.9f + i * 1.3f) * 0.62f
        let size = 0.34f + 0.05f * sin (i * 1.4f)

        objects.Add(
            cube
                (Vector3(cos angle * radius, height, sin angle * radius))
                (Quaternion.CreateFromYawPitchRoll(angle + t * 0.2f, t * 0.5f + i, angle * 0.2f))
                (Vector3(size, size, size))
                outerMaterial
        )

    // Four distant pillars give the grid a sense of scale.
    for sx in [ -1f; 1f ] do
        for sz in [ -1f; 1f ] do
            objects.Add(
                cube
                    (Vector3(sx * 17f, 2.5f, sz * 17f))
                    (Quaternion.CreateFromYawPitchRoll(sx * sz * 0.15f, 0f, 0f))
                    (Vector3(1.0f, 5.0f, 1.0f))
                    { pillarMaterial with
                        Emissive = Vector3(0.004f, 0.010f, 0.014f) }
            )

    let orbit = t * 0.1f

    let camera =
        { Camera.Default with
            Position = Vector3(cos orbit * 13.5f, 6.1f + sin (t * 0.25f) * 0.6f, sin orbit * 13.5f)
            Target = Vector3(0f, 1.7f, 0f)
            FieldOfView = radians 50f
            NearPlane = 0.1f
            FarPlane = 400f }

    { Scene.Empty with
        Camera = camera
        Objects = objects.ToArray()
        Grid =
            Some
                { GridSettings.Default with
                    MinorColor = Vector3(0.10f, 0.14f, 0.20f)
                    MajorColor = Vector3(0.19f, 0.27f, 0.37f)
                    AxisColor = Vector3(0.10f, 0.68f, 0.78f)
                    Extent = 120f
                    FadeStart = 15f
                    FadeEnd = 58f
                    Strength = 0.9f }
        Ambient = 0.52f
        SunDirection = Vector3.Normalize(Vector3(0.55f, 0.72f, 0.42f))
        SunColor = Vector3(1.0f, 0.86f, 0.68f)
        SkyColor = Vector3(0.018f, 0.028f, 0.060f)
        HorizonColor = Vector3(0.090f, 0.150f, 0.260f)
        Shadow =
            Some
                { Center = Vector3(0f, 1.5f, 0f)
                  Extent = 16f
                  Bias = 0.002f } }

// ── Elmish ───────────────────────────────────────────────────────────

type Model = { Theme: ExtendedTheme; Scene: Scene }

type Msg = | NoOp

let init () =
    { Theme = theme
      Scene = sceneAt TimeSpan.Zero },
    Cmd.none

let update (_msg: Msg) (model: Model) = model, Cmd.none

let mapInputToMsg (_event: InputEvent) : Msg option = None

// ── UI ───────────────────────────────────────────────────────────────

let private labelStyle (size: float32) (color: Color) (bold: bool) : TextStyle =
    { FontFamily = "Arial"
      Size = size
      Color = color
      Bold = bold
      Italic = false }

let private statRow (label: string) (value: string) : Element =
    hstack
        [ widthFill; justify Justify.SpaceBetween; gap 18f ]
        [ text label [ textStyle (labelStyle 11f textSecondary false) ]
          text value [ textStyle (labelStyle 13f textPrimary true) ] ]

let view (model: Model) (_dispatch: Msg -> unit) : Element =
    let scene = model.Scene

    let triangles =
        scene.Objects
        |> Array.sumBy (fun sceneObject -> sceneObject.Mesh.Indices.Length / 3)

    vstack
        [ widthFill; heightFill; padding 34f; gap 20f ]
        [ hstack
              [ widthFill; justify Justify.SpaceBetween; align Align.Start; gap 24f ]
              [ vstack
                    [ gap 10f ]
                    [ text "FENIX ENGINE" [ textStyle (labelStyle 30f textPrimary true) ]
                      vstack [ width 46f; height 3f; background { Color = accent }; cornerRadius 2f ] []
                      text "WebGPU renderer · F# end to end" [ textStyle (labelStyle 13f textSecondary false) ] ]
                vstack
                    [ background { Color = Color.rgba 9uy 15uy 27uy 205uy }
                      border
                          { Width = 1f
                            Color = Color.rgba 96uy 126uy 172uy 80uy }
                      cornerRadius 14f
                      padding 18f
                      width 230f
                      gap 9f ]
                    [ text "FRAME" [ textStyle (labelStyle 10f accent true) ]
                      statRow "Objects" (string scene.Objects.Length)
                      statRow "Triangles" (string triangles)
                      statRow "Backend" "WebGPU"
                      statRow "Text" "FreeType" ] ]
          vstack [ widthFill; heightFill ] []
          hstack
              [ widthFill; justify Justify.SpaceBetween ]
              [ text "scene(t) · deterministic · headless-capturable" [ textStyle (labelStyle 11f textSecondary false) ]
                text "WGSL · SDL3 · FreeType" [ textStyle (labelStyle 11f textSecondary false) ] ] ]
