module Sample.Football.MatchData

open System.Numerics
open Fenix.Engine.Football

let private kit shirt shorts socks : Kit =
    { Shirt = shirt
      Shorts = shorts
      Socks = socks }

let private player name number role : Player =
    { Name = name
      Number = number
      Role = role }

let private homeTeam =
    { Name = "FENIX FC"
      ShortName = "FENIX"
      Abbreviation = "FEN"
      Kit = kit (Vector3(0.70f, 0.055f, 0.080f)) (Vector3(0.90f, 0.90f, 0.89f)) (Vector3(0.58f, 0.045f, 0.065f))
      GoalkeeperKit = kit (Vector3(0.72f, 0.82f, 0.10f)) (Vector3(0.07f, 0.09f, 0.07f)) (Vector3(0.72f, 0.82f, 0.10f)) }

let private awayTeam =
    { Name = "NORTHSIDE"
      ShortName = "NORTH"
      Abbreviation = "NOR"
      Kit = kit (Vector3(0.055f, 0.150f, 0.470f)) (Vector3(0.030f, 0.050f, 0.120f)) (Vector3(0.055f, 0.150f, 0.470f))
      GoalkeeperKit = kit (Vector3(0.90f, 0.36f, 0.045f)) (Vector3(0.09f, 0.05f, 0.03f)) (Vector3(0.90f, 0.36f, 0.045f)) }

let private homePlayers =
    [| player "M. Silva" 1 Role.Goalkeeper
       player "J. Rivas" 2 Role.Defender
       player "A. Costa" 4 Role.Defender
       player "L. Ferrer" 5 Role.Defender
       player "D. Sosa" 3 Role.Defender
       player "N. Paz" 6 Role.Midfielder
       player "T. Vidal" 8 Role.Midfielder
       player "E. Blanco" 10 Role.Midfielder
       player "R. Nunez" 7 Role.Forward
       player "G. Acosta" 9 Role.Forward
       player "M. Rojas" 11 Role.Forward |]

let private awayPlayers =
    [| player "P. Duarte" 1 Role.Goalkeeper
       player "S. Ibarra" 2 Role.Defender
       player "F. Molina" 4 Role.Defender
       player "V. Leal" 5 Role.Defender
       player "H. Prado" 3 Role.Defender
       player "C. Luna" 7 Role.Midfielder
       player "A. Vega" 6 Role.Midfielder
       player "D. Peralta" 8 Role.Midfielder
       player "I. Romero" 11 Role.Midfielder
       player "B. Castro" 9 Role.Forward
       player "E. Quiroga" 10 Role.Forward |]

let pitch = Pitch.Standard

let matchState: FootballMatch =
    { Home =
        { Team = homeTeam
          Formation = Formations.fourThreeThree
          Poses = Formations.place pitch Formations.fourThreeThree homePlayers false }
      Away =
        { Team = awayTeam
          Formation = Formations.fourFourTwo
          Poses = Formations.place pitch Formations.fourFourTwo awayPlayers true }
      HomeScore = 0
      AwayScore = 0
      Minute = 0
      Period = "1T"
      Pitch = pitch
      Ball =
        { Position = Vector3.Zero
          Radius = 0.11f } }
