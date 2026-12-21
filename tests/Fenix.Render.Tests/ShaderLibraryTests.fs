module Fenix.Render.Tests.ShaderLibraryTests

open System
open Expecto
open Fenix.Gpu

let private library modules =
    modules
    |> List.fold (fun library (name, source) -> ShaderLibrary.add name source library) ShaderLibrary.empty

let private composeOk entry modules =
    match ShaderLibrary.compose entry (library modules) with
    | Ok shader -> shader
    | Error message -> failtest message

let private tryGpu () =
    try
        Some(GpuDevice.Create())
    with _ when Environment.GetEnvironmentVariable("FENIX_GPU_SMOKE") <> "1" ->
        None

let tests =
    testList
        "Fenix.Gpu shaders"
        [ test "imports are included once, before their first importer, in dependency order" {
              let shader =
                  composeOk
                      "Main"
                      [ "Common", "const A: u32 = 1u;"
                        "Lighting", "#import Common\nfn light() -> u32 { return A; }"
                        "Main", "#import Common\n#import Lighting\nfn main() -> u32 { return light(); }" ]

              Expect.equal
                  shader.Text
                  "const A: u32 = 1u;\nfn light() -> u32 { return A; }\nfn main() -> u32 { return light(); }\n"
                  "Common once, then Lighting, then Main"

              Expect.equal
                  shader.Origins
                  [| struct ("Common", 1); struct ("Lighting", 2); struct ("Main", 3) |]
                  "each line remembers its module and line"
          }

          test "an unknown import names the importing module and line" {
              match ShaderLibrary.compose "Main" (library [ "Main", "fn a() {}\n#import Missing" ]) with
              | Ok _ -> failtest "an unknown import must fail"
              | Error message -> Expect.stringContains message "Main.wgsl:2" "points at the import line"
          }

          test "a cycle of imports is reported with its chain" {
              match ShaderLibrary.compose "A" (library [ "A", "#import B"; "B", "#import A" ]) with
              | Ok _ -> failtest "a cycle must fail"
              | Error message -> Expect.stringContains message "A -> B -> A" "the chain"
          }

          test "compiler locations map back to the module a person edits" {
              let shader =
                  composeOk "Main" [ "Common", "const A: u32 = 1u;"; "Main", "#import Common\nbad line" ]

              Expect.equal
                  (ShaderLibrary.explain shader "error at wgsl:2:5 here")
                  "error at Main.wgsl:2:5 here"
                  "line 2 of the composed text is line 2 of Main"
          }

          test "constants become typed WGSL declarations" {
              Expect.equal
                  (ShaderLibrary.constants [ "COUNT", UInt 28u; "OFFSET", Int -2; "SCALE", Float 0.5f; "ON", Bool true ])
                  "const COUNT: u32 = 28u;\nconst OFFSET: i32 = -2i;\nconst SCALE: f32 = 0.5f;\nconst ON: bool = true;\n"
                  "one const per value"
          }

          test "uniform offsets follow WGSL alignment and the struct rounds to 16 bytes" {
              let layout =
                  UniformLayout.create
                      "Camera"
                      [ "viewProjection", Mat4
                        "roots", ArrayOf(Mat4, 28)
                        "position", Vec3
                        "time", F32
                        "flags", U32
                        "size", Vec2 ]
                  |> Result.defaultWith failtest

              Expect.equal (layout.Offset "roots") 64 "after one matrix"
              Expect.equal (layout.Offset "position") (64 + 28 * 64) "after the array"
              Expect.equal (layout.Offset "time") (64 + 28 * 64 + 12) "a scalar packs into the vec3 tail"
              Expect.equal (layout.Offset "flags") (64 + 28 * 64 + 16) "the next scalar"
              Expect.equal (layout.Offset "size") (64 + 28 * 64 + 24) "vec2 aligns to 8"
              Expect.equal layout.Size (64 + 28 * 64 + 32) "rounded to 16"
              Expect.equal (layout.ElementOffset "roots") 16 "offsets in float elements"

              Expect.equal
                  (UniformLayout.wgsl layout)
                  "struct Camera {\n    viewProjection: mat4x4<f32>,\n    roots: array<mat4x4<f32>, 28>,\n    position: vec3<f32>,\n    time: f32,\n    flags: u32,\n    size: vec2<f32>,\n}\n"
                  "the WGSL declaration comes from the same description"
          }

          test "uniform layouts reject what WGSL rejects" {
              Expect.isError
                  (UniformLayout.create "S" [ "values", ArrayOf(F32, 4) ])
                  "a scalar array has a 4-byte stride"

              Expect.isError (UniformLayout.create "S" [ "a", Vec4; "a", F32 ]) "a repeated member"
              Expect.isError (UniformLayout.create "S" []) "an empty struct"

              Expect.throwsT<ArgumentException>
                  (fun () ->
                      (UniformLayout.create "S" [ "a", Vec4 ] |> Result.defaultWith failtest).Offset "b"
                      |> ignore)
                  "an unknown member"
          }

          test "a generated uniform struct compiles and compile errors name the module" {
              match tryGpu () with
              | None -> Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu

                  let layout =
                      UniformLayout.create "Camera" [ "viewProjection", Mat4; "position", Vec4 ]
                      |> Result.defaultWith failtest

                  let modules =
                      library
                          [ "Camera", UniformLayout.wgsl layout + "@group(0) @binding(0) var<uniform> camera: Camera;"
                            "Constants", ShaderLibrary.constants [ "SCALE", Float 2f ]
                            "Main",
                            "#import Camera\n#import Constants\n@vertex fn vs() -> @builtin(position) vec4<f32> { return camera.viewProjection * camera.position * SCALE; }"
                            "Broken", "#import Constants\nfn f() -> f32 { return SCALE + undefinedName; }" ]

                  match ShaderLibrary.build gpu "Main" modules with
                  | Ok shader -> (shader :> IDisposable).Dispose()
                  | Error error -> failtest (GpuError.describe error)

                  match ShaderLibrary.build gpu "Broken" modules with
                  | Ok _ -> failtest "an undefined name must not compile"
                  | Error error ->
                      Expect.stringContains (GpuError.describe error) "Broken.wgsl:2" "the error points at Broken"

                  gpu.TakeValidationErrors() |> ignore
          } ]
