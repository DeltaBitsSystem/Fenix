namespace Fenix.IDE

open System
open System.IO
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls

module TaskPanel =
    let private label value =
        text
            value
            [ textStyle (toTextStyle Theme.dark.Text.Secondary)
              textWrap true
              textAlign TextAlign.Left
              shrink 0f ]

    let private heading value =
        text
            value
            [ textStyle (toTextStyle Theme.dark.Text.Primary)
              textAlign TextAlign.Left
              height 28f
              shrink 0f ]

    let private statusColor status =
        match status with
        | TaskStatus.Completed -> Theme.dark.Success
        | TaskStatus.Failed -> Theme.dark.Danger
        | TaskStatus.Running
        | TaskStatus.Preparing
        | TaskStatus.Validating -> Theme.dark.Warning
        | _ -> Theme.dark.Text.Secondary.Color

    let private statusBadge status =
        text
            (TaskTypes.statusText status)
            [ textStyle
                  { toTextStyle Theme.dark.Text.Secondary with
                      Color = statusColor status
                      Size = 11f }
              shrink 0f ]

    let private taskList (state: IdeState) (dispatch: IdeMsg -> unit) =
        let action caption available message =
            button
                caption
                [ enabled available
                  height 28f
                  shrink 0f
                  paddingHorizontal 8f
                  background { Color = Theme.surfaceBorder }
                  textStyle (toTextStyle Theme.dark.Text.Secondary)
                  onClick (fun () ->
                      if available then
                          dispatch message) ]

        let modeButton caption selectedValue message =
            button
                caption
                [ height 28f
                  shrink 0f
                  paddingHorizontal 8f
                  background
                      { Color =
                          if state.TaskDraft.Mode = selectedValue then
                              Theme.dark.Accent.Primary
                          else
                              Theme.surfaceBorder }
                  textStyle (toTextStyle Theme.dark.Text.Secondary)
                  onClick (fun () -> dispatch message) ]

        let card (task: StudioTask) =
            let selected = state.SelectedTaskId = Some task.Id

            vstack
                [ gap 3f
                  padding 8f
                  cornerRadius 5f
                  align Align.Start
                  background { Color = if selected then Theme.dark.SurfaceRaised else Theme.surface }
                  onClick (fun () -> dispatch (SelectTask task.Id)) ]
                [ text
                      task.Title
                      [ textStyle (toTextStyle Theme.dark.Text.Primary)
                        textWrap true
                        textAlign TextAlign.Left
                        shrink 0f ]
                  hstack
                      [ gap 5f; shrink 0f ]
                      [ statusBadge task.Status
                        text
                            (TaskTypes.modeText task.Mode)
                            [ textStyle
                                  { toTextStyle Theme.dark.Text.Secondary with
                                      Size = 10f } ] ] ]

        let draft =
            if not state.TaskDraftOpen then
                [ action "Nueva tarea" true OpenTaskDraft ]
            else
                [ vstack
                      [ gap 6f
                        padding 8f
                        shrink 0f
                        background { Color = Theme.dark.SurfaceRaised } ]
                      [ heading "Nueva tarea"
                        TextInput.create
                            Theme.dark
                            state.TaskDraft.Title
                            "Título"
                            [ key "task.title"; height 28f; shrink 0f ]
                            (TaskDraftTitleChanged >> dispatch)
                        TextInput.create
                            Theme.dark
                            state.TaskDraft.Objective
                            "Objetivo"
                            [ key "task.objective"; height 28f; shrink 0f ]
                            (TaskDraftObjectiveChanged >> dispatch)
                        TextInput.create
                            Theme.dark
                            state.TaskDraft.Acceptance
                            "Criterio de aceptación"
                            [ key "task.acceptance"; height 28f; shrink 0f ]
                            (TaskDraftAcceptanceChanged >> dispatch)
                        TextInput.create
                            Theme.dark
                            state.TaskDraft.Model
                            "Modelo"
                            [ key "task.model"; height 28f; shrink 0f ]
                            (TaskDraftModelChanged >> dispatch)
                        hstack
                            [ gap 4f; shrink 0f ]
                            [ modeButton "Worktree" WorktreeTask (TaskDraftModeChanged WorktreeTask)
                              modeButton "Edición rápida" QuickEditTask (TaskDraftModeChanged QuickEditTask) ]
                        label (
                            (if state.TaskDraft.Mode = WorktreeTask then
                                 "Modo worktree seleccionado. "
                             else
                                 "Modo edición rápida seleccionado. ")
                            + (if state.TaskDraft.Mode = WorktreeTask then
                                   "Aislado; el workspace principal no se toca hasta aplicar."
                               else
                                   "Propone cambios en el workspace actual; cada archivo se aplica con confirmación.")
                        )
                        TextInput.create
                            Theme.dark
                            state.TaskDraft.CandidateProject
                            "Proyecto candidato (vacío = automático)"
                            [ key "task.candidate"; height 28f; shrink 0f ]
                            (TaskDraftCandidateChanged >> dispatch)
                        TextInput.create
                            Theme.dark
                            state.TaskDraft.CandidateArguments
                            "Argumentos de la candidata"
                            [ key "task.arguments"; height 28f; shrink 0f ]
                            (TaskDraftArgumentsChanged >> dispatch)
                        hstack
                            [ gap 4f; shrink 0f ]
                            [ action
                                  "Crear"
                                  (not state.TaskBusy
                                   && not (String.IsNullOrWhiteSpace state.TaskDraft.Title)
                                   && not (String.IsNullOrWhiteSpace state.TaskDraft.Objective))
                                  CreateTask
                              action "Cancelar" (not state.TaskBusy) CloseTaskDraft ] ] ]

        vstack
            [ width 300f
              shrink 0f
              heightFill
              gap 6f
              padding 10f
              background { Color = Theme.surface } ]
            [ heading "Tareas"
              match state.TaskError with
              | Some error ->
                  text
                      error
                      [ textStyle
                            { toTextStyle Theme.dark.Text.Secondary with
                                Color = Theme.dark.Danger }
                        textWrap true ]
              | None -> ()
              yield! draft
              ScrollContainer.create
                  Theme.dark
                  [ key "tasks.list"
                    grow 1f
                    widthFill
                    direction Direction.Column
                    overflow Overflow.Scroll
                    gap 5f ]
                  [ for task in state.Tasks do
                        card task
                    if state.Tasks.IsEmpty && not state.TaskDraftOpen then
                        label "Todavía no hay tareas. Creá una para que DeepSeek trabaje en un workspace aislado." ] ]

    let private patchView (task: StudioTask) (patch: TaskPatch) (dispatch: IdeMsg -> unit) =
        let action caption available message =
            button
                caption
                [ enabled available
                  height 26f
                  shrink 0f
                  paddingHorizontal 6f
                  background { Color = Theme.surfaceBorder }
                  textStyle (toTextStyle Theme.dark.Text.Secondary)
                  onClick (fun () ->
                      if available then
                          dispatch message) ]

        vstack
            [ gap 3f; paddingVertical 5f ]
            [ text
                  patch.Path
                  [ textStyle (toTextStyle Theme.dark.Text.Primary)
                    textWrap true
                    textAlign TextAlign.Left
                    shrink 0f ]
              label patch.Reason
              hstack
                  [ gap 4f; shrink 0f ]
                  [ text
                        (if patch.Applied then "aplicado" else "pendiente")
                        [ textStyle
                              { toTextStyle Theme.dark.Text.Secondary with
                                  Color =
                                      (if patch.Applied then
                                           Theme.dark.Success
                                       else
                                           Theme.dark.Warning)
                                  Size = 10f } ]
                    if task.Mode = QuickEditTask && not patch.Applied then
                        action "Aplicar archivo" (not task.Candidate.Running) (ApplyTaskPatch(task.Id, patch.Id)) ] ]

    let private detailView (task: StudioTask) (state: IdeState) (dispatch: IdeMsg -> unit) =
        let active = TaskTypes.isActive task.Status

        let action caption available message =
            button
                caption
                [ enabled available
                  height 28f
                  shrink 0f
                  paddingHorizontal 8f
                  background { Color = Theme.surfaceBorder }
                  textStyle (toTextStyle Theme.dark.Text.Secondary)
                  onClick (fun () ->
                      if available then
                          dispatch message) ]

        let contextButton caption key enabled =
            action (caption + (if enabled then ": sí" else ": no")) true (ToggleTaskContext key)

        let validations =
            if task.Validations.IsEmpty then
                [ label "Sin validaciones todavía." ]
            else
                task.Validations
                |> List.rev
                |> List.truncate 6
                |> List.rev
                |> List.collect (fun validation ->
                    [ text
                          (sprintf
                              "%s · %s · %s"
                              validation.Kind
                              (if validation.Success then "OK" else "FALLÓ")
                              validation.Summary)
                          [ textStyle
                                { toTextStyle Theme.dark.Text.Secondary with
                                    Color =
                                        (if validation.Success then
                                             Theme.dark.Success
                                         else
                                             Theme.dark.Danger)
                                    Size = 11f }
                            textWrap true ]
                      for diagnostic in validation.Diagnostics |> List.truncate 5 do
                          let relative =
                              if diagnostic.File.StartsWith(task.TaskRoot, StringComparison.Ordinal) then
                                  Path.GetRelativePath(task.TaskRoot, diagnostic.File)
                              else
                                  diagnostic.File

                          action
                              (sprintf
                                  "%s(%d,%d): %s %s"
                                  relative
                                  diagnostic.Line
                                  diagnostic.Column
                                  diagnostic.Code
                                  diagnostic.Message)
                              true
                              (NavigateTo(relative, diagnostic.Line, diagnostic.Column)) ])

        let candidate =
            [ label (
                  "Candidata: "
                  + task.Candidate.Project
                  + (match task.Candidate.LastExitCode with
                     | Some code -> sprintf " · último código %d" code
                     | None -> "")
              )
              hstack
                  [ gap 4f; shrink 0f ]
                  [ if task.Candidate.Running then
                        action "Detener candidata" true (StopTaskCandidate task.Id)
                    else
                        action
                            "Iniciar candidata"
                            (not task.Candidate.Running && task.TaskRoot <> "")
                            (RunTaskCandidate task.Id)

                    action "Capturar UI" (not task.Candidate.Running && task.TaskRoot <> "") (CaptureTask task.Id) ] ]

        let evidence =
            if task.Evidence.IsEmpty then
                []
            else
                [ label "Evidencia:"
                  for path in task.Evidence |> List.rev |> List.truncate 3 do
                      label path ]

        let actions =
            [ hstack
                  [ gap 4f; wrap Wrap.Wrap; justify Justify.Start ]
                  [ if active then
                        action "Detener" true (StopTask task.Id)
                    else
                        action "Iniciar / continuar" (TaskTypes.canStart task.Status) (StartTask task.Id)
                    action "Validar" (not active) (ValidateTask task.Id)
                    action "Revisar diff" true (ReviewTaskDiff task.Id)
                    if task.Mode = WorktreeTask && task.Status <> TaskStatus.Completed then
                        action "Aplicar a main" (not active && not task.Patches.IsEmpty) (ApplyTask task.Id)
                    if task.Mode = WorktreeTask && task.Status = TaskStatus.Completed then
                        action "Deshacer aplicación" (not active) (RevertTask task.Id)
                    action "Descartar" (not active) (DiscardTask task.Id) ] ]

        vstack
            [ grow 1f
              widthFill
              heightFill
              align Align.Start
              gap 8f
              padding 14f
              background { Color = Theme.canvas } ]
            [ text
                  task.Title
                  [ textStyle
                        { toTextStyle Theme.dark.Text.Primary with
                            Size = 18f
                            Bold = true }
                    textWrap true
                    shrink 0f ]
              hstack
                  [ gap 8f; shrink 0f ]
                  [ statusBadge task.Status
                    text
                        (TaskTypes.modeText task.Mode)
                        [ textStyle
                              { toTextStyle Theme.dark.Text.Secondary with
                                  Size = 11f } ]
                    if task.Branch <> "" then
                        text
                            task.Branch
                            [ textStyle
                                  { toTextStyle Theme.dark.Text.Secondary with
                                      Size = 10f } ] ]
              label (
                  (if task.Branch = "" then
                       "Workspace de tarea: "
                   else
                       "Worktree: ")
                  + task.TaskRoot
              )
              label ("Objetivo: " + task.Objective)
              label ("Aceptación: " + task.Acceptance)
              yield! actions
              if not (String.IsNullOrWhiteSpace state.TaskMessage) then
                  label state.TaskMessage
              hstack
                  [ gap 4f; wrap Wrap.Wrap; justify Justify.Start ]
                  [ contextButton "Build/tests" "validations" state.TaskContext.IncludeValidations
                    contextButton "Diff" "diff" state.TaskContext.IncludeDiff
                    contextButton "Archivo activo" "file" state.TaskContext.IncludeActiveFile ]
              text "Conversación" [ textStyle (toTextStyle Theme.dark.Text.Primary); height 22f ]
              ScrollContainer.create
                  Theme.dark
                  [ key "tasks.transcript"
                    widthFill
                    height 150f
                    direction Direction.Column
                    overflow Overflow.Scroll ]
                  [ label (
                        if task.Transcript = "" then
                            "La actividad de DeepSeek aparecerá acá."
                        else
                            task.Transcript
                    ) ]
              if not task.Activity.IsEmpty then
                  text "Actividad" [ textStyle (toTextStyle Theme.dark.Text.Primary); height 22f ]

              for activity in task.Activity |> List.rev |> List.truncate 10 |> List.rev do
                  label ("· " + activity)

              text "Cambios" [ textStyle (toTextStyle Theme.dark.Text.Primary); height 22f ]
              if task.Patches.IsEmpty then
                  label "Sin cambios propuestos."
              for patch in task.Patches do
                  patchView task patch dispatch
              text "Validaciones" [ textStyle (toTextStyle Theme.dark.Text.Primary); height 22f ]
              yield! validations
              text "Candidata" [ textStyle (toTextStyle Theme.dark.Text.Primary); height 22f ]
              yield! candidate
              yield! evidence
              text
                  (sprintf
                      "Rondas: %d/%d · tokens: %d/%d · duración: %d ms"
                      task.Rounds
                      state.TaskLimits.MaxRounds
                      task.InputTokens
                      state.TaskLimits.MaxOutputTokens
                      task.DurationMs)
                  [ textStyle
                        { toTextStyle Theme.dark.Text.Secondary with
                            Size = 10f } ] ]

    let view (state: IdeState) (dispatch: IdeMsg -> unit) =
        let selected =
            state.SelectedTaskId
            |> Option.bind (fun id -> state.Tasks |> List.tryFind (fun task -> task.Id = id))

        hstack
            [ grow 1f; heightFill; background { Color = Theme.canvas } ]
            [ taskList state dispatch
              match selected with
              | Some task ->
                  ScrollContainer.create
                      Theme.dark
                      [ key "task.detail"
                        grow 1f
                        widthFill
                        heightFill
                        direction Direction.Column
                        overflow Overflow.Scroll ]
                      [ detailView task state dispatch ]
              | None ->
                  vstack
                      [ grow 1f
                        heightFill
                        padding 24f
                        gap 8f
                        align Align.Center
                        justify Justify.Center ]
                      [ heading "Centro de tareas"
                        label
                            "Creá una tarea para que DeepSeek lea, proponga, compile y pruebe en un workspace aislado."
                        label "El modo worktree no toca main. La edición rápida pide confirmación por archivo." ] ]
