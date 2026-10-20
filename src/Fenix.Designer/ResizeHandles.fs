namespace Fenix.Designer

open Fenix.Core

module ResizeHandles =
    let handleSize = 8f

    let getHandleRects (nodeRect: Rect) : (ResizeHandle * Rect) list =
        let hs = handleSize
        let half = hs / 2f

        [ TopLeft,
          { X = nodeRect.X - half
            Y = nodeRect.Y - half
            Width = hs
            Height = hs }
          Top,
          { X = nodeRect.X + nodeRect.Width / 2f - half
            Y = nodeRect.Y - half
            Width = hs
            Height = hs }
          TopRight,
          { X = nodeRect.Right - half
            Y = nodeRect.Y - half
            Width = hs
            Height = hs }
          Left,
          { X = nodeRect.X - half
            Y = nodeRect.Y + nodeRect.Height / 2f - half
            Width = hs
            Height = hs }
          Right,
          { X = nodeRect.Right - half
            Y = nodeRect.Y + nodeRect.Height / 2f - half
            Width = hs
            Height = hs }
          BottomLeft,
          { X = nodeRect.X - half
            Y = nodeRect.Bottom - half
            Width = hs
            Height = hs }
          Bottom,
          { X = nodeRect.X + nodeRect.Width / 2f - half
            Y = nodeRect.Bottom - half
            Width = hs
            Height = hs }
          BottomRight,
          { X = nodeRect.Right - half
            Y = nodeRect.Bottom - half
            Width = hs
            Height = hs } ]

    let hitTest (point: Point) (nodeRect: Rect) : ResizeHandle option =
        let handles = getHandleRects nodeRect
        handles |> List.tryFind (fun (_, r) -> r.Contains point) |> Option.map fst

    let cursorForHandle (handle: ResizeHandle) =
        match handle with
        | TopLeft
        | BottomRight -> "nwse-resize"
        | TopRight
        | BottomLeft -> "nesw-resize"
        | Top
        | Bottom -> "ns-resize"
        | Left
        | Right -> "ew-resize"

    let applyResize (handle: ResizeHandle) (delta: Point) (rect: Rect) : Rect =
        match handle with
        | TopLeft ->
            { X = rect.X + delta.X
              Y = rect.Y + delta.Y
              Width = rect.Width - delta.X
              Height = rect.Height - delta.Y }
        | Top ->
            { X = rect.X
              Y = rect.Y + delta.Y
              Width = rect.Width
              Height = rect.Height - delta.Y }
        | TopRight ->
            { X = rect.X
              Y = rect.Y + delta.Y
              Width = rect.Width + delta.X
              Height = rect.Height - delta.Y }
        | Left ->
            { X = rect.X + delta.X
              Y = rect.Y
              Width = rect.Width - delta.X
              Height = rect.Height }
        | Right ->
            { X = rect.X
              Y = rect.Y
              Width = rect.Width + delta.X
              Height = rect.Height }
        | BottomLeft ->
            { X = rect.X + delta.X
              Y = rect.Y
              Width = rect.Width - delta.X
              Height = rect.Height + delta.Y }
        | Bottom ->
            { X = rect.X
              Y = rect.Y
              Width = rect.Width
              Height = rect.Height + delta.Y }
        | BottomRight ->
            { X = rect.X
              Y = rect.Y
              Width = rect.Width + delta.X
              Height = rect.Height + delta.Y }
