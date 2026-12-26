namespace Fenix.Platform

open System.Threading.Tasks

/// A kind of file a dialog offers: its name and its extensions without the dot. No extensions means any file.
type FileFilter =
    { Name: string
      Extensions: string list }

type FileDialogKind =
    | OpenFile
    | OpenFiles
    | OpenFolder
    | SaveFile

type FileDialogRequest =
    {
        Kind: FileDialogKind
        Filters: FileFilter list
        /// Where the dialog starts: a folder, or a file to suggest when saving.
        Location: string option
    }

type FileDialogResult =
    /// Full paths, never empty. A saved name comes as the user wrote it, which may lack the extension.
    | Chosen of string list
    | Cancelled
    /// The system has no dialog to show, and why.
    | Unavailable of string

/// The system's own dialogs to choose files. The window keeps running while one is open.
type IFileDialogs =
    abstract member Show: FileDialogRequest -> Task<FileDialogResult>

module FileDialogs =
    /// For platforms without dialogs.
    let unavailable (reason: string) : IFileDialogs =
        { new IFileDialogs with
            member _.Show _ = Task.FromResult(Unavailable reason) }
