namespace Fenix.Platform.Sdl

open System
open System.Runtime.InteropServices
open System.Threading
open Fenix.Platform

[<Struct; StructLayout(LayoutKind.Sequential)>]
type internal SdlAudioSpec =
    { Format: int
      Channels: int
      Frequency: int }

module internal SdlAudioNative =
    [<Literal>]
    let InitAudio = 0x00000010u

    [<Literal>]
    let FormatFloat32 = 0x8120

    [<Literal>]
    let DefaultPlayback = 0xFFFFFFFFu

    [<DllImport(SdlNative.Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_InitSubSystem(uint32 flags)

    [<DllImport(SdlNative.Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_QuitSubSystem(uint32 flags)

    [<DllImport(SdlNative.Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_OpenAudioDeviceStream(uint32 device, SdlAudioSpec& spec, nativeint callback, nativeint userdata)

    [<DllImport(SdlNative.Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_ResumeAudioStreamDevice(nativeint stream)

    [<DllImport(SdlNative.Library, CallingConvention = CallingConvention.Cdecl)>]
    extern int SDL_GetAudioStreamQueued(nativeint stream)

    [<DllImport(SdlNative.Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_PutAudioStreamData(nativeint stream, nativeint data, int length)

    [<DllImport(SdlNative.Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_DestroyAudioStream(nativeint stream)

/// The system's default speakers. SDL follows the user when the default device changes.
type SdlAudioOutput private (stream: nativeint, mixer: AudioMixer) =
    // Ten milliseconds at a time and fifty ahead: soon enough to hear a kick with its picture, far enough ahead to
    // outlast a garbage collection.
    let frames = mixer.SampleRate / 100
    let ahead = 5 * frames * 2 * sizeof<float32>
    let block = GC.AllocateArray<float32>(2 * frames, pinned = true)
    let address = Marshal.UnsafeAddrOfPinnedArrayElement(block, 0)
    let mutable running = true

    let feed () =
        while Volatile.Read &running do
            while Volatile.Read &running && SdlAudioNative.SDL_GetAudioStreamQueued stream < ahead do
                mixer.Render(Span block)

                if not (SdlAudioNative.SDL_PutAudioStreamData(stream, address, block.Length * sizeof<float32>)) then
                    Volatile.Write(&running, false)

            Thread.Sleep 5

    let thread =
        Thread(feed, IsBackground = true, Name = "fenix audio", Priority = ThreadPriority.AboveNormal)

    do
        SdlAudioNative.SDL_ResumeAudioStreamDevice stream |> ignore
        thread.Start()

    /// Opens the default device. A machine without one is an error to report, not to crash on.
    static member Open(?sampleRate: int) : Result<IAudioOutput, string> =
        let sampleRate = defaultArg sampleRate 48000

        try
            if not (SdlAudioNative.SDL_InitSubSystem SdlAudioNative.InitAudio) then
                Error(SdlNative.lastError ())
            else
                let mutable spec =
                    { Format = SdlAudioNative.FormatFloat32
                      Channels = 2
                      Frequency = sampleRate }

                let stream =
                    SdlAudioNative.SDL_OpenAudioDeviceStream(SdlAudioNative.DefaultPlayback, &spec, 0n, 0n)

                if stream = 0n then
                    let reason = SdlNative.lastError ()
                    SdlAudioNative.SDL_QuitSubSystem SdlAudioNative.InitAudio
                    Error reason
                else
                    Ok(new SdlAudioOutput(stream, AudioMixer sampleRate) :> IAudioOutput)
        with
        | :? DllNotFoundException as error -> Error error.Message
        | :? EntryPointNotFoundException as error -> Error error.Message

    interface IAudioOutput with
        member _.Mixer = mixer

        member _.Dispose() =
            if thread.IsAlive then
                Volatile.Write(&running, false)
                thread.Join()
                SdlAudioNative.SDL_DestroyAudioStream stream
                SdlAudioNative.SDL_QuitSubSystem SdlAudioNative.InitAudio
