namespace Fenix.Dsl

open System.IO
open System.Text
open System.Text.Json
open Fenix.Core
open Fenix.Layout

type SemanticNode =
    { Id: string
      Role: Role
      Name: string option
      Description: string option
      Value: string option
      Bounds: Rect
      Checked: bool option
      Selected: bool option
      Expanded: bool option
      Disabled: bool
      Required: bool
      Invalid: bool
      Focusable: bool
      Level: int option
      Range: SemanticRange option
      Children: SemanticNode list }

module SemanticTree =
    let private enabledKey = "controls.isEnabled"

    let isEnabled (element: Element) =
        match element.Extra.TryFind enabledKey with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private nonBlank (value: string option) =
        value |> Option.filter (fun text -> not (System.String.IsNullOrWhiteSpace text))

    let private inferredRole (element: Element) : Role option =
        let semantics = element.Semantics

        match semantics.Role with
        | Some role -> Some role
        | None ->
            match element.Kind with
            | Box ->
                if semantics.Name.IsSome || semantics.Description.IsSome then
                    Some Role.Group
                else
                    None
            | Text
            | TextBlock -> Some Role.Label
            | Button -> Some Role.Button
            | TextInput -> Some Role.TextBox
            | Image -> if semantics.Name.IsSome then Some Role.Image else None
            | Checkbox -> Some Role.CheckBox
            | RadioButton -> Some Role.RadioButton
            | Slider -> Some Role.Slider
            | ComboBox -> Some Role.ComboBox
            | ScrollContainer -> Some Role.ScrollArea
            | TabControl -> Some Role.TabList
            | MenuItem -> Some Role.MenuItem
            | MenuBar -> Some Role.MenuBar
            | TreeView -> Some Role.Tree
            | ListView -> Some Role.List
            | DataGrid -> Some Role.Grid
            | Dialog -> Some Role.Dialog
            | Custom name -> Some(Role.Custom name)

    let roleOf (element: Element) : Role option =
        match inferredRole element with
        | Some Role.Presentation -> None
        | other -> other

    let private textBlockContent (element: Element) =
        element.TextBlockData
        |> Option.map (fun data -> data.Runs |> Array.map (fun run -> run.Text) |> String.concat "")

    let private nameOf (element: Element) =
        match nonBlank element.Semantics.Name with
        | Some name -> Some name
        | None ->
            match element.Kind with
            | Text
            | Button
            | Checkbox
            | RadioButton
            | MenuItem -> nonBlank element.Text
            | TextBlock -> nonBlank (textBlockContent element)
            | _ -> None

    let isFocusable (element: Element) =
        element.OnFocus.IsSome && isEnabled element && not element.Semantics.Disabled

    let private itemRole parent =
        match parent with
        | Role.Tree -> Role.TreeItem
        | Role.TabList -> Role.Tab
        | Role.Grid -> Role.Row
        | _ -> Role.ListItem

    let private emptyNode id role bounds =
        { Id = id
          Role = role
          Name = None
          Description = None
          Value = None
          Bounds = bounds
          Checked = None
          Selected = None
          Expanded = None
          Disabled = false
          Required = false
          Invalid = false
          Focusable = false
          Level = None
          Range = None
          Children = [] }

    let private itemNodes parentId parentRole (disabled: bool) (bounds: Rect) (semantics: Semantics) =
        let role = itemRole parentRole

        let headers =
            semantics.Headers
            |> List.mapi (fun index header ->
                { emptyNode (sprintf "%s/header.%d" parentId index) Role.ColumnHeader bounds with
                    Name = Some header })

        let items =
            semantics.Items
            |> List.mapi (fun index item ->
                let id = sprintf "%s/item.%d" parentId index

                let cells =
                    item.Cells
                    |> List.mapi (fun column cell ->
                        { emptyNode (sprintf "%s/cell.%d" id column) Role.Cell bounds with
                            Name = Some cell })

                { emptyNode id role bounds with
                    Name = Some item.Label
                    Selected = Some item.Selected
                    Expanded = item.Expanded
                    Disabled = disabled
                    Level = if parentRole = Role.Tree then Some item.Level else None
                    Children = cells })

        headers @ items

    let rec private visit (path: int list) (element: Element) (result: LayoutResult) : SemanticNode list =
        let semantics = element.Semantics

        if semantics.Hidden then
            []
        else
            let children =
                if element.Children.Length = result.Children.Length then
                    List.zip element.Children (List.ofArray result.Children)
                    |> List.mapi (fun index (child, childResult) -> visit (path @ [ index ]) child childResult)
                    |> List.concat
                else
                    []

            match roleOf element with
            | None -> children
            | Some Role.Label when (nameOf element).IsNone -> children
            | Some role ->
                let id =
                    match element.Key with
                    | Some key -> key
                    | None -> "n." + String.concat "." (List.map string path)

                let disabled = semantics.Disabled || not (isEnabled element)

                [ { Id = id
                    Role = role
                    Name = nameOf element
                    Description = nonBlank semantics.Description
                    Value = semantics.Value
                    Bounds = result.Rect
                    Checked = semantics.Checked
                    Selected = semantics.Selected
                    Expanded = semantics.Expanded
                    Disabled = disabled
                    Required = semantics.Required
                    Invalid = semantics.Invalid
                    Focusable = isFocusable element
                    Level = None
                    Range = semantics.Range
                    Children = itemNodes id role disabled result.Rect semantics @ children } ]

    let build (root: Element) (layout: LayoutResult) : SemanticNode =
        { emptyNode "root" Role.Window layout.Rect with
            Name = nonBlank root.Semantics.Name
            Description = nonBlank root.Semantics.Description
            Children = visit [] root layout }

    let rec flatten (node: SemanticNode) : SemanticNode list =
        node :: (node.Children |> List.collect flatten)

    let roleName role =
        match role with
        | Role.Window -> "window"
        | Role.Group -> "group"
        | Role.Label -> "label"
        | Role.Button -> "button"
        | Role.TextBox -> "textbox"
        | Role.CheckBox -> "checkbox"
        | Role.RadioButton -> "radio"
        | Role.Slider -> "slider"
        | Role.ComboBox -> "combobox"
        | Role.Image -> "image"
        | Role.TabList -> "tablist"
        | Role.Tab -> "tab"
        | Role.TabPanel -> "tabpanel"
        | Role.List -> "list"
        | Role.ListItem -> "listitem"
        | Role.Tree -> "tree"
        | Role.TreeItem -> "treeitem"
        | Role.Grid -> "grid"
        | Role.Row -> "row"
        | Role.Cell -> "cell"
        | Role.ColumnHeader -> "columnheader"
        | Role.Menu -> "menu"
        | Role.MenuBar -> "menubar"
        | Role.MenuItem -> "menuitem"
        | Role.Toolbar -> "toolbar"
        | Role.Separator -> "separator"
        | Role.Dialog -> "dialog"
        | Role.ScrollArea -> "scrollarea"
        | Role.Log -> "log"
        | Role.Presentation -> "presentation"
        | Role.Custom name -> "custom:" + name

    let private writeNumber (writer: Utf8JsonWriter) (name: string) (value: float32) =
        if System.Single.IsFinite value then
            writer.WriteNumber(name, System.Math.Round(float value, 2))
        else
            writer.WriteNull name

    let rec private writeNode (writer: Utf8JsonWriter) (node: SemanticNode) =
        writer.WriteStartObject()
        writer.WriteString("id", node.Id)
        writer.WriteString("role", roleName node.Role)
        node.Name |> Option.iter (fun value -> writer.WriteString("name", value))

        node.Description
        |> Option.iter (fun value -> writer.WriteString("description", value))

        node.Value |> Option.iter (fun value -> writer.WriteString("value", value))
        writer.WriteStartObject "bounds"
        writeNumber writer "x" node.Bounds.X
        writeNumber writer "y" node.Bounds.Y
        writeNumber writer "width" node.Bounds.Width
        writeNumber writer "height" node.Bounds.Height
        writer.WriteEndObject()
        node.Checked |> Option.iter (fun value -> writer.WriteBoolean("checked", value))

        node.Selected
        |> Option.iter (fun value -> writer.WriteBoolean("selected", value))

        node.Expanded
        |> Option.iter (fun value -> writer.WriteBoolean("expanded", value))

        node.Level |> Option.iter (fun value -> writer.WriteNumber("level", value))

        node.Range
        |> Option.iter (fun range ->
            writer.WriteStartObject "range"
            writeNumber writer "min" range.Minimum
            writeNumber writer "max" range.Maximum
            writeNumber writer "value" range.Current
            writer.WriteEndObject())

        if node.Disabled then
            writer.WriteBoolean("disabled", true)

        if node.Required then
            writer.WriteBoolean("required", true)

        if node.Invalid then
            writer.WriteBoolean("invalid", true)

        if node.Focusable then
            writer.WriteBoolean("focusable", true)

        writer.WriteStartArray "children"

        for child in node.Children do
            writeNode writer child

        writer.WriteEndArray()
        writer.WriteEndObject()

    let toJson (node: SemanticNode) : string =
        use stream = new MemoryStream()

        let options =
            JsonWriterOptions(
                Indented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            )

        (use writer = new Utf8JsonWriter(stream, options)
         writeNode writer node)

        Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n")
