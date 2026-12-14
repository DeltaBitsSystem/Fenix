namespace FootballManager

open System
open FootballEngine
open System.Globalization
open FootballEngine.Core.Match
open FootballEngine.Domain
open FootballEngine.Settings
open FootballEngine.World.Agents

module Formats =

    let culture = CultureInfo.GetCultureInfo "es-AR"

    let money (amount: Money) : string =
        let value = Money.toDecimal amount

        if value >= 1_000_000m then $"€{value / 1_000_000m:F1}M"
        elif value >= 1_000m then $"€{value / 1_000m:F0}K"
        else $"€{value:F0}"

    let longDate (date: DateTime) =
        date.ToString("dddd d MMMM", culture).ToUpperInvariant()

    let shortDate (date: DateTime) = date.ToString("ddd d MMM", culture)

    let monthYear (date: DateTime) = date.ToString("MMMM yyyy", culture)

    let positionLabel (position: Position) =
        match position with
        | GK -> "POR"
        | DR -> "LD"
        | DC -> "DFC"
        | DL -> "LI"
        | WBR -> "CAD"
        | WBL -> "CAI"
        | DM -> "MCD"
        | MR -> "MD"
        | MC -> "MC"
        | ML -> "MI"
        | AMR -> "ED"
        | AMC -> "MP"
        | AML -> "EI"
        | ST -> "DC"

    let positionLine (position: Position) =
        match position with
        | GK -> 0
        | DR
        | DC
        | DL
        | WBR
        | WBL -> 1
        | DM
        | MR
        | MC
        | ML -> 2
        | AMR
        | AMC
        | AML
        | ST -> 3

    let formationLabel (formation: Formation) =
        match formation with
        | F442 -> "4-4-2"
        | F442Diamond -> "4-4-2 Diamante"
        | F433 -> "4-3-3"
        | F433Flat -> "4-3-3 Plano"
        | F451 -> "4-5-1"
        | F4141 -> "4-1-4-1"
        | F4231 -> "4-2-3-1"
        | F4312 -> "4-3-1-2"
        | F4321 -> "4-3-2-1"
        | F352 -> "3-5-2"
        | F343 -> "3-4-3"
        | F3421 -> "3-4-2-1"
        | F532 -> "5-3-2"
        | F541 -> "5-4-1"
        | F523 -> "5-2-3"

    let clubName (gs: GameState) (clubId: ClubId) =
        gs.Clubs |> Map.tryFind clubId |> Option.map _.Name |> Option.defaultValue "—"

    let playerName (gs: GameState) (id: PlayerId) =
        gs.Players |> Map.tryFind id |> Option.map _.Name |> Option.defaultValue "—"

module Lineup =

    type Readiness =
        { SlotCount: int
          EmptySlots: int
          UnavailableStarters: string list
          HasDuplicates: bool }

        member this.IsReady =
            this.SlotCount = 11
            && this.EmptySlots = 0
            && this.UnavailableStarters.IsEmpty
            && not this.HasDuplicates

    let readiness (gs: GameState) =
        let slots =
            GameState.getLineup gs.UserClubId gs
            |> Option.map _.Slots
            |> Option.defaultValue []

        let ids = slots |> List.choose _.PlayerId

        { SlotCount = slots.Length
          EmptySlots = slots |> List.filter (fun slot -> slot.PlayerId.IsNone) |> List.length
          HasDuplicates = (ids |> List.distinct |> List.length) <> ids.Length
          UnavailableStarters =
            ids
            |> List.choose (fun id ->
                match Map.tryFind id gs.Players with
                | Some player when Player.clubOf player = Some gs.UserClubId && player.Status = Available -> None
                | Some player -> Some player.Name
                | None -> Some(Formats.playerName gs id)) }

