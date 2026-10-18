namespace Fenix.IDE

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

type ErrorListState = {
    Errors: CompileError list
    Filter: ErrorSeverity option
    IsVisible: bool
}

module ErrorListState =
    let empty =
        { Errors = []
          Filter = None
          IsVisible = false }

module ErrorList =
    let create
        (theme: ExtendedTheme)
        (state: ErrorListState)
        (onErrorClick: CompileError -> unit)
        (onClear: unit -> unit)
        : Element =
        if not state.IsVisible then
            vstack [] []
        else
            let filteredErrors =
                match state.Filter with
                | None -> state.Errors
                | Some sev -> state.Errors |> List.filter (fun e -> e.Severity = sev)

            let errorCount =
                state.Errors |> List.filter (fun e -> e.Severity = SeverityError) |> List.length

            let warnCount =
                state.Errors |> List.filter (fun e -> e.Severity = SeverityWarning) |> List.length

            vstack
                [ gap 4f
                  grow 1f ]
                [
                  hstack
                    [ gap 8f
                      padding 4f
                      align Align.Center
                      background { Color = theme.Surface } ]
                    [
                      text
                          "Error List"
                          [
                            textStyle
                                { FontFamily = "Arial"
                                  Size = 12f
                                  Color = theme.Text.Primary.Color
                                  Bold = true
                                  Italic = false }
                          ]
                      text
                          (sprintf "%d errors, %d warnings" errorCount warnCount)
                          [
                            textStyle
                                { FontFamily = "Arial"
                                  Size = 11f
                                  Color = theme.Text.Secondary.Color
                                  Bold = false
                                  Italic = false }
                          ]
                      button "Clear" [ height 24f; onClick onClear ]
                    ]
                  vstack
                    [ gap 2f
                      overflow Overflow.Scroll
                      grow 1f ]
                    [
                      for err in filteredErrors |> List.truncate 100 do
                          let color =
                              match err.Severity with
                              | SeverityError -> theme.Danger
                              | SeverityWarning -> theme.Warning
                              | SeverityInfo -> theme.Text.Secondary.Color

                          let icon =
                              match err.Severity with
                              | SeverityError -> "X"
                              | SeverityWarning -> "!"
                              | SeverityInfo -> "i"

                          hstack
                            [ gap 6f
                              padding 2f
                              onClick (fun () -> onErrorClick err) ]
                            [
                              text
                                  icon
                                  [
                                    textStyle
                                        { FontFamily = "Arial"
                                          Size = 11f
                                          Color = color
                                          Bold = true
                                          Italic = false }
                                    width 16f
                                  ]
                              text
                                  err.Message
                                  [
                                    textStyle
                                        { FontFamily = "Consolas"
                                          Size = 11f
                                          Color = theme.Text.Primary.Color
                                          Bold = false
                                          Italic = false }
                                    grow 1f
                                  ]
                            ]
                    ]
                ]
