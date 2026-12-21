namespace Fenix.Controls

open System
open System.Collections.Generic
open System.IO
open System.Reflection
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Render

type StudioIcon =
    | FilesIcon
    | SearchIcon
    | ChangesIcon
    | PackagesIcon
    | SettingsIcon
    | AssistantIcon
    | TaskIcon
    | UndoIcon
    | RedoIcon
    | SaveIcon
    | BuildIcon
    | RunIcon
    | StopIcon
    | TestIcon
    | CodeIcon
    | SplitIcon
    | LayoutIcon
    | CommandIcon
    | PlusIcon
    | FolderIcon
    | FileIcon
    | ChevronRightIcon
    | ChevronDownIcon
    | PanelBottomIcon
    | TerminalIcon
    | SunIcon
    | MoonIcon
    | RefreshIcon
    | CloseIcon
    | MoreIcon
    | TrashIcon
    | ExternalIcon
    | InfoIcon
    | WarningIcon
    | ErrorIcon
    | CheckIcon
    | PinIcon
    | BranchIcon
    | EditIcon
    | SendIcon
    | PauseIcon

module StudioIcon =
    let segments icon =
        match icon with
        | TaskIcon ->
            [ (4f, 4f, 8f, 4f)
              (12f, 4f, 20f, 4f)
              (5f, 6f, 7f, 8f)
              (7f, 8f, 10f, 5f)
              (4f, 12f, 8f, 12f)
              (12f, 12f, 20f, 12f)
              (5f, 14f, 7f, 16f)
              (7f, 16f, 10f, 13f)
              (4f, 20f, 8f, 20f)
              (12f, 20f, 20f, 20f) ]
        | AssistantIcon ->
            [ (3f, 4f, 21f, 4f)
              (21f, 4f, 21f, 17f)
              (21f, 17f, 10f, 17f)
              (10f, 17f, 5f, 21f)
              (5f, 21f, 5f, 17f)
              (5f, 17f, 3f, 17f)
              (3f, 17f, 3f, 4f)
              (7f, 9f, 17f, 9f)
              (7f, 13f, 14f, 13f) ]
        | FilesIcon ->
            [ (5f, 3f, 15f, 3f)
              (15f, 3f, 19f, 7f)
              (19f, 7f, 19f, 21f)
              (19f, 21f, 5f, 21f)
              (5f, 21f, 5f, 3f)
              (15f, 3f, 15f, 8f)
              (15f, 8f, 19f, 8f) ]
        | SearchIcon ->
            [ (5f, 5f, 14f, 5f)
              (14f, 5f, 17f, 9f)
              (17f, 9f, 14f, 15f)
              (14f, 15f, 5f, 15f)
              (5f, 15f, 3f, 9f)
              (3f, 9f, 5f, 5f)
              (15f, 15f, 21f, 21f) ]
        | ChangesIcon ->
            [ (6f, 3f, 6f, 21f)
              (6f, 16f, 17f, 10f)
              (17f, 10f, 17f, 3f)
              (3f, 3f, 9f, 3f)
              (3f, 21f, 9f, 21f)
              (14f, 3f, 20f, 3f) ]
        | PackagesIcon ->
            [ (3f, 7f, 12f, 3f)
              (12f, 3f, 21f, 7f)
              (21f, 7f, 21f, 18f)
              (21f, 18f, 12f, 22f)
              (12f, 22f, 3f, 18f)
              (3f, 18f, 3f, 7f)
              (3f, 7f, 12f, 11f)
              (12f, 11f, 21f, 7f)
              (12f, 11f, 12f, 22f) ]
        | SettingsIcon ->
            [ (3f, 6f, 21f, 6f)
              (3f, 12f, 21f, 12f)
              (3f, 18f, 21f, 18f)
              (8f, 3f, 8f, 9f)
              (16f, 9f, 16f, 15f)
              (10f, 15f, 10f, 21f) ]
        | SendIcon ->
            [ (3f, 11f, 21f, 3f)
              (21f, 3f, 14f, 21f)
              (14f, 21f, 10f, 13f)
              (10f, 13f, 3f, 11f)
              (10f, 13f, 21f, 3f) ]
        | PauseIcon -> [ (8f, 4f, 8f, 20f); (16f, 4f, 16f, 20f) ]
        | TerminalIcon ->
            [ (3f, 4f, 21f, 4f)
              (21f, 4f, 21f, 20f)
              (21f, 20f, 3f, 20f)
              (3f, 20f, 3f, 4f)
              (7f, 9f, 10f, 12f)
              (10f, 12f, 7f, 15f)
              (12f, 15f, 17f, 15f) ]
        | _ -> []

    let private resourceName icon =
        let name =
            match icon with
            | FilesIcon -> "files"
            | SearchIcon -> "search"
            | ChangesIcon -> "changes"
            | PackagesIcon -> "packages"
            | SettingsIcon -> "settings"
            | AssistantIcon -> "assistant"
            | TaskIcon -> "tasks"
            | UndoIcon -> "undo"
            | RedoIcon -> "redo"
            | SaveIcon -> "save"
            | BuildIcon -> "build"
            | RunIcon -> "run"
            | StopIcon -> "stop"
            | TestIcon -> "test"
            | CodeIcon -> "code"
            | SplitIcon -> "split"
            | LayoutIcon -> "layout"
            | CommandIcon -> "command"
            | PlusIcon -> "plus"
            | FolderIcon -> "folder"
            | FileIcon -> "file"
            | ChevronRightIcon -> "chevron-right"
            | ChevronDownIcon -> "chevron-down"
            | PanelBottomIcon -> "panel-bottom"
            | TerminalIcon -> "terminal"
            | SunIcon -> "sun"
            | MoonIcon -> "moon"
            | RefreshIcon -> "refresh"
            | CloseIcon -> "close"
            | MoreIcon -> "more"
            | TrashIcon -> "trash"
            | ExternalIcon -> "external"
            | InfoIcon -> "info"
            | WarningIcon -> "warning"
            | ErrorIcon -> "error"
            | CheckIcon -> "check"
            | PinIcon -> "pin"
            | BranchIcon -> "branch"
            | EditIcon -> "edit"
            | SendIcon -> "send"
            | PauseIcon -> "pause"

        "Fenix.Controls.Icons." + name + ".png"

    let private loadName (resource: string) =
        use stream = Assembly.GetExecutingAssembly().GetManifestResourceStream resource

        if isNull stream then
            None
        else
            use buffer = new MemoryStream()
            stream.CopyTo buffer

            match Png.decode (buffer.ToArray()) with
            | Ok image -> Some(ImageHandle image)
            | Error _ -> None

    let private handles = Dictionary<struct (StudioIcon * int), ImageHandle>()

    let private handle (icon: StudioIcon) (bucket: int) =
        let key = struct (icon, bucket)

        lock handles (fun () ->
            match handles.TryGetValue key with
            | true, value -> Some value
            | _ ->
                let loadVariant () =
                    if bucket = 48 then
                        loadName (resourceName icon)
                    else
                        match loadName (resourceName icon + "." + string bucket) with
                        | Some value -> Some value
                        | None -> loadName (resourceName icon)

                match loadVariant () with
                | Some value ->
                    handles[key] <- value
                    Some value
                | None -> None)

    let private bucketFor (size: float32) =
        if size <= 16f then 16
        elif size <= 20f then 20
        elif size <= 24f then 24
        elif size <= 32f then 32
        else 48

    let private paintFallback (icon: StudioIcon) (color: Color) (canvas: ICanvas) (rect: Rect) =
        let scale = min rect.Width rect.Height / 24f

        let point x y =
            { X = rect.X + x * scale
              Y = rect.Y + y * scale }

        for x1, y1, x2, y2 in segments icon do
            canvas.DrawLine(point x1 y1, point x2 y2, { Width = 1.5f; Color = color })

    let private createWith icon (colorOf: Theme -> Color) props =
        let element =
            List.fold (fun element prop -> prop element) Element.Default ([ width 24f; height 24f; shrink 0f ] @ props)

        { element with
            RenderCallback =
                Some(fun canvas (element: Element) layout _ ->
                    let color = colorOf (element.Theme |> Option.defaultValue Theme.Default)
                    let size = min layout.Rect.Width layout.Rect.Height

                    match handle icon (bucketFor size) with
                    | Some image ->
                        let rect =
                            { X = layout.Rect.X + (layout.Rect.Width - size) / 2f
                              Y = layout.Rect.Y + (layout.Rect.Height - size) / 2f
                              Width = size
                              Height = size }

                        canvas.DrawImage(
                            image,
                            rect,
                            { ImageOptions.Default with
                                Fit = ImageFit.Contain
                                Tint = color }
                        )
                    | None -> paintFallback icon color canvas layout.Rect) }

    let create icon (color: Color) props = createWith icon (fun _ -> color) props

    let button icon (label: string) (color: Color) available action =
        { Fenix.Dsl.Leaves.button
              ""
              [ width 28f
                height 28f
                shrink 0f
                padding 0f
                variant ButtonVariant.Ghost
                enabled available
                tooltip label
                accessibleName label
                onClick action ] with
            Text = None
            Children =
                [ createWith
                      icon
                      (fun theme -> if available then color else theme.Text.Muted.Color)
                      [ width 16f; height 16f; shrink 0f ] ] }