module Coach =

    type Record =
        | FirstMeeting
        | Meetings of played: int * won: int * drawn: int * lost: int

    type View =
        { Name: string
          Archetype: string
          Behaviour: string
          Stars: int
          Record: Record
          Formation: string
          PlanReason: string }

    let private archetypeText archetype =
        match archetype with
        | ManagerArchetype.Copycat -> "Copión", "Si le ganás con algo, te lo copia."
        | ManagerArchetype.Hothead -> "Temperamental", "Reacciona en caliente: cambios rápidos y dobles al entretiempo."
        | ManagerArchetype.Strategist -> "Estratega", "Lee el partido y te estudia: tu receta le dura poco."
        | ManagerArchetype.Romantic -> "Romántico", "Juega a lo suyo pase lo que pase."
        | ManagerArchetype.Gambler -> "Jugador", "Arriesga: sale a buscarlo temprano."
        | ManagerArchetype.Conservative -> "Conservador", "Cuida el resultado y se cierra pronto."
        | ManagerArchetype.Pragmatist -> "Pragmático", "Elige lo que le sirve en cada partido."

    let private stars (coach: Staff) =
        1 + int (Math.Round(ManagerMind.reading coach * 4.0))

    let private philosophyText philosophy =
        match philosophy with
        | Philosophy.Possession -> "posesión"
        | Philosophy.Pressing -> "presión alta"
        | Philosophy.Counter -> "contragolpe"
        | Philosophy.Direct -> "juego directo"
        | Philosophy.Fortress -> "cerrojo"
        | Philosophy.Fluid -> "juego fluido"

    let project (balance: BalanceConfig) (gs: GameState) : View option =
        let cfg = balance.RivalManager

        GameState.getUserNextFixture gs
        |> Option.bind (fun (_, fixture) ->
            let rivalId =
                if fixture.HomeClubId = gs.UserClubId then
                    fixture.AwayClubId
                else
                    fixture.HomeClubId

            GameState.headCoach rivalId gs
            |> Option.map (fun coach ->
                let user = GameState.headCoach gs.UserClubId gs
                let archetype, behaviour = archetypeText (ManagerMind.archetypeOf coach)

                let record =
                    user
                    |> Option.bind (fun u -> Map.tryFind u.Id coach.Mind.Rivals)
                    |> Option.filter (fun r -> r.Played > 0)
                    |> Option.map (fun r -> Meetings(r.Played, r.Lost, r.Drawn, r.Won))
                    |> Option.defaultValue FirstMeeting

                let plan = GamePlanner.preview balance gs fixture

                let planReason =
                    match plan with
                    | None -> "Todavía no definió su once"
                    | Some(_, note) ->
                        match note.Approach with
                        | OwnIdentity -> $"Juega a lo suyo: {philosophyText coach.Mind.Philosophy}"
                        | CounterRecipe formation ->
                            $"Te estudió: va a neutralizar tu {Formats.formationLabel formation}"
                        | CopyRecipe formation ->
                            $"Te copia el {Formats.formationLabel formation} con el que le ganaste"
                        | Revenge ->
                            match user |> Option.bind (fun u -> Map.tryFind u.Id coach.Mind.Rivals) with
                            | Some rival -> $"Busca revancha: la última vez perdió por {abs rival.LastMargin}"
                            | None -> "Busca revancha"
                        | Underdog ->
                            if coach.Mind.Boldness >= cfg.UnderdogBoldnessPivot then
                                "Se siente inferior pero se anima: va a presionarte arriba"
                            else
                                "Se siente inferior: se cierra y sale de contra"

                { Name = coach.Name
                  Archetype = archetype
                  Behaviour = behaviour
                  Stars = stars coach
                  Record = record
                  Formation =
                    plan
                    |> Option.map (fun (_, note) -> Formats.formationLabel note.Formation)
                    |> Option.defaultValue "—"
                  PlanReason = planReason }))

module Squad =

    type Row =
        { Number: int option
          Name: string
          Position: Position
          Age: int
          CurrentSkill: int
          PotentialSkill: int
          Value: string
          Morale: int
          Condition: int
          Status: PlayerStatus
          IsStarter: bool }

    let rows (gs: GameState) : Row list =
        let starterIds =
            GameState.getLineup gs.UserClubId gs
            |> Option.map (fun lineup -> lineup.Slots |> List.choose _.PlayerId |> Set.ofList)
            |> Option.defaultValue Set.empty

        GameState.getUserSquad gs
        |> List.sortBy (fun p -> Formats.positionLine p.Position, -p.CurrentSkill)
        |> List.map (fun p ->
            { Number = p.Look.ShirtNumber
              Name = p.Name
              Position = p.Position
              Age = Player.age gs.CurrentDate p
              CurrentSkill = p.CurrentSkill
              PotentialSkill = p.PotentialSkill
              Value = Formats.money (Player.playerValue p.CurrentSkill)
              Morale = p.Mood.Morale
              Condition = p.Fitness.Condition
              Status = p.Status
              IsStarter = Set.contains p.Id starterIds })
