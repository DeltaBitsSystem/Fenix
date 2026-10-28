namespace Fenix.Ai

open System
open System.Collections.Concurrent
open System.Diagnostics
open System.IO
open System.Runtime.InteropServices
open System.Security.Cryptography
open System.Text

type TokenStoreError = string

type ITokenStore =
    abstract Save: key: string * payload: string -> Result<unit, TokenStoreError>
    abstract Load: key: string -> Result<string option, TokenStoreError>
    abstract Delete: key: string -> Result<unit, TokenStoreError>

type InMemoryTokenStore() =
    let values = ConcurrentDictionary<string, string>(StringComparer.Ordinal)

    member _.Count = values.Count
    member _.Keys = values.Keys |> Seq.toList

    interface ITokenStore with
        member _.Save(key, payload) =
            values[key] <- payload
            Ok()

        member _.Load key =
            match values.TryGetValue key with
            | true, value -> Ok(Some value)
            | _ -> Ok None

        member _.Delete key =
            values.TryRemove key |> ignore
            Ok()

type UnavailableTokenStore(message: string) =
    interface ITokenStore with
        member _.Save(_, _) = Error message
        member _.Load _ = Error message
        member _.Delete _ = Error message

module internal SecureFile =
    let ensureDirectory (path: string) =
        Directory.CreateDirectory path |> ignore

        if not (OperatingSystem.IsWindows()) then
            try
                File.SetUnixFileMode(
                    path,
                    UnixFileMode.UserRead ||| UnixFileMode.UserWrite ||| UnixFileMode.UserExecute
                )
            with _ ->
                ()

    let writeAtomic (path: string) (bytes: byte[]) =
        let directory = Path.GetDirectoryName path
        ensureDirectory directory
        let temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp"

        try
            use stream =
                new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    4096,
                    FileOptions.WriteThrough
                )

            stream.Write(bytes, 0, bytes.Length)
            stream.Flush true

            if not (OperatingSystem.IsWindows()) then
                File.SetUnixFileMode(temporary, UnixFileMode.UserRead ||| UnixFileMode.UserWrite)

            File.Move(temporary, path, true)
        finally
            if File.Exists temporary then
                File.Delete temporary

type FileTokenStore(directory: string, ?protect: byte[] -> byte[], ?unprotect: byte[] -> byte[]) =
    let protect = defaultArg protect id
    let unprotect = defaultArg unprotect id

    let fileName (key: string) =
        let hash = SHA256.HashData(Encoding.UTF8.GetBytes key)
        Convert.ToHexString(hash).ToLowerInvariant() + ".cred"

    let pathFor key = Path.Combine(directory, fileName key)

    interface ITokenStore with
        member _.Save(key, payload) =
            try
                let bytes = payload |> Encoding.UTF8.GetBytes |> protect
                SecureFile.writeAtomic (pathFor key) bytes
                Ok()
            with error ->
                Error error.Message

        member _.Load key =
            try
                let path = pathFor key

                if File.Exists path then
                    let bytes = File.ReadAllBytes path |> unprotect
                    Ok(Some(Encoding.UTF8.GetString bytes))
                else
                    Ok None
            with error ->
                Error error.Message

        member _.Delete key =
            try
                let path = pathFor key

                if File.Exists path then
                    File.Delete path

                Ok()
            with error ->
                Error error.Message

module private Command =
    type Output =
        { ExitCode: int
          StandardOutput: string
          StandardError: string }

    let run (fileName: string) (arguments: string list) (input: string option) =
        try
            let info = ProcessStartInfo(fileName)

            for argument in arguments do
                info.ArgumentList.Add argument

            info.UseShellExecute <- false
            info.RedirectStandardInput <- input.IsSome
            info.RedirectStandardOutput <- true
            info.RedirectStandardError <- true
            info.CreateNoWindow <- true
            use child = new Process(StartInfo = info)

            if not (child.Start()) then
                Error(sprintf "'%s' did not start." fileName)
            else
                match input with
                | Some value ->
                    child.StandardInput.Write value
                    child.StandardInput.Close()
                | None -> ()

                let stdout = child.StandardOutput.ReadToEndAsync()
                let stderr = child.StandardError.ReadToEndAsync()
                child.WaitForExit()

                Ok
                    { ExitCode = child.ExitCode
                      StandardOutput = stdout.GetAwaiter().GetResult()
                      StandardError = stderr.GetAwaiter().GetResult() }
        with error ->
            Error error.Message

