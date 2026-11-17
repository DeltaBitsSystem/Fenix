namespace Fenix.IDE

open Fenix.Platform

module StudioShortcuts =
    let map (state: IdeState option) event =
        let modalOpen =
            state
            |> Option.exists (fun state ->
                not state.ExternalChanges.IsEmpty
                || state.PendingQuit
                || state.PendingClose.IsSome
                || state.ProjectDialog.IsSome
                || state.FilePrompt.IsSome
                || state.PendingLocalRequest.IsSome
                || state.TaskPending.IsSome
                || state.PaletteQuery.IsSome)

        match event with
        | Key _ when modalOpen -> None
        | Key event when
            state
            |> Option.exists (fun state -> state.Terminal.Focused && state.Terminal.Active.IsSome)
            && not (TerminalShortcuts.isReserved event)
            ->
            None
        | Key event ->
            let modifiers =
                { event.Modifiers with
                    Ctrl = event.Modifiers.Ctrl || event.Modifiers.Meta }

            match event.Key with
            | Unknown 53 when modifiers.Ctrl && modifiers.Shift -> Some NewTerminal
            | Unknown 53 when modifiers.Ctrl -> Some ToggleTerminal
            | Escape when state |> Option.exists (fun state -> state.OpenMenu.IsSome) -> Some CloseMenu
            | Escape when
                state
                |> Option.exists (fun state -> state.Mode = DesignerView || state.Mode = SplitView)
                ->
                Some CancelDesignerGesture
            | _ when modifiers.Ctrl && event.NativeCode = 44 -> Some(SelectStudioPanel SettingsPanel)
            | KeyH when modifiers.Ctrl -> Some(SwitchBottomPanel SearchTab)
            | ArrowLeft when modifiers.Alt -> Some NavigateBack
            | KeyG when modifiers.Ctrl && modifiers.Shift -> Some(SelectStudioPanel ChangesPanel)
            | KeyT when modifiers.Ctrl && modifiers.Shift -> Some(SelectStudioPanel TasksPanel)
            | KeyA when modifiers.Ctrl && modifiers.Shift -> Some ToggleAgentPanel
            | KeyG when modifiers.Ctrl -> Some(PaletteQueryChanged ":")
            | KeyO when modifiers.Ctrl && modifiers.Shift -> Some(PaletteQueryChanged "@")
            | KeyE when modifiers.Ctrl && modifiers.Shift -> Some(SelectStudioPanel ExplorerPanel)
            | KeyF when modifiers.Ctrl && modifiers.Alt -> Some FormatDocument
            | KeyF when modifiers.Ctrl && modifiers.Shift -> Some SearchWorkspace
            | KeyF when modifiers.Ctrl -> Some(SwitchBottomPanel SearchTab)
            | KeyP when modifiers.Ctrl -> Some OpenCommandPalette
            | KeyO when modifiers.Ctrl -> Some(ShowProjectDialog OpenProject)
            | KeyN when modifiers.Ctrl -> Some(ShowFilePrompt NewFile)
            | KeyJ when modifiers.Ctrl -> Some ToggleBottomPanel
            | KeyB when modifiers.Ctrl && modifiers.Shift -> Some BuildProject
            | KeyT when modifiers.Ctrl && modifiers.Alt -> Some(ExecuteLocalAction LocalTests)
            | F5 -> Some(if modifiers.Shift then StopProject else RunProject)
            | Digit1 when modifiers.Alt -> Some(SwitchMode CodeView)
            | Digit2 when modifiers.Alt -> Some(SwitchMode DesignerView)
            | Digit3 when modifiers.Alt -> Some(ExecuteLocalAction LocalGitDiff)
            | KeyS
            | KeyW when modifiers.Ctrl -> Some(EditorKeyDown(event.Key, modifiers))
            | KeyZ
            | KeyY when modifiers.Ctrl -> Some(DesignerHistoryKey(modifiers.Shift || event.Key = KeyY))
            | _ -> None
        | _ -> None
