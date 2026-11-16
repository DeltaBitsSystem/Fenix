namespace Fenix.IDE

open System
open System.IO
open Fenix.Ai

type TaskMode =
    | WorktreeTask
    | QuickEditTask
    | LiveTask

type TaskStatus =
    | Draft
    | Preparing
    | Running
    | Validating
    | Review
    | Completed
    | Failed
    | Cancelled
    | Discarded

type TaskPatch =
    { Id: Guid
      Path: string
      Original: string option
      Content: string
      Reason: string
      Applied: bool }

type TaskDiagnostic =
    { File: string
      Line: int
      Column: int
      Severity: string
      Code: string
      Message: string }

type TaskValidation =
    { Kind: string
      Command: string
      ExitCode: int
      Success: bool
      Summary: string
      OutputTail: string
      Diagnostics: TaskDiagnostic list
      DurationMs: int64 }

type TaskCandidate =
    { Project: string
      Arguments: string list
      Running: bool
      LastExitCode: int option
      Evidence: string list }

type StudioTask =
    { Id: Guid
      Title: string
      Objective: string
      Acceptance: string
      Model: string
      Mode: TaskMode
      Status: TaskStatus
      Workspace: string
      RepositoryRoot: string
      ProjectRelative: string
      TaskRoot: string
      Branch: string
      BaseRef: string
      Candidate: TaskCandidate
      CreatedAt: DateTimeOffset
      UpdatedAt: DateTimeOffset
      Transcript: string
      Activity: string list
      Messages: ChatMessage list
      Patches: TaskPatch list
      Validations: TaskValidation list
      Evidence: string list
      Rounds: int
      InputTokens: int
      OutputTokens: int
      DurationMs: int64
      Error: string option }

type TaskEvent =
    | TaskText of string
    | TaskActivity of string
    | TaskPatchReady of TaskPatch
    | TaskValidationReady of TaskValidation
    | TaskUsage of Usage
    | TaskStatusChanged of TaskStatus
    | TaskCandidateChanged of TaskCandidate
    | TaskEvidence of string
    | TaskDesignChanged of path: string * document: string

type TaskActivityKind =
    | ActivityRead
    | ActivityEdit
    | ActivityCommand
    | ActivityCommandSucceeded
    | ActivityCommandFailed
    | ActivityBuild
    | ActivityTest
    | ActivityFormat
    | ActivityDiagnostics
    | ActivityInspection
    | ActivityCapture
    | ActivityOther

type TaskActivityInfo =
    { Kind: TaskActivityKind
      Label: string
      Detail: string }

type TaskEvidenceKind =
    | SemanticReport
    | UiCapture
    | OtherEvidence

type CredentialState =
    | CredentialUnchecked
    | CredentialWorking
    | CredentialPresent
    | CredentialMissing

