namespace Fenix.IDE

open System
open Fenix.Ai

type TaskMode =
    | WorktreeTask
    | QuickEditTask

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

module TaskTypes =
    let modeText mode =
        match mode with
        | WorktreeTask -> "worktree"
        | QuickEditTask -> "edición rápida"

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
        | _ -> WorktreeTask

    let modeToText mode =
        match mode with
        | WorktreeTask -> "worktree"
        | QuickEditTask -> "quick"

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
