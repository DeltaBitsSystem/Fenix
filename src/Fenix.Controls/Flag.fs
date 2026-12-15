namespace Fenix.Controls

open System
open System.Collections.Generic
open System.IO
open System.Reflection
open Fenix.Core
open Fenix.Dsl
open Fenix.Render

/// Country flags bundled as 80px-wide PNGs, one per ISO 3166-1 alpha-2 code, and drawn as an
/// image instead of a colour-emoji font. Flags keep their proportions through `AspectRatio`;
/// an unknown code draws a labelled placeholder so a typo is visible.
module Flag =
    let private cache = Dictionary<string, ImageHandle option>()

    let private normalize (code: string) =
        if String.IsNullOrWhiteSpace code then
            ""
        else
            code.Trim().ToLowerInvariant()

    let private resourceName (code: string) = "Fenix.Controls.Flags." + code + ".png"

    let private load (code: string) =
        use stream =
            Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName code)

        if isNull stream then
            None
        else
            use buffer = new MemoryStream()
            stream.CopyTo buffer

            match Png.decode (buffer.ToArray()) with
            | Ok image -> Some(ImageHandle image)
            | Error _ -> None

    /// The decoded image for `code`, or `None` when the code is not a bundled ISO alpha-2 flag.
    let tryImage (code: string) : ImageHandle option =
        let code = normalize code

        match cache.TryGetValue code with
        | true, image -> image
        | _ ->
            let image = if code = "" then None else load code
            cache[code] <- image
            image

    /// A flag in a 3:2 box by default. `props` run after the defaults, so `width` and `height`
    /// override the size and `accessibleName` replaces the code-derived name.
    let create (code: string) (props: Prop list) : Element =
        let code = normalize code

        let defaults: Prop list =
            [ Props.aspectRatio 1.5f
              Props.width 24f
              Props.shrink 0f
              Props.role Role.Image
              Props.accessibleName (
                  if code = "" then
                      "Flag"
                  else
                      "Flag " + code.ToUpperInvariant()
              ) ]

        let baseElement =
            match tryImage code with
            | Some handle -> Leaves.image handle []
            | None ->
                { Element.Default with
                    Kind = Box
                    Text = Some(if code = "" then "?" else code.ToUpperInvariant())
                    Background = Some { Color = Color.rgb 238uy 238uy 238uy } }

        List.fold (fun element prop -> prop element) baseElement (defaults @ props)
