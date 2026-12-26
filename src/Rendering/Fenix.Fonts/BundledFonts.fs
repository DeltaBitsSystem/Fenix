namespace Fenix.Fonts

open System
open System.Collections.Generic
open System.IO
open System.Reflection

/// The fonts every Fenix program carries, so text looks the same on every system.
module BundledFonts =
    let private normalize (value: string) =
        value.ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("_", "")

    let private uiFamilies =
        set
            [ "inter"
              "systemui"
              "arial"
              "helvetica"
              "segoeui"
              "sfpro"
              "ubuntu"
              "roboto"
              "cantarell"
              "notosans"
              "liberationsans"
              "dejavusans"
              "sansserif"
              "sans" ]

    let private monoFamilies =
        set
            [ "jetbrainsmono"
              "monospace"
              "mono"
              "consolas"
              "cascadiacode"
              "menlo"
              "couriernew"
              "liberationmono"
              "dejavusansmono"
              "sfmono" ]

    let private cache = Dictionary<string, byte[]>(StringComparer.Ordinal)

    let private styleName (bold: bool) (italic: bool) =
        match bold, italic with
        | true, true -> "BoldItalic"
        | true, false -> "Bold"
        | false, true -> "Italic"
        | false, false -> "Regular"

    let private resourceName (family: string) (bold: bool) (italic: bool) =
        $"Fenix.Fonts.{family}-{styleName bold italic}.ttf"

    /// The bundled face for a family or one of its usual substitutes.
    let tryResolve (family: string) (bold: bool) (italic: bool) : string option =
        let normalized = normalize family

        if normalized = "barlowcondensed" then
            let weight = if bold then "ExtraBold" else "SemiBold"
            Some($"Fenix.Fonts.BarlowCondensed-{weight}.ttf")
        elif uiFamilies.Contains normalized then
            Some(resourceName "Inter" bold italic)
        elif monoFamilies.Contains normalized then
            Some(resourceName "JetBrainsMono" bold italic)
        else
            None

    let defaultResource (bold: bool) (italic: bool) = resourceName "Inter" bold italic

    /// The bytes of a face. They are shared: do not write to them.
    let read (resource: string) : byte[] =
        lock cache (fun () ->
            match cache.TryGetValue resource with
            | true, bytes -> bytes
            | _ ->
                use stream = Assembly.GetExecutingAssembly().GetManifestResourceStream resource

                if isNull stream then
                    failwithf "Bundled font resource '%s' was not found." resource

                use buffer = new MemoryStream()
                stream.CopyTo buffer
                let bytes = buffer.ToArray()
                cache[resource] <- bytes
                bytes)

    let private parsed = Dictionary<string, TrueTypeFont>(StringComparer.Ordinal)

    /// The first bundled face of a list of families like `"Calibri, Arial"`, or Inter. For renderers that cannot use the
    /// fonts of the system.
    let resolve (families: string) (bold: bool) (italic: bool) : string =
        families.Split([| ','; ';' |], StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
        |> Array.tryPick (fun family -> tryResolve family bold italic)
        |> Option.defaultWith (fun () -> defaultResource bold italic)

    let load (resource: string) : TrueTypeFont =
        let bytes = read resource

        lock parsed (fun () ->
            match parsed.TryGetValue resource with
            | true, font -> font
            | _ ->
                let font = TrueTypeFont bytes
                parsed[resource] <- font
                font)
