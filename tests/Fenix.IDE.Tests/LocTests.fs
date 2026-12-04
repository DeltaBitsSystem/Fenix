module Fenix.IDE.Tests.LocTests

open System.IO
open System.Text.RegularExpressions
open Expecto
open Fenix.Dsl
open Fenix.IDE

let private sourceRoot = Path.Combine(__SOURCE_DIRECTORY__, "..", "..", "src")

let private literals pattern (files: string list) =
    files
    |> List.collect (fun file ->
        Regex.Matches(File.ReadAllText(Path.Combine(sourceRoot, file)), pattern)
        |> Seq.map (fun found -> found.Groups.[1].Value)
        |> List.ofSeq)
    |> List.distinct

let private studioFiles =
    [ "Fenix.IDE/Model.fs"
      "Fenix.IDE/Update.fs"
      "Fenix.IDE/View.fs"
      "Fenix.IDE/TaskPanel.fs" ]

let private formatSpecifiers (text: string) =
    Regex.Matches(text, "%[a-zA-Z0-9.]+")
    |> Seq.map (fun found -> found.Value)
    |> List.ofSeq

let rec private containsText (text: string) (element: Element) =
    element.Text = Some text || element.Children |> List.exists (containsText text)

let tests =
    testList
        "Localization"
        [ test "every Studio text has an English translation with the same format" {
              let sources = literals "Loc\\.(?:t|fmt) \"((?:[^\"\\\\]|\\\\.)*)\"" studioFiles

              Expect.isGreaterThan sources.Length 200 "The scan finds the Studio texts"

              for source in sources do
                  Expect.isTrue (Loc.has English source) (sprintf "Missing English text: %s" source)

                  Expect.equal
                      (formatSpecifiers (Loc.textIn English source))
                      (formatSpecifiers source)
                      (sprintf "Format specifiers differ: %s" source)
          }

          test "every toolbox text has a Spanish translation" {
              let sources =
                  literals "translate \"((?:[^\"\\\\]|\\\\.)*)\"" [ "Fenix.Designer/ToolboxPalette.fs" ]

              Expect.isGreaterThan sources.Length 10 "The scan finds the toolbox texts"

              for source in sources do
                  Expect.isTrue (Loc.has Spanish source) (sprintf "Missing Spanish text: %s" source)
          }

          test "every inspector text has a Spanish translation" {
              let used = System.Collections.Generic.HashSet<string>()

              let record (source: string) =
                  used.Add source |> ignore
                  source

              for control in Fenix.Designer.DesignCatalog.controls do
                  let node =
                      { Fenix.Designer.DesignerNode.createDefault "node" "Node" control.Kind with
                          Properties =
                              control.Properties
                              |> List.map (fun key -> key, Fenix.Designer.DesignCatalog.defaultValue key)
                              |> Map.ofList }

                  let state =
                      { Fenix.Designer.DesignerState.initial with
                          RootNode =
                              { Fenix.Designer.DesignerState.initial.RootNode with
                                  Children = [ node ] }
                          Selection =
                              { Fenix.Designer.SelectionState.empty with
                                  SelectedId = Some "node"
                                  MultiSelectedIds = [ "node"; "root" ] } }

                  Fenix.Designer.PropertyInspector.createWith ExtendedTheme.Default record state ignore ignore []
                  |> ignore

              Fenix.Designer.PropertyInspector.createWith
                  ExtendedTheme.Default
                  record
                  { Fenix.Designer.DesignerState.initial with
                      Selection = Fenix.Designer.SelectionState.empty }
                  ignore
                  ignore
                  []
              |> ignore

              Expect.isGreaterThan used.Count 40 "The inspector asks for its texts"

              for source in used do
                  Expect.isTrue (Loc.has Spanish source) (sprintf "Missing Spanish text: %s" source)
          }

          test "the language setting switches the rendered Studio" {
              let state, _ = Ide.init ()
              let english, _ = Ide.update (SetLanguage English) state

              try
                  Expect.isTrue (containsText "Archivo" (IdeView.view state ignore)) "Spanish menu"
                  Expect.isTrue (containsText "File" (IdeView.view english ignore)) "English menu"
                  Expect.isTrue (containsText "Run" (IdeView.view english ignore)) "English toolbar"
              finally
                  Loc.set Spanish
          }

          test "the language survives a saved layout" {
              let layout =
                  { StudioLayout.defaults with
                      Language = "en" }

              Expect.equal (Loc.ofCode layout.Language) English "English code"
              Expect.equal (Loc.ofCode "xx") Spanish "Unknown codes fall back to Spanish"
          } ]
