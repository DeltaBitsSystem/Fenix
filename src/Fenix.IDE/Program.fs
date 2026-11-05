namespace Fenix.IDE

open Fenix.Core
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation.WebGPU.Sdl
open Fenix.Elmish

module Program =
    let private runStudio () =
        Logger.setSink (StdErrSink(LogLevel.Debug, []) :> ILogSink)
        Logger.info LogArea.Platform (obj ()) "Fenix IDE starting"
        let program = Program.mkProgram Ide.init Ide.update IdeView.view
        use application = new SdlApplicationHost()

        let host =
            (application :> IApplicationHost)
                .CreateWindow("Fenix Studio IDE & GUI Designer", { Width = 1280f; Height = 800f })

        use presenter = new WebGpuSdlPresenter(host, None)

        IdeRuntime.setDispatcher host.Dispatcher

        let mapInput evt =
            match evt with
            | Fenix.Platform.Key keyEvent when keyEvent.Modifiers.Ctrl && keyEvent.Key = KeyO ->
                Some(IdeMsg.ShowProjectDialog OpenProject)
            | Fenix.Platform.Key keyEvent when keyEvent.Modifiers.Ctrl && keyEvent.Key = KeyN ->
                Some(IdeMsg.ShowProjectDialog CreateProject)
            | Fenix.Platform.Key keyEvent when keyEvent.Modifiers.Ctrl && keyEvent.Key = KeyS ->
                Some(IdeMsg.EditorKeyDown(keyEvent.Key, keyEvent.Modifiers))
            | Fenix.Platform.Key keyEvent when keyEvent.Modifiers.Ctrl && keyEvent.Key = KeyW ->
                Some(IdeMsg.EditorKeyDown(keyEvent.Key, keyEvent.Modifiers))
            | Fenix.Platform.Key keyEvent when keyEvent.Modifiers.Ctrl && keyEvent.Key = KeyF ->
                Some(IdeMsg.EditorKeyDown(keyEvent.Key, keyEvent.Modifiers))
            | Fenix.Platform.Key keyEvent when keyEvent.Modifiers.Ctrl && (keyEvent.Key = KeyZ || keyEvent.Key = KeyY) ->
                Some(IdeMsg.EditorKeyDown(keyEvent.Key, keyEvent.Modifiers))
            | _ -> None

        Render.run host presenter Theme.canvas Theme.dark mapInput IdeView.view program
        IdeRuntime.cancelRun () |> ignore
        0

    [<EntryPoint>]
    let main args =
        match args with
        | [||] -> runStudio ()
        | [| "--help" |]
        | [| "-h" |] ->
            System.Console.Out.WriteLine Commands.CommandCli.usage
            0
        | args when args.Length > 0 && (args.[0] = "commands" || args.[0] = "command") ->
            Commands.CommandCli.run args System.Console.Out System.Console.Error
        | _ -> DesignCli.run args System.Console.Out
