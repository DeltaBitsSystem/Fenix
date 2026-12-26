module Fenix.Render.Tests.BindingTests

open System
open System.IO
open System.Reflection
open System.Runtime.InteropServices
open Expecto
open Fenix.Gpu

/// `webgpu-layouts.txt` is what a C compiler says about the headers the bindings were generated from.
let private layouts =
    File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "webgpu-layouts.txt"))
    |> Array.map (fun line -> line.Split ' ')

let private bindings = typeof<GpuDevice>.Assembly.GetType "Fenix.Gpu.Wgpu"

let tests =
    testList
        "WebGPU bindings"
        [ test "every struct has the size and field offsets of the C headers" {
              Expect.isGreaterThan layouts.Length 100 "the whole API"

              for layout in layouts do
                  let name = layout[0]

                  let kind =
                      bindings.GetNestedType(name, BindingFlags.NonPublic ||| BindingFlags.Public)

                  Expect.isNotNull kind name
                  Expect.equal (Marshal.SizeOf kind) (int layout[1]) $"size of {name}"

                  for field in layout[2..] do
                      let parts = field.Split ':'
                      let offset = Marshal.OffsetOf(kind, parts[0])
                      Expect.equal (int offset) (int parts[1]) $"{name}.{parts[0]}"
          }

          test "the library that ships is the one the bindings were generated for" {
              match NativeLibraryLocation.find () with
              | Error searched -> failtest $"wgpu-native is missing from the build output:\n{searched}"
              | Ok _ ->
                  NativeLibraryLocation.register ()
                  let version = Wgpu.getVersion ()
                  let part shift = (version >>> shift) &&& 0xFFu
                  Expect.equal $"v{part 24}.{part 16}.{part 8}.{part 0}" Wgpu.Version "version"
          } ]
