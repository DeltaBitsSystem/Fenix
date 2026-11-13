module Fenix.Designer.RuntimeTests

open System.IO
open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Designer

let private theme = Themes.dark

let private root children =
    { DesignerNode.createDefault "root" "Root" ElementKind.Box with
        Properties = Map.ofList [ ("Gap", "8"); ("Padding", "12") ]
        Children = children }

[<Tests>]
let runtimeTests =
    testList
        "DesignRuntime"
        [ testCase "direction row renders a horizontal stack"
          <| fun () ->
              let design =
                  { root
                        [ { DesignerNode.createDefault "first" "First" ElementKind.Text with
                              Properties = Map.ofList [ ("Text", "First") ] }
                          { DesignerNode.createDefault "second" "Second" ElementKind.Text with
                              Properties = Map.ofList [ ("Text", "Second") ] } ] with
                      Properties = Map.ofList [ ("Direction", "row") ] }

              let element = DesignRuntime.render theme design Map.empty ignore Map.empty
              Expect.equal element.Style.Direction Direction.Row "The document direction drives the layout"

          testCase "bindings replace text at runtime"
          <| fun () ->
              let design =
                  root
                      [ { DesignerNode.createDefault "count" "0" ElementKind.Text with
                            Properties = Map.ofList [ ("Text", "0"); ("Bind", "count") ] } ]

              let element =
                  DesignRuntime.render theme design (Map.ofList [ "count", "42" ]) ignore Map.empty

              Expect.equal element.Children.Head.Text (Some "42") "The bound value wins over the stored text"

          testCase "buttons dispatch their action id"
          <| fun () ->
              let design =
                  root
                      [ { DesignerNode.createDefault "increment" "+" ElementKind.Button with
                            Properties = Map.ofList [ ("Text", "+"); ("Action", "increment") ] } ]

              let mutable action = None

              let element =
                  DesignRuntime.render theme design Map.empty (fun id -> action <- Some id) Map.empty

              let button = element.Children.Head

              match button.OnClick with
              | Some handler -> handler ()
              | None -> failtest "The button has no action"

              Expect.equal action (Some "increment") "The action id is forwarded"

          testCase "named slots resolve application content"
          <| fun () ->
              let design =
                  root
                      [ { DesignerNode.createDefault "workspace" "Workspace" (ElementKind.Custom "slot:workspace") with
                            Properties = Map.ofList [ ("Grow", "1") ] } ]

              let slots = Map.ofList [ "workspace", Leaves.text "Application content" [] ]
              let element = DesignRuntime.render theme design Map.empty ignore slots
              let slot = element.Children.Head

              Expect.equal slot.Children.Head.Text (Some "Application content") "The slot receives the app element"

          testCase "theme tokens resolve in colors"
          <| fun () ->
              let design =
                  root
                      [ { DesignerNode.createDefault "label" "Label" ElementKind.Text with
                            Properties = Map.ofList [ ("Text", "Label"); ("Color", "$accent") ] } ]

              let element = DesignRuntime.render theme design Map.empty ignore Map.empty

              Expect.equal
                  element.Children.Head.TextStyle.Value.Color
                  theme.Accent.Primary
                  "The accent token follows the active theme"

          testCase "designer preview uses the same renderer as the application"
          <| fun () ->
              let design =
                  root
                      [ { DesignerNode.createDefault "label" "Label" ElementKind.Text with
                            Properties =
                                Map.ofList
                                    [ ("Text", "Label")
                                      ("FontSize", "17.5")
                                      ("Color", "#123456")
                                      ("BgColor", "$surfaceRaised")
                                      ("Radius", "9")
                                      ("Bold", "true") ] } ]

              let runtime = DesignRuntime.render theme design Map.empty ignore Map.empty

              let state =
                  { DesignerState.initial with
                      RootNode = design
                      Selection = SelectionState.empty }

              let preview = DesignerCanvas.renderDesignerNodeWith theme state ignore design
              let runtimeLabel = runtime.Children.Head
              let previewLabel = preview.Children.Head

              Expect.equal
                  previewLabel.TextStyle.Value.Size
                  runtimeLabel.TextStyle.Value.Size
                  "The preview and runtime share font size"

              Expect.equal previewLabel.TextStyle.Value.Bold true "The preview and runtime share weight"

              Expect.equal
                  previewLabel.TextStyle.Value.Color
                  runtimeLabel.TextStyle.Value.Color
                  "The preview and runtime share color"

              Expect.equal previewLabel.Background runtimeLabel.Background "The preview and runtime share fills"
              Expect.equal previewLabel.CornerRadius runtimeLabel.CornerRadius "The preview and runtime share radius"

          testCase "the sample counter design drives the runtime"
          <| fun () ->
              let path =
                  Path.GetFullPath(
                      Path.Combine(__SOURCE_DIRECTORY__, "../../samples/Sample.Counter/MainForm.fenix.json")
                  )

              let design =
                  match DesignerSerializer.load path with
                  | Ok root -> root
                  | Error message -> failtest message

              let mutable action = None

              let element =
                  DesignRuntime.render
                      theme
                      design
                      (Map.ofList [ "count", "7" ])
                      (fun id -> action <- Some id)
                      Map.empty

              let rec findText value (element: Element) =
                  if element.Text = Some value then
                      Some element
                  else
                      element.Children |> List.tryPick (findText value)

              Expect.isSome (findText "7" element) "The count binding is rendered"

              let rec findNode id (element: Element) =
                  if element.Key = Some id then
                      Some element
                  else
                      element.Children |> List.tryPick (findNode id)

              let increment =
                  findNode "increment" element
                  |> Option.defaultWith (fun () -> failtest "The increment button is missing")

              increment.OnClick.Value()
              Expect.equal action (Some "increment") "The design action is wired" ]
