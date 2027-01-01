namespace Fenix.Engine.Core

open System

/// Configuration for GPU-timed dynamic resolution scaling.
type DynamicResolutionSettings =
    {
        /// Lowest render scale permitted under load (e.g. 0.55).
        MinScale: float32
        /// Highest render scale permitted with GPU headroom (e.g. 1.0 or 1.25 for SSAA).
        MaxScale: float32
        /// GPU time budget in milliseconds; exceeding it scales down promptly.
        TargetGpuMs: float32
        /// Headroom below `TargetGpuMs` required before scaling back up.
        HeadroomMs: float32
        /// Multiplicative scale drop per over-budget sample.
        StepDown: float32
        /// Multiplicative scale rise per settled under-budget step.
        StepUp: float32
        /// Consecutive calm frames under budget before stepping scale upward.
        SettleFrames: int
    }

[<Struct>]
type DynamicResolutionState = { Scale: float32; CalmFrames: int }

[<RequireQualifiedAccess>]
module DynamicResolution =
    let forBudget targetGpuMs minScale maxScale =
        { MinScale = minScale
          MaxScale = maxScale
          TargetGpuMs = targetGpuMs
          HeadroomMs = targetGpuMs * 0.18f
          StepDown = 0.06f
          StepUp = 0.03f
          SettleFrames = 24 }

    let validate (settings: DynamicResolutionSettings) : Result<DynamicResolutionSettings, string> =
        let finite value = Single.IsFinite value

        if not (finite settings.MinScale && finite settings.MaxScale) then
            Error "Dynamic resolution bounds must be finite."
        elif
            settings.MinScale < 0.25f
            || settings.MaxScale > 2.0f
            || settings.MinScale > settings.MaxScale
        then
            Error "Dynamic resolution bounds must satisfy 0.25 <= MinScale <= MaxScale <= 2.0."
        elif not (finite settings.TargetGpuMs) || settings.TargetGpuMs <= 0f then
            Error "TargetGpuMs must be positive."
        elif
            not (finite settings.HeadroomMs)
            || settings.HeadroomMs < 0f
            || settings.HeadroomMs >= settings.TargetGpuMs
        then
            Error "HeadroomMs must be non-negative and less than TargetGpuMs."
        elif
            not (finite settings.StepDown)
            || settings.StepDown <= 0f
            || settings.StepDown >= 0.5f
        then
            Error "StepDown must be between 0 and 0.5."
        elif not (finite settings.StepUp) || settings.StepUp <= 0f || settings.StepUp >= 0.5f then
            Error "StepUp must be between 0 and 0.5."
        elif settings.SettleFrames < 1 then
            Error "SettleFrames must be at least 1."
        else
            Ok settings

    let init (settings: DynamicResolutionSettings) (initialScale: float32) : DynamicResolutionState =
        { Scale = Math.Clamp(initialScale, settings.MinScale, settings.MaxScale)
          CalmFrames = 0 }

    /// Advances the render scale from the latest asynchronous GPU frame time.
    /// Drops immediately when over budget and climbs gradually only after sustained headroom.
    let step
        (settings: DynamicResolutionSettings)
        (gpuMs: float voption)
        (state: DynamicResolutionState)
        : DynamicResolutionState =
        match gpuMs with
        | ValueNone -> state
        | ValueSome measured when not (Double.IsFinite measured) || measured <= 0.0 -> state
        | ValueSome measured ->
            let ms = float32 measured

            if ms > settings.TargetGpuMs then
                let ratio = Math.Clamp(settings.TargetGpuMs / ms, 0.7f, 1.0f)
                let dropped = min (state.Scale - settings.StepDown) (state.Scale * MathF.Sqrt ratio)

                { Scale = Math.Clamp(dropped, settings.MinScale, settings.MaxScale)
                  CalmFrames = 0 }
            elif ms < settings.TargetGpuMs - settings.HeadroomMs then
                let calm = state.CalmFrames + 1

                if calm >= settings.SettleFrames then
                    { Scale = Math.Clamp(state.Scale + settings.StepUp, settings.MinScale, settings.MaxScale)
                      CalmFrames = 0 }
                else
                    { state with CalmFrames = calm }
            else
                { state with CalmFrames = 0 }

    /// Even pixel dimensions >= 2 so half-resolution passes (AO, bloom) align cleanly with the scene.
    let dimensions (scale: float32) (width: int) (height: int) : struct (int * int) =
        let even pixels =
            let raw = max 2 (int (MathF.Round(float32 pixels * scale)))
            raw - (raw &&& 1) |> max 2

        struct (even width, even height)
