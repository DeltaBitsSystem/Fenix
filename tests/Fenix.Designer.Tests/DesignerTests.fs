module Fenix.Designer.Tests

open System.Globalization
open Expecto
open Fenix.Dsl
open Fenix.Core
open Fenix.Designer

let private unwrap =
    function
    | Ok value -> value
    | Error message -> failtest message

let private root () = DesignerState.initial.RootNode

[<Tests>]
let designerTests =
    testList
        "Fenix.Designer"
        [ testCase "clipboard clones avoid existing IDs and group moves undo atomically"
          <| fun () ->
              let first = DesignerNode.createDefault "copy_1" "First" ElementKind.Button
              let second = DesignerNode.createDefault "second" "Second" ElementKind.Button

              let root =
                  { root () with
                      Children = [ first; second ] }

              let state =
                  { DesignerState.initial with
                      RootNode = root
                      NextId = 1
                      Selection =
                          { SelectionState.empty with
                              SelectedId = Some first.Id
                              MultiSelectedIds = [ first.Id; second.Id ] } }

              let json = DesignerEditing.copyJson state |> unwrap
              let operations, ids, _ = DesignerEditing.paste json state |> unwrap
              let pasted = DesignerDocument.transact operations root |> unwrap
              Expect.hasLength ids 2 "Both selected controls are copied"
              let allIds = DesignerNode.collectAllIds pasted
              Expect.equal (List.distinct allIds |> List.length) allIds.Length "Every clone gets a fresh ID"

              let move =
                  DesignerEditing.move [ first ] { ParentId = root.Id; Index = 2 } root |> unwrap

              let history =
                  DocumentHistory.create root |> unwrap |> DocumentHistory.transact move |> unwrap

              Expect.equal
                  ((DocumentHistory.current history).Children |> List.map (fun node -> node.Id))
                  [ second.Id; first.Id ]
                  "Move preserves insertion order"

              Expect.equal
                  (history |> DocumentHistory.undo |> DocumentHistory.current)
                  root
                  "One undo restores the whole gesture"
          testCase "resize clamps dimensions and snaps to the logical grid"
          <| fun () ->
              let rect =
                  { X = 10f
                    Y = 20f
                    Width = 100f
                    Height = 40f }

              let snapped =
                  DesignerSurface.resizeRect true 8f BottomRight { X = 13f; Y = 11f } rect

              Expect.equal snapped.Width 112f "Width snaps"
              Expect.equal snapped.Height 48f "Height snaps"

              let minimum =
                  DesignerSurface.resizeRect false 8f BottomRight { X = -500f; Y = -500f } rect

              Expect.equal (minimum.Width, minimum.Height) (16f, 16f) "Minimum usable size"
          testCase "extended selection toggles without selecting descendants twice"
          <| fun () ->
              let root = root ()

              let state =
                  { DesignerState.initial with
                      RootNode = root
                      Selection = SelectionState.empty }

              let selected = DesignerEditing.select root.Id true state
              Expect.hasLength (DesignerEditing.selected selected) 1 "Root is selected"

              Expect.isEmpty
                  (DesignerEditing.select root.Id true selected |> DesignerEditing.selected)
                  "Ctrl click toggles off"
          testCase "property defaults and supported metadata are valid"
          <| fun () ->
              for kind in
                  [ ElementKind.Box
                    ElementKind.Text
                    ElementKind.Button
                    ElementKind.Checkbox
                    ElementKind.RadioButton
                    ElementKind.Slider ] do
                  for key in DesignerProperties.keys do
                      if DesignerProperties.supports kind key then
                          Expect.isOk
                              (DesignerProperties.parse key (DesignerProperties.defaultValue key))
                              "Every offered property has a validated default"
          testCase "inspector boolean editor applies typed changes"
          <| fun () ->
              let node = DesignerNode.createDefault "check" "Check" ElementKind.Checkbox

              let state =
                  { DesignerState.initial with
                      RootNode = node
                      Selection =
                          { SelectionState.empty with
                              SelectedId = Some node.Id } }

              let mutable changed = None

              let inspector =
                  PropertyInspector.create state (fun operations -> changed <- Some operations) ignore []

              let rec find (element: Element) =
                  if element.Key = Some "property.check.Checked" then
                      Some element
                  else
                      element.Children |> List.tryPick find

              let checkbox = find inspector |> Option.get
              checkbox.OnClick.Value()

              Expect.equal
                  changed
                  (Some [ SetProperty("check", "Checked", "true") ])
                  "Boolean properties do not require typing true/false"
          testCase "inspector size modes switch between auto, fill and pixels"
          <| fun () ->
              let node = DesignerNode.createDefault "btn" "Btn" ElementKind.Button

              let state =
                  { DesignerState.initial with
                      RootNode = node
                      Selection =
                          { SelectionState.empty with
                              SelectedId = Some node.Id } }

              let mutable changed = []

              let inspector =
                  PropertyInspector.create state (fun operations -> changed <- operations) ignore []

              let rec find (element: Element) =
                  if element.Key = Some "property.btn.Width.mode" then
                      Some element
                  else
                      element.Children |> List.tryPick find

              let modes = find inspector |> Option.get
              let fill = modes.Children |> List.find (fun child -> child.Text = Some "Fill")
              fill.OnClick.Value()

              Expect.equal
                  changed
                  [ ClearProperty("btn", "Width"); SetProperty("btn", "WidthFill", "true") ]
                  "Fill replaces the fixed width"

              let filled = DesignerDocument.transact changed node |> unwrap
              Expect.isFalse (filled.Properties.ContainsKey "Width") "The fixed width is gone"
              Expect.equal (filled.Properties.TryFind "WidthFill") (Some "true") "The node fills"
          testCase "inspector shows only the properties that matter for the kind"
          <| fun () ->
              let button = DesignerNode.createDefault "btn" "Btn" ElementKind.Button
              let box = DesignerNode.createDefault "box" "Box" ElementKind.Box

              Expect.isFalse (PropertyInspector.relevant button "Direction") "Buttons do not lay out children"
              Expect.isTrue (PropertyInspector.relevant box "Direction") "Containers do"
              Expect.isFalse (PropertyInspector.relevant box "Placeholder") "Boxes have no placeholder"
              Expect.isFalse (PropertyInspector.relevant box "FontSize") "Boxes have no text"

              Expect.isTrue
                  (PropertyInspector.relevant
                      { box with
                          Properties = box.Properties.Add("FontSize", "12") }
                      "FontSize")
                  "A value already set stays visible"
          testCase "clearing a property restores its default and spreads over the selection"
          <| fun () ->
              let root = root ()

              let state =
                  { DesignerState.initial with
                      Selection =
                          { SelectionState.empty with
                              SelectedId = Some "btn_1"
                              MultiSelectedIds = [ "btn_1"; "label_1" ] } }

              let operations =
                  DesignerEditing.forSelection state [ ClearProperty("btn_1", "Text") ]

              Expect.equal
                  operations
                  [ ClearProperty("label_1", "Text"); ClearProperty("btn_1", "Text") ]
                  "Edits reach every selected node"

              let cleared = DesignerDocument.transact operations root |> unwrap
              let button = DesignerNode.findById "btn_1" cleared |> Option.get
              Expect.isFalse (button.Properties.ContainsKey "Text") "The key is removed"

              Expect.equal
                  (DesignerCommands.deserialize """[{"op":"clear","id":"btn_1","key":"Text"}]""")
                  (Ok [ ClearProperty("btn_1", "Text") ])
                  "Agents clear with the same operation"
          testCase "toolbox search filters actual insertion actions"
          <| fun () ->
              let toolbox = ToolboxPalette.createFiltered "Button" ignore []

              let rec buttons (element: Element) =
                  (if element.Kind = ElementKind.Button then
                       [ element ]
                   else
                       [])
                  @ (element.Children |> List.collect buttons)

              let items = buttons toolbox
              Expect.hasLength items 1 "Only the searched control remains"
              Expect.isSome items.Head.OnClick "The result is an actual insertion action"
          testCase "preview honors dimensions colors and font size"
          <| fun () ->
              let node =
                  { DesignerNode.createDefault "label" "Label" ElementKind.Text with
                      Properties =
                          Map.ofList
                              [ "Width", "123.5"
                                "Height", "24"
                                "FontSize", "17.5"
                                "Color", "#123456"
                                "BgColor", "#654321" ] }

              let state =
                  { DesignerState.initial with
                      RootNode = node
                      Selection = SelectionState.empty }

              let element = DesignerCanvas.renderDesignerNode state ignore node
              Expect.equal element.Style.Width (Some(Dim.Px 123.5f)) "The preview must honor stored width"
              Expect.equal element.Style.Height (Some(Dim.Px 24f)) "The preview must honor stored height"
              Expect.equal element.TextStyle.Value.Size 17.5f "The preview must honor the font size"
              Expect.equal element.TextStyle.Value.Color (Color.rgb 18uy 52uy 86uy) "The preview must honor text color"

              Expect.equal
                  element.Background.Value.Color
                  (Color.rgb 101uy 67uy 33uy)
                  "The preview must honor background color"

          testCase "JSON commands share transactional validation"
          <| fun () ->
              let json =
                  """[{"op":"insert","parentId":"root","index":0,"id":"input","name":"Entrada","kind":"TextInput"},{"op":"set","id":"input","key":"Text","value":"hello"},{"op":"rename","id":"input","name":"Renamed"},{"op":"move","id":"input","parentId":"root","index":2},{"op":"remove","id":"label_1"}]"""

              let operations = DesignerCommands.deserialize json |> unwrap
              let updated = DesignerDocument.transact operations (root ()) |> unwrap
              Expect.equal updated.Children.[1].Id "input" "Commands execute in the specified order"

              Expect.equal
                  updated.Children.[1].Properties.["Text"]
                  "hello"
                  "Insert and set share the same document semantics"

              for invalid in [ "null"; "{}"; "[{\"op\":\"unknown\"}]"; "[{\"op\":\"set\",\"id\":null}]" ] do
                  Expect.isError (DesignerCommands.deserialize invalid) "Malformed commands must return errors"

          testCase "versioned documents round trip the complete tree"
          <| fun () ->
              let original = root ()
              let json = DesignerSerializer.serialize original |> unwrap
              Expect.stringContains json "formatVersion" "The wire format must be versioned"

              Expect.equal
                  (DesignerSerializer.deserialize json |> unwrap)
                  original
                  "No properties or identities may be lost"

          testCase "invalid documents and unknown controls are rejected"
          <| fun () ->
              let json = DesignerSerializer.serialize (root ()) |> unwrap

              for invalid in
                  [ "null"
                    "{}"
                    "{broken"
                    json.Replace("\"formatVersion\": 1", "\"formatVersion\": 99")
                    json.Replace("\"Button\"", "\"FutureButton\"")
                    json.Replace("\"children\": [", "\"children\": null, \"unused\": [") ] do
                  Expect.isError (DesignerSerializer.deserialize invalid) "Invalid data must produce an explicit error"

          testCase "custom and text block kinds are preserved"
          <| fun () ->
              for kind in [ ElementKind.Custom "Widget"; ElementKind.TextBlock ] do
                  let node = DesignerNode.createDefault "custom" "Widget" kind
                  let original = { root () with Children = [ node ] }

                  let restored =
                      DesignerSerializer.serialize original
                      |> unwrap
                      |> DesignerSerializer.deserialize
                      |> unwrap

                  Expect.equal restored original "The serializer must not silently convert controls into containers"

          testCase "insert rejects duplicate IDs and leaf parents"
          <| fun () ->
              let original = root ()
              let child = DesignerNode.createDefault "new" "New" ElementKind.Text

              for operation in
                  [ InsertNode("btn_1", 0, child)
                    InsertNode("missing", 0, child)
                    InsertNode("root", -1, child)
                    InsertNode("root", 99, child)
                    InsertNode("root", 0, original.Children.Head) ] do
                  Expect.isError
                      (DesignerDocument.transact [ operation ] original)
                      "An invalid insertion must fail without mutating the input"

              let updated =
                  DesignerDocument.transact [ InsertNode("root", 1, child) ] original |> unwrap

              Expect.equal updated.Children.[1].Id "new" "Insertion order must be explicit"
              Expect.equal original.Children.Length 2 "The input remains immutable"

          testCase "move rejects roots cycles invalid destinations and indices"
          <| fun () ->
              let child =
                  { DesignerNode.createDefault "container" "Container" ElementKind.Box with
                      Children = [ DesignerNode.createDefault "nested" "Nested" ElementKind.Box ] }

              let original =
                  { root () with
                      Children = child :: (root ()).Children }

              for operation in
                  [ MoveNode("root", "container", 0)
                    MoveNode("container", "nested", 0)
                    MoveNode("container", "container", 0)
                    MoveNode("btn_1", "missing", 0)
                    MoveNode("btn_1", "root", 99) ] do
                  Expect.isError
                      (DesignerDocument.transact [ operation ] original)
                      "A rejected move must never lose the source"

              let moved =
                  DesignerDocument.transact [ MoveNode("btn_1", "container", 1) ] original
                  |> unwrap

              Expect.equal
                  (DesignerNode.findById "container" moved).Value.Children.[1].Id
                  "btn_1"
                  "Valid moves preserve the subtree"

              Expect.equal
                  (DesignerNode.collectAllIds moved |> List.sort)
                  (DesignerNode.collectAllIds original |> List.sort)
                  "A move preserves every identity"

          testCase "root removal and missing targets are explicit errors"
          <| fun () ->
              for operation in
                  [ RemoveNode "root"
                    RemoveNode "missing"
                    RenameNode("missing", "New")
                    RenameNode("btn_1", " ")
                    SetProperty("missing", "Text", "New") ] do
                  Expect.isError
                      (DesignerDocument.transact [ operation ] (root ()))
                      "Invalid targets must not be silent no-ops"

          testCase "properties reject malformed numbers booleans colors and unknown keys"
          <| fun () ->
              for key, value in
                  [ "Width", "NaN"
                    "Height", "Infinity"
                    "Width", "-1"
                    "Gap", "1,5"
                    "Value", "101"
                    "Checked", "yes"
                    "Color", "#oops"
                    "Text", null
                    "Typo", "10" ] do
                  Expect.isError (DesignerProperties.parse key value) "Properties must have valid typed values"

          testCase "transactions are all or nothing"
          <| fun () ->
              let history = DocumentHistory.create (root ()) |> unwrap

              let rejected =
                  DocumentHistory.transact
                      [ SetProperty("btn_1", "Text", "Changed"); MoveNode("btn_1", "missing", 0) ]
                      history

              Expect.isError rejected "A later failure rejects the whole transaction"
              Expect.equal (DocumentHistory.current history) (root ()) "The original history remains unchanged"
              Expect.isFalse (DocumentHistory.canUndo history) "Rejected edits must not create history entries"

          testCase "undo redo and branch edits preserve transaction boundaries"
          <| fun () ->
              let initial = DocumentHistory.create (root ()) |> unwrap

              let edited =
                  DocumentHistory.transact
                      [ SetProperty("btn_1", "Text", "Changed"); RenameNode("btn_1", "Renamed") ]
                      initial
                  |> unwrap

              let undone = DocumentHistory.undo edited
              Expect.equal (DocumentHistory.current undone) (root ()) "One undo reverses the complete transaction"

              Expect.equal
                  (DocumentHistory.redo undone |> DocumentHistory.current)
                  (DocumentHistory.current edited)
                  "Redo restores the complete transaction"

              let branched =
                  DocumentHistory.transact [ RenameNode("btn_1", "Other") ] undone |> unwrap

              Expect.isFalse (DocumentHistory.canRedo branched) "A new edit discards the redo branch"
              let unchanged = DocumentHistory.transact [] initial |> unwrap
              Expect.isFalse (DocumentHistory.canUndo unchanged) "No-op transactions do not occupy history"

          testCase "history retains at most one hundred transactions"
          <| fun () ->
              let initial = DocumentHistory.create (root ()) |> unwrap

              let edited =
                  [ 1..150 ]
                  |> List.fold
                      (fun history index ->
                          DocumentHistory.transact [ RenameNode("btn_1", string index) ] history |> unwrap)
                      initial

              let undone =
                  [ 1..100 ] |> List.fold (fun history _ -> DocumentHistory.undo history) edited

              Expect.isFalse (DocumentHistory.canUndo undone) "History must remain bounded"

          testCase "generation escapes strings and does not use display names as identifiers"
          <| fun () ->
              let node =
                  { DesignerNode.createDefault "id\"\\\n" "nombre con espacios" ElementKind.TextInput with
                      Properties = Map.ofList [ "Text", "\"\\\n\t"; "Placeholder", "\"quoted\"" ] }

              let code =
                  CodeGenerator.generateViewModule "TestForm" { root () with Children = [ node ] }
                  |> unwrap

              Expect.stringContains code "\\\"" "Quotes must be escaped"
              Expect.stringContains code "\\n" "Newlines must be escaped"
              Expect.isFalse (code.Contains("model.nombre con espacios")) "Names are not executable identifiers"
              Expect.isFalse (code.Contains("EntryPoint")) "Generated views must not own the user's application logic"

          testCase "generation is deterministic and culture invariant"
          <| fun () ->
              let previous = CultureInfo.CurrentCulture

              try
                  let original =
                      { root () with
                          Properties = Map.ofList [ "Gap", "1.5"; "Padding", "2.25" ] }

                  CultureInfo.CurrentCulture <- CultureInfo.GetCultureInfo "en-US"
                  let first = CodeGenerator.generateViewModule "TestForm" original |> unwrap
                  CultureInfo.CurrentCulture <- CultureInfo.GetCultureInfo "es-AR"

                  Expect.equal
                      (CodeGenerator.generateViewModule "TestForm" original |> unwrap)
                      first
                      "Wire values and code must not depend on the machine's locale"

                  Expect.stringContains first "1.5f" "F# numbers use invariant decimals"
              finally
                  CultureInfo.CurrentCulture <- previous

          testCase "unsupported export fails instead of dropping controls"
          <| fun () ->
              let unsupported =
                  { root () with
                      Children = [ DesignerNode.createDefault "grid" "Grid" ElementKind.DataGrid ] }

              Expect.isError
                  (CodeGenerator.generateViewModule "TestForm" unsupported)
                  "An export must never silently omit a control"

              Expect.isError
                  (CodeGenerator.generateViewModule "Injected\nCode" (root ()))
                  "Module names must be validated"

          CatalogTests.tests
          RuntimeTests.runtimeTests
          GeometryTests.tests
          DropTargetTests.tests
          HoverTests.tests
          DragTests.tests ]

[<EntryPoint>]
let main args =
    runTestsWithCLIArgs [] args designerTests
