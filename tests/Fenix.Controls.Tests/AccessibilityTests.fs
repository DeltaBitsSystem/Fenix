module Fenix.Controls.Tests.AccessibilityTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Elmish

let private theme = ExtendedTheme.Default

let private measure (text: string) (style: TextStyle) : TextMetrics =
    { Width = float32 text.Length * style.Size * 0.6f
      Height = style.Size
      Baseline = style.Size * 0.8f }

let private resolve element =
    ControlState.resolve (ControlStateStore()) element

let private semanticsOf element =
    let resolved = resolve element

    let layout =
        ToLayout.toLayoutNode measure resolved
        |> LayoutCompute.compute { Width = 800f; Height = 600f }

    SemanticTree.build resolved layout

let private describe (node: SemanticNode) =
    let flags =
        [ node.Checked
          |> Option.map (fun value -> if value then "checked" else "unchecked")
          node.Selected
          |> Option.bind (fun value -> if value then Some "selected" else None)
          node.Expanded
          |> Option.map (fun value -> if value then "expanded" else "collapsed")
          (if node.Disabled then Some "disabled" else None)
          (if node.Required then Some "required" else None)
          (if node.Invalid then Some "invalid" else None)
          (if node.Focusable then Some "focusable" else None)
          node.Level |> Option.map (sprintf "level=%d")
          node.Range
          |> Option.map (fun range -> sprintf "range=%g..%g@%g" range.Minimum range.Maximum range.Current) ]
        |> List.choose id

    let name = node.Name |> Option.map (sprintf " \"%s\"") |> Option.defaultValue ""

    let value =
        node.Value |> Option.map (sprintf " value=\"%s\"") |> Option.defaultValue ""

    let suffix =
        if flags.IsEmpty then
            ""
        else
            " [" + String.concat ", " flags + "]"

    SemanticTree.roleName node.Role + name + value + suffix

let private outline (node: SemanticNode) =
    let rec lines depth (current: SemanticNode) =
        (String.replicate depth "  " + describe current)
        :: (current.Children |> List.collect (lines (depth + 1)))

    lines 0 node

let private toolBarItem id label isChecked =
    { Id = id
      Label = Some label
      Tooltip = label
      IsEnabled = true
      IsChecked = isChecked
      GroupId = None }

let private grid () =
    DataGrid.create
        theme
        [ { Header = "Name"
            Width = 120f
            accessor = fun row -> string row }
          { Header = "Size"
            Width = 80f
            accessor = fun row -> string (String.length (string row)) } ]
        [ box "alpha"; box "be" ]
        []

let private stockControls: (string * Element) list =
    [ "button", button "Save" [ onClick ignore ]
      "textbox", TextInput.create theme "hello" "Name" [] ignore
      "checkbox", Checkbox.create theme true "Agree" [] ignore
      "radio", RadioButton.create theme false "Option" [] ignore
      "slider", Slider.create theme 3f 0f 10f [] ignore
      "combobox", ComboBox.create theme [ "a"; "b" ] 1 [] ignore
      "tabs", TabControl.create theme [ "One", text "1" []; "Two", text "2" [] ] 0 [] ignore
      "list", ListView.create theme [ "x"; "y" ] 0 [] ignore
      "tree",
      TreeView.create
          theme
          [ { Label = "root"
              Children = [ { Label = "leaf"; Children = [] } ] } ]
          (Set.ofList [ "root" ])
          []
          ignore
      "grid", grid ()
      "menu item", Menu.menuItem theme "File" [] ignore
      "toolbar",
      ToolBar.create theme [ toolBarItem "save" "Save" None; toolBarItem "bold" "Bold" (Some true) ] [] ignore
      "document tabs",
      DocumentTabs.create
          theme
          [ { Id = "a"
              Title = "A.fs"
              IsDirty = true
              IsCloseable = true } ]
          "a"
          []
          ignore
          ignore
          ignore ]

