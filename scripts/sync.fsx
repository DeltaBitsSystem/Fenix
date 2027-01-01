// Takes the Fenix commits made here, or inside a game's external/Fenix, to every game of this computer.
//
//   dotnet fsi scripts/sync.fsx                    from Fenix
//   dotnet fsi external/Fenix/scripts/sync.fsx     from a game
//
// 1. Puts the commits on top of the main of the Fenix folder and runs scripts/gates.sh, GPU suites included.
// 2. Moves the main of the Fenix folder to them.
// 3. In each game beside it, moves external/Fenix, runs the game's own check and commits the new pin. A game whose
//    check fails goes back to the Fenix it had; the one the command ran from stays on the new one, to be fixed.
//
// A game joins with one line in its .gitmodules, under its Fenix submodule:
//
//   check = the command that must pass
//
// Nothing is pushed. What already passed is not run again. One game runs at a time: two programs on one GPU can take
// the driver down.

open System
open System.Diagnostics
open System.IO

exception Stop of string

let stop reason = raise (Stop reason)

let start (folder: string) (file: string) (arguments: string list) capture =
    let info =
        ProcessStartInfo(file, WorkingDirectory = folder, UseShellExecute = false)

    info.RedirectStandardOutput <- capture
    info.RedirectStandardError <- capture
    info.Environment["FENIX_GPU_SMOKE"] <- "1"
    arguments |> List.iter info.ArgumentList.Add
    use child = Process.Start info

    if capture then
        let error = child.StandardError.ReadToEndAsync()
        let output = child.StandardOutput.ReadToEnd()
        child.WaitForExit()
        child.ExitCode, output.Trim(), error.Result.Trim()
    else
        child.WaitForExit()
        child.ExitCode, "", ""

let tryGit folder arguments =
    match start folder "git" arguments true with
    | 0, output, _ -> Some output
    | _ -> None

let git folder arguments =
    match start folder "git" arguments true with
    | 0, output, _ -> output
    | _, output, error ->
        let command = String.concat " " arguments
        stop $"git {command} failed in {folder}:\n{output}\n{error}"

/// Git's own bash: on Windows a bare `bash` can be the one of WSL.
let bash =
    if OperatingSystem.IsWindows() then
        let beside =
            Path.Combine(git "." [ "--exec-path" ], "..", "..", "..", "bin", "bash.exe")

        Path.GetFullPath beside
    else
        "bash"

let run folder command =
    let code, _, _ = start folder bash [ "-c"; command ] false
    code = 0

let short (commit: string) = commit.Substring(0, 9)
let head folder = git folder [ "rev-parse"; "HEAD" ]

let holds folder commit =
    (tryGit folder [ "merge-base"; "--is-ancestor"; commit; "HEAD" ]).IsSome

let isChanged folder untracked =
    git
        folder
        [ "status"
          "--porcelain"
          "--ignore-submodules=all"
          $"--untracked-files={untracked}" ]
    <> ""

/// The content that last passed its check, kept inside the folder's git directory.
module Passed =
    let private file folder =
        Path.Combine(git folder [ "rev-parse"; "--absolute-git-dir" ], "fenix-sync-passed")

    let private content folder =
        git folder [ "rev-parse"; "HEAD^{tree}" ]

    let has folder =
        File.Exists(file folder) && File.ReadAllText(file folder) = content folder

    let note folder =
        File.WriteAllText(file folder, content folder)

type Game =
    { Name: string
      Folder: string
      Fenix: string
      Path: string
      Check: string option }

let games projects =
    [ for folder in Directory.GetDirectories projects |> Array.sort do
          let modules = Path.Combine(folder, ".gitmodules")

          if File.Exists modules then
              let value key =
                  tryGit folder [ "config"; "-f"; ".gitmodules"; "--get"; key ]

              let sections =
                  tryGit
                      folder
                      [ "config"
                        "-f"
                        ".gitmodules"
                        "--name-only"
                        "--get-regexp"
                        @"^submodule\..*\.path$" ]
                  |> Option.defaultValue ""

              for key in sections.Split('\n', StringSplitOptions.RemoveEmptyEntries) do
                  let section = key.Trim().Substring(0, key.Trim().Length - ".path".Length)
                  let path = (value $"{section}.path").Value

                  if Path.GetFileName path = "Fenix" then
                      { Name = Path.GetFileName folder
                        Folder = folder
                        Fenix = Path.Combine(folder, path)
                        Path = path
                        Check = value $"{section}.check" } ]

