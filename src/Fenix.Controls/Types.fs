namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module internal Keys =
    let caretPos = "controls.caretPos"
    let selectionStart = "controls.selectionStart"
    let selectionEnd = "controls.selectionEnd"
    let scrollX = "controls.scrollX"
    let scrollY = "controls.scrollY"
    let isChecked = "controls.isChecked"
    let sliderValue = "controls.sliderValue"
    let selectedindex = "controls.selectedIndex"
    let isOpen = "controls.isOpen"
    let activeTabIndex = "controls.activeTabIndex"
    let expandedNodes = "controls.expandedNodes"
    let selectedRows = "controls.selectedRows"
    let dialogOpen = "controls.dialogOpen"
    let hoverIndex = "controls.hoverIndex"
    let menuOpen = "controls.menuOpen"
    let splitterRatio = "controls.splitterRatio"
    let splitterDragging = "controls.splitterDragging"
    let outputScrollY = "controls.outputScrollY"

type TextInputState =
    { CaretPosition: int
      SelectionStart: int
      SelectionEnd: int }

    static member Default =
        { CaretPosition = 0
          SelectionStart = 0
          SelectionEnd = 0 }

type ScrollContainerState =
    { ScrollX: float32
      ScrollY: float32 }

    static member Default = { ScrollX = 0f; ScrollY = 0f }

type SliderState =
    { Value: float32 }

    static member Default = { Value = 0.5f }

module internal Accessibility =
    let focusable (enabled: bool) (element: Element) : Element =
        if enabled then
            { element with
                OnFocus = element.OnFocus |> Option.orElse (Some ignore)
                OnBlur = element.OnBlur |> Option.orElse (Some ignore) }
        else
            { element with
                OnFocus = None
                OnBlur = None }

module internal TextLayout =
    let centeredBaseline (rect: Rect) (metrics: TextMetrics) =
        rect.Y + (rect.Height - metrics.Height) / 2f + metrics.Baseline

    let lineBaseline top lineHeight (metrics: TextMetrics) =
        top + (lineHeight - metrics.Height) / 2f + metrics.Baseline
