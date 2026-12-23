namespace Fenix.Platform

open System

/// One channel of samples in [-1, 1]. Clips are shared, never copied: build one once and play it as often as needed.
type AudioClip = { SampleRate: int; Samples: float32[] }

[<Struct>]
type PlayOptions =
    {
        /// 1 plays the clip as it is; 0 is silence.
        Gain: float32
        /// -1 is left, 1 is right.
        Pan: float32
        /// 2 plays twice as fast and an octave higher.
        Pitch: float32
        Loop: bool
        /// Seconds the sound takes to reach its gain.
        FadeIn: float32
    }

    static member Default =
        { Gain = 1f
          Pan = 0f
          Pitch = 1f
          Loop = false
          FadeIn = 0f }

/// A sound being played. It stays valid after the sound ends; using it then does nothing.
[<Struct>]
type AudioVoice = private { Slot: int; Serial: int }

[<Struct>]
type private Voice =
    {
        mutable Clip: AudioClip
        mutable Serial: int
        mutable Active: bool
        mutable Loop: bool
        mutable Cursor: float
        mutable Step: float
        mutable Left: float32
        mutable Right: float32
        mutable TargetLeft: float32
        mutable TargetRight: float32
        /// Change per sample while a gain moves to its target.
        mutable Slope: float32
        mutable Ending: bool
    }

