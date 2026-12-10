namespace Fenix.Elmish

open System
open Fenix.Core

module TouchScroll =
    [<Literal>]
    let TouchSlop = 10f

    [<Literal>]
    let MinFlingVelocity = 120f

    [<Literal>]
    let MaxFlingVelocity = 4500f

    [<Literal>]
    let StopVelocity = 15f

    [<Literal>]
    let DecelerationRate = 4.5f

    type ActiveTouch =
        { Id: int64
          StartPosition: Point
          LastPosition: Point
          LastTimestamp: int64
          VelocityY: float32
          IsScrolling: bool
          HasScrollTarget: bool }

    type FlingState = { Position: Point; VelocityY: float32 }

    let private clampVelocity v =
        max -MaxFlingVelocity (min MaxFlingVelocity v)

    let beginTouch (id: int64) (pos: Point) (timestamp: int64) (hasScrollTarget: bool) : ActiveTouch =
        { Id = id
          StartPosition = pos
          LastPosition = pos
          LastTimestamp = timestamp
          VelocityY = 0f
          IsScrolling = false
          HasScrollTarget = hasScrollTarget }

    let moveTouch (touch: ActiveTouch) (pos: Point) (timestamp: int64) : ActiveTouch * float32 option =
        let dy = pos.Y - touch.StartPosition.Y
        let deltaY = pos.Y - touch.LastPosition.Y
        let dtNs = timestamp - touch.LastTimestamp

        let nextVelocity =
            if dtNs > 0L then
                let dt = float32 dtNs / 1_000_000_000f

                if dt > 0.1f then
                    0f
                else
                    let clampedDt = max 0.001f dt
                    let instant = clampVelocity (deltaY / clampedDt)

                    if touch.VelocityY = 0f then
                        instant
                    else
                        clampVelocity (touch.VelocityY * 0.45f + instant * 0.55f)
            else
                touch.VelocityY

        let scrolling = touch.IsScrolling || (touch.HasScrollTarget && abs dy >= TouchSlop)

        let updated =
            { touch with
                LastPosition = pos
                LastTimestamp = timestamp
                VelocityY = nextVelocity
                IsScrolling = scrolling }

        let scrollDelta = if scrolling && deltaY <> 0f then Some deltaY else None
        updated, scrollDelta

    let endTouch (touch: ActiveTouch) : FlingState option =
        if touch.IsScrolling && abs touch.VelocityY >= MinFlingVelocity then
            Some
                { Position = touch.LastPosition
                  VelocityY = clampVelocity touch.VelocityY }
        else
            None

    let stepFling (dtSeconds: float32) (fling: FlingState) : float32 * FlingState option =
        let dt = max 0.001f (min 0.05f dtSeconds)
        let deltaY = fling.VelocityY * dt
        let nextVelocity = fling.VelocityY * exp (-DecelerationRate * dt)

        if abs nextVelocity < StopVelocity then
            deltaY, None
        else
            deltaY, Some { fling with VelocityY = nextVelocity }
