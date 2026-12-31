namespace Fenix.Platform

open System
open System.Numerics

/// One channel of samples in [-1, 1]. Clips are shared, never copied: build one once and play it as often as needed.
type AudioClip = { SampleRate: int; Samples: float32[] }

/// The band of frequencies that gets through, in hertz. Outside of it sound falls 12 dB per octave.
[<Struct>]
type AudioFilter =
    {
        /// What is above fades out; infinity lets everything through.
        LowPass: float32
        /// What is below fades out; 0 lets everything through.
        HighPass: float32
    }

    static member Open =
        { LowPass = Single.PositiveInfinity
          HighPass = 0f }

    static member Below cutoff =
        { AudioFilter.Open with
            LowPass = cutoff }

    static member Above cutoff =
        { AudioFilter.Open with
            HighPass = cutoff }

/// The groups sounds are mixed in, each with its own gain and filter.
[<RequireQualifiedAccess>]
type AudioBus =
    | Effects = 0
    | Interface = 1
    | Music = 2
    | Ambience = 3

/// Where a sound comes from.
[<Struct>]
type AudioPlace =
    {
        Position: Vector3
        /// Distance at which it has lost half of its loudness.
        Reach: float32
    }

/// The head that hears. `Right` and `Forward` are unit vectors.
[<Struct>]
type AudioListener =
    { Position: Vector3
      Right: Vector3
      Forward: Vector3 }

    static member Default =
        { Position = Vector3.Zero
          Right = Vector3.UnitX
          Forward = Vector3.UnitZ }

[<Struct>]
type PlayOptions =
    {
        /// 1 plays the clip as it is; 0 is silence.
        Gain: float32
        /// -1 is left, 1 is right. A sound with a place ignores it.
        Pan: float32
        /// 2 plays twice as fast and an octave higher.
        Pitch: float32
        Loop: bool
        /// Seconds the sound takes to reach its gain.
        FadeIn: float32
        Filter: AudioFilter
        Bus: AudioBus
        /// With a place, distance and direction decide the loudness, the delay and the tone in each ear.
        Place: AudioPlace voption
    }

    static member Default =
        { Gain = 1f
          Pan = 0f
          Pitch = 1f
          Loop = false
          FadeIn = 0f
          Filter = AudioFilter.Open
          Bus = AudioBus.Effects
          Place = ValueNone }

/// How a place sounds in each ear.
[<Struct>]
type EarCues =
    {
        Left: float32
        Right: float32
        /// Seconds the sound takes to go around the head.
        LeftDelay: float32
        RightDelay: float32
        /// Frequency above which the head shadows the ear.
        LeftCutoff: float32
        RightCutoff: float32
    }

module Hearing =
    /// Longest difference between the ears, for a sound exactly at one side.
    let maxDelay = 0.00066f

    let private openEar = 18000f
    let private shadowed = 1800f
    let private behind = 6500f

    /// Loudness left after `distance`.
    let attenuation reach distance =
        let ratio = distance / max 1e-3f reach
        1f / (1f + ratio * ratio)

    /// Equal power, so a sound is as loud in the middle as at either side.
    let sides gain pan =
        let angle = (Math.Clamp(pan, -1f, 1f) + 1f) * MathF.PI * 0.25f
        let gain = max 0f gain
        struct (gain * MathF.Cos angle, gain * MathF.Sin angle)

    /// Cutoff of an ear that hears up to `ceiling` in the open, by how far the head shadows it.
    let private shadedCutoff ceiling shade =
        ceiling * MathF.Pow(shadowed / ceiling, shade)

    let cues (listener: AudioListener) gain (place: AudioPlace) =
        let offset = place.Position - listener.Position
        let distance = offset.Length()
        // Inside the head there is no direction.
        let presence = Math.Clamp(distance / 0.5f, 0f, 1f)

        let direction = if distance > 1e-4f then offset / distance else Vector3.Zero

        let side = Math.Clamp(Vector3.Dot(listener.Right, direction), -1f, 1f) * presence
        let back = max 0f -(Vector3.Dot(listener.Forward, direction)) * presence

        let struct (left, right) =
            sides (gain * attenuation place.Reach distance) (side * 0.8f)

        let ceiling = openEar + (behind - openEar) * back

        { Left = left
          Right = right
          LeftDelay = maxDelay * max 0f side
          RightDelay = maxDelay * max 0f -side
          LeftCutoff = shadedCutoff ceiling (max 0f side)
          RightCutoff = shadedCutoff ceiling (max 0f -side) }

