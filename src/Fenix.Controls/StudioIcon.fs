namespace Fenix.Controls

open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props

type StudioIcon =
    | FilesIcon
    | SearchIcon
    | ChangesIcon
    | PackagesIcon
    | SettingsIcon
    | AssistantIcon
    | TaskIcon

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

    let create icon color props =
        let element =
            List.fold (fun element prop -> prop element) Element.Default ([ width 24f; height 24f; shrink 0f ] @ props)

        { element with
            RenderCallback =
                Some(fun canvas _ layout _ ->
                    let scale = min layout.Rect.Width layout.Rect.Height / 24f

                    let point x y =
                        { X = layout.Rect.X + x * scale
                          Y = layout.Rect.Y + y * scale }

                    for x1, y1, x2, y2 in segments icon do
                        canvas.DrawLine(point x1 y1, point x2 y2, { Width = 1.5f; Color = color })) }
