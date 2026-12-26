namespace Fenix.Engine.Core

open System

/// Chooses among the levels of a mesh, such as those of `MeshSimplifier`, by how large it is in the picture. The rule
/// holds for every resolution and lens, which a table of distances does not.
module DetailLevel =
    /// Pixels a metre covers `distance` metres away, in a picture `height` pixels tall seen through a vertical
    /// `fieldOfView` in radians.
    let pixelsPerMetre (height: int) (fieldOfView: float32) (distance: float32) =
        float32 height / (2f * MathF.Tan(fieldOfView * 0.5f) * distance)

    /// The coarsest of `errors` (ascending, in metres, the first always allowed) that is off by at most
    /// `allowedPixels` where a metre covers `scale` pixels.
    let choose (allowedPixels: float32) (errors: float32[]) (scale: float32) =
        let mutable chosen = 0

        for index in 1 .. errors.Length - 1 do
            if errors[index] * scale <= allowedPixels then
                chosen <- index

        chosen
