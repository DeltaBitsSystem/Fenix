module Fenix.Platform.Tests.AudioTests

open System
open System.Numerics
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

/// A tone at a real sample rate, where filters have room to work.
let private hifi = 48000

let private tone (frequency: float32) seconds =
    { SampleRate = hifi
      Samples =
        Array.init (int (seconds * float hifi)) (fun index ->
            0.5f * MathF.Sin(2f * MathF.PI * frequency * float32 index / float32 hifi)) }

/// Loudness of one side after the first tenth of a second.
let private loudness side (output: float32[]) =
    let from = output.Length / 20
    let mutable sum = 0f

    for frame in from .. output.Length / 2 - 1 do
        sum <- sum + output[2 * frame + side] * output[2 * frame + side]

    MathF.Sqrt(sum / float32 (output.Length / 2 - from))

let private heardThrough filter frequency =
    let mixer = AudioMixer hifi

    mixer.Play(
        tone frequency 1.,
        { PlayOptions.Default with
            Filter = filter }
    )
    |> ignore

    loudness 0 (render mixer 24000)

let private at position =
    { PlayOptions.Default with
        Place = ValueSome { Position = position; Reach = 10f } }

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

          test "a low-pass keeps the lows and takes the highs, a high-pass the opposite" {
              let low = heardThrough (AudioFilter.Below 500f)
              let high = heardThrough (AudioFilter.Above 2000f)
              let plain = heardThrough AudioFilter.Open 100f

              Expect.floatClose
                  Accuracy.medium
                  (float plain)
                  (0.25 * sqrt 0.5 * sqrt 2.)
                  "an open filter changes nothing"

              Expect.isGreaterThan (low 100f) (plain * 0.95f) "lows pass"
              Expect.isLessThan (low 4000f) (plain * 0.05f) "highs do not"
              Expect.isGreaterThan (high 8000f) (plain * 0.9f) "highs pass"
              Expect.isLessThan (high 200f) (plain * 0.05f) "lows do not"
          }

          test "a filter glides while the sound plays, without a click" {
              let mixer = AudioMixer hifi
              let voice = mixer.Play(tone 3000f 2., PlayOptions.Default)
              let before = loudness 0 (render mixer 9600)
              mixer.SetFilter(voice, AudioFilter.Below 300f)
              let change = render mixer 4800
              let after = loudness 0 (render mixer 9600)
              Expect.isLessThan after (before * 0.05f) "muffled"

              let jumps =
                  [ for frame in 1..4799 -> abs (change[2 * frame] - change[2 * (frame - 1)]) ]

              Expect.isLessThan (List.max jumps) 0.16f "no step larger than the tone's own"
              mixer.SetFilter(voice, AudioFilter.Open)
              render mixer 9600 |> ignore
              Expect.floatClose Accuracy.low (float (loudness 0 (render mixer 9600))) (float before) "and back"
          }

          test "extreme cutoffs stay stable" {
              for cutoff in [ 0f; 1f; 23999f; 1e9f; nanf ] do
                  for filter in [ AudioFilter.Below cutoff; AudioFilter.Above cutoff ] do
                      let level = heardThrough filter 1000f
                      Expect.isTrue (Single.IsFinite level && level < 0.6f) $"{filter} gives {level}"
          }

          test "a place decides loudness, side, delay and tone" {
              let listener = AudioListener.Default

              let cues position =
                  Hearing.cues listener 1f { Position = position; Reach = 10f }

              let ahead = cues (Vector3(0f, 0f, 10f))
              Expect.floatClose Accuracy.medium (float ahead.Left) (0.5 * sqrt 0.5) "half as loud at its reach"
              Expect.equal ahead.Left ahead.Right "the same in both ears"
              let right = cues (Vector3(10f, 0f, 0f))
              Expect.isGreaterThan right.Right (right.Left * 2f) "louder on its side"
              Expect.equal right.RightDelay 0f "first on its side"
              Expect.floatClose Accuracy.medium (float right.LeftDelay) (float Hearing.maxDelay) "later on the other"
              Expect.isLessThan right.LeftCutoff (right.RightCutoff * 0.2f) "and duller"
              let behind = cues (Vector3(0f, 0f, -10f))
              Expect.isLessThan behind.LeftCutoff (ahead.LeftCutoff * 0.5f) "what is behind is duller"
              let inside = cues Vector3.Zero
              Expect.equal inside.LeftDelay 0f "a sound in the head has no side"
          }

          test "the far ear hears the same sound later" {
              let mixer = AudioMixer hifi

              let clip =
                  { SampleRate = hifi
                    Samples = Array.create 400 0.5f }

              mixer.Play(clip, at (Vector3(5f, 0f, 0f))) |> ignore
              let output = render mixer 600

              let first side =
                  Seq.findIndex (fun frame -> abs output[2 * frame + side] > 1e-4f) (seq { 0..599 })

              let delay = first 0 - first 1
              Expect.isTrue (delay >= 28 && delay <= 34) $"some 32 samples, got {delay}"
              Expect.equal mixer.ActiveVoices 0 "and the voice ends after both"
          }

          test "a placed sound follows the head and its own movement" {
              let mixer = AudioMixer hifi
              let voice = mixer.Play(tone 400f 4., at (Vector3(3f, 0f, 0f)))
              let output = render mixer 9600
              Expect.isGreaterThan (loudness 1 output) (loudness 0 output) "starts on the right"

              mixer.Listener <-
                  { AudioListener.Default with
                      Right = -Vector3.UnitX
                      Forward = -Vector3.UnitZ }

              render mixer 4800 |> ignore
              let output = render mixer 9600
              Expect.isGreaterThan (loudness 0 output) (loudness 1 output) "the head turned around"
              mixer.Move(voice, Vector3(-300f, 0f, 0f))
              render mixer 4800 |> ignore
              Expect.isLessThan (loudness 1 (render mixer 9600)) 0.01f "it went away"
          }

          test "each bus has its own gain and filter" {
              let play bus =
                  let mixer = AudioMixer hifi
                  mixer.SetBusGain(AudioBus.Music, 0f)
                  mixer.SetBusFilter(AudioBus.Ambience, AudioFilter.Below 200f)
                  mixer.Play(tone 3000f 1., { PlayOptions.Default with Bus = bus }) |> ignore
                  render mixer 4800 |> ignore
                  loudness 0 (render mixer 9600)

              Expect.isLessThan (play AudioBus.Music) 1e-5f "silenced"
              Expect.isLessThan (play AudioBus.Ambience) (play AudioBus.Effects * 0.05f) "muffled"

              Expect.floatClose
                  Accuracy.low
                  (float (play AudioBus.Interface))
                  (float (play AudioBus.Effects))
                  "untouched"
          }

          test "deafness muffles the world, spares the interface and wears off" {
              let after bus seconds =
                  let mixer = AudioMixer hifi
                  mixer.Play(tone 5000f 4., { PlayOptions.Default with Bus = bus }) |> ignore
                  mixer.Deafen(1f, 1f)
                  render mixer (int (seconds * float hifi)) |> ignore
                  loudness 0 (render mixer 4800)

              let normal = 0.25f
              Expect.isLessThan (after AudioBus.Effects 0.05) (normal * 0.3f) "muffled at once"
              Expect.isGreaterThan (after AudioBus.Interface 0.05) (normal * 0.9f) "the interface is not"
              Expect.isGreaterThan (after AudioBus.Effects 1.6) (normal * 0.95f) "back to normal"
              let mixer = AudioMixer hifi
              mixer.Deafen(1f, 4f)
              mixer.Deafen(0.2f, 0.1f)
              Expect.equal mixer.Deafness 1f "a small one does not shorten a big one"
              render mixer (2 * hifi) |> ignore
              Expect.isGreaterThan mixer.Deafness 0.4f "still going"
              mixer.Recover()
              Expect.equal mixer.Deafness 0f "healed"
          }

          test "rendering allocates nothing" {
              let mixer = AudioMixer rate
              mixer.Play(constant 1.0, { PlayOptions.Default with Loop = true }) |> ignore

              mixer.Play(
                  constant 1.0,
                  { at (Vector3(2f, 0f, 1f)) with
                      Loop = true
                      Filter = AudioFilter.Below 200f
                      Bus = AudioBus.Ambience }
              )
              |> ignore

              let output = Array.zeroCreate<float32> 200

              let allocated () =
                  mixer.Deafen(1f, 30f)
                  let before = GC.GetAllocatedBytesForCurrentThread()

                  for index in 1..100 do
                      mixer.Listener <-
                          { AudioListener.Default with
                              Position = Vector3(float32 index, 0f, 0f) }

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
