// Generates src/Fenix.Icons/TablerIcons.fs from Tabler Icons (MIT), pinned below.
//
//   dotnet fsi scripts/generate-icons.fsx
//
// Tabler draws 2-unit strokes on a 24-unit grid with round caps and joins, which is how `Icon.ofSvg` strokes a glyph,
// so the icons render as designed. A name under "filled/" is drawn filled. Each case of `IconKind` is the Tabler name
// in PascalCase (`users-group` is `UsersGroup`, `filled/star` is `StarFilled`), so tabler.io finds any of them. To add
// an icon, add its Tabler name to `icons` and run the script. `own` holds icons Tabler lacks, drawn on its grid.

open System
open System.IO
open System.Net.Http
open System.Text
open System.Text.Json

let version = "3.60.0"

let icons =
    [ "adjustments-horizontal"
      "alert-circle"
      "filled/alert-circle"
      "alert-triangle"
      "align-center"
      "align-justified"
      "align-left"
      "align-right"
      "ambulance"
      "arrow-back-up"
      "arrow-big-up"
      "arrow-down"
      "arrow-forward-up"
      "arrow-left"
      "arrow-merge"
      "arrow-right"
      "arrow-up"
      "arrows-diagonal"
      "arrows-exchange"
      "arrows-exchange-2"
      "arrows-maximize"
      "arrows-sort"
      "arrows-split-2"
      "ball-football"
      "bandage"
      "barbell"
      "battery-vertical-charging"
      "bell"
      "binoculars"
      "blockquote"
      "bold"
      "bolt"
      "bookmark"
      "border-all"
      "border-bottom"
      "border-left"
      "border-none"
      "border-outer"
      "border-right"
      "border-top"
      "box-align-bottom"
      "box-align-top"
      "brain"
      "briefcase"
      "building-bank"
      "building-stadium"
      "cake"
      "calendar"
      "calendar-month"
      "chart-area"
      "chart-area-line"
      "chart-bar"
      "chart-donut"
      "chart-dots"
      "chart-line"
      "chart-pie"
      "check"
      "chevron-down"
      "chevron-left"
      "chevron-right"
      "chevron-up"
      "chevrons-right"
      "circle-arrow-down"
      "circle-arrow-up"
      "circle-caret-right"
      "circle-check"
      "filled/circle-check"
      "circle-x"
      "clear-formatting"
      "clipboard"
      "clipboard-text"
      "clock"
      "clock-hour-4"
      "color-picker"
      "column-insert-left"
      "column-insert-right"
      "column-remove"
      "columns-2"
      "command"
      "copy"
      "currency-dollar"
      "cut"
      "database"
      "decimal"
      "device-floppy"
      "dots-vertical"
      "download"
      "eraser"
      "external-link"
      "eye"
      "eye-off"
      "file"
      "file-export"
      "file-import"
      "file-pencil"
      "file-plus"
      "file-text"
      "filter"
      "filter-off"
      "flag"
      "flag-2"
      "filled/flag"
      "folder"
      "folder-open"
      "hand-stop"
      "heart"
      "heart-handshake"
      "heartbeat"
      "help-circle"
      "highlight"
      "history"
      "home"
      "hourglass"
      "inbox"
      "indent-decrease"
      "indent-increase"
      "info-circle"
      "italic"
      "key"
      "keyboard"
      "language"
      "layout-align-bottom"
      "layout-align-middle"
      "layout-align-top"
      "layout-grid"
      "layout-sidebar"
      "letter-case"
      "line-height"
      "link"
      "link-off"
      "list"
      "list-check"
      "list-details"
      "list-numbers"
      "lock"
      "lock-open"
      "mail"
      "math-function"
      "menu-2"
      "message"
      "message-plus"
      "minus"
      "mood-sad"
      "mood-smile"
      "moon"
      "notes"
      "page-break"
      "paint"
      "palette"
      "pencil"
      "percentage"
      "photo"
      "pilcrow"
      "pin"
      "player-pause"
      "player-play"
      "player-skip-back"
      "player-skip-forward"
      "player-stop"
      "player-track-next"
      "player-track-prev"
      "plug-connected-x"
      "plus"
      "printer"
      "rectangle-vertical"
      "filled/rectangle-vertical"
      "refresh"
      "replace"
      "route"
      "row-insert-bottom"
      "row-insert-top"
      "row-remove"
      "run"
      "school"
      "search"
      "settings"
      "shield"
      "filled/shield"
      "shoe"
      "snowflake"
      "soccer-field"
      "sort-ascending"
      "sort-ascending-letters"
      "sort-descending"
      "sort-descending-letters"
      "speakerphone"
      "star"
      "filled/star"
      "strikethrough"
      "subscript"
      "sum"
      "sun"
      "superscript"
      "table"
      "table-off"
      "tag"
      "target"
      "text-decrease"
      "text-increase"
      "text-size"
      "text-spellcheck"
      "text-wrap"
      "tie"
      "tool"
      "trash"
      "trending-up"
      "trophy"
      "filled/trophy"
      "typography"
      "underline"
      "upload"
      "user"
      "users-group"
      "own/whistle"
      "world"
      "x"
      "zoom-in"
      "zoom-out" ]

