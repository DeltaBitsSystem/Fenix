namespace Fenix.Layout

open Fenix.Core

module Engine =

    let private sharedManager = LayoutManager()
    let private syncRoot = obj ()

    let compute (constraint': LayoutConstraint) (node: LayoutNode) : ArrangeResult =
        lock syncRoot (fun () ->
            Measure.resetStats ()
            sharedManager.Reset()
            sharedManager.InvalidateMeasure(node)
            let sw1 = System.Diagnostics.Stopwatch.StartNew()
            let result = sharedManager.ExecutePass(node, constraint')
            sw1.Stop()

            Fenix.Core.Logger.info
                LogArea.Layout
                (obj ())
                (sprintf
                    "Layout pass: %dms, %d measure calls, %d passes"
                    sw1.ElapsedMilliseconds
                    (Measure.getMeasureCount ())
                    sharedManager.PassCount)

            result)

module LayoutCompute =

    let rec private toLayoutResult (node: LayoutNode) (arr: ArrangeResult) : LayoutResult =
        { Node = node
          Rect = arr.Rect
          Children =
            if node.Children.Length = 0 then
                [||]
            else
                Array.map2 toLayoutResult node.Children arr.Children }

    let compute (available: Size) (node: LayoutNode) : LayoutResult =
        let constraint' =
            { MinWidth = 0f
              MaxWidth = available.Width
              MinHeight = 0f
              MaxHeight = available.Height }

        let arrangeResult = Engine.compute constraint' node
        toLayoutResult node arrangeResult
