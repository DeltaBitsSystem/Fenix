# Content and packages of a game

`fenix` is the command that turns what an artist has into what a player downloads. From a clone:

```bash
dotnet run --project tools/Fenix.Tool -c Release -- <command>
```

## Textures

```bash
fenix textures assets/recipe.json --images assets/source --out assets/textures
fenix textures assets/recipe.json brick_wall      # only one of them
fenix inspect assets/textures/brick_wall.texture
```

The recipe names the images, and the textures that each file holds. Images that are not in the folder are downloaded
from their `url`; one whose `sha256` is another is refused. `engine/src/Fenix.Engine.Content/TextureRecipe.fs` has the
format, and `engine/tests/Fenix.Engine.Content.Tests` an example.

| Kind | Format | Bytes per pixel | For |
|---|---|---|---|
| Color | BC7, sRGB | 1 | What the eye sees; mips are made in linear light |
| Data | BC7 | 1 | Up to four channels that are numbers, such as roughness and height |
| Normal | BC5 | 1 | X and Y of a normal; the shader finds Z |
| Relief | BC7 | 1 | A normal in red, green and blue and its roughness in alpha; mips of a bumpy surface get rougher |
| Mask | BC4 | 0.5 | One channel |

An RGBA image takes 4 bytes per pixel, in memory and on the card. The command prints how close each texture is to its
image, in decibels: over 40 the eye does not find the difference.

In the game:

```fsharp
match TextureFile.load "assets/textures/brick_wall.texture" with
| Ok textures -> GpuTextures.create gpu "brick wall" textures["color"]
| Error error -> failwith (AssetError.describe error)
```

`GpuTextures.createArray` makes one array of several of the same size, and `TextureData.withoutLargest` skips the
largest mips for cards with little memory.

## Files of your own

`ChunkFile.writePacked` writes any chunks compressed without loss. It asks how many bytes each element of a chunk has:
vertices and poses compress far better when it knows. `ChunkFile.read` gives back the same bytes.

Files in a format of your own stay as they are in the repository, where any tool can read them. Read them in the game
with `AssetFile.read`, `readVerified` or `readChunks`, and `fenix publish --pack '*.bin'` leaves them packed in the
package: the game asks for the same name and gets the same bytes.

## Packages

```bash
fenix publish src/MyGame --runtime win-x64 --name MyGame --out artifacts
```

Leaves `artifacts/MyGame` and `artifacts/MyGame.zip`, with .NET inside, compiled ahead of time so it opens fast and
without symbols. Players install nothing. `--single-file` puts the libraries in one executable, and
`--property NAME=VALUE` passes a property to MSBuild, and `--pack` packs files of data without loss. It replaces only folders that it made before.
