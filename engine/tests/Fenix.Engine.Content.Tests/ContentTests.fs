module Fenix.Engine.Content.Tests.ContentTests

open System
open System.IO
open System.Security.Cryptography
open Expecto
open Fenix.Core
open Fenix.Engine.Content
open Fenix.Engine.Core

let private paint width height (texel: int -> int -> struct (int * int * int * int)) : ImageData =
    let pixels = Array.zeroCreate<byte> (width * height * 4)

    for y in 0 .. height - 1 do
        for x in 0 .. width - 1 do
            let struct (r, g, b, a) = texel x y
            let at = (y * width + x) * 4
            pixels[at] <- byte (Math.Clamp(r, 0, 255))
            pixels[at + 1] <- byte (Math.Clamp(g, 0, 255))
            pixels[at + 2] <- byte (Math.Clamp(b, 0, 255))
            pixels[at + 3] <- byte (Math.Clamp(a, 0, 255))

    { Width = width
      Height = height
      Pixels = pixels }

/// Slopes of light, grain and hard edges between two colours: what photographs are made of.
let private photograph hasAlpha =
    let random = Random 5

    paint 256 256 (fun x y ->
        let light = 60 + x / 3 + int (30.0 * sin (float y / 17.0))
        let grain = random.Next 14
        let isBrick = (x + (y / 16 % 2) * 12) % 24 > 2 && y % 16 > 2

        let struct (r, g, b) =
            if isBrick then
                struct (light + 50, light / 2, light / 3)
            else
                struct (light, light, light - 10)

        struct (r + grain, g + grain, b + grain / 2, (if hasAlpha then 255 - y + random.Next 9 else 255)))

let private quality kind image =
    TextureBuilder.quality kind image (TextureBuilder.ofImage kind 256 image)

let private recipe hash =
    $$"""{ "sources": { "a.png": { "url": "https://example.test/a.png", "sha256": "{{hash}}" } },
  "files": { "wall.texture": {
    "color": { "kind": "color", "size": 64, "image": "a.png" },
    "surface": { "kind": "data", "size": 32, "image": ["a.png:g", "a.png:r"] } } } }"""

