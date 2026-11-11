namespace Fenix.Dsl

open Fenix.Core

type ContrastFinding =
    { Id: string
      Text: string
      Foreground: Color
      Background: Color
      Ratio: float
      Required: float
      Passed: bool }

module ContrastAudit =
    let private finding id text (style: TextStyle) background =
        let foreground = Contrast.composite style.Color background
        let ratio = Contrast.ratio foreground background
        let required = Contrast.requiredRatio style.Size style.Bold

        { Id = id
          Text = text
          Foreground = foreground
          Background = background
          Ratio = ratio
          Required = required
          Passed = ratio >= required }

    let private foregroundStyle (element: Element) =
        match element.Kind, element.TextStyle, element.Theme with
        | _, Some style, _ -> Some style
        | Text, None, Some theme -> Some(toTextStyle theme.Text.Primary)
        | _ -> None

    let audit (canvasBackground: Color) (root: Element) : ContrastFinding list =
        let rec walk (path: int list) (background: Color) (element: Element) : ContrastFinding list =
            if element.Semantics.Hidden then
                []
            else
                let background =
                    match element.Background with
                    | Some fill -> Contrast.composite fill.Color background
                    | None -> background

                let id =
                    match element.Key with
                    | Some key -> key
                    | None -> "n." + String.concat "." (List.map string path)

                let own =
                    if not (SemanticTree.isEnabled element) || element.Semantics.Disabled then
                        []
                    else
                        match element.Kind with
                        | Text
                        | Button ->
                            match element.Text, foregroundStyle element with
                            | Some text, Some style when not (System.String.IsNullOrWhiteSpace text) ->
                                [ finding id text style background ]
                            | _ -> []
                        | TextBlock ->
                            match element.TextBlockData with
                            | Some data ->
                                data.Runs
                                |> Array.toList
                                |> List.mapi (fun index run ->
                                    finding (sprintf "%s/run.%d" id index) run.Text run.Style background)
                                |> List.filter (fun result -> not (System.String.IsNullOrWhiteSpace result.Text))
                            | None -> []
                        | _ -> []

                own
                @ (element.Children
                   |> List.mapi (fun index child -> walk (path @ [ index ]) background child)
                   |> List.concat)

        walk [] canvasBackground root

    let failures (findings: ContrastFinding list) =
        findings |> List.filter (fun result -> not result.Passed)
