# Fenix in a browser

A program made of `init`, `update` and `view` runs in a page without changes. What changes is its entry point, a project of
its own beside the desktop one, as on Android. `samples/Sample.Counter.Web` is the smallest one.

```bash
dotnet publish samples/Sample.Counter.Web -c Release -o out   # serve out/wwwroot with any web server
```

The project uses `Microsoft.NET.Sdk.WebAssembly`, which comes with the SDK, and needs no workload. Its page only starts it.
It is static files: there is no server side.

## How it works

- `WebCanvas` is an `ICanvas` that writes each frame as a list of numbers. `fenix.js` reads it and draws with the page's
  2D canvas. It crosses to the page once a frame.
- Text is measured in F# from the bundled fonts, so views are laid out as on the desktop. Other families use their
  substitute; the page draws and measures only the characters no bundled font has.
- `fenix.js` decides nothing. It turns what happens into messages that `WebInput` reads, and it travels inside the assembly.
- There is one thread. `Task.Run` works, but long work stops the page: cut it in pieces or do less.

## What is different

| | |
| --- | --- |
| Files | Opened and dropped files are copies with a path in memory. What a program writes to the path of a save dialog is downloaded, each time it changes |
| Settings | `window.Keep folder` makes a folder last between visits, in the browser's own storage |
| Clipboard | Pasting with the keyboard always works; pasting from a menu may make the browser ask |
| Keys | The browser keeps some: `Ctrl+N`, `Ctrl+T`, `Ctrl+W`, `F5`, `F12` |
| Closing | A program that cancels `CloseRequested` gets the browser's own question; it cannot show its own |
| Drawing | Layers fade each thing they hold and not the group; blurs are left out. No 3D scenes: those need WebGPU |
| Native libraries | Only those linked into the program, which needs the `wasm-tools` workload |

## Why not WebGPU

The renderer draws through wgpu-native, a library of the system. The page's canvas gives the same interface in every
browser with no native code to build. `ICanvas` hides the difference, so a WebGPU one can replace it if a program needs it.