module TaskTypes =
    let modeText mode =
        match mode with
        | WorktreeTask -> "worktree"
        | QuickEditTask -> "edición rápida"
        | LiveTask -> "en vivo"

    let statusText status =
        match status with
        | Draft -> "borrador"
        | Preparing -> "preparando"
        | Running -> "trabajando"
        | Validating -> "validando"
        | Review -> "revisión"
        | Completed -> "terminada"
        | Failed -> "falló"
        | Cancelled -> "cancelada"
        | Discarded -> "descartada"

    let modeOfText (value: string) =
        match value.Trim().ToLowerInvariant() with
        | "quick"
        | "quickedit"
        | "edición rápida" -> QuickEditTask
        | "live"
        | "envivo"
        | "en vivo" -> LiveTask
        | _ -> WorktreeTask

    let modeToText mode =
        match mode with
        | WorktreeTask -> "worktree"
        | QuickEditTask -> "quick"
        | LiveTask -> "live"

    let statusOfText (value: string) =
        match value.Trim().ToLowerInvariant() with
        | "preparing" -> Preparing
        | "running" -> Running
        | "validating" -> Validating
        | "review" -> Review
        | "completed" -> Completed
        | "failed" -> Failed
        | "cancelled" -> Cancelled
        | "discarded" -> Discarded
        | _ -> Draft

    let statusToText status =
        match status with
        | Draft -> "draft"
        | Preparing -> "preparing"
        | Running -> "running"
        | Validating -> "validating"
        | Review -> "review"
        | Completed -> "completed"
        | Failed -> "failed"
        | Cancelled -> "cancelled"
        | Discarded -> "discarded"

    let isActive status =
        match status with
        | Preparing
        | Running
        | Validating -> true
        | Draft
        | Review
        | Completed
        | Failed
        | Cancelled
        | Discarded -> false

    let canStart status =
        match status with
        | Draft
        | Review
        | Failed
        | Cancelled -> true
        | Preparing
        | Running
        | Validating
        | Completed
        | Discarded -> false

    let private afterPrefix (prefix: string) (value: string) = value.Substring(prefix.Length).Trim()

    let private startsWith (prefix: string) (value: string) =
        value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)

    let private isInspectionTool (name: string) =
        name.Contains("inspect", StringComparison.OrdinalIgnoreCase)

    let activityInfo (value: string) : TaskActivityInfo =
        let value = if isNull value then "" else value.Trim()

        let info kind label detail =
            { Kind = kind
              Label = label
              Detail = detail }

        if startsWith "Comando falló:" value then
            let detail = afterPrefix "Comando falló:" value
            info ActivityCommandFailed "Comando falló" detail
        elif startsWith "Comando OK:" value then
            let name = afterPrefix "Comando OK:" value

            if isInspectionTool name then
                info ActivityInspection "Inspección OK" name
            else
                info ActivityCommandSucceeded "Comando OK" name
        elif startsWith "Comando:" value then
            let name = afterPrefix "Comando:" value

            if isInspectionTool name then
                info ActivityInspection "Inspección" name
            else
                info ActivityCommand "Comando" name
        elif startsWith "Leer:" value then
            info ActivityRead "Leer" (afterPrefix "Leer:" value)
        elif startsWith "Patch:" value then
            info ActivityEdit "Patch" (afterPrefix "Patch:" value)
        elif startsWith "Crear:" value then
            info ActivityEdit "Crear" (afterPrefix "Crear:" value)
        elif startsWith "Borrar:" value then
            info ActivityEdit "Borrar" (afterPrefix "Borrar:" value)
        elif startsWith "Mover:" value then
            info ActivityEdit "Mover" (afterPrefix "Mover:" value)
        elif startsWith "Renombrar símbolo:" value then
            info ActivityEdit "Renombrar" (afterPrefix "Renombrar símbolo:" value)
        elif startsWith "Propuesta pendiente:" value then
            info ActivityEdit "Propuesta" (afterPrefix "Propuesta pendiente:" value)
        elif startsWith "Aplicado:" value then
            info ActivityEdit "Aplicado" (afterPrefix "Aplicado:" value)
        elif startsWith "Deshecho:" value then
            info ActivityEdit "Deshecho" (afterPrefix "Deshecho:" value)
        elif value = "Build" then
            info ActivityBuild "Build" "Validación de compilación"
        elif value = "Tests" then
            info ActivityTest "Tests" "Validación de tests"
        elif value = "Formato" then
            info ActivityFormat "Formato" "Validación de estilo"
        elif startsWith "FCS diagnostics" value then
            info ActivityDiagnostics "Diagnóstico FCS" "Chequeo semántico"
        elif startsWith "Captura de UI" value then
            info ActivityCapture "Captura" "Evidencia visual"
        else
            info ActivityOther "Actividad" value

    let evidenceKind (path: string) : TaskEvidenceKind =
        match Path.GetExtension(path).ToLowerInvariant() with
        | ".json" -> SemanticReport
        | ".ppm"
        | ".png"
        | ".jpg"
        | ".jpeg"
        | ".webp" -> UiCapture
        | _ -> OtherEvidence

    let evidenceText kind =
        match kind with
        | SemanticReport -> "reporte semántico"
        | UiCapture -> "captura"
        | OtherEvidence -> "archivo"

    let formatDuration (milliseconds: int64) =
        if milliseconds < 1000L then
            sprintf "%d ms" milliseconds
        elif milliseconds < 60_000L then
            sprintf "%.1f s" (float milliseconds / 1000.0)
        else
            let totalSeconds = milliseconds / 1000L
            sprintf "%d min %02d s" (totalSeconds / 60L) (totalSeconds % 60L)

    let formatTokens value =
        if value >= 1_000_000 then
            sprintf "%.1fM" (float value / 1_000_000.0)
        elif value >= 1_000 then
            sprintf "%.1fk" (float value / 1_000.0)
        else
            string value

module CredentialState =
    let ofStatus (status: string option) =
        match status with
        | None -> CredentialUnchecked
        | Some value ->
            let text = value.ToLowerInvariant()

            if
                text.Contains "comprobando"
                || text.Contains "probando"
                || text.Contains "guardando"
                || text.Contains "borrando"
            then
                CredentialWorking
            elif
                text.Contains "no hay"
                || text.Contains "falta"
                || text.Contains "no es válida"
                || text.Contains "no se pudo"
                || text.Contains "error"
                || text.Contains "inválida"
            then
                CredentialMissing
            elif
                text.Contains "presente"
                || text.Contains "usando"
                || text.Contains " ok"
                || text.Contains "guardada"
            then
                CredentialPresent
            else
                CredentialUnchecked

    let text state =
        match state with
        | CredentialUnchecked -> "sin verificar"
        | CredentialWorking -> "verificando"
        | CredentialPresent -> "configurada"
        | CredentialMissing -> "revisar"