/// Mixes clips into interleaved stereo. Any thread may play and any may render; rendering allocates nothing.
type AudioMixer(sampleRate: int, ?voices: int) =
    do
        if sampleRate <= 0 then
            invalidArg "sampleRate" "the sample rate must be positive"

    let pool = Array.zeroCreate<Voice> (max 1 (defaultArg voices 64))
    let gate = obj ()
    let mutable serial = 0
    let mutable master = 1f
    let mutable heard = 1f

    /// Gains never jump: a step in the signal is a click.
    let shortest = 1f / (0.004f * float32 sampleRate)

    let slopeOf seconds =
        if seconds <= 0.004f then
            shortest
        else
            1f / (seconds * float32 sampleRate)

    // Equal power, so a sound is as loud in the middle as at either side.
    let sides gain pan =
        let angle = (Math.Clamp(pan, -1f, 1f) + 1f) * MathF.PI * 0.25f
        let gain = max 0f gain
        struct (gain * MathF.Cos angle, gain * MathF.Sin angle)

    let toward value target step =
        if value < target then min target (value + step)
        elif value > target then max target (value - step)
        else value

    let quietest () =
        let mutable best = 0
        let mutable level = Single.MaxValue

        for index = 0 to pool.Length - 1 do
            let voice = &pool[index]

            let loudness =
                if not voice.Active then -1f
                elif voice.Loop then Single.MaxValue
                else voice.TargetLeft + voice.TargetRight

            if loudness < level then
                best <- index
                level <- loudness

        best

    member _.SampleRate = sampleRate

    /// Gain of everything, applied smoothly.
    member _.Master
        with get () = master
        and set (value: float32) = lock gate (fun () -> master <- max 0f value)

    member _.ActiveVoices =
        lock gate (fun () ->
            let mutable count = 0

            for index = 0 to pool.Length - 1 do
                if pool[index].Active then
                    count <- count + 1

            count)

    /// Starts a clip. With every voice busy the quietest one that does not loop gives way.
    member _.Play(clip: AudioClip, options: PlayOptions) : AudioVoice =
        if clip.Samples.Length = 0 || clip.SampleRate <= 0 then
            { Slot = 0; Serial = 0 }
        else
            lock gate (fun () ->
                let slot = quietest ()
                let voice = &pool[slot]
                serial <- serial + 1
                let struct (left, right) = sides options.Gain options.Pan
                voice.Clip <- clip
                voice.Serial <- serial
                voice.Active <- true
                voice.Loop <- options.Loop
                voice.Cursor <- 0.0

                voice.Step <-
                    float (Math.Clamp(options.Pitch, 0.05f, 8f)) * float clip.SampleRate
                    / float sampleRate

                voice.TargetLeft <- left
                voice.TargetRight <- right
                voice.Ending <- false

                if options.FadeIn > 0f then
                    voice.Left <- 0f
                    voice.Right <- 0f
                    voice.Slope <- slopeOf options.FadeIn * max left right
                else
                    voice.Left <- left
                    voice.Right <- right
                    voice.Slope <- shortest

                { Slot = slot; Serial = serial })

    /// Moves a playing sound to another gain and side over some seconds.
    member _.Set(voice: AudioVoice, gain: float32, pan: float32, seconds: float32) =
        lock gate (fun () ->
            let playing = &pool[voice.Slot]

            if playing.Active && playing.Serial = voice.Serial && not playing.Ending then
                let struct (left, right) = sides gain pan
                playing.TargetLeft <- left
                playing.TargetRight <- right

                playing.Slope <- slopeOf seconds * max (abs (left - playing.Left)) (abs (right - playing.Right)))

    /// Fades a sound out and frees its voice.
    member _.Stop(voice: AudioVoice, seconds: float32) =
        lock gate (fun () ->
            let playing = &pool[voice.Slot]

            if playing.Active && playing.Serial = voice.Serial then
                playing.TargetLeft <- 0f
                playing.TargetRight <- 0f
                playing.Slope <- slopeOf seconds * max playing.Left playing.Right
                playing.Ending <- true)

    member _.StopAll(seconds: float32) =
        lock gate (fun () ->
            for index = 0 to pool.Length - 1 do
                let playing = &pool[index]

                if playing.Active then
                    playing.TargetLeft <- 0f
                    playing.TargetRight <- 0f
                    playing.Slope <- slopeOf seconds * max playing.Left playing.Right
                    playing.Ending <- true)

    /// Fills interleaved left and right samples.
    member _.Render(output: Span<float32>) =
        output.Clear()
        let frames = output.Length / 2
        let mutable locked = false

        try
            Threading.Monitor.Enter(gate, &locked)

            for index = 0 to pool.Length - 1 do
                let voice = &pool[index]

                if voice.Active then
                    let samples = voice.Clip.Samples
                    let length = float samples.Length
                    let mutable frame = 0

                    while frame < frames && voice.Active do
                        let at = int voice.Cursor
                        let blend = float32 (voice.Cursor - float at)

                        let next =
                            if at + 1 < samples.Length then samples[at + 1]
                            elif voice.Loop then samples[0]
                            else 0f

                        let value = samples[at] + (next - samples[at]) * blend
                        output[2 * frame] <- output[2 * frame] + value * voice.Left
                        output[2 * frame + 1] <- output[2 * frame + 1] + value * voice.Right
                        voice.Left <- toward voice.Left voice.TargetLeft voice.Slope
                        voice.Right <- toward voice.Right voice.TargetRight voice.Slope
                        voice.Cursor <- voice.Cursor + voice.Step

                        if voice.Cursor >= length then
                            if voice.Loop then
                                voice.Cursor <- voice.Cursor % length
                            else
                                voice.Active <- false

                        if voice.Ending && voice.Left <= 0f && voice.Right <= 0f then
                            voice.Active <- false

                        frame <- frame + 1

            for frame = 0 to frames - 1 do
                heard <- toward heard master shortest

                for side = 0 to 1 do
                    let value = output[2 * frame + side] * heard
                    let size = abs value

                    // Untouched up to 0.7; above it peaks bend toward 1 instead of clipping.
                    output[2 * frame + side] <-
                        if size <= 0.7f then
                            value
                        else
                            float32 (sign value) * (0.7f + 0.3f * MathF.Tanh((size - 0.7f) / 0.3f))
        finally
            if locked then
                Threading.Monitor.Exit gate

/// A device playing what its mixer holds.
type IAudioOutput =
    inherit IDisposable
    abstract member Mixer: AudioMixer
