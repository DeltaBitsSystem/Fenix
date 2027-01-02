namespace Fenix.Dsl

open Fenix.Core
open Fenix.Render

/// What a control opens over the page, such as the list of a `ComboBox`. The runtime draws it after
/// the page, so nothing covers or clips it, and gives it the pointer before the page. It belongs to
/// the focused control: a control without the focus shows no popup.
type Popup =
    {
        IsOpen: unit -> bool
        /// The place it takes in a window of this size, given where its control is in the window.
        Area: Size -> Rect -> Rect
        Paint: Theme -> ICanvas -> Rect -> unit
        /// The pointer moved over the popup, which takes the given area.
        Hover: Rect -> Point -> unit
        /// The primary button went down or up over the popup.
        Choose: Rect -> Point -> unit
        /// The wheel turned over the popup; a positive number of pixels shows what is above.
        Scroll: Rect -> float32 -> unit
        Close: unit -> unit
    }

module Popup =
    let attach (popup: Popup) (element: Element) =
        { element with
            Extra = element.Extra.Add(ElementKeys.Popup, box popup) }

    /// The popup of an element, if it has one and it is open.
    let openOf (element: Element) =
        match element.Extra.TryFind ElementKeys.Popup with
        | Some(:? Popup as popup) when popup.IsOpen() -> Some popup
        | _ -> None
