#nowarn "44"

namespace Fenix.Platform.Android

open System
open System.Threading
open System.Threading.Tasks
open Android.Content
open Android.OS
open Android.Views
open Android.Views.InputMethods
open Fenix.Platform

type AndroidClipboard(context: Context) =
    let manager () =
        match context.GetSystemService(Context.ClipboardService) with
        | :? ClipboardManager as clipboard -> Some clipboard
        | _ -> None

    interface IClipboard with
        member _.GetText _ =
            let text =
                manager ()
                |> Option.bind (fun clipboard ->
                    if not clipboard.HasPrimaryClip then
                        None
                    else
                        let clip = clipboard.PrimaryClip

                        if isNull clip || clip.ItemCount = 0 then
                            None
                        else
                            let item = clip.GetItemAt(0)

                            if isNull item then
                                None
                            else
                                let value = item.CoerceToText(context)
                                if isNull value then None else Some value)

            ValueTask<string option>(text)

        member _.SetText(text, _) =
            manager ()
            |> Option.iter (fun clipboard ->
                let clip = ClipData.NewPlainText("fenix", text)
                clipboard.PrimaryClip <- clip)

            ValueTask()

        // Images go through a content provider in Android, which belongs to the application.
        member this.GetData(kinds, token) =
            let html () =
                manager ()
                |> Option.bind (fun clipboard -> Option.ofObj clipboard.PrimaryClip)
                |> Option.filter (fun clip -> clip.ItemCount > 0)
                |> Option.bind (fun clip -> Option.ofObj (clip.GetItemAt 0))
                |> Option.bind (fun item -> Option.ofObj item.HtmlText)

            let found =
                kinds
                |> List.tryPick (fun kind ->
                    match kind with
                    | ClipboardKind.Html -> html () |> Option.map (ClipboardItem.ofText kind)
                    | ClipboardKind.Text ->
                        (this :> IClipboard).GetText(token).Result
                        |> Option.map (ClipboardItem.ofText kind)
                    | _ -> None)

            ValueTask<ClipboardItem option>(found)

        member _.SetData(items, _) =
            let textOf kind =
                items
                |> List.tryFind (fun item -> item.Kind = kind)
                |> Option.map ClipboardItem.text

            let text = textOf ClipboardKind.Text |> Option.defaultValue ""

            manager ()
            |> Option.iter (fun clipboard ->
                clipboard.PrimaryClip <-
                    match textOf ClipboardKind.Html with
                    | Some html -> ClipData.NewHtmlText("fenix", text, html)
                    | None -> ClipData.NewPlainText("fenix", text))

            ValueTask()

type AndroidCursorService() =
    interface ICursorService with
        member _.SetCursor _ = ()

type AndroidTextInputService(view: View) =
    let mutable active = false

    member _.IsActive = active

    interface ITextInputService with
        member _.Start _ =
            active <- true
            view.Focusable <- true
            view.FocusableInTouchMode <- true

            view.Post(
                Action(fun () ->
                    if active then
                        view.RequestFocus() |> ignore

                        match view.Context.GetSystemService(Context.InputMethodService) with
                        | :? InputMethodManager as imm ->
                            imm.RestartInput(view)
                            imm.ShowSoftInput(view, enum<ShowFlags> 0) |> ignore
                        | _ -> ()

                        if OperatingSystem.IsAndroidVersionAtLeast(30) then
                            match view.WindowInsetsController with
                            | null -> ()
                            | controller -> controller.Show(WindowInsets.Type.Ime()))
            )
            |> ignore

        member _.Place _ = ()

        member _.Update composition =
            match view.Context.GetSystemService(Context.InputMethodService) with
            | :? InputMethodManager as imm ->
                imm.UpdateSelection(
                    view,
                    composition.SelectionStart,
                    composition.SelectionStart + composition.SelectionLength,
                    composition.ReplacementStart,
                    composition.ReplacementStart + composition.ReplacementLength
                )
            | _ -> ()

        member _.Stop() =
            active <- false

            if OperatingSystem.IsAndroidVersionAtLeast(30) then
                match view.WindowInsetsController with
                | null -> ()
                | controller -> controller.Hide(WindowInsets.Type.Ime())

            match view.Context.GetSystemService(Context.InputMethodService) with
            | :? InputMethodManager as imm ->
                imm.HideSoftInputFromWindow(view.WindowToken, HideSoftInputFlags.None) |> ignore
            | _ -> ()

