# Samples

Every sample is a standalone project under `samples/` or `engine/samples/`.
Run them from the repository root with the .NET 10 SDK. GUI samples need a
display; on a headless Linux machine run them under Xvfb with
`SDL_VIDEODRIVER=x11`. Samples that support `--capture` can also run with no
display at all.

| Sample | Demonstrates | Run |
|---|---|---|
| `Sample.HelloWorld` | Minimal SDL3 + Skia window with the DSL | `dotnet run --project samples/Sample.HelloWorld` |
| `Sample.Gallery` | Control catalog: icons, toggles, level meters, text props | `dotnet run --project samples/Sample.Gallery` |
| `Sample.Counter` | Elmish counter, gradients, shadows and theme toggle | `dotnet run --project samples/Sample.Counter` |
| `Sample.TodoApp` | Real `TextInput` with caret, selection, clipboard and Enter to add | `dotnet run --project samples/Sample.TodoApp` |
| `Sample.TaskTracker` | Full controls showcase: TextInput, ComboBox, Slider, TabControl, ListView, Checkbox rows | `dotnet run --project samples/Sample.TaskTracker` |
| `Sample.Http` | Cancellable async HTTP command with dispatcher delivery and Stop | `dotnet run --project samples/Sample.Http` |
| `Sample.Dashboard` | Layout engine without a window; prints the computed rect tree | `dotnet run --project samples/Sample.Dashboard` |
| `Sample.Scene3D` | First engine milestone: animated WebGPU 3D scene composed with the Fenix UI | `dotnet run --project engine/samples/Sample.Scene3D` |

## Sample.HelloWorld

![HelloWorld sample](../screenshots/sample-helloworld.png)

The shortest complete app: a window, one `view`, and no messages. Use it to
check that the SDL3/Skia path starts on a new machine.

## Sample.Gallery

![Gallery sample](../screenshots/sample-gallery.png)

A catalog of controls built for custom-control authors: the icon set,
`Toggle`, `LevelMeter` (driven by a `Sub.every` timer) and the theme-aware
text props. Its two scenes (`gallery-dark`, `gallery-light`) render with
`--fenix-snapshots`. See [custom-controls.md](custom-controls.md).

## Sample.Counter

![Counter sample](../screenshots/sample-counter.png)

Reference Elmish app. Shows `mapInputToMsg`, `Cmd.none`, a theme toggle, button
hover and press states, gradients, rounded corners and shadows.

## Sample.TodoApp

![TodoApp sample](../screenshots/sample-todoapp.png)

A todo list built on the real `TextInput`: focus, caret, selection, clipboard,
and Enter to add. Useful for checking text input and focus routing.

## Sample.TaskTracker

![TaskTracker sample](../screenshots/tasktracker-showcase.png)

The controls showcase. Combines a TextInput, priority ComboBox, effort Slider,
TabControl with Tasks/Overview/Details pages, a selectable ListView, per-task
Checkbox rows and action buttons. The `tasktracker-*.png` screenshots show
hover, pressed and focused states.

## Sample.Http

![HTTP sample](../screenshots/sample-http.png)

Fetches a URL with `HttpClient` through `Cmd.ofAsyncKeyed`. The request runs off
the UI thread, the result returns through `IWindow.Dispatcher`, and pressing
Fetch again cancels the previous request. The Stop button uses
`Cmd.cancelKey`. See `docs/async.md` for the pattern.

## Sample.Dashboard

A console sample: it builds a dashboard layout with `Fenix.Layout.Combinators`
and prints the measured rects. No window or renderer is involved, so it runs on
a headless machine.

```text
[0] 0,0 960x640
  [0] 0,0 120x640
    [0] 0,8 180x28
    [1] 0,40 200x40
  [1] 120,0 840x640
    [0] 144,24 792x32
    ...
```

## Sample.Scene3D

![Scene3D sample](../screenshots/sample-scene3d.png)

The first engine milestone. `Fenix.Engine.Core` defines the scene, a pure
function of time, and `Fenix.Engine.Render.WebGPU` renders it into the offscreen
texture the WebGPU presenter composes with the Fenix UI. Run it with a window,
or capture the same frame headlessly:

```bash
dotnet run --project engine/samples/Sample.Scene3D
dotnet run --project engine/samples/Sample.Scene3D -- --capture /tmp/scene3d.png --time 2
```

The capture path creates no surface: it renders the scene, paints the DSL
overlay, reads the pixels back and writes a PNG. Use `--width` and `--height`
to change the capture size.

## Samples and the roadmap

Samples are acceptance tests for the framework and for packaging. They must
build against project references in this checkout and, after P7.T3, against the
published packages from a clean directory. New samples need a row above, a run
command, and a screenshot when they open a window.
