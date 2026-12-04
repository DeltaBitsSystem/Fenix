namespace Fenix.Designer

open System
open System.Text.Json

module DesignerEditing =
    let selected (state: DesignerState) =
        let ids =
            (if state.Selection.MultiSelectedIds.IsEmpty then
                 state.Selection.SelectedId |> Option.toList
             else
                 state.Selection.MultiSelectedIds)
            |> Set.ofList

        let rec collect (node: DesignerNode) =
            if ids.Contains node.Id then
                [ node ]
            else
                node.Children |> List.collect collect

        collect state.RootNode

    let forSelection (state: DesignerState) (operations: DocumentOperation list) =
        let targets (nodeId: string) (key: string) =
            if List.contains nodeId state.Selection.MultiSelectedIds then
                selected state
                |> List.filter (fun node -> DesignerProperties.supports node.Kind key)
                |> List.map (fun node -> node.Id)
            else
                [ nodeId ]

        operations
        |> List.collect (fun operation ->
            match operation with
            | SetProperty(id, key, value) -> targets id key |> List.map (fun target -> SetProperty(target, key, value))
            | ClearProperty(id, key) -> targets id key |> List.map (fun target -> ClearProperty(target, key))
            | other -> [ other ])

    let select id extend (state: DesignerState) =
        if DesignerNode.findById id state.RootNode |> Option.isNone then
            state
        else
            let ids =
                if extend then
                    let current =
                        if state.Selection.MultiSelectedIds.IsEmpty then
                            state.Selection.SelectedId |> Option.toList
                        else
                            state.Selection.MultiSelectedIds

                    if List.contains id current then
                        current |> List.filter ((<>) id)
                    else
                        current @ [ id ]
                else
                    [ id ]

            { state with
                Selection =
                    { state.Selection with
                        SelectedId = List.tryLast ids
                        MultiSelectedIds = if extend then ids else [] } }

    let delete state =
        selected state |> List.map (fun node -> RemoveNode node.Id)

    let move (nodes: DesignerNode list) (target: DropTarget) (root: DesignerNode) =
        match DesignerNode.findById target.ParentId root with
        | None -> Error "El destino de movimiento ya no existe."
        | Some parent ->
            let moved = nodes |> List.map (fun node -> node.Id) |> Set.ofList

            let before =
                parent.Children
                |> List.truncate target.Index
                |> List.filter (fun node -> moved.Contains node.Id)
                |> List.length

            let index = max 0 (target.Index - before)

            Ok(
                (nodes |> List.map (fun node -> RemoveNode node.Id))
                @ (nodes
                   |> List.mapi (fun offset node -> InsertNode(parent.Id, index + offset, node)))
            )

    let copyJson state =
        selected state
        |> List.map DesignerSerializer.serialize
        |> List.fold
            (fun result item ->
                result
                |> Result.bind (fun items -> item |> Result.map (fun item -> item :: items)))
            (Ok [])
        |> Result.map (List.rev >> String.concat "," >> (fun nodes -> "[" + nodes + "]"))

    let private parseClipboard (json: string) =
        if isNull json || json.Length > 1048576 then
            Error "El clipboard de diseño excede el limite de 1 MiB."
        else
            try
                use document = JsonDocument.Parse json

                let items =
                    if document.RootElement.ValueKind = JsonValueKind.Array then
                        document.RootElement.EnumerateArray() |> Seq.toList
                    else
                        [ document.RootElement ]

                if items.Length > 1000 then
                    Error "Demasiados nodos de clipboard."
                else
                    items
                    |> List.fold
                        (fun result item ->
                            result
                            |> Result.bind (fun nodes ->
                                DesignerSerializer.deserialize (item.GetRawText())
                                |> Result.bind (fun node ->
                                    CodeGenerator.generateViewModule "ClipboardView" node
                                    |> Result.map (fun _ -> nodes @ [ node ]))))
                        (Ok [])
            with :? JsonException ->
                Error "El clipboard no contiene un diseño Fenix válido."

    let private cloneFresh (nodes: DesignerNode list) (state: DesignerState) =
        let rec clone (node: DesignerNode) next used =
            let rec free index =
                if Set.contains (sprintf "copy_%d" index) used then
                    free (index + 1)
                else
                    index

            let next = free next
            let id = sprintf "copy_%d" next

            let children, next, used =
                node.Children
                |> List.fold
                    (fun (children, next, used) child ->
                        let copied, next, used = clone child next used
                        copied :: children, next, used)
                    ([], next + 1, Set.add id used)

            { node with
                Id = id
                Children = List.rev children },
            next,
            used

        nodes
        |> List.fold
            (fun (copies, next, used) node ->
                let copy, next, used = clone node next used
                copy :: copies, next, used)
            ([], state.NextId, DesignerNode.collectAllIds state.RootNode |> Set.ofList)
        |> fun (copies, next, _) -> List.rev copies, next

    let paste json (state: DesignerState) =
        parseClipboard json
        |> Result.map (fun nodes ->
            let copies, next = cloneFresh nodes state

            let parent =
                state.Selection.SelectedId
                |> Option.bind (fun id -> DesignerNode.findById id state.RootNode)
                |> Option.filter (fun node -> ControlKind.isContainer node.Kind)
                |> Option.defaultValue state.RootNode

            copies
            |> List.mapi (fun offset node -> InsertNode(parent.Id, parent.Children.Length + offset, node)),
            copies |> List.map (fun node -> node.Id),
            next)

    let duplicate (state: DesignerState) =
        let nodes = selected state

        let rec parentOf id (node: DesignerNode) =
            if node.Children |> List.exists (fun child -> child.Id = id) then
                Some node
            else
                node.Children |> List.tryPick (parentOf id)

        if nodes |> List.exists (fun node -> node.Id = state.RootNode.Id) then
            Error "No se duplica la raiz del documento."
        else
            let parents =
                nodes
                |> List.choose (fun node -> parentOf node.Id state.RootNode)
                |> List.distinctBy (fun node -> node.Id)

            let parent =
                match parents with
                | [ parent ] -> parent
                | _ -> state.RootNode

            copyJson state
            |> Result.bind (fun json ->
                paste
                    json
                    { state with
                        Selection =
                            { SelectionState.empty with
                                SelectedId = Some parent.Id } })