module private Dpapi =
    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type DataBlob = { CbData: int; PbData: nativeint }

    [<DllImport("crypt32.dll", EntryPoint = "CryptProtectData", CharSet = CharSet.Unicode, SetLastError = true)>]
    extern bool cryptProtectData(
        DataBlob& dataIn,
        string description,
        DataBlob& entropy,
        nativeint reserved,
        nativeint prompt,
        int flags,
        DataBlob& dataOut
    )

    [<DllImport("crypt32.dll", EntryPoint = "CryptUnprotectData", CharSet = CharSet.Unicode, SetLastError = true)>]
    extern bool cryptUnprotectData(
        DataBlob& dataIn,
        nativeint& description,
        DataBlob& entropy,
        nativeint reserved,
        nativeint prompt,
        int flags,
        DataBlob& dataOut
    )

    [<DllImport("kernel32.dll", EntryPoint = "LocalFree", SetLastError = true)>]
    extern nativeint localFree(nativeint memory)

    let private flags = 0x1

    let protect (data: byte[]) =
        let input = Marshal.AllocHGlobal data.Length

        try
            Marshal.Copy(data, 0, input, data.Length)
            let mutable inputBlob = { CbData = data.Length; PbData = input }
            let mutable entropy = { CbData = 0; PbData = IntPtr.Zero }
            let mutable outputBlob = { CbData = 0; PbData = IntPtr.Zero }

            if
                cryptProtectData (
                    &inputBlob,
                    "Fenix AI credential",
                    &entropy,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    flags,
                    &outputBlob
                )
            then
                try
                    let result = Array.zeroCreate<byte> outputBlob.CbData
                    Marshal.Copy(outputBlob.PbData, result, 0, result.Length)
                    result
                finally
                    if outputBlob.PbData <> IntPtr.Zero then
                        localFree outputBlob.PbData |> ignore
            else
                raise (System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()))
        finally
            Marshal.FreeHGlobal input

    let unprotect (data: byte[]) =
        let input = Marshal.AllocHGlobal data.Length

        try
            Marshal.Copy(data, 0, input, data.Length)
            let mutable inputBlob = { CbData = data.Length; PbData = input }
            let mutable entropy = { CbData = 0; PbData = IntPtr.Zero }
            let mutable outputBlob = { CbData = 0; PbData = IntPtr.Zero }
            let mutable description = IntPtr.Zero

            if
                cryptUnprotectData (&inputBlob, &description, &entropy, IntPtr.Zero, IntPtr.Zero, flags, &outputBlob)
            then
                try
                    let result = Array.zeroCreate<byte> outputBlob.CbData
                    Marshal.Copy(outputBlob.PbData, result, 0, result.Length)
                    result
                finally
                    if outputBlob.PbData <> IntPtr.Zero then
                        localFree outputBlob.PbData |> ignore

                    if description <> IntPtr.Zero then
                        localFree description |> ignore
            else
                raise (System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()))
        finally
            Marshal.FreeHGlobal input

type private KeyringKind =
    | SecretTool
    | MacOsSecurity

type private KeyringTokenStore(service: string, kind: KeyringKind, fallback: ITokenStore option) =
    let arguments key =
        match kind with
        | SecretTool -> [ "service"; service; "username"; key ]
        | MacOsSecurity -> [ "-s"; service; "-a"; key ]

    let savePrimary key payload =
        match kind with
        | SecretTool ->
            Command.run "secret-tool" ([ "store"; "--label"; "Fenix AI credential" ] @ arguments key) (Some payload)
        | MacOsSecurity -> Command.run "security" ([ "add-generic-password"; "-U"; "-w"; payload ] @ arguments key) None

    let deletePrimary key =
        match kind with
        | SecretTool -> Command.run "secret-tool" ([ "clear" ] @ arguments key) None
        | MacOsSecurity -> Command.run "security" ([ "delete-generic-password" ] @ arguments key) None

    let loadPrimary key =
        match kind with
        | SecretTool -> Command.run "secret-tool" ([ "lookup" ] @ arguments key) None
        | MacOsSecurity -> Command.run "security" ([ "find-generic-password"; "-w" ] @ arguments key) None

    let succeeded (output: Command.Output) = output.ExitCode = 0

    let failure name (output: Command.Output) =
        if String.IsNullOrWhiteSpace output.StandardError then
            sprintf "%s exited with %d." name output.ExitCode
        else
            output.StandardError.Trim()

    let missing (output: Command.Output) =
        String.IsNullOrWhiteSpace output.StandardError
        || output.StandardError.Contains("not found", StringComparison.OrdinalIgnoreCase)
        || output.StandardError.Contains("could not be found", StringComparison.OrdinalIgnoreCase)

    interface ITokenStore with
        member _.Save(key, payload) =
            let primaryResult =
                match savePrimary key payload with
                | Ok output when succeeded output -> Ok()
                | Ok output -> Error(failure "The keyring" output)
                | Error message -> Error message

            match primaryResult, fallback with
            | Ok(), _ -> Ok()
            | Error message, Some store -> store.Save(key, payload)
            | Error message, None -> Error message

        member _.Load key =
            match loadPrimary key with
            | Ok output when succeeded output -> Ok(Some(output.StandardOutput.TrimEnd('\r', '\n')))
            | Ok output when missing output ->
                match fallback with
                | Some store -> store.Load key
                | None -> Ok None
            | Ok output ->
                match fallback with
                | Some store -> store.Load key
                | None -> Error(failure "The keyring" output)
            | Error message ->
                match fallback with
                | Some store -> store.Load key
                | None -> Error message

        member _.Delete key =
            let primary =
                match deletePrimary key with
                | Ok output when succeeded output -> Ok()
                | Ok output when missing output -> Ok()
                | Ok output -> Error(failure "The keyring" output)
                | Error message -> Error message

            let secondary =
                match fallback with
                | Some store -> store.Delete key
                | None -> Ok()

            match primary, secondary with
            | Error message, _ -> Error message
            | Ok(), Error message -> Error message
            | Ok(), Ok() -> Ok()

