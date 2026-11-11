namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls.Editor

type SearchState =
    { Query: string
      Replacement: string
      IsRegex: bool
      CaseSensitive: bool
      Matches: Position list
      CurrentMatchIndex: int
      IsOpen: bool }

type SearchPanelLabels =
    { SearchPlaceholder: string
      ReplacementLabel: string
      ReplacementPlaceholder: string
      Previous: string
      Next: string
      Replace: string
      ReplaceAll: string
      Close: string }

module SearchPanelLabels =
    let defaultLabels =
        { SearchPlaceholder = "Search..."
          ReplacementLabel = "Replace:"
          ReplacementPlaceholder = "Replace..."
          Previous = "<"
          Next = ">"
          Replace = "Replace"
          ReplaceAll = "All"
          Close = "X" }

module SearchState =
    let empty =
        { Query = ""
          Replacement = ""
          IsRegex = false
          CaseSensitive = false
          Matches = []
          CurrentMatchIndex = 0
          IsOpen = false }

module SearchPanel =
    let createWithLabels
        (theme: ExtendedTheme)
        (labels: SearchPanelLabels)
        (state: SearchState)
        (props: Prop list)
        (onSearch: string -> unit)
        (onReplacementChanged: string -> unit)
        (onReplace: string -> string -> unit)
        (onReplaceAll: string -> string -> unit)
        (onNavigate: int -> unit)
        (onClose: unit -> unit)
        : Element =
        if not state.IsOpen then
            vstack [] []
        else
            vstack
                ([ gap 4f
                   padding 8f
                   background { Color = theme.Surface }
                   border
                       { Width = 1f
                         Color = theme.Border.Default } ]
                 @ props)
                [ hstack
                      [ gap 8f; align Align.Center ]
                      [ TextInput.create
                            theme
                            state.Query
                            labels.SearchPlaceholder
                            [ key "search.query"; width 200f; height 28f ]
                            onSearch
                        text
                            (sprintf
                                "%d/%d"
                                (if state.Matches.IsEmpty then
                                     0
                                 else
                                     state.CurrentMatchIndex + 1)
                                (state.Matches.Length))
                            [ textStyle
                                  { FontFamily = "Arial"
                                    Size = 12f
                                    Color = theme.Text.Secondary.Color
                                    Bold = false
                                    Italic = false } ]
                        button labels.Previous [ height 28f; width 28f; onClick (fun () -> onNavigate -1) ]
                        button labels.Next [ height 28f; width 28f; onClick (fun () -> onNavigate 1) ]
                        text
                            labels.ReplacementLabel
                            [ textStyle
                                  { FontFamily = "Arial"
                                    Size = 12f
                                    Color = theme.Text.Secondary.Color
                                    Bold = false
                                    Italic = false } ]
                        TextInput.create
                            theme
                            state.Replacement
                            labels.ReplacementPlaceholder
                            [ key "search.replacement"; width 200f; height 28f ]
                            onReplacementChanged
                        button
                            labels.Replace
                            [ height 28f; onClick (fun () -> onReplace state.Query state.Replacement) ]
                        button
                            labels.ReplaceAll
                            [ height 28f; onClick (fun () -> onReplaceAll state.Query state.Replacement) ]
                        button labels.Close [ height 28f; width 28f; onClick onClose ] ] ]

    let create
        (theme: ExtendedTheme)
        (state: SearchState)
        (props: Prop list)
        (onSearch: string -> unit)
        (onReplacementChanged: string -> unit)
        (onReplace: string -> string -> unit)
        (onReplaceAll: string -> string -> unit)
        (onNavigate: int -> unit)
        (onClose: unit -> unit)
        : Element =
        createWithLabels
            theme
            SearchPanelLabels.defaultLabels
            state
            props
            onSearch
            onReplacementChanged
            onReplace
            onReplaceAll
            onNavigate
            onClose