module internal AndroidKeyMap =
    let mapModifiers (metaState: MetaKeyStates) : KeyModifiers =
        { Ctrl = metaState.HasFlag(MetaKeyStates.CtrlOn)
          Shift = metaState.HasFlag(MetaKeyStates.ShiftOn)
          Alt = metaState.HasFlag(MetaKeyStates.AltOn)
          Meta = metaState.HasFlag(MetaKeyStates.MetaOn) }

    let mapKeyCode (code: Keycode) : Key =
        match code with
        | Keycode.A -> KeyA
        | Keycode.B -> KeyB
        | Keycode.C -> KeyC
        | Keycode.D -> KeyD
        | Keycode.E -> KeyE
        | Keycode.F -> KeyF
        | Keycode.G -> KeyG
        | Keycode.H -> KeyH
        | Keycode.I -> KeyI
        | Keycode.J -> KeyJ
        | Keycode.K -> KeyK
        | Keycode.L -> KeyL
        | Keycode.M -> KeyM
        | Keycode.N -> KeyN
        | Keycode.O -> KeyO
        | Keycode.P -> KeyP
        | Keycode.Q -> KeyQ
        | Keycode.R -> KeyR
        | Keycode.S -> KeyS
        | Keycode.T -> KeyT
        | Keycode.U -> KeyU
        | Keycode.V -> KeyV
        | Keycode.W -> KeyW
        | Keycode.X -> KeyX
        | Keycode.Y -> KeyY
        | Keycode.Z -> KeyZ
        | Keycode.Num0 -> Digit0
        | Keycode.Num1 -> Digit1
        | Keycode.Num2 -> Digit2
        | Keycode.Num3 -> Digit3
        | Keycode.Num4 -> Digit4
        | Keycode.Num5 -> Digit5
        | Keycode.Num6 -> Digit6
        | Keycode.Num7 -> Digit7
        | Keycode.Num8 -> Digit8
        | Keycode.Num9 -> Digit9
        | Keycode.Escape -> Escape
        | Keycode.Enter
        | Keycode.NumpadEnter -> Enter
        | Keycode.Del -> Backspace
        | Keycode.ForwardDel -> Delete
        | Keycode.Tab -> Tab
        | Keycode.Space -> Space
        | Keycode.DpadUp -> ArrowUp
        | Keycode.DpadDown -> ArrowDown
        | Keycode.DpadLeft -> ArrowLeft
        | Keycode.DpadRight -> ArrowRight
        | Keycode.MoveHome -> Home
        | Keycode.MoveEnd -> End
        | Keycode.PageUp -> PageUp
        | Keycode.Equals
        | Keycode.Plus
        | Keycode.NumpadAdd -> Equals
        | Keycode.Minus
        | Keycode.NumpadSubtract -> Minus
        | Keycode.Comma -> Comma
        | Keycode.Period -> Period
        | Keycode.Semicolon -> Semicolon
        | Keycode.Slash -> Slash
        | Keycode.LeftBracket -> LeftBracket
        | Keycode.RightBracket -> RightBracket
        | Keycode.Grave -> Backquote
        | Keycode.PageDown -> PageDown
        | Keycode.Insert -> Insert
        | other -> Unknown(int other)

type FenixInputConnection(targetView: View, publishInput: InputEvent -> unit) =
    inherit BaseInputConnection(targetView, true)

    let emitKey key =
        publishInput (
            Key
                { Key = key
                  NativeCode = 0
                  IsRepeat = false
                  Modifiers =
                    { Ctrl = false
                      Shift = false
                      Alt = false
                      Meta = false }
                  Timestamp = SystemClock.ElapsedRealtimeNanos() }
        )

    override _.CommitText(text, newCursorPosition) =
        if not (isNull text) then
            let value = text.ToString()

            if value.Length > 0 then
                publishInput (TextCommitted value)

        base.CommitText(text, newCursorPosition)

    override _.SetComposingText(text, newCursorPosition) =
        let value = if isNull text then "" else text.ToString()

        publishInput (
            CompositionChanged
                { Text = value
                  SelectionStart = value.Length
                  SelectionLength = 0
                  ReplacementStart = 0
                  ReplacementLength = value.Length }
        )

        base.SetComposingText(text, newCursorPosition)

    override _.FinishComposingText() =
        publishInput CompositionEnded
        base.FinishComposingText()

    override _.DeleteSurroundingText(beforeLength, afterLength) =
        for _ in 1..beforeLength do
            emitKey Backspace

        for _ in 1..afterLength do
            emitKey Delete

        base.DeleteSurroundingText(beforeLength, afterLength)

    override _.SendKeyEvent(e) =
        if not (isNull e) && e.Action = KeyEventActions.Down then
            let key = AndroidKeyMap.mapKeyCode e.KeyCode

            let unicode = e.UnicodeChar

            if unicode > 0 && key <> Backspace && key <> Delete && key <> Enter && key <> Tab then
                publishInput (TextCommitted(string (char unicode)))
            else
                publishInput (
                    Key
                        { Key = key
                          NativeCode = int e.KeyCode
                          IsRepeat = e.RepeatCount > 0
                          Modifiers = AndroidKeyMap.mapModifiers e.MetaState
                          Timestamp = e.EventTime * 1_000_000L }
                )

        base.SendKeyEvent(e)
