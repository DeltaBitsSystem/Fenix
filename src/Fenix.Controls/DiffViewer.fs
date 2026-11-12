namespace Fenix.Controls

open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

module DiffViewer =
    let lineColor (theme: ExtendedTheme) (line: string) =
        if line.StartsWith("+++") || line.StartsWith("---") then
            theme.Diff.Header
        elif line.StartsWith("+") then
            theme.Diff.Addition
        elif line.StartsWith("-") then
            theme.Diff.Deletion
        elif line.StartsWith("@@") then
            theme.Diff.Hunk
        else
            theme.Diff.Context

    let create theme lines props =
        ScrollContainer.create
            theme
            ([ key "diff.viewer"
               direction Direction.Column
               grow 1f
               overflow Overflow.Scroll
               padding 8f
               gap 2f ]
             @ props)
            [ for line in lines do
                  text
                      line
                      [ shrink 0f
                        textStyle
                            { FontFamily = "JetBrains Mono"
                              Size = 12f
                              Bold = false
                              Italic = false
                              Color = lineColor theme line } ] ]