/// A sound being played. It stays valid after the sound ends; using it then does nothing.
[<Struct>]
type AudioVoice = private { Slot: int; Serial: int }

/// A second-order Butterworth filter over two channels whose cutoff glides to its target.
[<Struct>]
type private Biquad =
    { mutable Cutoff: float32
      mutable Target: float32
      mutable Working: bool
      mutable B0: float32
      mutable B1: float32
      mutable A1: float32
      mutable A2: float32
      mutable Left1: float32
      mutable Left2: float32
      mutable Right1: float32
      mutable Right2: float32 }

[<Struct>]
type private Voice =
    {
        mutable Clip: AudioClip
        mutable Serial: int
        mutable Active: bool
        mutable Loop: bool
        /// True once a loop has gone around, so a delayed ear hears the end of the clip and not silence.
        mutable Around: bool
        mutable Cursor: float
        mutable Step: float
        mutable Left: float32
        mutable Right: float32
        mutable TargetLeft: float32
        mutable TargetRight: float32
        /// Change per sample while a gain moves to its target.
        mutable Slope: float32
        mutable Ending: bool
        mutable Bus: int
        mutable Gain: float32
        mutable Placed: bool
        mutable Place: AudioPlace
        /// Delays in samples of the output.
        mutable LeftDelay: float32
        mutable RightDelay: float32
        mutable TargetLeftDelay: float32
        mutable TargetRightDelay: float32
        /// Share of the way to the input that a shadowed ear moves per sample.
        mutable LeftOpen: float32
        mutable RightOpen: float32
        mutable LeftHeard: float32
        mutable RightHeard: float32
        mutable Low: Biquad
        mutable High: Biquad
    }

[<Struct>]
type private Bus =
    { mutable Gain: float32
      mutable Heard: float32
      mutable Filter: AudioFilter
      mutable Low: Biquad
      mutable High: Biquad }