let tests =
    testList
        "Content"
        [ test "compression cannot be told from the picture" {
              Expect.isGreaterThan (quality Color (photograph false)) 42.0 "colour"
              Expect.isGreaterThan (quality Data (photograph true)) 36.0 "four channels that do not go together"
              Expect.isGreaterThan (quality Mask (photograph false)) 44.0 "one channel"

              let waves =
                  paint 256 256 (fun x y ->
                      let slope value =
                          128 + int (70.0 * sin (float value / 9.0))

                      struct (slope x, slope y, 255, 255))

              Expect.isGreaterThan (quality Normal waves) 46.0 "directions"
          }

          test "blocks of few colours are exact or nearly so" {
              let worst (image: ImageData) =
                  let texture = TextureBuilder.ofImage Color 256 image

                  let decoded =
                      TextureBuilder.decode Bc7 image.Width image.Height (TextureData.mip 0 texture)

                  Array.fold2 (fun worst a b -> max worst (abs (int a - int b))) 0 image.Pixels decoded

              let random = Random 9

              let colors =
                  Array.init 4096 (fun _ -> struct (random.Next 256, random.Next 256, random.Next 256, 255))

              Expect.isLessThanOrEqual
                  (worst (paint 256 256 (fun x y -> colors[y / 4 * 64 + x / 4])))
                  1
                  "one colour a block"

              Expect.equal (worst (paint 16 16 (fun _ _ -> struct (255, 255, 255, 255)))) 0 "white"
              Expect.equal (worst (paint 16 16 (fun _ _ -> struct (0, 0, 0, 255)))) 0 "black"
          }

          test "what is solid stays solid" {
              let image = photograph false
              let texture = TextureBuilder.ofImage Color 256 image

              for level in 0 .. TextureData.mipCount 256 256 - 1 do
                  let side = max 1 (256 >>> level)
                  let decoded = TextureBuilder.decode Bc7 side side (TextureData.mip level texture)

                  for index in 0 .. side * side - 1 do
                      if decoded[index * 4 + 3] <> 255uy then
                          failtest $"a hole in mip {level}"
          }

          test "mips shrink as light does, and keep the length of directions" {
              let board =
                  paint 64 64 (fun x y ->
                      let value = if (x + y) % 2 = 0 then 255 else 0
                      struct (value, value, value, 255))

              let texture = TextureBuilder.ofImage Color 64 board
              let second = TextureBuilder.decode Bc7 32 32 (TextureData.mip 1 texture)
              // Half the light of white is 188 in sRGB, not 128.
              Expect.isLessThanOrEqual (abs (int second[0] - 188)) 1 "half the light"

              let ridges =
                  paint 64 64 (fun x _ ->
                      struct ((if x % 2 = 0 then 218 else 128), (if x % 2 = 0 then 128 else 218), 0, 255))

              let directions = TextureBuilder.ofImage Normal 64 ridges
              let second = TextureBuilder.decode Bc5 32 32 (TextureData.mip 1 directions)
              let x = float second[0] / 255.0 * 2.0 - 1.0
              Expect.floatClose { absolute = 0.02; relative = 0.02 } x 0.408 "the mean of both, at full length"
          }

          test "a bumpy relief is rough from afar, and a flat one is as it was" {
              let second tilt =
                  let side = int (255.0 * (0.5 + 0.5 * sin tilt))
                  let up = int (255.0 * (0.5 + 0.5 * cos tilt))

                  let ridges =
                      paint 64 64 (fun x _ -> struct ((if x % 2 = 0 then side else 255 - side), 128, up, 102))

                  let relief = TextureBuilder.ofImage Relief 64 ridges
                  let texels = TextureBuilder.decode Bc7 32 32 (TextureData.mip 1 relief)
                  int texels[2], float texels[3] / 255.0

              let up, roughness = second 0.9
              Expect.isGreaterThan up 250 "the slopes cancel out, at full length"
              Expect.floatClose { absolute = 0.02; relative = 0.0 } roughness 0.68 "the spread of the slopes"
              Expect.floatClose { absolute = 0.01; relative = 0.0 } (snd (second 0.0)) 0.4 "no slopes"
          }

          test "sides that are not powers of two reach the last mip" {
              let image = paint 100 37 (fun x y -> struct (x * 2, y * 5, 90, 255))
              let texture = TextureBuilder.ofImage Color 50 image
              Expect.equal (texture.Width, texture.Height) (50, 18) "half"
              Expect.equal texture.Data.Length (TextureData.totalBytes Bc7 50 18) "every mip"
          }

          test "an exact size changes the proportions and not the picture" {
              let image = paint 64 130 (fun x y -> struct (x * 4, y, 90, 255))
              let resized = TextureBuilder.resize Data 32 64 image
              Expect.equal (resized.Width, resized.Height) (32, 64) "size"
              let last = (63 * 32 + 31) * 4
              Expect.isLessThanOrEqual (abs (int resized.Pixels[last] - 250)) 1 "the right side"
              Expect.isLessThanOrEqual (abs (int resized.Pixels[last + 1] - 128)) 1 "the bottom"
              Expect.equal resized.Pixels[2] 90uy "what is even stays so"
          }

          test "a recipe makes its files from the images of a folder" {
              let folder = Directory.CreateTempSubdirectory("fenix-recipe-").FullName

              try
                  let image = paint 64 64 (fun x y -> struct (x * 4, y * 4, 20, 255))
                  let bytes = Fenix.Render.Png.encode image.Width image.Height image.Pixels
                  File.WriteAllBytes(Path.Combine(folder, "a.png"), bytes)

                  match TextureRecipe.parse (recipe (Convert.ToHexString(SHA256.HashData bytes))) with
                  | Error message -> failtest message
                  | Ok recipe ->
                      Expect.equal (TextureRecipe.fetch folder recipe ignore) (Ok()) "nothing to download"
                      let name, steps = recipe.Files.Head
                      Expect.equal name "wall.texture" "name"
                      let file, quality = TextureRecipe.build folder steps
                      Expect.equal (List.map fst quality) [ "color" ] "only what did not shrink is compared"

                      match TextureFile.read name file with
                      | Error error -> failtest (AssetError.describe error)
                      | Ok textures ->
                          let surface = textures["surface"]
                          Expect.equal surface.Width 32 "shrunk"

                          let texels = TextureBuilder.decode Bc7 32 32 (TextureData.mip 0 surface)

                          // The last texel of the first row: green was low there and red high.
                          Expect.isLessThan texels[31 * 4] 20uy "red comes from green"
                          Expect.isGreaterThan texels[31 * 4 + 1] 235uy "green comes from red"
                          Expect.equal texels[31 * 4 + 3] 255uy "what is missing is full"
              finally
                  Directory.Delete(folder, true)
          }

          test "a recipe cannot name files outside of its folders" {
              for name in [ "../a.png"; "b/a.png"; ".." ] do
                  Expect.isError
                      (TextureRecipe.parse (
                          $$"""{ "files": { "{{name}}": { "color": { "kind": "color", "size": 4, "image": "a" } } } }"""
                      ))
                      name
          } ]

[<EntryPoint>]
let main argv = runTestsWithCLIArgs [] argv tests
