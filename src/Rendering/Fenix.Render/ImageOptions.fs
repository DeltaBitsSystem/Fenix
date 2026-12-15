namespace Fenix.Render

open Fenix.Core

/// Optional image drawing controls. The source rectangle is measured in image
/// pixels; tint and opacity combine with the sampled RGBA value.
type ImageOptions =
    { Source: Rect option
      Fit: ImageFit
      CornerRadius: float32
      Tint: Color
      Opacity: float32 }

    static member Default =
        { Source = None
          Fit = ImageFit.Fill
          CornerRadius = 0f
          Tint = Color.White
          Opacity = 1f }