/// Mixes clips into interleaved stereo. Any thread may play and any may render; rendering allocates nothing.
type AudioMixer(sampleRate: int, ?voices: int) =
    do
        if sampleRate <= 0 then
            invalidArg "sampleRate" "the sample rate must be positive"

    /// Frames between two updates of filters and places.
    let block = 64
    let busCount = 4
    let pool = Array.zeroCreate<Voice> (max 1 (defaultArg voices 64))

    let buses =
        Array.init busCount (fun _ ->
            let mutable bus = Unchecked.defaultof<Bus>
            bus.Gain <- 1f
            bus.Heard <- 1f
            bus.Filter <- AudioFilter.Open
            bus.Low.Cutoff <- Single.PositiveInfinity
            bus.Low.Target <- Single.PositiveInfinity
            bus)

    let submixes = Array.init busCount (fun _ -> Array.zeroCreate<float32> (2 * block))
    let gate = obj ()
    let rate = float32 sampleRate
    /// A cutoff this high or this low is as good as no filter.
    let highest = 0.45f * rate
    let lowest = 10f
    let mutable serial = 0
    let mutable master = 1f
    let mutable heard = 1f
    let mutable listener = AudioListener.Default
    /// From 0, hearing well, to 1.
    let mutable deafness = 0f
    let mutable recovery = 0f
    let mutable ringing = 0f
    let mutable ringPhase = 0f

    /// Gains never jump: a step in the signal is a click.
    let shortest = 1f / (0.004f * rate)

    /// Share of the way a cutoff glides in a block; it settles in some ten milliseconds.
    let glide = 1f - MathF.Exp(-float32 block / (0.004f * rate))

    let slopeOf seconds =
        if seconds <= 0.004f then
            shortest
        else
            1f / (seconds * rate)

    let toward value target step =
        if value < target then min target (value + step)
        elif value > target then max target (value - step)
        else value

    let clampLow cutoff =
        if Single.IsNaN cutoff || cutoff >= highest then
            Single.PositiveInfinity
        else
            max 20f cutoff

    let clampHigh cutoff =
        if Single.IsNaN cutoff || cutoff <= lowest then
            0f
        else
            min highest cutoff

    /// The coefficients of a low-pass; a high-pass is told apart by the sign of `B1`.
    let tune (filter: byref<Biquad>) isHigh =
        let angle = 2f * MathF.PI * Math.Clamp(filter.Cutoff, lowest, highest) / rate
        let cosine = MathF.Cos angle
        let alpha = MathF.Sin angle * 0.70710678f
        let scale = 1f / (1f + alpha)

        if isHigh then
            filter.B0 <- (1f + cosine) * 0.5f * scale
            filter.B1 <- -(1f + cosine) * scale
        else
            filter.B0 <- (1f - cosine) * 0.5f * scale
            filter.B1 <- (1f - cosine) * scale

        filter.A1 <- -2f * cosine * scale
        filter.A2 <- (1f - alpha) * scale

    let rest (filter: byref<Biquad>) =
        filter.Working <- false
        filter.Left1 <- 0f
        filter.Left2 <- 0f
        filter.Right1 <- 0f
        filter.Right2 <- 0f

    /// Starts at the target without gliding.
    let settle (filter: byref<Biquad>) cutoff isHigh =
        rest &filter
        filter.Cutoff <- cutoff
        filter.Target <- cutoff
        filter.Working <- if isHigh then cutoff > 0f else Single.IsFinite cutoff

        if filter.Working then
            tune &filter isHigh

    let effective isHigh cutoff =
        if isHigh then max lowest cutoff else min highest cutoff

    /// Moves a cutoff toward its target. A filter that opens completely stops costing anything.
    let update (filter: byref<Biquad>) isHigh =
        if filter.Cutoff <> filter.Target then
            let idle = if isHigh then lowest else highest

            let from = effective isHigh filter.Cutoff
            let target = effective isHigh filter.Target
            // In octaves, as it is heard.
            let next = from * MathF.Pow(target / from, glide)
            filter.Working <- true

            if abs (next - target) <= 0.005f * target then
                filter.Cutoff <- filter.Target

                if target = idle then rest &filter else tune &filter isHigh
            else
                filter.Cutoff <- next
                tune &filter isHigh

    let runLeft (filter: byref<Biquad>) (input: float32) =
        let output = filter.B0 * input + filter.Left1
        filter.Left1 <- filter.B1 * input - filter.A1 * output + filter.Left2
        filter.Left2 <- filter.B0 * input - filter.A2 * output
        output

    let runRight (filter: byref<Biquad>) (input: float32) =
        let output = filter.B0 * input + filter.Right1
        filter.Right1 <- filter.B1 * input - filter.A1 * output + filter.Right2
        filter.Right2 <- filter.B0 * input - filter.A2 * output
        output

    let openness cutoff =
        if cutoff >= highest then
            1f
        else
            1f - MathF.Exp(-2f * MathF.PI * cutoff / rate)

    /// Points a placed voice at where it is now, `immediately` or over the next block.
    let locate (voice: byref<Voice>) immediately =
        let cues = Hearing.cues listener voice.Gain voice.Place

        if not voice.Ending then
            voice.TargetLeft <- cues.Left
            voice.TargetRight <- cues.Right

        voice.TargetLeftDelay <- cues.LeftDelay * rate
        voice.TargetRightDelay <- cues.RightDelay * rate
        voice.LeftOpen <- openness cues.LeftCutoff
        voice.RightOpen <- openness cues.RightCutoff

        if immediately then
            voice.LeftDelay <- voice.TargetLeftDelay
            voice.RightDelay <- voice.TargetRightDelay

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

    /// The clip at a fractional position; silent before its start and after its end.
    let sampleAt (samples: float32[]) (position: float) loop around =
        let position =
            if position < 0.0 && around then
                position + float samples.Length
            else
                position

        if position < 0.0 || position >= float samples.Length then
            0f
        else
            let at = int position
            let blend = float32 (position - float at)

            let next =
                if at + 1 < samples.Length then samples[at + 1]
                elif loop then samples[0]
                else 0f

            samples[at] + (next - samples[at]) * blend

    let mixVoice (voice: byref<Voice>) frames =
        update &voice.Low false
        update &voice.High true

        if voice.Placed then
            locate &voice false

        let output = submixes[voice.Bus]
        let samples = voice.Clip.Samples
        let length = float samples.Length

        // The far ear still hears the end of the clip after the near one.
        let tail =
            if voice.Placed then
                float (max voice.LeftDelay voice.RightDelay) * voice.Step
            else
                0.0

        let mutable frame = 0

        while frame < frames && voice.Active do
            let mutable left =
                sampleAt samples (voice.Cursor - float voice.LeftDelay * voice.Step) voice.Loop voice.Around

            let mutable right =
                if voice.Placed then
                    sampleAt samples (voice.Cursor - float voice.RightDelay * voice.Step) voice.Loop voice.Around
                else
                    left

            if voice.Low.Working then
                left <- runLeft &voice.Low left
                right <- runRight &voice.Low right

            if voice.High.Working then
                left <- runLeft &voice.High left
                right <- runRight &voice.High right

            if voice.Placed then
                voice.LeftHeard <- voice.LeftHeard + (left - voice.LeftHeard) * voice.LeftOpen
                voice.RightHeard <- voice.RightHeard + (right - voice.RightHeard) * voice.RightOpen
                left <- voice.LeftHeard
                right <- voice.RightHeard
                // Fast enough to follow a turning head, slow enough not to bend the pitch.
                voice.LeftDelay <- toward voice.LeftDelay voice.TargetLeftDelay 0.02f
                voice.RightDelay <- toward voice.RightDelay voice.TargetRightDelay 0.02f

            output[2 * frame] <- output[2 * frame] + left * voice.Left
            output[2 * frame + 1] <- output[2 * frame + 1] + right * voice.Right
            voice.Left <- toward voice.Left voice.TargetLeft voice.Slope
            voice.Right <- toward voice.Right voice.TargetRight voice.Slope
            voice.Cursor <- voice.Cursor + voice.Step

            if voice.Loop then
                if voice.Cursor >= length then
                    voice.Cursor <- voice.Cursor % length
                    voice.Around <- true
            elif voice.Cursor >= length + tail then
                voice.Active <- false

            if voice.Ending && voice.Left <= 0f && voice.Right <= 0f then
                voice.Active <- false

            frame <- frame + 1

    let mixBus index (output: Span<float32>) frames =
        let bus = &buses[index]
        let submix = submixes[index]
        let isDeafened = deafness > 0f && index <> int AudioBus.Interface

        bus.Low.Target <-
            if isDeafened then
                min (clampLow bus.Filter.LowPass) (highest * MathF.Pow(min 1f (320f / highest), deafness))
            else
                clampLow bus.Filter.LowPass

        bus.High.Target <- clampHigh bus.Filter.HighPass
        update &bus.Low false
        update &bus.High true

        let gain =
            if isDeafened then
                bus.Gain * (1f - 0.75f * deafness)
            else
                bus.Gain

        for frame = 0 to frames - 1 do
            let mutable left = submix[2 * frame]
            let mutable right = submix[2 * frame + 1]

            if bus.Low.Working then
                left <- runLeft &bus.Low left
                right <- runRight &bus.Low right

            if bus.High.Working then
                left <- runLeft &bus.High left
                right <- runRight &bus.High right

            bus.Heard <- toward bus.Heard gain shortest
            output[2 * frame] <- output[2 * frame] + left * bus.Heard
            output[2 * frame + 1] <- output[2 * frame + 1] + right * bus.Heard

    let mixRinging (output: Span<float32>) frames =
        let level = 0.07f * deafness * deafness

        if level > 0f || ringing > 0f then
            for frame = 0 to frames - 1 do
                ringing <- toward ringing level (0.07f * shortest)
                ringPhase <- (ringPhase + 3150f / rate) % 1f
                let value = ringing * MathF.Sin(2f * MathF.PI * ringPhase)
                output[2 * frame] <- output[2 * frame] + value
                output[2 * frame + 1] <- output[2 * frame + 1] + value

        deafness <- max 0f (deafness - recovery * float32 frames)

    let finish (output: Span<float32>) frames =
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

    member _.SampleRate = sampleRate

    /// Gain of everything, applied smoothly.
    member _.Master
        with get () = master
        and set (value: float32) = lock gate (fun () -> master <- max 0f value)

    /// The head every placed sound is heard from. Playing sounds follow it.
    member _.Listener
        with get () = listener
        and set (value: AudioListener) =
            let mutable locked = false

            try
                Threading.Monitor.Enter(gate, &locked)
                listener <- value
            finally
                if locked then
                    Threading.Monitor.Exit gate

    member _.ActiveVoices =
        lock gate (fun () ->
            let mutable count = 0

            for index = 0 to pool.Length - 1 do
                if pool[index].Active then
                    count <- count + 1

            count)

    member _.BusGain(bus: AudioBus) = buses[int bus].Gain

    member _.SetBusGain(bus: AudioBus, gain: float32) =
        lock gate (fun () -> buses[int bus].Gain <- max 0f gain)

    member _.SetBusFilter(bus: AudioBus, filter: AudioFilter) =
        lock gate (fun () -> buses[int bus].Filter <- filter)

    /// From 0, hearing well, to 1, right after `Deafen` at full strength.
    member _.Deafness = deafness

    /// Muffles every bus but the interface and leaves the ears ringing, back to normal over
    /// `seconds`. It never shortens a deafness already going on.
    member _.Deafen(strength: float32, seconds: float32) =
        let strength = Math.Clamp(strength, 0f, 1f)

        if strength > 0f && seconds > 0f then
            lock gate (fun () ->
                let left = if recovery > 0f then deafness / recovery else 0f
                deafness <- max deafness strength
                recovery <- deafness / max left (seconds * rate))

    member _.Recover() = lock gate (fun () -> deafness <- 0f)

    /// Starts a clip. With every voice busy the quietest one that does not loop gives way.
    member _.Play(clip: AudioClip, options: PlayOptions) : AudioVoice =
        if clip.Samples.Length = 0 || clip.SampleRate <= 0 then
            { Slot = 0; Serial = 0 }
        else
            lock gate (fun () ->
                let slot = quietest ()
                let voice = &pool[slot]
                serial <- serial + 1
                voice.Clip <- clip
                voice.Serial <- serial
                voice.Active <- true
                voice.Loop <- options.Loop
                voice.Around <- false
                voice.Cursor <- 0.0

                voice.Step <-
                    float (Math.Clamp(options.Pitch, 0.05f, 8f)) * float clip.SampleRate
                    / float sampleRate

                voice.Ending <- false
                voice.Bus <- Math.Clamp(int options.Bus, 0, busCount - 1)
                voice.Gain <- options.Gain
                voice.LeftDelay <- 0f
                voice.RightDelay <- 0f
                voice.LeftHeard <- 0f
                voice.RightHeard <- 0f
                settle &voice.Low (clampLow options.Filter.LowPass) false
                settle &voice.High (clampHigh options.Filter.HighPass) true

                match options.Place with
                | ValueSome place ->
                    voice.Placed <- true
                    voice.Place <- place
                    locate &voice true
                | ValueNone ->
                    let struct (left, right) = Hearing.sides options.Gain options.Pan
                    voice.Placed <- false
                    voice.TargetLeft <- left
                    voice.TargetRight <- right

                if options.FadeIn > 0f then
                    voice.Left <- 0f
                    voice.Right <- 0f
                    voice.Slope <- slopeOf options.FadeIn * max voice.TargetLeft voice.TargetRight
                else
                    voice.Left <- voice.TargetLeft
                    voice.Right <- voice.TargetRight
                    voice.Slope <- shortest

                { Slot = slot; Serial = serial })

    /// Moves a playing sound to another gain and side over some seconds. A placed sound keeps its place.
    member _.Set(voice: AudioVoice, gain: float32, pan: float32, seconds: float32) =
        lock gate (fun () ->
            let playing = &pool[voice.Slot]

            if playing.Active && playing.Serial = voice.Serial && not playing.Ending then
                playing.Gain <- gain

                if playing.Placed then
                    locate &playing false
                else
                    let struct (left, right) = Hearing.sides gain pan
                    playing.TargetLeft <- left
                    playing.TargetRight <- right

                playing.Slope <-
                    slopeOf seconds
                    * max (abs (playing.TargetLeft - playing.Left)) (abs (playing.TargetRight - playing.Right)))

    /// Glides the filter of a playing sound to another band, for something that starts to be heard through a wall.
    member _.SetFilter(voice: AudioVoice, filter: AudioFilter) =
        lock gate (fun () ->
            let playing = &pool[voice.Slot]

            if playing.Active && playing.Serial = voice.Serial then
                playing.Low.Target <- clampLow filter.LowPass
                playing.High.Target <- clampHigh filter.HighPass)

    /// Moves a placed sound.
    member _.Move(voice: AudioVoice, position: Vector3) =
        lock gate (fun () ->
            let playing = &pool[voice.Slot]

            if playing.Active && playing.Serial = voice.Serial && playing.Placed then
                playing.Place <-
                    { playing.Place with
                        Position = position })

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
        let total = output.Length / 2
        let mutable locked = false

        try
            Threading.Monitor.Enter(gate, &locked)
            let mutable start = 0

            while start < total do
                let frames = min block (total - start)
                let part = output.Slice(2 * start, 2 * frames)

                for bus = 0 to busCount - 1 do
                    Array.Clear submixes[bus]

                for index = 0 to pool.Length - 1 do
                    if pool[index].Active then
                        mixVoice &pool[index] frames

                for bus = 0 to busCount - 1 do
                    mixBus bus part frames

                mixRinging part frames
                finish part frames
                start <- start + frames
        finally
            if locked then
                Threading.Monitor.Exit gate

/// A device playing what its mixer holds.
type IAudioOutput =
    inherit IDisposable
    abstract member Mixer: AudioMixer
