module Sample.Football.Demo

open System
open System.Numerics
open Fenix.Core
open Fenix.Platform
open Fenix.Elmish
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Engine.Core
open Fenix.Engine.Football

// ── Theme ────────────────────────────────────────────────────────────

let theme = ExtendedTheme.Default

let private accent = Color.rgb 64uy 196uy 214uy
let private textPrimary = Color.rgb 234uy 241uy 250uy
let private textSecondary = Color.rgb 132uy 150uy 176uy
let private homeColor = Color.rgb 226uy 59uy 78uy
let private awayColor = Color.rgb 79uy 124uy 255uy
let private panelColor = Color.rgba 8uy 13uy 24uy 224uy
let private panelBorder = Color.rgba 96uy 126uy 172uy 80uy

// ── Scene ────────────────────────────────────────────────────────────

/// The MVP snapshot is static. The renderer still accepts a time function so
/// live match frames can replace this without changing the presentation path.
let scene = MatchScene.create MatchData.matchState

let sceneAt (_: TimeSpan) = scene

// ── Elmish ───────────────────────────────────────────────────────────

type Model =
    { Theme: ExtendedTheme
      Match: FootballMatch
      Scene: Scene }

type Msg = | NoOp

let init () =
    { Theme = theme
      Match = MatchData.matchState
      Scene = scene },
    Cmd.none

let update (_msg: Msg) (model: Model) = model, Cmd.none

let mapInputToMsg (_event: InputEvent) : Msg option = None

// ── UI ───────────────────────────────────────────────────────────────

let private labelStyle (size: float32) (color: Color) (bold: bool) : TextStyle =
    { FontFamily = "Arial"
      Size = size
      Color = color
      Bold = bold
      Italic = false }

let private statRow (label: string) (value: string) : Element =
    hstack
        [ widthFill; justify Justify.SpaceBetween; gap 18f ]
        [ text label [ textStyle (labelStyle 11f textSecondary false) ]
          text value [ textStyle (labelStyle 12f textPrimary true) ] ]

let private kitChip (color: Vector3) : Element =
    vstack
        [ width 30f
          height 30f
          background { Color = Color.rgb (byte (color.X * 255f)) (byte (color.Y * 255f)) (byte (color.Z * 255f)) }
          cornerRadius 7f
          border
              { Width = 1f
                Color = Color.rgba 255uy 255uy 255uy 40uy } ]
        []

let private teamBlock (team: Team) (color: Vector3) : Element =
    hstack
        [ gap 9f; align Align.Center ]
        [ kitChip color
          vstack
              [ gap 1f ]
              [ text team.Abbreviation [ textStyle (labelStyle 14f textPrimary true) ]
                text team.ShortName [ textStyle (labelStyle 9f textSecondary false) ] ] ]

let private scoreboard (matchState: FootballMatch) : Element =
    vstack
        [ background { Color = panelColor }
          border { Width = 1f; Color = panelBorder }
          cornerRadius 15f
          padding 15f
          width 470f
          gap 9f ]
        [ hstack
              [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
              [ text "LIGA FENIX · MATCHDAY 01" [ textStyle (labelStyle 9f accent true) ]
                text "BROADCAST" [ textStyle (labelStyle 9f textSecondary true) ] ]
          hstack
              [ widthFill; justify Justify.SpaceBetween; align Align.Center ]
              [ teamBlock matchState.Home.Team matchState.Home.Team.Kit.Shirt
                vstack
                    [ gap 0f; align Align.Center ]
                    [ text
                          $"{matchState.HomeScore}  :  {matchState.AwayScore}"
                          [ textStyle (labelStyle 28f textPrimary true) ]
                      text $"00:00 · {matchState.Period}" [ textStyle (labelStyle 10f textSecondary true) ] ]
                teamBlock matchState.Away.Team matchState.Away.Team.Kit.Shirt ] ]

let private statsCard (matchState: FootballMatch) : Element =
    let shapes =
        $"{matchState.Home.Formation.Name}  /  {matchState.Away.Formation.Name}"

    vstack
        [ background { Color = panelColor }
          border { Width = 1f; Color = panelBorder }
          cornerRadius 14f
          padding 16f
          width 250f
          gap 8f ]
        [ text "MATCH LAB" [ textStyle (labelStyle 9f accent true) ]
          statRow "Players" "22"
          statRow "Formation" shapes
          statRow "Camera" "Broadcast"
          statRow "Scene" "Static snapshot"
          statRow "Backend" "WebGPU" ]

let view (model: Model) (_dispatch: Msg -> unit) : Element =
    let matchState = model.Match

    vstack
        [ widthFill; heightFill; padding 30f; gap 16f ]
        [ hstack
              [ widthFill; justify Justify.SpaceBetween; align Align.Start; gap 24f ]
              [ vstack
                    [ gap 8f ]
                    [ text "FENIX FOOTBALL" [ textStyle (labelStyle 28f textPrimary true) ]
                      vstack [ width 52f; height 3f; background { Color = accent }; cornerRadius 2f ] []
                      text "MATCH VIEWER · WEBGPU · F# END TO END" [ textStyle (labelStyle 10f textSecondary false) ] ]
                scoreboard matchState
                statsCard matchState ]
          vstack [ widthFill; heightFill ] []
          hstack
              [ widthFill; justify Justify.SpaceBetween ]
              [ text "KICKOFF · STATIC SNAPSHOT · DETERMINISTIC" [ textStyle (labelStyle 10f textSecondary false) ]
                text
                    $"22 PLAYERS · {int matchState.Pitch.Length} × {int matchState.Pitch.Width} M · WGSL"
                    [ textStyle (labelStyle 10f textSecondary false) ] ] ]
