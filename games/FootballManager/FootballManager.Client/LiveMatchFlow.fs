namespace FootballManager

open System
open System.Security.Cryptography
open FootballEngine
open FootballEngine.AppTypes
open FootballEngine.Client.Match3D
open FootballEngine.Core.Match
open FootballEngine.Domain
open FootballEngine.LiveMatch
open FootballEngine.World
open FootballEngine.Settings

/// A match being watched in the 3D viewer: the runtime simulates and publishes, the live state reduces what it
/// published, and the result waits for the manager to confirm it before it reaches the career.
type LiveView =
    { RuntimeId: MatchRuntimeId
      MatchId: MatchId
      Live: LiveMatchState option
      Camera: ViewerCamera
      ReadPlay: bool
      Result: MatchJobResult option
      Error: string option }

module LiveMatchFlow =
    // OS entropy belongs to the application boundary: it seeds the match once, never a tick.
    let private beginAttempt (gs: GameState) =
        { gs with
            ExecutionSeed = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof<uint64>), 0) }

    let start (gs: GameState) (clock: WorldClock) (matchId: MatchId) : GameState * LiveView =
        let gs = beginAttempt gs

        let runtimeId =
            MatchRuntime.createUserMatch matchId gs clock (Some SaveSettings.defaults) HighlightFilter.KeyMoments

        gs,
        { RuntimeId = runtimeId
          MatchId = matchId
          Live = None
          Camera = ViewerCamera.Broadcast
          ReadPlay = false
          Result = None
          Error = None }

    let private applyCore (message: LiveMatchMsg) (view: LiveView) =
        let live, _ = LiveMatchUpdate.update message view.Live
        { view with Live = live }

    let private applySemantic (reset: bool) (semantic: LiveRuntimeSemantic) (view: LiveView) =
        let update: LiveSemanticUpdate =
            { Revision = semantic.Revision
              Clock = semantic.Clock
              Score = semantic.Score
              Metrics = semantic.Metrics
              Squads = semantic.Squads
              Events = Array.toList semantic.Events }

        let updated =
            applyCore
                (if reset then
                     SemanticReset update
                 else
                     SemanticReceived update)
                view

        match updated.Live with
        | Some live when semantic.Revision >= live.Revision ->
            let evidence =
                match semantic.Evidence with
                | Some publication -> Some(Observation.merge live.Evidence publication)
                | None -> live.Evidence

            { updated with
                Live = Some { live with Evidence = evidence } }
        | _ -> updated

    /// Drains what the runtime published since the last wake. The budget hands the thread back to rendering during
    /// a skip, which publishes as fast as the worker runs; `true` means more is waiting.
    let drain (view: LiveView) : LiveView * bool =
        let rec loop budget view =
            if budget = 0 then
                view, true
            else
                match MatchRuntime.tryTake view.RuntimeId with
                | None -> view, false
                | Some publication ->
                    match publication with
                    | MatchRuntimePublication.Connected(sessionId, fixture, revision, source) ->
                        loop (budget - 1) (applyCore (SessionConnected(sessionId, fixture, revision, source)) view)
                    | MatchRuntimePublication.CommandAccepted(commandId, point) ->
                        loop (budget - 1) (applyCore (CommandAccepted(commandId, point)) view)
                    | MatchRuntimePublication.CommandApplied(commandId, revision, appliedAt) ->
                        loop (budget - 1) (applyCore (CommandApplied(commandId, revision, appliedAt)) view)
                    | MatchRuntimePublication.CommandRejected(commandId, rejection) ->
                        loop (budget - 1) (applyCore (CommandRejected(commandId, rejection)) view)
                    | MatchRuntimePublication.StatusChanged status ->
                        loop (budget - 1) (applyCore (RuntimeStatusChanged status) view)
                    | MatchRuntimePublication.Semantic semantic -> loop (budget - 1) (applySemantic false semantic view)
                    | MatchRuntimePublication.SemanticReset semantic ->
                        loop (budget - 1) (applySemantic true semantic view)
                    | MatchRuntimePublication.Failed message -> { view with Error = Some message }, false
                    | MatchRuntimePublication.Finished result -> { view with Result = Some result }, false

        loop 64 view

    let submit (payload: LiveMatchCommandPayload) (view: LiveView) =
        match view.Live with
        | None -> view
        | Some live ->
            let command: LiveMatchCommand =
                { CommandId = MatchCommandId live.NextCommandId
                  SessionId = live.SessionId
                  ExpectedRevision = live.Revision
                  IssuedAt = live.Clock.Elapsed
                  Payload = payload }

            MatchRuntime.submit view.RuntimeId command
            applyCore (CommandSubmitted command) view

    /// Stopped by the runtime (a key moment, half time) or by the manager: the button resumes in both cases.
    let isStopped (view: LiveView) =
        match view.Live |> Option.map _.Status with
        | Some Paused
        | Some HalfTime
        | Some(KeyMomentStop _) -> true
        | _ -> false

    let togglePause (view: LiveView) =
        submit (if isStopped view then ResumeMatch else PauseMatch) view

    let close (view: LiveView) = MatchRuntime.close view.RuntimeId

    let binding (view: LiveView) =
        view.Live |> Option.map (StadiumScene.binding view.RuntimeId)
