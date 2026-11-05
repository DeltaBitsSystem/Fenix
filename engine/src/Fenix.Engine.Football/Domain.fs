namespace Fenix.Engine.Football

open System.Numerics

/// Pitch dimensions in metres.
[<Struct>]
type Pitch =
    { Length: float32
      Width: float32 }

    static member Standard = { Length = 105f; Width = 68f }

[<RequireQualifiedAccess>]
type Role =
    | Goalkeeper
    | Defender
    | Midfielder
    | Forward

[<Struct>]
type Player =
    { Name: string
      Number: int
      Role: Role }

[<Struct>]
type Kit =
    { Shirt: Vector3
      Shorts: Vector3
      Socks: Vector3 }

[<Struct>]
type Team =
    { Name: string
      ShortName: string
      Abbreviation: string
      Kit: Kit
      GoalkeeperKit: Kit }

/// Normalized formation position. Depth 0 is the own goal line and 1 is the
/// opponent goal line; width 0 is the left touchline and 1 the right one.
[<Struct>]
type FormationSlot =
    { Label: string
      Role: Role
      Depth: float32
      Width: float32 }

type Formation =
    { Name: string; Slots: FormationSlot[] }

/// One player as the renderer sees it. Position is in pitch metres (X length,
/// Z width) and facing is a yaw in radians where 0 points towards +X.
[<Struct>]
type PlayerPose =
    { Player: Player
      Slot: string
      Position: Vector3
      Facing: float32 }

/// A team sheet. Poses are authoritative: the renderer never reconstructs
/// positions from the formation, so live simulation snapshots can fill them in.
type MatchSide =
    { Team: Team
      Formation: Formation
      Poses: PlayerPose[] }

[<Struct>]
type Ball = { Position: Vector3; Radius: float32 }

/// Everything the match viewer needs to draw one deterministic frame. This is a
/// presentation snapshot, not the simulation state of the eventual match engine.
type FootballMatch =
    { Home: MatchSide
      Away: MatchSide
      HomeScore: int
      AwayScore: int
      Minute: int
      Period: string
      Pitch: Pitch
      Ball: Ball }
