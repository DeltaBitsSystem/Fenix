namespace Fenix.Elmish

open Fenix.Dsl

type KeyboardFinding =
    { Id: string
      Role: Role
      Reason: string }

module KeyboardAudit =
    let private interactiveRoles =
        set
            [ Role.Button
              Role.TextBox
              Role.CheckBox
              Role.RadioButton
              Role.Slider
              Role.ComboBox
              Role.TabList
              Role.List
              Role.Tree
              Role.Grid
              Role.MenuItem ]

    let private hasHandler (element: Element) =
        element.OnClick.IsSome
        || element.OnTextChanged.IsSome
        || element.OnValueChanged.IsSome
        || element.OnCheckedChanged.IsSome
        || element.OnKeyDown.IsSome

    let private isInteractive (element: Element) =
        match SemanticTree.roleOf element with
        | Some role ->
            Set.contains role interactiveRoles
            && hasHandler element
            && KeyboardNavigation.isEnabled element
            && not element.Semantics.Disabled
        | None -> false

    let audit (root: Element) : KeyboardFinding list =
        let focusable = KeyboardNavigation.collectFocusable root

        let reachable (element: Element) =
            element.Key.IsSome
            && focusable
               |> List.exists (fun candidate -> obj.ReferenceEquals(candidate, element))

        let rec walk (path: int list) (element: Element) : KeyboardFinding list =
            if element.Semantics.Hidden then
                []
            else
                let own =
                    if isInteractive element && not (reachable element) then
                        let id =
                            match element.Key with
                            | Some key -> key
                            | None -> "n." + String.concat "." (List.map string path)

                        let reason =
                            if element.OnFocus.IsNone then
                                "interactive element has no focus handler"
                            else
                                "focusable element has no resolved key"

                        [ { Id = id
                            Role = (SemanticTree.roleOf element).Value
                            Reason = reason } ]
                    else
                        []

                own
                @ (element.Children
                   |> List.mapi (fun index child -> walk (path @ [ index ]) child)
                   |> List.concat)

        walk [] root
