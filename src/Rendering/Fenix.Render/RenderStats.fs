namespace Fenix.Render

/// How a renderer handles a rune whose face has no glyph.
type MissingGlyphPolicy =
    | ToFu
    | Skip

/// Renderer-neutral frame and cache observations. A renderer fills this record
/// once per frame; tools, tests and debug overlays consume it without touching a
/// native GPU type.
[<Struct>]
type RenderStats =
    { FrameNumber: int64
      CpuFrameMilliseconds: float
      GpuFrameMilliseconds: float option
      SurfaceWidth: int
      SurfaceHeight: int
      Scale: float32
      TargetFormat: string
      PresentMode: string option
      DrawCalls: int
      Instances: int
      Vertices: int
      Batches: int
      PipelineSwitches: int
      BindGroupSwitches: int
      UploadBytes: int64
      TransientTextures: int
      Passes: int
      GlyphAtlasPages: int
      GlyphEntries: int
      GlyphCacheHits: int64
      GlyphCacheMisses: int64
      TextRunCacheHits: int64
      TextRunCacheMisses: int64
      MissingGlyphs: int64
      ImageCacheEntries: int
      ImageCacheBytes: int64
      ImageCacheHits: int64
      ImageCacheMisses: int64
      ImageCacheEvictions: int64
      ResourceCount: int
      EstimatedGpuBytes: int64 }

    static member Empty =
        { FrameNumber = 0L
          CpuFrameMilliseconds = 0.0
          GpuFrameMilliseconds = None
          SurfaceWidth = 0
          SurfaceHeight = 0
          Scale = 1f
          TargetFormat = ""
          PresentMode = None
          DrawCalls = 0
          Instances = 0
          Vertices = 0
          Batches = 0
          PipelineSwitches = 0
          BindGroupSwitches = 0
          UploadBytes = 0L
          TransientTextures = 0
          Passes = 0
          GlyphAtlasPages = 0
          GlyphEntries = 0
          GlyphCacheHits = 0L
          GlyphCacheMisses = 0L
          TextRunCacheHits = 0L
          TextRunCacheMisses = 0L
          MissingGlyphs = 0L
          ImageCacheEntries = 0
          ImageCacheBytes = 0L
          ImageCacheHits = 0L
          ImageCacheMisses = 0L
          ImageCacheEvictions = 0L
          ResourceCount = 0
          EstimatedGpuBytes = 0L }

/// A renderer or presenter that can report frame statistics.
type IRenderStatsSource =
    abstract member Stats: RenderStats
