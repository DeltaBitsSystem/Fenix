module Fenix.Controls.Tests.SearchPanelTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let theme = ExtendedTheme.Default

let private openState = { SearchState.empty with IsOpen = true }

let private noop2 (_: string) (_: string) = ()

let rec private flatten (element: Element) =
    seq {
        yield element

        for child in element.Children do
            yield! flatten child
    }

let tests =
    testList
        "SearchPanel"
        [ test "SearchPanel.create returns empty element when closed" {
              let elem =
                  SearchPanel.create theme SearchState.empty [] ignore ignore noop2 noop2 ignore ignore

              Expect.hasLength elem.Children 0 "Closed panel should have no children"
          }

          test "SearchPanel.create returns populated element when open" {
              let elem =
                  SearchPanel.create theme openState [] ignore ignore noop2 noop2 ignore ignore

              Expect.isFalse (List.isEmpty elem.Children) "Open panel should have children"
          }

          test "SearchPanel.create open panel contains input and navigation controls" {
              let elem =
                  SearchPanel.create theme openState [] ignore ignore noop2 noop2 ignore ignore

              Expect.isTrue (elem.Children.Length >= 1) "Open panel should contain a control row"
          }

          test "SearchPanel.create uses English default labels" {
              let elem =
                  SearchPanel.create theme openState [] ignore ignore noop2 noop2 ignore ignore

              let elements = flatten elem |> List.ofSeq

              Expect.isTrue
                  (elements
                   |> List.exists (fun element -> element.Extra.TryFind ElementKeys.Placeholder = Some(box "Search...")))
                  "Default search placeholder should be English"

              Expect.isTrue
                  (elements |> List.exists (fun element -> element.Text = Some "Replace:"))
                  "Default replacement label should be English"
          }

          test "SearchPanel.createWithLabels uses the supplied labels" {
              let labels =
                  { SearchPanelLabels.defaultLabels with
                      SearchPlaceholder = "Find"
                      ReplacementLabel = "Swap with"
                      ReplacementPlaceholder = "Replacement"
                      Replace = "Swap"
                      ReplaceAll = "Swap all"
                      Close = "Dismiss" }

              let elem =
                  SearchPanel.createWithLabels theme labels openState [] ignore ignore noop2 noop2 ignore ignore

              let elements = flatten elem |> List.ofSeq

              Expect.isTrue
                  (elements
                   |> List.exists (fun element -> element.Extra.TryFind ElementKeys.Placeholder = Some(box "Find")))
                  "Custom search placeholder should reach the input"

              Expect.isTrue
                  (elements |> List.exists (fun element -> element.Text = Some "Swap with"))
                  "Custom replacement label should paint"

              Expect.isTrue
                  (elements |> List.exists (fun element -> element.Text = Some "Swap all"))
                  "Custom replace-all label should paint"
          }

          test "SearchPanel.create does not throw with all handlers" {
              let elem =
                  SearchPanel.create theme openState [] (fun _ -> ()) (fun _ -> ()) noop2 noop2 (fun _ -> ()) (fun () ->
                      ())

              Expect.isTrue (List.isEmpty elem.Children |> not) "Open panel should render with all handlers wired"
          } ]