module TokenStore =
    let defaultDirectory () =
        let root =
            if OperatingSystem.IsWindows() then
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            elif OperatingSystem.IsMacOS() then
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Library",
                    "Application Support"
                )
            else
                match Environment.GetEnvironmentVariable "XDG_CONFIG_HOME" with
                | null
                | "" -> Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
                | value -> value

        Path.Combine(root, "fenix", "ai")

    let private hasProjectMarker (directory: DirectoryInfo) =
        try
            Directory.Exists(Path.Combine(directory.FullName, ".git"))
            || File.Exists(Path.Combine(directory.FullName, ".git"))
            || not (directory.EnumerateFiles "*.fsproj" |> Seq.isEmpty)
            || not (directory.EnumerateFiles "*.sln" |> Seq.isEmpty)
        with _ ->
            false

    let rec private ancestors (directory: DirectoryInfo) =
        seq {
            match directory with
            | null -> ()
            | current ->
                yield current
                yield! ancestors current.Parent
        }

    let isProjectPath (path: string) =
        try
            let full = Path.GetFullPath path

            let start =
                if File.Exists full then
                    DirectoryInfo(Path.GetDirectoryName full)
                else
                    DirectoryInfo full

            ancestors start |> Seq.exists hasProjectMarker
        with _ ->
            false

    let private executableOnPath (name: string) =
        match Environment.GetEnvironmentVariable "PATH" with
        | null
        | "" -> false
        | value ->
            let names =
                if OperatingSystem.IsWindows() then
                    [ name; name + ".exe"; name + ".cmd"; name + ".bat" ]
                else
                    [ name ]

            value.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            |> Array.exists (fun directory ->
                names
                |> List.exists (fun candidate -> File.Exists(Path.Combine(directory, candidate))))

    type Options =
        { ServiceName: string
          Directory: string option
          AllowKeyring: bool
          AllowFileFallback: bool }

    module Options =
        let defaults =
            { ServiceName = "dev.fenix.ai"
              Directory = None
              AllowKeyring = true
              AllowFileFallback = false }

    let create (options: Options) : ITokenStore =
        let directory = defaultArg options.Directory (defaultDirectory ())

        if isProjectPath directory then
            invalidArg "options" "Credential storage must not be under a project directory."

        let fileStore = FileTokenStore(directory)

        if OperatingSystem.IsWindows() then
            FileTokenStore(directory, Dpapi.protect, Dpapi.unprotect) :> ITokenStore
        elif
            options.AllowKeyring
            && OperatingSystem.IsLinux()
            && executableOnPath "secret-tool"
        then
            let fallback =
                if options.AllowFileFallback then
                    Some(fileStore :> ITokenStore)
                else
                    None

            KeyringTokenStore(options.ServiceName, SecretTool, fallback) :> ITokenStore
        elif options.AllowKeyring && OperatingSystem.IsMacOS() && executableOnPath "security" then
            let fallback =
                if options.AllowFileFallback then
                    Some(fileStore :> ITokenStore)
                else
                    None

            KeyringTokenStore(options.ServiceName, MacOsSecurity, fallback) :> ITokenStore
        elif options.AllowFileFallback then
            fileStore :> ITokenStore
        else
            UnavailableTokenStore(
                "No operating-system keyring is available. "
                + "Enable the local file fallback in the AI settings to store keys on this machine."
            )
            :> ITokenStore

    let createDefault () = create Options.defaults
