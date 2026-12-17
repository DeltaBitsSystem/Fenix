namespace Fenix.Engine.Core

/// The steps one `FixedStepClock.Advance` call asks the caller to simulate, in order:
/// `FirstStep`, `FirstStep + 1`, ... `FirstStep + Steps - 1`.
[<Struct>]
type FixedStepAdvance =
    { Clock: FixedStepClock
      FirstStep: int64
      Steps: int }

/// Fixed-timestep accumulator with frame-delta clamping and interpolation alpha. Advancing returns
/// how many steps to run instead of calling back, so the frame loop has no closure.
and [<Struct>] FixedStepClock =
    { FixedDt: float
      MaxFrameDelta: float
      Accumulator: float
      StepCount: int64 }

    /// How far the clock is into the next step, in [0, 1): the render interpolation factor.
    member this.Alpha =
        if this.FixedDt > 0.0 then
            this.Accumulator / this.FixedDt
        else
            0.0

    static member Create(fixedDt: float, ?maxFrameDelta: float) : FixedStepClock =
        let dt = max 1e-6 fixedDt

        { FixedDt = dt
          MaxFrameDelta = max dt (defaultArg maxFrameDelta (dt * 8.0))
          Accumulator = 0.0
          StepCount = 0L }

    member this.Advance(frameDelta: float) : FixedStepAdvance =
        let clamped = max 0.0 (min this.MaxFrameDelta frameDelta)
        let mutable accumulator = this.Accumulator + clamped
        let mutable steps = 0

        while accumulator >= this.FixedDt do
            accumulator <- accumulator - this.FixedDt
            steps <- steps + 1

        let first = this.StepCount

        { Clock =
            { FixedDt = this.FixedDt
              MaxFrameDelta = this.MaxFrameDelta
              Accumulator = accumulator
              StepCount = first + int64 steps }
          FirstStep = first
          Steps = steps }