/// Icons Tabler has no glyph for, on its grid: 2-unit strokes, round caps, 2 units of margin.
let own =
    Map
        [ "whistle",
          [ "M2 14a6 6 0 1 0 12 0a6 6 0 1 0 -12 0"
            "M8 8h12a1 1 0 0 1 1 1v2a1 1 0 0 1 -1 1h-6.5"
            "M8 14h.01" ] ]

let root = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, ".."))
let cache = Path.Combine(root, "artifacts", "icons", $"tabler-{version}")

let package =
    let marker = Path.Combine(cache, "package", "tabler-nodes-outline.json")

    if not (File.Exists marker) then
        Directory.CreateDirectory cache |> ignore
        use http = new HttpClient()
        let url = $"https://registry.npmjs.org/@tabler/icons/-/icons-{version}.tgz"
        printfn "downloading %s" url
        let archive = Path.Combine(cache, "icons.tgz")
        File.WriteAllBytes(archive, http.GetByteArrayAsync(url).Result)
        use tar = Diagnostics.Process.Start("tar", [| "-xzf"; archive; "-C"; cache |])
        tar.WaitForExit()

        if tar.ExitCode <> 0 then
            failwithf "tar could not extract %s" archive

    Path.Combine(cache, "package")

let nodes (style: string) =
    use doc =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(package, $"tabler-nodes-{style}.json")))

    doc.RootElement.EnumerateObject()
    |> Seq.map (fun icon ->
        let paths =
            [ for node in icon.Value.EnumerateArray() do
                  let tag = node[0].GetString()

                  if tag <> "path" then
                      failwithf "%s: <%s> is not a path; convert it before using this icon" icon.Name tag

                  node[1].GetProperty("d").GetString() ]

        icon.Name, paths)
    |> Map.ofSeq

let outline, filled = nodes "outline", nodes "filled"

type Entry =
    { Case: string
      Name: string
      Paths: string list
      Filled: bool }

let pascal (name: string) =
    name.Split('-')
    |> Array.map (fun part -> string (Char.ToUpperInvariant part[0]) + part.Substring 1)
    |> String.concat ""

let entry (source: string) =
    let lookup (set: Map<string, string list>) name =
        match set.TryFind name with
        | Some paths -> paths
        | None -> failwithf "Tabler %s has no icon %s" version source

    match source.Split('/', 2) with
    | [| "filled"; name |] ->
        { Case = pascal name + "Filled"
          Name = name + "-filled"
          Paths = lookup filled name
          Filled = true }
    | [| "own"; name |] ->
        { Case = pascal name
          Name = name
          Paths = own[name]
          Filled = false }
    | _ ->
        { Case = pascal source
          Name = source
          Paths = lookup outline source
          Filled = false }

