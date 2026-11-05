module Fenix.Engine.Football.Formations

open System
open System.Numerics
open Fenix.Engine.Football

let private slot label role depth width : FormationSlot =
    { Label = label
      Role = role
      Depth = depth
      Width = width }

/// 4-3-3 with a holding midfielder and two advanced central midfielders.
let fourThreeThree =
    { Name = "4-3-3"
      Slots =
        [| slot "GK" Role.Goalkeeper 0.045f 0.50f
           slot "RB" Role.Defender 0.200f 0.86f
           slot "CB" Role.Defender 0.160f 0.62f
           slot "CB" Role.Defender 0.160f 0.38f
           slot "LB" Role.Defender 0.200f 0.14f
           slot "DM" Role.Midfielder 0.300f 0.50f
           slot "CM" Role.Midfielder 0.350f 0.30f
           slot "CM" Role.Midfielder 0.350f 0.70f
           slot "RW" Role.Forward 0.450f 0.86f
           slot "ST" Role.Forward 0.470f 0.50f
           slot "LW" Role.Forward 0.450f 0.14f |] }

/// Classic 4-4-2 with two banks of four.
let fourFourTwo =
    { Name = "4-4-2"
      Slots =
        [| slot "GK" Role.Goalkeeper 0.045f 0.50f
           slot "RB" Role.Defender 0.200f 0.86f
           slot "CB" Role.Defender 0.160f 0.62f
           slot "CB" Role.Defender 0.160f 0.38f
           slot "LB" Role.Defender 0.200f 0.14f
           slot "RM" Role.Midfielder 0.350f 0.86f
           slot "CM" Role.Midfielder 0.300f 0.60f
           slot "CM" Role.Midfielder 0.300f 0.40f
           slot "LM" Role.Midfielder 0.350f 0.14f
           slot "ST" Role.Forward 0.450f 0.60f
           slot "ST" Role.Forward 0.450f 0.40f |] }

/// 4-2-3-1 with a double pivot and three attacking midfielders.
let fourTwoThreeOne =
    { Name = "4-2-3-1"
      Slots =
        [| slot "GK" Role.Goalkeeper 0.045f 0.50f
           slot "RB" Role.Defender 0.200f 0.86f
           slot "CB" Role.Defender 0.160f 0.62f
           slot "CB" Role.Defender 0.160f 0.38f
           slot "LB" Role.Defender 0.200f 0.14f
           slot "DM" Role.Midfielder 0.290f 0.40f
           slot "DM" Role.Midfielder 0.290f 0.60f
           slot "AMR" Role.Midfielder 0.430f 0.86f
           slot "AMC" Role.Midfielder 0.430f 0.50f
           slot "AML" Role.Midfielder 0.430f 0.14f
           slot "ST" Role.Forward 0.470f 0.50f |] }

/// World position of a normalized formation slot. The mirrored side attacks -X
/// and mirrors its width too, so both teams keep the same handedness.
let positionOf (pitch: Pitch) (mirror: bool) (slot: FormationSlot) : Vector3 =
    let depth = Math.Clamp(slot.Depth, 0f, 1f)
    let width = Math.Clamp(slot.Width, 0f, 1f)

    if mirror then
        Vector3(pitch.Length * 0.5f - depth * pitch.Length, 0f, (0.5f - width) * pitch.Width)
    else
        Vector3(-pitch.Length * 0.5f + depth * pitch.Length, 0f, (width - 0.5f) * pitch.Width)

/// Builds the kickoff poses of a team sheet.
let place (pitch: Pitch) (formation: Formation) (players: Player[]) (mirror: bool) : PlayerPose[] =
    if players.Length <> formation.Slots.Length then
        invalidArg "players" $"Formation {formation.Name} needs {formation.Slots.Length} players, got {players.Length}."

    let facing = if mirror then MathF.PI else 0f

    Array.init formation.Slots.Length (fun index ->
        let formationSlot = formation.Slots[index]

        { Player = players[index]
          Slot = formationSlot.Label
          Position = positionOf pitch mirror formationSlot
          Facing = facing })
