namespace Fenix.Controls

open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves

/// A disclosure panel: a header row that toggles a body. `create` keeps the open state
/// as view state (see `Stateful`) — no message in the app model; it is dropped when the
/// expander leaves the tree. `controlled` takes the state from the caller instead.
module Expander =
    let private build (isOpen: bool) (onToggle: bool -> unit) (header: string) (body: Element) (props: Prop list) =
        let chevron = if isOpen then "v" else ">"

        let headerButton =
            button
                (chevron + "  " + header)
                [ Props.variant ButtonVariant.Ghost
                  Props.accessibleName header
                  Props.onClick (fun () -> onToggle (not isOpen)) ]

        let children = [ headerButton ] @ (if isOpen then [ body ] else [])

        vstack ([ Props.gap 4f ] @ props) children
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some(Role.Custom "expander")
                Name = Some header
                Expanded = Some isOpen }

    /// Controlled form: the caller owns `isOpen` and learns about toggles.
    let controlled
        (isOpen: bool)
        (onToggle: bool -> unit)
        (header: string)
        (body: Element)
        (props: Prop list)
        : Element =
        build isOpen onToggle header body props

    /// View-state form, keyed by position in the tree. Starts closed.
    let create (header: string) (body: Element) (props: Prop list) : Element =
        Stateful.create false (fun isOpen set -> build isOpen set header body props)

    /// View-state form under an explicit key with a starting state, stable when the
    /// element moves between positions.
    let keyed (key: string) (initiallyOpen: bool) (header: string) (body: Element) (props: Prop list) : Element =
        Stateful.keyed key initiallyOpen (fun isOpen set -> build isOpen set header body props)
