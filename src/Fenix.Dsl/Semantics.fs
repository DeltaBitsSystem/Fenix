namespace Fenix.Dsl

[<CompilationRepresentation(CompilationRepresentationFlags.ModuleSuffix)>]
module Semantics =
    let merge (defaults: Semantics) (explicit: Semantics) : Semantics =
        { Role = explicit.Role |> Option.orElse defaults.Role
          Name = explicit.Name |> Option.orElse defaults.Name
          Description = explicit.Description |> Option.orElse defaults.Description
          Value = explicit.Value |> Option.orElse defaults.Value
          Checked = explicit.Checked |> Option.orElse defaults.Checked
          Selected = explicit.Selected |> Option.orElse defaults.Selected
          Expanded = explicit.Expanded |> Option.orElse defaults.Expanded
          Disabled = explicit.Disabled || defaults.Disabled
          Required = explicit.Required || defaults.Required
          Invalid = explicit.Invalid || defaults.Invalid
          Hidden = explicit.Hidden || defaults.Hidden
          Range = explicit.Range |> Option.orElse defaults.Range
          Headers =
            if explicit.Headers.IsEmpty then
                defaults.Headers
            else
                explicit.Headers
          Items =
            if explicit.Items.IsEmpty then
                defaults.Items
            else
                explicit.Items }

    let withDefaults (defaults: Semantics) (element: Element) : Element =
        { element with
            Semantics = merge defaults element.Semantics }

    let item label =
        { Label = label
          Selected = false
          Expanded = None
          Level = 0
          Cells = [] }