let entries = icons |> List.map entry |> List.sortBy _.Case

let quote (s: string) = "\"" + s.Replace("\"", "\\\"") + "\""

let text =
    let sb = StringBuilder()
    let line (s: string) = sb.AppendLine s |> ignore
    line "// <auto-generated>"
    line $"// Generated by scripts/generate-icons.fsx from Tabler Icons {version} (https://tabler.io/icons)."
    line "// Do not edit by hand. Tabler Icons are MIT licensed; see LICENSE-TABLER.txt."
    line "// </auto-generated>"
    line ""
    line "namespace Fenix.Icons"
    line ""
    line "open System.Collections.Generic"
    line "open Fenix.Core"
    line "open Fenix.Render"
    line "open Fenix.Dsl"
    line "open Fenix.Controls"
    line ""
    line "/// A curated Tabler icon: 2-unit line glyphs on a 24-unit grid, or a filled glyph for the `Filled` cases."
    line "/// Each case is the Tabler name in PascalCase."
    line "[<RequireQualifiedAccess>]"
    line "type IconKind ="

    for e in entries do
        line $"    | {e.Case}"

    line ""
    line "module Icons ="
    line "    let private build (kind: IconKind) : IconGlyph ="
    line "        match kind with"

    for e in entries do
        let make = if e.Filled then "Icon.ofSvgFilled" else "Icon.ofSvg"
        let paths = e.Paths |> List.map quote |> String.concat "; "
        line $"        | IconKind.{e.Case} -> {make} {quote e.Name} [ {paths} ]"

    line ""
    line "    /// Every curated kind, in name order."
    line "    let allKinds: IconKind list ="
    line "        ["

    for e in entries do
        line $"            IconKind.{e.Case}"

    line "        ]"
    line ""
    line "    let private glyphs ="
    line "        let table = Dictionary<IconKind, IconGlyph>()"
    line "        for kind in allKinds do"
    line "            table[kind] <- build kind"
    line "        table"
    line ""

    line
        "    /// The glyph for `kind`. Every glyph is parsed once, when the module loads, so bad data fails at startup."

    line "    let glyph (kind: IconKind) : IconGlyph = glyphs[kind]"
    line ""
    line "    let all: IconGlyph list = allKinds |> List.map glyph"
    line ""
    line "    /// The glyph for a Tabler name (`\"home\"`, `\"circle-check\"`, `\"star-filled\"`), case-insensitive."
    line "    let tryGlyph (name: string) : IconGlyph option ="
    line "        let wanted = name.Trim().ToLowerInvariant()"
    line "        all |> List.tryFind (fun glyph -> glyph.IconName = wanted)"
    line ""
    line "    /// Paints `kind` centered in `bounds` with `color` (the `Icon.draw` shape)."
    line "    let draw (canvas: ICanvas) (bounds: Rect) (color: Color) (kind: IconKind) ="
    line "        Icon.draw canvas bounds color (glyph kind)"
    line ""
    line "    /// An element drawing `kind`; size with `width`/`height`, colour with `foreground`."
    line "    let view (kind: IconKind) (props: Prop list) : Element = Icon.view (glyph kind) props"
    sb.ToString()

let target = Path.Combine(root, "src", "Fenix.Icons", "TablerIcons.fs")
File.WriteAllText(target, text)
File.Copy(Path.Combine(package, "LICENSE"), Path.Combine(root, "src", "Fenix.Icons", "LICENSE-TABLER.txt"), true)
use fantomas = Diagnostics.Process.Start("dotnet", [| "fantomas"; target |])
fantomas.WaitForExit()

if fantomas.ExitCode <> 0 then
    failwith "fantomas could not format the generated file"

printfn "wrote %s (%d icons)" (Path.GetRelativePath(root, target)) entries.Length