let private stock name =
    stockControls |> List.find (fun (id, _) -> id = name) |> snd

let private form () =
    vstack
        [ key "form" ]
        [ text "Sign in" []
          TextInput.create theme "" "Email" [ required true; accessibleDescription "Work address" ] ignore
          TextInput.create theme "secret" "Password" [ masked true; invalid true ] ignore
          Checkbox.create theme true "Remember me" [] ignore
          Slider.create theme 3f 0f 10f [ key "volume"; accessibleName "Volume" ] ignore
          button "Submit" [ onClick ignore; enabled false ]
          vstack [] [ text "" [] ] ]

let tests =
    testList
        "Accessibility"
        [ test "composed form produces the screen reader view" {
              Expect.equal
                  (outline (semanticsOf (form ())))
                  [ "window"
                    "  label \"Sign in\""
                    "  textbox \"Email\" value=\"\" [required, focusable]"
                    "  textbox \"Password\" [invalid, focusable]"
                    "  checkbox \"Remember me\" [checked, focusable]"
                    "  slider \"Volume\" value=\"3\" [focusable, range=0..10@3]"
                    "  button \"Submit\" [disabled]" ]
                  "Roles, names, values and states"
          }

          test "stock controls expose roles, items and state" {
              let view name = outline (semanticsOf (stock name))

              Expect.equal
                  (view "tabs")
                  [ "window"
                    "  tablist [focusable]"
                    "    tab \"One\" [selected]"
                    "    tab \"Two\""
                    "    label \"1\"" ]
                  "tabs"

              Expect.equal
                  (view "tree")
                  [ "window"
                    "  tree [focusable]"
                    "    treeitem \"root\" [expanded, level=0]"
                    "    treeitem \"leaf\" [level=1]" ]
                  "tree"

              Expect.equal
                  (view "grid")
                  [ "window"
                    "  grid [focusable]"
                    "    columnheader \"Name\""
                    "    columnheader \"Size\""
                    "    row \"alpha\""
                    "      cell \"alpha\""
                    "      cell \"5\""
                    "    row \"be\""
                    "      cell \"be\""
                    "      cell \"2\"" ]
                  "grid"

              Expect.equal
                  (view "combobox")
                  [ "window"
                    "  combobox value=\"b\" [collapsed, focusable]"
                    "    listitem \"a\""
                    "    listitem \"b\" [selected]" ]
                  "combobox"

              Expect.equal
                  (view "toolbar")
                  [ "window"
                    "  toolbar"
                    "    button \"Save\" [focusable]"
                    "    button \"Bold\" [checked, focusable]" ]
                  "toolbar"
          }

          test "node ids reuse resolved control keys and paths" {
              let ids =
                  SemanticTree.flatten (semanticsOf (form ())) |> List.map (fun node -> node.Id)

              Expect.contains ids "volume" "Explicit key"
              Expect.contains ids "cb.Remember me" "Control key"
              Expect.contains ids "n.0" "Path fallback for unkeyed nodes"
              Expect.equal ids (List.distinct ids) "Ids are unique"
          }

          test "semantic JSON is deterministic" {
              let first = SemanticTree.toJson (semanticsOf (form ()))
              let second = SemanticTree.toJson (semanticsOf (form ()))
              Expect.equal first second "Same tree, same bytes"
              Expect.stringContains first "\"role\": \"checkbox\"" "Role names are stable"
              Expect.stringContains first "\"required\": true" "Flags are serialized"
          }

          test "every stock control is reachable by keyboard" {
              for name, control in stockControls do
                  let tree = resolve (vstack [] [ control ])
                  Expect.isEmpty (KeyboardAudit.audit tree) (sprintf "%s must be reachable by Tab" name)

                  Expect.isNonEmpty
                      (KeyboardNavigation.collectFocusable tree)
                      (sprintf "%s must expose a focus target" name)
          } ]
