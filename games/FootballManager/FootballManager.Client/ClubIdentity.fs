namespace FootballManager

open FootballEngine
open FootballEngine.Domain

module ClubIdentity =

    type Kit = ClubKit

    let private kit primary secondary pattern : Kit =
        { Primary = primary
          Secondary = secondary
          Trim = ClubKit.defaultTrim primary secondary
          Pattern = pattern }

    let private kits =
        [| kit "#FFFFFF" "#E2353B" Sash
           kit "#1C3F94" "#FFD200" Hoops
           kit "#6CABDD" "#FFFFFF" Stripes
           kit "#E2353B" "#FFFFFF" Plain
           kit "#0B6E3F" "#FFFFFF" Halves
           kit "#111111" "#FFFFFF" Stripes
           kit "#7A1F3D" "#4DA3FF" Plain
           kit "#F28C28" "#111111" Plain
           kit "#FFFFFF" "#1C3F94" Hoops
           kit "#B3121B" "#111111" Stripes
           kit "#1F7AE0" "#FFFFFF" Sash
           kit "#5B2A86" "#FFFFFF" Halves
           kit "#FFD200" "#0B4F9C" Plain
           kit "#0E7C86" "#F2F2F2" Stripes |]

    let private stableHash (text: string) =
        let mutable hash = 2166136261u

        for character in text do
            hash <- (hash ^^^ uint32 character) * 16777619u

        hash

    let generatedKit (clubName: string) : Kit =
        kits[int (stableHash clubName % uint32 kits.Length)]

    let kitOf (gs: GameState) (clubId: ClubId) : Kit =
        match gs.Clubs |> Map.tryFind clubId with
        | Some club -> club.Kit |> Option.defaultWith (fun () -> generatedKit club.Name)
        | None -> generatedKit ""

    let keeperKit: Kit = kit "#FFC83D" "#0A1020" Plain

    let leagueStanding (gs: GameState) (clubId: ClubId) : (string * int option) option =
        gs.Competitions
        |> Map.toSeq
        |> Seq.tryPick (fun (_, competition) ->
            match competition.Type with
            | NationalLeague(LeagueLevel 0, _) when List.contains clubId competition.ClubIds ->
                let position =
                    Competition.rankedStandings competition
                    |> List.tryFindIndex (fun (standingClub, _) -> standingClub = clubId)
                    |> Option.map ((+) 1)

                Some(competition.Name, position)
            | _ -> None)
