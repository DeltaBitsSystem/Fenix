module Fenix.Platform.Tests.AudioTests

open System
open Expecto
open System.Runtime.InteropServices
open Fenix.Platform
open Fenix.Platform.Sdl

let private rate = 1000

let private constant seconds =
    { SampleRate = rate
      Samples = Array.create (int (seconds * float rate)) 0.5f }

let private render (mixer: AudioMixer) frames =
    let output = Array.zeroCreate<float32> (2 * frames)
    mixer.Render(Span output)
    output

[<DllImport("SDL3", CallingConvention = CallingConvention.Cdecl)>]
extern bool private SDL_SetHint(string name, string value)

[<Tests>]
let tests =
    testList
        "Audio"
        [ test "a sound plays once, for as long as it lasts" {
              let mixer = AudioMixer rate
              mixer.Play(constant 0.1, PlayOptions.Default) |> ignore
              let output = render mixer 200
              Expect.floatClose Accuracy.medium (float output[20]) (0.5 * sqrt 0.5) "both sides share the power"
              Expect.equal output[20] output[21] "in the middle they are equal"
              Expect.equal output[2 * 150] 0f "it ends with its clip"
              Expect.equal mixer.ActiveVoices 0 "and frees its voice"
          }

          test "pan sends the sound to one side" {
              let mixer = AudioMixer rate
              mixer.Play(constant 0.1, { PlayOptions.Default with Pan = 1f }) |> ignore
              let output = render mixer 20
              Expect.isLessThan (abs output[20]) 1e-5f "nothing on the left"
              Expect.floatClose Accuracy.medium (float output[21]) 0.5 "all of it on the right"
          }

          test "pitch shortens a sound" {
              let mixer = AudioMixer rate
              mixer.Play(constant 0.1, { PlayOptions.Default with Pitch = 2f }) |> ignore
              let output = render mixer 100
              Expect.isGreaterThan output[2 * 40] 0f "still going before half its length"
              Expect.equal output[2 * 60] 0f "over after it"
          }

          test "a loop goes on until it is stopped, and stops without a click" {
              let mixer = AudioMixer rate
              let voice = mixer.Play(constant 0.05, { PlayOptions.Default with Loop = true })
              render mixer 500 |> ignore
              Expect.equal mixer.ActiveVoices 1 "ten times its length later it still plays"
              mixer.Stop(voice, 0.1f)
              let output = render mixer 200

              let steps =
                  [ for frame in 1..199 -> abs (output[2 * frame] - output[2 * (frame - 1)]) ]

              Expect.isLessThan (List.max steps) 0.02f "it fades"
              Expect.equal mixer.ActiveVoices 0 "to nothing"
          }

          test "the voice of a finished sound does not touch the one that took its place" {
              let mixer = AudioMixer(rate, 1)
              let first = mixer.Play(constant 0.01, PlayOptions.Default)
              render mixer 20 |> ignore
              mixer.Play(constant 1.0, PlayOptions.Default) |> ignore
              mixer.Stop(first, 0f)
              render mixer 50 |> ignore
              Expect.equal mixer.ActiveVoices 1 "the second sound goes on"
          }

          test "with every voice busy the quietest gives way and loops stay" {
              let mixer = AudioMixer(rate, 2)

              mixer.Play(
                  constant 1.0,
                  { PlayOptions.Default with
                      Loop = true
                      Gain = 0.01f }
              )
              |> ignore

              let quiet = mixer.Play(constant 1.0, { PlayOptions.Default with Gain = 0.1f })
              mixer.Play(constant 1.0, PlayOptions.Default) |> ignore
              mixer.Stop(quiet, 0f)
              render mixer 50 |> ignore
              Expect.equal mixer.ActiveVoices 2 "the loop and the new sound"
          }

          test "a crowd of loud sounds never clips" {
              let mixer = AudioMixer rate

              for _ in 1..40 do
                  mixer.Play(constant 0.1, PlayOptions.Default) |> ignore

              Expect.isLessThanOrEqual (render mixer 50 |> Array.max) 1f "within full scale"
          }

          test "master silences everything" {
              let mixer = AudioMixer rate
              mixer.Play(constant 1.0, PlayOptions.Default) |> ignore
              mixer.Master <- 0f
              render mixer 20 |> ignore
              Expect.equal (render mixer 20 |> Array.max) 0f "after the few milliseconds it takes to fall"
          }

          test "rendering allocates nothing" {
              let mixer = AudioMixer rate
              mixer.Play(constant 1.0, { PlayOptions.Default with Loop = true }) |> ignore
              let output = Array.zeroCreate<float32> 200

              let allocated () =
                  let before = GC.GetAllocatedBytesForCurrentThread()

                  for _ in 1..100 do
                      mixer.Render(Span output)

                  GC.GetAllocatedBytesForCurrentThread() - before

              // The first round includes what the runtime allocates to compile the loop.
              allocated () |> ignore
              Expect.equal (allocated ()) 0L "no garbage on the audio thread"
          }

          test "sound outlives the windows" {
              SDL_SetHint("SDL_VIDEO_DRIVER", "dummy") |> ignore
              SDL_SetHint("SDL_AUDIO_DRIVER", "dummy") |> ignore

              match SdlAudioOutput.Open(milliseconds = 20) with
              | Error reason -> failtest reason
              | Ok output ->
                  let host = new SdlApplicationHost() :> IApplicationHost

                  let voice =
                      { constant 0.05 with
                          SampleRate = output.Mixer.SampleRate }

                  host.Dispose()
                  output.Mixer.Play(voice, PlayOptions.Default) |> ignore
                  let waited = Diagnostics.Stopwatch.StartNew()

                  while output.Mixer.ActiveVoices > 0 && waited.ElapsedMilliseconds < 5000L do
                      Threading.Thread.Sleep 5

                  let left = output.Mixer.ActiveVoices
                  output.Dispose()
                  Expect.equal left 0 "it kept playing"
          } ]
