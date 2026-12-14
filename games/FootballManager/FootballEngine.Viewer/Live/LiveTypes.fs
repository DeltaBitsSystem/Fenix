namespace FootballEngine

open FootballEngine.Core.Match

/// The live-match identifiers the viewer and runtime share with the client; the rest of the client state stays in
/// the client, so the viewer library never depends on pages or messages.
module AppTypes =
    [<Struct>]
    type MatchRuntimeId = MatchRuntimeId of uint64

    type LiveRuntimeSemantic =
        { RuntimeId: MatchRuntimeId
          Revision: uint64
          Frontier: int<subtick>
          Evidence: ObservationSnapshot option
          Events: MatchEvent array
          Clock: FootballEngine.LiveMatch.LiveClock
          Score: int * int
          Metrics: FootballEngine.LiveMatch.LiveMetrics
          Squads: FootballEngine.LiveMatch.LiveSquads }
