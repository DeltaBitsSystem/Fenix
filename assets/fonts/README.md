# Bundled fonts

- Inter 4.1: https://github.com/rsms/inter/releases/tag/v4.1
- JetBrains Mono 2.304: https://github.com/JetBrains/JetBrainsMono/releases/tag/v2.304
- Barlow Condensed: https://github.com/jpt/barlow (SemiBold and ExtraBold)

Regular, bold, italic and bold-italic static faces are embedded in
`Fenix.Render.WebGPU`. Original font files are unchanged and distributed under
the SIL Open Font License; the accompanying license files are embedded too.
Common UI and monospace family aliases resolve to these fonts, so basic text
does not require installed fonts or fontconfig. Custom installed families use
optional system discovery. Per-character fallback and complex shaping are not
implemented yet.