/// Puts the commits of `source` on top of the main of `hub`, tests them and moves that main to them.
let publish hub source =
    let isHub = Path.GetFullPath hub = Path.GetFullPath source

    if isChanged source "normal" then
        stop $"{source} has changes without a commit."

    if git hub [ "branch"; "--show-current" ] <> "main" then
        stop $"{hub} is not on main."

    if not isHub then
        git source [ "fetch"; "--quiet"; hub; "main" ] |> ignore
        let theirs = git source [ "rev-parse"; "FETCH_HEAD" ]

        if not (holds source theirs) then
            printfn "Fenix's main moved on: putting the commits of %s on top of it." source

            if (tryGit source [ "rebase"; "--quiet"; theirs ]).IsNone then
                tryGit source [ "rebase"; "--abort" ] |> ignore

                stop
                    $"The commits of {source} conflict with the main of {hub}. Run `git rebase {short theirs}` there and try again."

    if Passed.has source then
        printfn "Fenix %s already passed its gates." (short (head source))
    else
        printfn "Testing Fenix %s" (short (head source))

        if not (run source "scripts/gates.sh") then
            stop "Fenix does not pass its gates. Nothing was moved."

        Passed.note source

    let commit = head source

    if not isHub then
        git hub [ "fetch"; "--quiet"; source; commit ] |> ignore
        git hub [ "merge"; "--ff-only"; "--quiet"; commit ] |> ignore

        if not (isChanged hub "normal") then
            Passed.note hub

    commit

type Outcome =
    | Moved of string
    | Same
    | Skipped of string
    | Failed of string

let update hub source commit game =
    let isSource = Path.GetFullPath game.Fenix = Path.GetFullPath source
    let pinned = tryGit game.Folder [ "rev-parse"; $"HEAD:{game.Path}" ]

    match game.Check with
    | None -> Skipped $"its .gitmodules has no `check` for {game.Path}"
    | _ when
        (tryGit game.Fenix [ "rev-parse"; "--show-toplevel" ]
         |> Option.map Path.GetFileName)
        <> Some "Fenix"
        ->
        Skipped $"{game.Path} is empty; run `git submodule update --init`"
    | _ when git game.Folder [ "branch"; "--show-current" ] = "" -> Skipped "it is not on a branch"
    | _ when isChanged game.Folder "no" -> Skipped "it has changes without a commit"
    | _ when isChanged game.Fenix "normal" -> Skipped $"{game.Path} has changes without a commit"
    | Some check ->
        git game.Fenix [ "fetch"; "--quiet"; hub; "main" ] |> ignore
        let before = head game.Fenix

        if (tryGit game.Fenix [ "merge-base"; "--is-ancestor"; before; commit ]).IsNone then
            Skipped $"{game.Path} has commits that Fenix's main lacks; run the command from there"
        elif pinned = Some commit && before = commit && Passed.has game.Folder then
            Same
        else
            let moveTo target =
                git game.Fenix [ "checkout"; "--quiet"; "-B"; "main"; target ] |> ignore

            moveTo commit
            printfn "\nTesting %s with Fenix %s" game.Name (short commit)

            if not (run game.Folder check) then
                if not isSource then
                    moveTo before

                Failed check
            else
                if pinned <> Some commit then
                    let news =
                        match pinned with
                        | Some old ->
                            tryGit game.Fenix [ "log"; "--reverse"; "--format=* %s"; $"{old}..{commit}" ]
                            |> Option.defaultValue ""
                        | None -> ""

                    git
                        game.Folder
                        [ "commit"
                          "--quiet"
                          "-m"
                          $"build(fenix): move to {short commit}"
                          "-m"
                          news
                          "--"
                          game.Path ]
                    |> ignore

                Passed.note game.Folder

                if pinned = Some commit then
                    Same
                else
                    Moved(git game.Folder [ "branch"; "--show-current" ])

let sync () =
    let source = git __SOURCE_DIRECTORY__ [ "rev-parse"; "--show-toplevel" ]

    let hub =
        match git source [ "rev-parse"; "--show-superproject-working-tree" ] with
        | "" -> source
        | game -> Path.Combine(Path.GetDirectoryName game, "Fenix")

    if not (Directory.Exists(Path.Combine(hub, ".git"))) then
        stop $"Fenix must be beside the games, at {hub}."

    if (tryGit hub [ "var"; "GIT_COMMITTER_IDENT" ]).IsNone then
        stop "Git does not know who commits: set user.name and user.email."

    let commit = publish hub source

    let outcomes =
        [ for game in games (Path.GetDirectoryName(Path.GetFullPath hub)) ->
              game,
              try
                  update hub source commit game
              with Stop reason ->
                  Failed reason ]

    printfn "\nFenix %s" (short commit)

    for game, outcome in outcomes do
        match outcome with
        | Moved branch -> printfn "  %s: passed and committed on %s" game.Name branch
        | Same -> printfn "  %s: already there" game.Name
        | Skipped reason -> printfn "  %s: SKIPPED, %s" game.Name reason
        | Failed reason -> printfn "  %s: FAILED, %s" game.Name reason

    if outcomes |> List.exists (fun (_, outcome) -> outcome.IsFailed) then
        1
    else
        0

try
    exit (sync ())
with Stop reason ->
    eprintfn "%s" reason
    exit 1
