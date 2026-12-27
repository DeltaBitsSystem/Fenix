#nowarn "9"

namespace Fenix.Platform.Web

open System
open System.IO
open System.Runtime.InteropServices.JavaScript
open System.Threading.Tasks

/// Calls to `fenix.js`. The usual attributes for this need a C# generator, so what it would write is written here.
[<AbstractClass; Sealed>]
type internal Page private () =
    static let moduleName = "fenix"

    static let bind name result (parameters: JSMarshalerType list) =
        lazy (JSFunctionBinding.BindJSFunction(name, moduleName, ReadOnlySpan(List.toArray (result :: parameters))))

    static let bytes = JSMarshalerType.Array JSMarshalerType.Byte

    static let text, number, whole =
        JSMarshalerType.String, JSMarshalerType.Double, JSMarshalerType.Int32

    static let nothing = JSMarshalerType.Void

    /// The first two arguments are for the exception and the result.
    static let call (binding: Lazy<JSFunctionBinding>) (fill: JSMarshalerArgument[] -> unit) =
        let arguments = Array.zeroCreate<JSMarshalerArgument> 8
        arguments[0].Initialize()
        arguments[1].Initialize()
        fill arguments
        JSFunctionBinding.InvokeJS(binding.Value, Span arguments)
        arguments

    static let run binding fill = call binding fill |> ignore

    static let start =
        bind "start" nothing [ text; JSMarshalerType.Action JSMarshalerType.String ]

    static let draw =
        bind "draw" nothing [ JSMarshalerType.Array number; JSMarshalerType.Array text ]

    static let take = bind "take" bytes [ whole ]
    static let measure = bind "measure" number [ whole; number; text ]
    static let loadFont = bind "loadFont" nothing [ whole; bytes ]
    static let loadGlyph = bind "loadGlyph" nothing [ whole; text ]
    static let loadImage = bind "loadImage" nothing [ whole; whole; whole; bytes ]
    static let pick = bind "pick" nothing [ whole; text; JSMarshalerType.Boolean ]
    static let download = bind "download" nothing [ text; bytes ]
    static let putStored = bind "putStored" nothing [ text; bytes ]
    static let write = bind "write" nothing [ JSMarshalerType.Boolean ]
    static let fullscreen = bind "setFullscreen" nothing [ JSMarshalerType.Boolean ]
    static let readClipboard = bind "readClipboard" nothing [ whole ]
    static let writeClipboard = bind "writeClipboard" nothing [ whole; text ]
    static let readClipboardData = bind "readClipboardData" nothing [ whole; text ]
    static let holdClipboardData = bind "holdClipboardData" nothing [ text; bytes ]
    static let writeClipboardData = bind "writeClipboardData" nothing [ whole ]
    static let placeWriter = bind "placeWriter" nothing [ number; number; number ]
    static let watch = bind "watch" nothing [ whole ]
    static let requestFrame = bind "requestFrame" nothing []
    static let post = bind "post" nothing []
    static let hold = bind "hold" nothing []
    static let now = bind "now" number []

    static let ofText name =
        let binding = bind name nothing [ text ]
        fun (value: string) -> run binding (fun a -> a[2].ToJS value)

    static let setTitle, setCursor = ofText "setTitle", ofText "setCursor"
    static let openStore, removeStored = ofText "openStore", ofText "removeStored"

    /// Brings the script into the page. It travels inside this assembly, so programs have no file to copy.
    static member Load() : Task =
        task {
            use stream =
                typeof<Page>.Assembly.GetManifestResourceStream "Fenix.Platform.Web.fenix.js"

            use buffer = new MemoryStream()
            do! stream.CopyToAsync buffer

            let! _ =
                JSHost.ImportAsync(
                    moduleName,
                    "data:text/javascript;base64," + Convert.ToBase64String(buffer.ToArray())
                )

            return ()
        }

    static member Start(title: string, tell: string -> unit) =
        run start (fun a ->
            a[2].ToJS title

            a[3]
                .ToJS(
                    Action<string> tell,
                    JSMarshalerArgument.ArgumentToManagedCallback<string>(fun argument value ->
                        argument.ToManaged &value)
                ))

    static member Draw(numbers: float[], texts: string[]) =
        run draw (fun a ->
            a[2].ToJS numbers
            a[3].ToJS texts)

    static member Take(id: int) : byte[] =
        let arguments = call take (fun a -> a[2].ToJS id)
        let mutable result: byte[] = null
        arguments[1].ToManaged &result
        result

    static member Measure(font: int, size: float, value: string) : float =
        let arguments =
            call measure (fun a ->
                a[2].ToJS font
                a[3].ToJS size
                a[4].ToJS value)

        let mutable result = 0.0
        arguments[1].ToManaged &result
        result

    static member Now() : float =
        let arguments = call now ignore
        let mutable result = 0.0
        arguments[1].ToManaged &result
        result

    static member LoadFont(index: int, value: byte[]) =
        run loadFont (fun a ->
            a[2].ToJS index
            a[3].ToJS value)

    static member LoadGlyph(id: int, path: string) =
        run loadGlyph (fun a ->
            a[2].ToJS id
            a[3].ToJS path)

    static member LoadImage(id: int, width: int, height: int, pixels: byte[]) =
        run loadImage (fun a ->
            a[2].ToJS id
            a[3].ToJS width
            a[4].ToJS height
            a[5].ToJS pixels)

    static member Pick(id: int, accept: string, several: bool) =
        run pick (fun a ->
            a[2].ToJS id
            a[3].ToJS accept
            a[4].ToJS several)

    static member Download(name: string, value: byte[]) =
        run download (fun a ->
            a[2].ToJS name
            a[3].ToJS value)

    static member PutStored(path: string, value: byte[]) =
        run putStored (fun a ->
            a[2].ToJS path
            a[3].ToJS value)

    static member RemoveStored(path: string) = removeStored path
    static member OpenStore(name: string) = openStore name
    static member SetTitle(value: string) = setTitle value
    static member SetCursor(value: string) = setCursor value
    static member Write(active: bool) = run write (fun a -> a[2].ToJS active)
    static member SetFullscreen(on: bool) = run fullscreen (fun a -> a[2].ToJS on)

    static member ReadClipboard(id: int) =
        run readClipboard (fun a -> a[2].ToJS id)

    static member WriteClipboard(id: int, value: string) =
        run writeClipboard (fun a ->
            a[2].ToJS id
            a[3].ToJS value)

    /// `kinds` has one to a line, the preferred first.
    static member ReadClipboardData(id: int, kinds: string) =
        run readClipboardData (fun a ->
            a[2].ToJS id
            a[3].ToJS kinds)

    /// Adds one of the forms of what `WriteClipboardData` copies.
    static member HoldClipboardData(kind: string, value: byte[]) =
        run holdClipboardData (fun a ->
            a[2].ToJS kind
            a[3].ToJS value)

    static member WriteClipboardData(id: int) =
        run writeClipboardData (fun a -> a[2].ToJS id)

    static member PlaceWriter(x: float, y: float, height: float) =
        run placeWriter (fun a ->
            a[2].ToJS x
            a[3].ToJS y
            a[4].ToJS height)

    static member Watch(milliseconds: int) =
        run watch (fun a -> a[2].ToJS milliseconds)

    static member RequestFrame() = run requestFrame ignore
    static member Post() = run post ignore
    static member Hold() = run hold ignore
