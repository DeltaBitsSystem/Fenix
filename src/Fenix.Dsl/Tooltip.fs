namespace Fenix.Dsl

open System
open Fenix.Core
open Fenix.Render

module Tooltip =
    let delay = TimeSpan.FromMilliseconds 450.0

    let offset = 18f

    type State =
        { Text: string option
          Anchor: Point
          Since: TimeSpan
          Dismissed: bool }

    let initial =
        { Text = None
          Anchor = { X = 0f; Y = 0f }
          Since = TimeSpan.Zero
          Dismissed = false }

    let textOf (chain: Element list) =
        chain
        |> List.tryPick (fun element ->
            let text =
                ElementExtra.tryGet<string> ElementKeys.Tooltip element
                |> Option.filter (String.IsNullOrWhiteSpace >> not)

            let chord =
                ElementExtra.tryGet<KeyChord> ElementKeys.Shortcut element
                |> Option.map KeyChord.text

            match text, chord with
            | Some text, Some chord -> Some $"{text} ({chord})"
            | text, chord -> Option.orElse chord text)

    let visible now state =
        state.Text.IsSome && not state.Dismissed && now - state.Since >= delay

    let hover now point text state =
        match text with
        | None -> initial
        | Some _ when text = state.Text ->
            if visible now state || state.Dismissed then
                state
            else
                { state with Anchor = point }
        | Some _ ->
            { Text = text
              Anchor = point
              Since = now
              Dismissed = false }

    let dismiss state = { state with Dismissed = true }

    let paint (theme: Theme) (canvas: ICanvas) (viewport: Size) state =
        match state.Text with
        | None -> ()
        | Some text ->
            let style =
                { toTextStyle theme.Text.Secondary with
                    Size = 12f
                    Color = theme.Tooltip.Normal.Foreground }

            let metrics = canvas.MeasureText(text, style)
            let padX, padY = 8f, 5f
            let width = metrics.Width + padX * 2f
            let height = metrics.Height + padY * 2f

            let x = max 4f (min (state.Anchor.X) (viewport.Width - width - 4f))

            let y =
                if state.Anchor.Y + offset + height <= viewport.Height - 4f then
                    state.Anchor.Y + offset
                else
                    max 4f (state.Anchor.Y - offset - height)

            let rect =
                { X = x
                  Y = y
                  Width = width
                  Height = height }

            canvas.DrawRoundedRect(
                rect,
                theme.Tooltip.Radius,
                Some { Color = theme.Tooltip.Normal.Background },
                Some
                    { Color = theme.Border.Default
                      Width = theme.BorderWidth }
            )

            canvas.DrawText(
                text,
                { X = x + padX
                  Y = y + padY + metrics.Baseline },
                style
            )
