namespace Fenix.Render

open Fenix.Core

/// Composite blend modes supported by the first layer slice.
type BlendMode =
    | Normal
    | Additive
    | Multiply
    | Screen

/// Options for one offscreen UI layer. Every layer is rendered into a transient
/// texture and composited back with these settings.
type LayerOptions =
    { Opacity: float32
      Clip: Rect option
      BlurRadius: float32
      BackdropBlur: float32
      BlendMode: BlendMode }

    static member Default =
        { Opacity = 1f
          Clip = None
          BlurRadius = 0f
          BackdropBlur = 0f
          BlendMode = Normal }
