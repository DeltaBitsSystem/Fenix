namespace Fenix.Presentation

open System
open Fenix.Platform

type FrameInfo =
    { Timestamp: int64
      Elapsed: TimeSpan
      Metrics: WindowMetrics }
