namespace Fenix.IDE

open System
open System.IO
open Fenix.Core
open Fenix.Designer
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls

module TaskPanel =
    let private statusColor (theme: Theme) status =
        match status with
        | TaskStatus.Completed -> theme.Success
        | TaskStatus.Failed -> theme.Danger
        | TaskStatus.Running
        | TaskStatus.Preparing
        | TaskStatus.Validating -> theme.Warning
        | TaskStatus.Review -> theme.Info
        | _ -> theme.Text.Secondary.Color

    let private credentialColor (theme: Theme) status =
        match CredentialState.ofStatus status with
        | CredentialPresent -> theme.Success
        | CredentialMissing -> theme.Danger
        | CredentialWorking -> theme.Warning
        | CredentialUnchecked -> theme.Text.Muted.Color

    let private modelName (value: string) =
        if String.IsNullOrWhiteSpace value then
            "deepseek-chat"
        else
            value.Trim()

    let private countLabel count singular plural =
        sprintf "%d %s" count (if count = 1 then singular else plural)

    let private dot color =
        vstack
            [ width 6f
              height 6f
              shrink 0f
              cornerRadius 3f
              background { Color = color } ]
            []

    let private pill (theme: Theme) label color backgroundColor =
        hstack
            [ height 18f
              shrink 0f
              paddingHorizontal 6f
              align Align.Center
              cornerRadius theme.CornerRadius
              background { Color = backgroundColor } ]
            [ text
                  label
                  [ textStyle
                        { toTextStyle theme.Text.Secondary with
                            Color = color
                            Size = 9.5f
                            Bold = true }
                    shrink 0f ] ]

    let private statusPill (theme: Theme) status =
        hstack
            [ height 20f
              shrink 0f
              paddingHorizontal 7f
              gap 4f
              align Align.Center
              cornerRadius theme.CornerRadius
              background { Color = theme.Surface } ]
            [ dot (statusColor theme status)
              text
                  (TaskTypes.statusText status)
                  [ textStyle
                        { toTextStyle theme.Text.Secondary with
                            Color = statusColor theme status
                            Size = 10f
                            Bold = true }
                    shrink 0f ] ]

    let private modePill (theme: Theme) mode =
        hstack
            [ height 20f
              shrink 0f
              paddingHorizontal 7f
              align Align.Center
              cornerRadius theme.CornerRadius
              background { Color = theme.Surface } ]
            [ text
                  (TaskTypes.modeText mode)
                  [ textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = 10f }
                    shrink 0f ] ]

    let private sectionHeader (theme: Theme) (title: string) detail =
        hstack
            [ gap 6f; widthFill; shrink 0f; align Align.Center ]
            [ text
                  (title.ToUpperInvariant())
                  [ textStyle
                        { toTextStyle theme.Text.Muted with
                            Size = 10f
                            Bold = true }
                    shrink 0f ]
              vstack [ grow 1f; height 1f; shrink 1f; background { Color = theme.Chrome.Border } ] []
              match detail with
              | Some value ->
                  text
                      value
                      [ textStyle
                            { toTextStyle theme.Text.Muted with
                                Size = 9.5f }
                        shrink 0f ]
              | None -> () ]

    let private card (theme: Theme) (children: Element list) =
        vstack
            [ widthFill
              shrink 0f
              gap 8f
              padding 10f
              cornerRadius theme.CornerRadius
              background { Color = theme.SurfaceRaised }
              align Align.Start ]
            children

    let private divider (theme: Theme) =
        vstack [ widthFill; height 1f; shrink 0f; background { Color = theme.Chrome.Border } ] []

    let private field (theme: Theme) (caption: string) value =
        vstack
            [ gap 3f; widthFill; shrink 0f ]
            [ text
                  (caption.ToUpperInvariant())
                  [ textStyle
                        { toTextStyle theme.Text.Muted with
                            Size = 9.5f
                            Bold = true }
                    shrink 0f ]
              text
                  (if String.IsNullOrWhiteSpace value then
                       "Sin definir."
                   else
                       value)
                  [ textStyle (
                        toTextStyle (
                            if String.IsNullOrWhiteSpace value then
                                theme.Text.Muted
                            else
                                theme.Text.Primary
                        )
                    )
                    textWrap true
                    textAlign TextAlign.Left
                    shrink 0f ] ]

    let private bodyText (theme: Theme) value =
        text
            value
            [ textStyle (toTextStyle theme.Text.Secondary)
              textWrap true
              textAlign TextAlign.Left
              shrink 0f ]

    let private captionText (theme: Theme) value =
        text
            value
            [ widthFill
              textStyle
                  { toTextStyle theme.Text.Muted with
                      Size = 9.5f }
              textWrap true
              textAlign TextAlign.Left
              shrink 0f ]

    let private monoText (theme: Theme) size color value =
        text
            value
            [ widthFill
              textStyle
                  { FontFamily = theme.Typography.MonoFamily
                    Size = size
                    Color = color
                    Bold = false
                    Italic = false }
              textWrap true
              textAlign TextAlign.Left
              shrink 0f ]

    let private actionButton (theme: Theme) caption available action =
        button
            caption
            [ height theme.Metrics.ButtonHeight
              shrink 0f
              paddingHorizontal 10f
              cornerRadius theme.Metrics.ControlRadius
              enabled available
              textStyle (toTextStyle theme.Text.Secondary)
              onClick (fun () ->
                  if available then
                      action ()) ]

    let private primaryButton (theme: Theme) caption available action =
        button
            caption
            [ height theme.Metrics.ButtonHeight
              shrink 0f
              paddingHorizontal 10f
              cornerRadius theme.Metrics.ControlRadius
              enabled available
              background { Color = theme.Accent.Primary }
              textStyle (toTextStyle theme.Text.OnAccent)
              onClick (fun () ->
                  if available then
                      action ()) ]

    let private dangerButton (theme: Theme) caption available action =
        button
            caption
            [ height theme.Metrics.ButtonHeight
              shrink 0f
              paddingHorizontal 10f
              cornerRadius theme.Metrics.ControlRadius
              enabled available
              textStyle
                  { toTextStyle theme.Text.Secondary with
                      Color = theme.Danger }
              onClick (fun () ->
                  if available then
                      action ()) ]

    let private textButton (theme: Theme) caption available action =
        button
            caption
            [ height 22f
              shrink 0f
              paddingHorizontal 6f
              cornerRadius theme.CornerRadius
              enabled available
              textStyle
                  { toTextStyle theme.Text.Secondary with
                      Size = 10.5f
                      Color = theme.Accent.Primary }
              onClick (fun () ->
                  if available then
                      action ()) ]

    let private banner (theme: Theme) color value =
        text
            value
            [ widthFill
              shrink 0f
              padding 8f
              cornerRadius theme.CornerRadius
              background { Color = theme.SurfaceRaised }
              border
                  { Width = theme.BorderWidth
                    Color = color }
              textStyle
                  { toTextStyle theme.Text.Secondary with
                      Color = color
                      Size = 10.5f }
              textWrap true
              textAlign TextAlign.Left ]

    let private infoBanner (theme: Theme) value =
        text
            value
            [ widthFill
              shrink 0f
              padding 8f
              cornerRadius theme.CornerRadius
              background { Color = theme.SurfaceRaised }
              textStyle
                  { toTextStyle theme.Text.Secondary with
                      Size = 10.5f }
              textWrap true
              textAlign TextAlign.Left ]

    let private inputLabel (theme: Theme) (value: string) =
        text
            value
            [ textStyle
                  { toTextStyle theme.Text.Muted with
                      Size = 9.5f
                      Bold = true }
              shrink 0f ]

    let rec private countNodes (node: DesignerNode) =
        1 + (node.Children |> List.sumBy countNodes)

    let private designContext (state: IdeState) =
        let hasDesignDocument =
            state.Project.Files
            |> List.exists (fun file -> file.RelativePath = state.DesignDocumentPath)

        if
            state.Project.ProjectFilePath.IsSome
            && state.DesignerLoadError.IsNone
            && hasDesignDocument
        then
            let root = state.Designer.RootNode

            let selected =
                state.Designer.Selection.SelectedId
                |> Option.bind (fun id -> DesignerNode.findById id root)
                |> Option.defaultValue root

            Some(root, selected)
        else
            None

    let private taskCard (state: IdeState) (task: StudioTask) dispatch =
        let theme = state.Theme
        let selected = state.SelectedTaskId = Some task.Id

        let evidenceCount = task.Evidence |> List.distinct |> List.length

        let counts =
            if task.Validations.IsEmpty && evidenceCount = 0 then
                []
            else
                [ text
                      (sprintf
                          "%s · %s"
                          (countLabel task.Validations.Length "validación" "validaciones")
                          (countLabel evidenceCount "evidencia" "evidencias"))
                      [ textStyle
                            { toTextStyle theme.Text.Muted with
                                Size = 9.5f }
                        shrink 0f ] ]

        let content =
            vstack
                [ widthFill; gap 4f; align Align.Start; shrink 0f ]
                [ text
                      task.Title
                      [ textStyle
                            { toTextStyle theme.Text.Primary with
                                Size = 12.5f
                                Bold = true }
                        textWrap true
                        textAlign TextAlign.Left
                        shrink 0f ]
                  hstack
                      [ gap 6f; shrink 0f; align Align.Center ]
                      [ dot (statusColor theme task.Status)
                        text
                            (TaskTypes.statusText task.Status)
                            [ textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Color = statusColor theme task.Status
                                      Size = 10f }
                              shrink 0f ]
                        text
                            (TaskTypes.modeText task.Mode)
                            [ textStyle
                                  { toTextStyle theme.Text.Muted with
                                      Size = 9.5f }
                              shrink 0f ]
                        text
                            (task.UpdatedAt.ToLocalTime().ToString("dd/MM HH:mm"))
                            [ textStyle
                                  { toTextStyle theme.Text.Muted with
                                      Size = 9.5f }
                              shrink 0f ] ]
                  yield! counts ]

        { button
              ""
              [ widthFill
                shrink 0f
                padding 9f
                cornerRadius theme.CornerRadius
                align Align.Start
                accessibleName task.Title
                background { Color = if selected then theme.SurfaceRaised else theme.Surface }
                border
                    { Width = if selected then theme.Focus.Width else theme.BorderWidth
                      Color =
                        if selected then
                            theme.Accent.Primary
                        else
                            theme.Chrome.Border }
                onClick (fun () -> dispatch (SelectTask task.Id)) ] with
            Text = None
            Children = [ content ] }

    let private aiStatusCard (state: IdeState) dispatch =
        let theme = state.Theme
        let status = state.Assistant.KeyStatus

        let detail =
            status
            |> Option.defaultValue "Sin verificar. Guardá la API key acá o definí DEEPSEEK_API_KEY."

        card
            theme
            [ hstack
                  [ gap 6f; widthFill; align Align.Center; shrink 0f ]
                  [ dot (credentialColor theme status)
                    text
                        ("DeepSeek · " + modelName state.TaskDraft.Model)
                        [ textStyle
                              { toTextStyle theme.Text.Secondary with
                                  Size = 10.5f }
                          shrink 0f ]
                    vstack [ grow 1f; height 1f; shrink 1f ] []
                    textButton theme "Comprobar" true (fun () -> dispatch CheckAssistantKey) ]
              TextInput.create
                  theme
                  state.Assistant.KeyDraft
                  "API key de DeepSeek"
                  [ key "task.key"; height 26f; masked true; enabled (not state.TaskBusy) ]
                  (AssistantKeyChanged >> dispatch)
              hstack
                  [ gap 4f; wrap Wrap.Wrap; shrink 0f ]
                  [ textButton theme "Guardar" (not state.TaskBusy && state.Assistant.KeyDraft.Trim() <> "") (fun () ->
                        dispatch SaveAssistantKey)
                    textButton theme "Probar" (not state.TaskBusy) (fun () -> dispatch TestAssistantConnection)
                    textButton theme "Borrar" (not state.TaskBusy) (fun () -> dispatch RemoveAssistantKey) ]
              captionText theme detail ]

    let private draftForm (state: IdeState) dispatch =
        let theme = state.Theme

        let selectedStyle selected =
            if selected then
                { toTextStyle theme.Text.OnAccent with
                    Size = 10.5f }
            else
                { toTextStyle theme.Text.Secondary with
                    Size = 10.5f }

        let modeButton caption mode =
            let selected = state.TaskDraft.Mode = mode

            button
                caption
                [ height 26f
                  shrink 0f
                  paddingHorizontal 8f
                  cornerRadius theme.CornerRadius
                  background { Color = if selected then theme.Accent.Primary else theme.Surface }
                  border
                      { Width = theme.BorderWidth
                        Color =
                          if selected then
                              theme.Accent.Primary
                          else
                              theme.Chrome.Border }
                  textStyle (selectedStyle selected)
                  onClick (fun () -> dispatch (TaskDraftModeChanged mode)) ]

        let description =
            match state.TaskDraft.Mode with
            | WorktreeTask -> "Worktree aislado. El workspace principal no se toca hasta aplicar el resultado."
            | LiveTask ->
                "En vivo. El agente edita el workspace actual; cada archivo modificado se abre en el editor para revisar las líneas."
            | QuickEditTask ->
                "Edición rápida. Propone archivos en el workspace actual; cada archivo se aplica con confirmación."

        vstack
            [ widthFill
              shrink 0f
              gap 7f
              padding 10f
              cornerRadius theme.CornerRadius
              background { Color = theme.SurfaceRaised }
              border
                  { Width = theme.BorderWidth
                    Color = theme.Chrome.Border }
              align Align.Start ]
            [ text
                  "Nueva tarea"
                  [ textStyle
                        { toTextStyle theme.Text.Primary with
                            Size = 13f
                            Bold = true }
                    shrink 0f ]
              captionText theme "El agente recibe objetivo y aceptación, usa herramientas y deja evidencia."
              inputLabel theme "Título"
              TextInput.create
                  theme
                  state.TaskDraft.Title
                  "Título"
                  [ key "task.title"; height 28f; shrink 0f ]
                  (TaskDraftTitleChanged >> dispatch)
              inputLabel theme "Objetivo"
              TextInput.create
                  theme
                  state.TaskDraft.Objective
                  "Objetivo"
                  [ key "task.objective"; height 28f; shrink 0f ]
                  (TaskDraftObjectiveChanged >> dispatch)
              inputLabel theme "Criterio de aceptación"
              TextInput.create
                  theme
                  state.TaskDraft.Acceptance
                  "Criterio de aceptación"
                  [ key "task.acceptance"; height 28f; shrink 0f ]
                  (TaskDraftAcceptanceChanged >> dispatch)
              inputLabel theme "Modo"
              hstack
                  [ gap 4f; shrink 0f; wrap Wrap.Wrap ]
                  [ modeButton "Worktree" WorktreeTask
                    modeButton "Edición rápida" QuickEditTask ]
              captionText theme description
              divider theme
              inputLabel theme "Modelo (DeepSeek)"
              TextInput.create
                  theme
                  state.TaskDraft.Model
                  "Modelo"
                  [ key "task.model"; height 28f; shrink 0f ]
                  (TaskDraftModelChanged >> dispatch)
              inputLabel theme "Candidata (opcional)"
              TextInput.create
                  theme
                  state.TaskDraft.CandidateProject
                  "Proyecto candidato (vacío = automático)"
                  [ key "task.candidate"; height 28f; shrink 0f ]
                  (TaskDraftCandidateChanged >> dispatch)
              TextInput.create
                  theme
                  state.TaskDraft.CandidateArguments
                  "Argumentos de la candidata"
                  [ key "task.arguments"; height 28f; shrink 0f ]
                  (TaskDraftArgumentsChanged >> dispatch)
              hstack
                  [ gap 4f; shrink 0f; wrap Wrap.Wrap ]
                  [ primaryButton
                        theme
                        "Crear"
                        (not state.TaskBusy
                         && not (String.IsNullOrWhiteSpace state.TaskDraft.Title)
                         && not (String.IsNullOrWhiteSpace state.TaskDraft.Objective))
                        (fun () -> dispatch CreateTask)
                    actionButton theme "Cancelar" (not state.TaskBusy) (fun () -> dispatch CloseTaskDraft) ] ]

    let private designCard (state: IdeState) dispatch =
        let theme = state.Theme

        match designContext state with
        | None -> []
        | Some(root, selected) ->
            let name =
                if String.IsNullOrWhiteSpace selected.Name then
                    selected.Id
                else
                    selected.Name

            let selectedText =
                if selected.Id = root.Id then
                    "raíz seleccionada"
                else
                    sprintf "%s · %s" name (ControlKind.name selected.Kind)

            let prefill () =
                dispatch OpenTaskDraft

                dispatch (TaskDraftTitleChanged("Mejorar " + name))

                dispatch (
                    TaskDraftObjectiveChanged(
                        sprintf
                            "Ajustar %s (%s) en %s y verificar el resultado con fenix_inspect_app."
                            name
                            (ControlKind.name selected.Kind)
                            state.DesignDocumentPath
                    )
                )

                dispatch (
                    TaskDraftAcceptanceChanged(
                        "El documento de diseño valida, build y tests pasan, y la inspección semántica muestra el cambio."
                    )
                )

            [ card
                  theme
                  [ hstack
                        [ gap 6f; widthFill; align Align.Center; shrink 0f ]
                        [ inputLabel theme "Diseño actual"
                          vstack [ grow 1f; height 1f; shrink 1f ] []
                          textButton theme "Ver diseño" true (fun () -> dispatch (SwitchMode DesignerView)) ]
                    monoText theme 10f theme.Text.Secondary.Color state.DesignDocumentPath
                    text
                        (sprintf "%s · %s" (countLabel (countNodes root) "nodo" "nodos") selectedText)
                        [ textStyle
                              { toTextStyle theme.Text.Muted with
                                  Size = 10f }
                          textWrap true
                          textAlign TextAlign.Left ]
                    textButton theme "Nueva tarea desde el diseño" (not state.TaskBusy) prefill ] ]

    let private taskList (state: IdeState) dispatch =
        let theme = state.Theme

        let draft =
            if state.TaskDraftOpen then
                draftForm state dispatch
            else
                primaryButton theme "Nueva tarea" (not state.TaskBusy) (fun () -> dispatch OpenTaskDraft)

        vstack
            [ width 320f
              shrink 0f
              heightFill
              gap 8f
              padding 10f
              background { Color = theme.Surface }
              border
                  { Width = theme.BorderWidth
                    Color = theme.Chrome.Border } ]
            [ hstack
                  [ gap 6f; widthFill; align Align.Center; shrink 0f ]
                  [ text
                        "SESIONES"
                        [ textStyle
                              { toTextStyle theme.Text.Primary with
                                  Size = 11f
                                  Bold = true }
                          shrink 0f ]
                    pill theme (string state.Tasks.Length) theme.Text.Secondary.Color theme.SurfaceRaised
                    vstack [ grow 1f; height 1f; shrink 1f ] []
                    textButton theme "Agente" true (fun () -> dispatch (SelectStudioPanel TasksPanel)) ]
              aiStatusCard state dispatch
              draft
              yield! designCard state dispatch
              match state.TaskError with
              | Some error -> banner theme theme.Danger error
              | None -> ()
              ScrollContainer.create
                  theme
                  [ key "tasks.list"
                    grow 1f
                    widthFill
                    direction Direction.Column
                    overflow Overflow.Scroll
                    gap 6f ]
                  [ for task in state.Tasks do
                        taskCard state task dispatch
                    if state.Tasks.IsEmpty && not state.TaskDraftOpen then
                        captionText
                            theme
                            "Todavía no hay sesiones. El agente edita en vivo y abre los archivos modificados." ] ]

    let private patchCard (theme: Theme) (task: StudioTask) (patch: TaskPatch) dispatch =
        vstack
            [ widthFill
              shrink 0f
              gap 4f
              padding 8f
              cornerRadius theme.CornerRadius
              background { Color = theme.Surface } ]
            [ monoText theme 10.5f theme.Text.Primary.Color patch.Path
              bodyText theme patch.Reason
              hstack
                  [ gap 6f; wrap Wrap.Wrap; align Align.Center; shrink 0f ]
                  [ pill
                        theme
                        (if patch.Applied then "aplicado" else "pendiente")
                        (if patch.Applied then theme.Success else theme.Warning)
                        theme.SurfaceRaised
                    if task.Mode = QuickEditTask && not patch.Applied then
                        textButton theme "Aplicar archivo" (not task.Candidate.Running) (fun () ->
                            dispatch (ApplyTaskPatch(task.Id, patch.Id))) ] ]

    let private activityColor (theme: Theme) kind =
        match kind with
        | ActivityCommandFailed -> theme.Danger
        | ActivityCommandSucceeded -> theme.Success
        | ActivityCommand -> theme.Info
        | ActivityBuild
        | ActivityTest
        | ActivityFormat
        | ActivityDiagnostics -> theme.Info
        | ActivityInspection -> theme.Accent.Primary
        | ActivityCapture -> theme.Info
        | ActivityEdit -> theme.Warning
        | ActivityRead -> theme.Text.Muted.Color
        | ActivityOther -> theme.Text.Muted.Color

    let private activityRow (theme: Theme) value =
        let info = TaskTypes.activityInfo value

        hstack
            [ gap 8f; widthFill; align Align.Start; shrink 0f ]
            [ vstack [ width 6f; shrink 0f; paddingTop 4f ] [ dot (activityColor theme info.Kind) ]
              vstack
                  [ grow 1f; gap 1f; align Align.Start; shrink 0f ]
                  [ text
                        info.Label
                        [ textStyle
                              { toTextStyle theme.Text.Secondary with
                                  Color = activityColor theme info.Kind
                                  Size = 10f
                                  Bold = true }
                          shrink 0f ]
                    if not (String.IsNullOrWhiteSpace info.Detail) then
                        text
                            info.Detail
                            [ textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Size = 10.5f }
                              textWrap true
                              textAlign TextAlign.Left
                              shrink 0f ] ] ]

    let private diagnosticRow (theme: Theme) (task: StudioTask) (diagnostic: TaskDiagnostic) dispatch =
        let relative =
            if diagnostic.File.StartsWith(task.TaskRoot, StringComparison.Ordinal) then
                Path.GetRelativePath(task.TaskRoot, diagnostic.File)
            else
                diagnostic.File

        let location = sprintf "%s(%d,%d)" relative diagnostic.Line diagnostic.Column

        { button
              ""
              [ widthFill
                shrink 0f
                paddingVertical 3f
                paddingHorizontal 4f
                cornerRadius theme.CornerRadius
                accessibleName (location + " " + diagnostic.Message)
                onClick (fun () -> dispatch (NavigateTo(relative, diagnostic.Line, diagnostic.Column))) ] with
            Text = None
            Children =
                [ vstack
                      [ gap 1f; widthFill; align Align.Start; shrink 0f ]
                      [ monoText theme 9.5f theme.Accent.Primary location
                        text
                            (diagnostic.Code + " · " + diagnostic.Message)
                            [ textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Size = 10f }
                              textWrap true
                              textAlign TextAlign.Left
                              shrink 0f ] ] ] }

    let private validationCard (theme: Theme) (task: StudioTask) (validation: TaskValidation) dispatch =
        vstack
            [ widthFill
              shrink 0f
              gap 5f
              padding 9f
              cornerRadius theme.CornerRadius
              background { Color = theme.SurfaceRaised } ]
            [ hstack
                  [ gap 6f; wrap Wrap.Wrap; widthFill; align Align.Center; shrink 0f ]
                  [ pill
                        theme
                        (if validation.Success then "OK" else "FALLÓ")
                        (if validation.Success then theme.Success else theme.Danger)
                        theme.Surface
                    text
                        validation.Kind
                        [ textStyle
                              { toTextStyle theme.Text.Primary with
                                  Size = 11f
                                  Bold = true }
                          shrink 0f ]
                    vstack [ grow 1f; height 1f; shrink 1f ] []
                    text
                        (TaskTypes.formatDuration validation.DurationMs)
                        [ textStyle
                              { toTextStyle theme.Text.Muted with
                                  Size = 9.5f }
                          shrink 0f ] ]
              bodyText theme validation.Summary
              if not (String.IsNullOrWhiteSpace validation.Command) then
                  monoText theme 9.5f theme.Text.Muted.Color validation.Command
              for diagnostic in validation.Diagnostics |> List.truncate 5 do
                  diagnosticRow theme task diagnostic dispatch ]

    let private evidenceRow (theme: Theme) (path: string) =
        let kind = TaskTypes.evidenceKind path

        let tone =
            match kind with
            | SemanticReport -> theme.Info
            | UiCapture -> theme.Accent.Primary
            | OtherEvidence -> theme.Text.Muted.Color

        let directory = Path.GetDirectoryName path |> Option.ofObj |> Option.defaultValue ""

        hstack
            [ gap 6f; widthFill; align Align.Center; shrink 0f ]
            [ pill theme (TaskTypes.evidenceText kind) tone theme.Surface
              vstack
                  [ grow 1f; gap 1f; align Align.Start; shrink 0f ]
                  [ monoText theme 10f theme.Text.Primary.Color (Path.GetFileName path)
                    if not (String.IsNullOrWhiteSpace directory) then
                        captionText theme directory ] ]

    let private evidenceCard (state: IdeState) (task: StudioTask) dispatch =
        let theme = state.Theme
        let evidence = task.Evidence |> List.distinct

        let groups =
            [ SemanticReport, "Reportes semánticos"
              UiCapture, "Capturas"
              OtherEvidence, "Otros archivos" ]

        vstack
            [ widthFill
              shrink 0f
              gap 6f
              padding 9f
              cornerRadius theme.CornerRadius
              background { Color = theme.SurfaceRaised } ]
            [ if evidence.IsEmpty then
                  captionText
                      theme
                      "Sin evidencia todavía. La inspección semántica y las capturas de la candidata aparecen acá."
              for kind, title in groups do
                  let items = evidence |> List.filter (fun path -> TaskTypes.evidenceKind path = kind)

                  if not items.IsEmpty then
                      text
                          title
                          [ textStyle
                                { toTextStyle theme.Text.Muted with
                                    Size = 9.5f
                                    Bold = true }
                            shrink 0f ]

                      for path in items do
                          evidenceRow theme path
              if task.TaskRoot <> "" then
                  hstack
                      [ gap 4f; shrink 0f ]
                      [ textButton theme "Capturar UI" (not task.Candidate.Running) (fun () ->
                            dispatch (CaptureTask task.Id)) ] ]

    let private candidateCard (state: IdeState) (task: StudioTask) dispatch =
        let theme = state.Theme
        let candidate = task.Candidate

        let projectName =
            if String.IsNullOrWhiteSpace candidate.Project then
                "Candidata sin configurar"
            else
                Path.GetFileName candidate.Project

        let status =
            if candidate.Running then
                pill theme "en ejecución" theme.Warning theme.Surface
            else
                match candidate.LastExitCode with
                | Some 0 -> pill theme "OK" theme.Success theme.Surface
                | Some code -> pill theme (sprintf "código %d" code) theme.Danger theme.Surface
                | None -> pill theme "sin ejecutar" theme.Text.Muted.Color theme.Surface

        card
            theme
            [ hstack
                  [ gap 6f; wrap Wrap.Wrap; widthFill; align Align.Center; shrink 0f ]
                  [ text
                        projectName
                        [ textStyle
                              { toTextStyle theme.Text.Primary with
                                  Size = 11.5f
                                  Bold = true }
                          shrink 0f ]
                    status ]
              match Path.GetDirectoryName candidate.Project |> Option.ofObj with
              | Some directory when not (String.IsNullOrWhiteSpace directory) ->
                  monoText theme 9.5f theme.Text.Muted.Color directory
              | _ -> ()

              hstack
                  [ gap 4f; wrap Wrap.Wrap; shrink 0f ]
                  [ if candidate.Running then
                        dangerButton theme "Detener candidata" true (fun () -> dispatch (StopTaskCandidate task.Id))
                    else
                        actionButton theme "Iniciar candidata" (task.TaskRoot <> "") (fun () ->
                            dispatch (RunTaskCandidate task.Id)) ] ]

    let private metricCard (theme: Theme) (caption: string) value detail =
        vstack
            [ grow 1f
              shrink 0f
              gap 2f
              padding 8f
              cornerRadius theme.CornerRadius
              background { Color = theme.SurfaceRaised }
              align Align.Start ]
            [ text
                  (caption.ToUpperInvariant())
                  [ textStyle
                        { toTextStyle theme.Text.Muted with
                            Size = 9f
                            Bold = true }
                    shrink 0f ]
              text
                  value
                  [ textStyle
                        { toTextStyle theme.Text.Primary with
                            Size = 14f
                            Bold = true }
                    shrink 0f ]
              captionText theme detail ]

    let private headerCard (state: IdeState) (task: StudioTask) =
        let theme = state.Theme

        let credential =
            state.Assistant.KeyStatus
            |> Option.defaultValue "sin verificar: guardá la API key arriba"

        let workspaceLabel = if task.Branch = "" then "Workspace" else "Worktree"

        card
            theme
            [ hstack
                  [ gap 6f; wrap Wrap.Wrap; widthFill; align Align.Center; shrink 0f ]
                  [ text
                        task.Title
                        [ textStyle
                              { toTextStyle theme.Text.Primary with
                                  Size = 18f
                                  Bold = true }
                          textWrap true
                          textAlign TextAlign.Left
                          shrink 0f ]
                    statusPill theme task.Status
                    modePill theme task.Mode ]
              hstack
                  [ gap 10f; wrap Wrap.Wrap; widthFill; shrink 0f ]
                  [ hstack
                        [ gap 4f; align Align.Center; shrink 0f ]
                        [ text
                              "PROVEEDOR"
                              [ textStyle
                                    { toTextStyle theme.Text.Muted with
                                        Size = 9f
                                        Bold = true }
                                shrink 0f ]
                          text
                              "DeepSeek"
                              [ textStyle
                                    { toTextStyle theme.Text.Secondary with
                                        Size = 10.5f }
                                shrink 0f ] ]
                    hstack
                        [ gap 4f; align Align.Center; shrink 0f ]
                        [ text
                              "MODELO"
                              [ textStyle
                                    { toTextStyle theme.Text.Muted with
                                        Size = 9f
                                        Bold = true }
                                shrink 0f ]
                          text
                              task.Model
                              [ textStyle
                                    { toTextStyle theme.Text.Secondary with
                                        Size = 10.5f }
                                shrink 0f ] ] ]
              hstack
                  [ gap 4f; widthFill; align Align.Start; shrink 0f ]
                  [ vstack
                        [ width 6f; shrink 0f; paddingTop 4f ]
                        [ dot (credentialColor theme state.Assistant.KeyStatus) ]
                    text
                        credential
                        [ textStyle
                              { toTextStyle theme.Text.Secondary with
                                  Size = 10.5f }
                          textWrap true
                          textAlign TextAlign.Left
                          grow 1f ] ]
              vstack
                  [ gap 1f; widthFill; shrink 0f ]
                  [ text
                        (workspaceLabel.ToUpperInvariant())
                        [ textStyle
                              { toTextStyle theme.Text.Muted with
                                  Size = 9f
                                  Bold = true }
                          shrink 0f ]
                    monoText theme 9.5f theme.Text.Muted.Color task.TaskRoot
                    if task.Branch <> "" then
                        monoText theme 9.5f theme.Text.Muted.Color task.Branch ] ]

    let private planCard (state: IdeState) (task: StudioTask) dispatch =
        let theme = state.Theme

        let contextToggle caption enabled key =
            button
                caption
                [ height 24f
                  shrink 0f
                  paddingHorizontal 8f
                  cornerRadius theme.CornerRadius
                  background { Color = if enabled then theme.Accent.Subtle else theme.Surface }
                  border
                      { Width = theme.BorderWidth
                        Color =
                          if enabled then
                              theme.Accent.Primary
                          else
                              theme.Chrome.Border }
                  textStyle
                      { toTextStyle theme.Text.Secondary with
                          Size = 10.5f
                          Color =
                              if enabled then
                                  theme.Text.Primary.Color
                              else
                                  theme.Text.Muted.Color }
                  onClick (fun () -> dispatch (ToggleTaskContext key)) ]

        card
            theme
            [ field theme "Objetivo" task.Objective
              field theme "Aceptación" task.Acceptance
              divider theme
              inputLabel theme "Contexto de la próxima ejecución"
              hstack
                  [ gap 4f; wrap Wrap.Wrap; shrink 0f ]
                  [ contextToggle "Build/tests" state.TaskContext.IncludeValidations "validations"
                    contextToggle "Diff" state.TaskContext.IncludeDiff "diff"
                    contextToggle "Archivo activo" state.TaskContext.IncludeActiveFile "file" ]
              captionText
                  theme
                  "El agente recibe el contexto marcado antes de empezar. Build, tests e inspección se ejecutan desde la tarea." ]

    let private detailView (task: StudioTask) (state: IdeState) dispatch =
        let theme = state.Theme
        let active = TaskTypes.isActive task.Status

        let actions =
            hstack
                [ gap 6f; wrap Wrap.Wrap; widthFill; justify Justify.Start; shrink 0f ]
                [ if active then
                      dangerButton theme "Detener" true (fun () -> dispatch (StopTask task.Id))
                  else
                      primaryButton theme "Iniciar / continuar" (TaskTypes.canStart task.Status) (fun () ->
                          dispatch (StartTask task.Id))

                  actionButton theme "Validar" (not active) (fun () -> dispatch (ValidateTask task.Id))
                  actionButton theme "Revisar diff" true (fun () -> dispatch (ReviewTaskDiff task.Id))
                  if task.Mode = WorktreeTask && task.Status <> TaskStatus.Completed then
                      actionButton theme "Aplicar a main" (not active && task.TaskRoot <> "") (fun () ->
                          dispatch (ApplyTask task.Id))
                  if task.Mode = WorktreeTask && task.Status = TaskStatus.Completed then
                      actionButton theme "Deshacer aplicación" (not active) (fun () -> dispatch (RevertTask task.Id))
                  dangerButton theme "Descartar" (not active) (fun () -> dispatch (DiscardTask task.Id)) ]

        let activity = task.Activity |> List.rev |> List.truncate 24 |> List.rev

        let activityDetail =
            if task.Activity.Length > activity.Length then
                Some(sprintf "últimos %d de %d" activity.Length task.Activity.Length)
            else
                Some(countLabel task.Activity.Length "evento" "eventos")

        let validations = task.Validations |> List.rev |> List.truncate 6 |> List.rev

        let validationDetail =
            if task.Validations.IsEmpty then
                None
            elif task.Validations.Length > validations.Length then
                Some(sprintf "últimas %d de %d" validations.Length task.Validations.Length)
            else
                Some(countLabel validations.Length "validación" "validaciones")

        let evidence = task.Evidence |> List.distinct

        let evidenceDetail =
            if evidence.IsEmpty then
                None
            else
                Some(countLabel evidence.Length "archivo" "archivos")

        let duration =
            if active && task.DurationMs <= 0L then
                "en curso"
            else
                TaskTypes.formatDuration task.DurationMs

        vstack
            [ widthFill; align Align.Start; gap 12f; padding 14f; shrink 0f ]
            [ headerCard state task
              match task.Error with
              | Some error ->
                  banner
                      theme
                      (if task.Status = TaskStatus.Failed then
                           theme.Danger
                       else
                           theme.Warning)
                      error
              | None -> ()
              if not (String.IsNullOrWhiteSpace state.TaskMessage) then
                  infoBanner theme state.TaskMessage
              actions
              sectionHeader theme "Plan" None
              planCard state task dispatch
              sectionHeader theme "Actividad" activityDetail
              card
                  theme
                  [ if activity.IsEmpty then
                        captionText theme "Sin actividad registrada todavía."
                    for item in activity do
                        activityRow theme item ]
              sectionHeader theme "Cambios" (Some(countLabel task.Patches.Length "patch" "patches"))
              if task.Patches.IsEmpty then
                  card theme [ captionText theme "Sin patches de archivo. Revisá el diff para cambios de diseño." ]
              else
                  card
                      theme
                      [ for patch in task.Patches do
                            patchCard theme task patch dispatch ]
              sectionHeader theme "Validaciones" validationDetail
              if validations.IsEmpty then
                  card theme [ captionText theme "Sin validaciones todavía. Validar ejecuta build y tests." ]
              else
                  vstack
                      [ widthFill; gap 6f; shrink 0f ]
                      [ for validation in validations do
                            validationCard theme task validation dispatch ]
              sectionHeader theme "Evidencia" evidenceDetail
              evidenceCard state task dispatch
              sectionHeader theme "Candidata" None
              candidateCard state task dispatch
              hstack
                  [ gap 6f; widthFill; shrink 0f ]
                  [ metricCard
                        theme
                        "Rondas"
                        (sprintf "%d/%d" task.Rounds state.TaskLimits.MaxRounds)
                        "límite de la tarea"
                    metricCard
                        theme
                        "Tokens"
                        (sprintf
                            "%s/%s"
                            (TaskTypes.formatTokens task.OutputTokens)
                            (TaskTypes.formatTokens state.TaskLimits.MaxOutputTokens))
                        (sprintf "entrada %s" (TaskTypes.formatTokens task.InputTokens))
                    metricCard theme "Duración" duration "desde la creación" ] ]

    let sessions (state: IdeState) (dispatch: IdeMsg -> unit) = taskList state dispatch

    let chat (state: IdeState) (dispatch: IdeMsg -> unit) =
        let theme = state.Theme

        let selected =
            state.SelectedTaskId
            |> Option.bind (fun id -> state.Tasks |> List.tryFind (fun task -> task.Id = id))

        let header =
            hstack
                [ height theme.Metrics.PanelHeaderHeight
                  widthFill
                  shrink 0f
                  paddingHorizontal 10f
                  gap 6f
                  align Align.Center
                  background { Color = theme.Surface }
                  border
                      { Width = theme.BorderWidth
                        Color = theme.Chrome.Border } ]
                [ text
                      "AGENTE"
                      [ textStyle
                            { toTextStyle theme.Text.Primary with
                                Size = 12f
                                Bold = true }
                        shrink 0f ]
                  match selected with
                  | Some task -> statusPill theme task.Status
                  | None -> pill theme "sin sesión" theme.Text.Muted.Color theme.SurfaceRaised
                  vstack [ grow 1f; height 1f; shrink 1f ] []
                  text
                      (selected
                       |> Option.map (fun task -> task.Title)
                       |> Option.defaultValue "Nueva sesión")
                      [ textStyle
                            { toTextStyle theme.Text.Secondary with
                                Size = 10.5f }
                        textWrap true
                        shrink 1f ]
                  { button
                        ""
                        [ width 20f
                          height 20f
                          padding 0f
                          accessibleName "Ocultar chat"
                          onClick (fun () -> dispatch ToggleAgentPanel) ] with
                      Text = None
                      Children = [ StudioIcon.create CloseIcon theme.Text.Muted.Color [ width 11f; height 11f ] ] } ]

        let empty =
            vstack
                [ grow 1f
                  widthFill
                  heightFill
                  padding 24f
                  gap 8f
                  align Align.Center
                  justify Justify.Center ]
                [ text
                      "Hablale al agente"
                      [ textStyle
                            { toTextStyle theme.Text.Primary with
                                Size = 18f
                                Bold = true } ]
                  captionText
                      theme
                      "El agente edita el workspace, ejecuta build/tests y abre los archivos que modifica. Podés aislarlo en un worktree desde Avanzado." ]

        let notice =
            match state.TaskError, state.TaskMessage with
            | Some error, _ ->
                [ text
                      error
                      [ widthFill
                        textStyle
                            { toTextStyle theme.Text.Secondary with
                                Color = theme.Danger }
                        textWrap true
                        shrink 0f ] ]
            | None, message when not (String.IsNullOrWhiteSpace message) ->
                [ text
                      message
                      [ widthFill
                        textStyle
                            { toTextStyle theme.Text.Muted with
                                Size = 9.5f }
                        textWrap true
                        shrink 0f ] ]
            | _ -> []

        let submitPrompt () =
            if not state.TaskBusy && not (String.IsNullOrWhiteSpace state.TaskDraft.Objective) then
                match selected with
                | Some task -> dispatch (TaskFollowUpPrompt(task.Id, state.TaskDraft.Objective))
                | None ->
                    dispatch (TaskDraftAutoStartChanged true)
                    dispatch CreateTask

        let running =
            state.TaskBusy
            || (selected |> Option.exists (fun task -> TaskTypes.isActive task.Status))

        let iconControl icon label backgroundColor isEnabled action =
            let button =
                button
                    ""
                    [ width 38f
                      height 40f
                      shrink 0f
                      cornerRadius theme.CornerRadius
                      background { Color = backgroundColor }
                      enabled isEnabled
                      accessibleName label
                      onClick (fun () ->
                          if isEnabled then
                              action ()) ]

            { button with
                Text = None
                Children =
                    [ StudioIcon.create
                          icon
                          (if icon = PauseIcon then
                               theme.Text.Primary.Color
                           else
                               theme.Text.OnAccent.Color)
                          [ width 17f; height 17f; shrink 0f ] ] }

        let composer =
            hstack
                [ widthFill
                  shrink 0f
                  padding 10f
                  gap 7f
                  align Align.Center
                  background { Color = theme.Surface }
                  border
                      { Width = theme.BorderWidth
                        Color = theme.Chrome.Border } ]
                [ TextInput.create
                      theme
                      state.TaskDraft.Objective
                      (if selected.IsSome then
                           "Seguí la sesión…"
                       else
                           "Pedile algo al agente…")
                      [ key "task.quick"
                        grow 1f
                        height 40f
                        enabled (not running)
                        onSubmit submitPrompt ]
                      (TaskDraftObjectiveChanged >> dispatch)
                  iconControl
                      (if running then PauseIcon else SendIcon)
                      (if running then "Pausar" else "Enviar")
                      (if running then
                           theme.Accent.Subtle
                       else
                           theme.Accent.Primary)
                      (if running then
                           selected.IsSome
                       else
                           not (String.IsNullOrWhiteSpace state.TaskDraft.Objective))
                      (fun () ->
                          if running then
                              selected |> Option.iter (fun task -> dispatch (StopTask task.Id))
                          else
                              submitPrompt ()) ]

        vstack
            [ grow 1f; widthFill; heightFill; background { Color = theme.Chrome.Canvas } ]
            [ header
              if not notice.IsEmpty then
                  vstack [ widthFill; shrink 0f; paddingHorizontal 10f; paddingVertical 5f; gap 3f ] notice
              ScrollContainer.create
                  theme
                  [ key "task.chat"
                    grow 1f
                    widthFill
                    heightFill
                    direction Direction.Column
                    overflow Overflow.Scroll ]
                  [ match selected with
                    | Some task -> detailView task state dispatch
                    | None -> empty ]
              composer ]
