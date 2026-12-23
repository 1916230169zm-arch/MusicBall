using System.Numerics;
using System.Threading;

namespace MusicBall;

// The physics driver is the sole producer of strikes. There is no score cursor,
// playback clock or lookahead here. Read and Strike run on the same audio thread.
public sealed class Synth
{
    const int Rate = 44100, Block = 256, Fade = Rate / 50, MaxVoices = 128;
    static int Frames(double seconds) => checked((int)Math.Round(seconds * Rate));

    readonly int defaultProgram;
    readonly Dictionary<(int Program, int Pitch), Tone> bank;
    readonly Voice[] voices = new Voice[MaxVoices];
    readonly Vector2[] mix = new Vector2[Block];
    readonly float[] mono = new float[Block];
    readonly Room room = new();
    int active;
    float gain = 1;
    bool started;

    public Synth(Score score, int defaultProgram, CancellationToken ct)
        : this(defaultProgram, new())
    {
        ct.ThrowIfCancellationRequested();
        foreach (var note in score.Notes)
        {
            ct.ThrowIfCancellationRequested();
            var key = Key(note);
            if (!bank.ContainsKey(key)) bank.Add(key, MakeTone(key.Program, key.Pitch));
        }
        ct.ThrowIfCancellationRequested();
    }

    Synth(int defaultProgram, Dictionary<(int, int), Tone> bank)
    {
        this.defaultProgram = defaultProgram;
        this.bank = bank;
        for (int i = 0; i < voices.Length; i++) voices[i] = new();
    }

    // Only the immutable instrument data is shared. A seek starts in a quiet room.
    public Synth Fork() => new(defaultProgram, bank);

    (int Program, int Pitch) Key(Note note)
    {
        int program = note.Program < 0 ? defaultProgram : note.Program;
        if (program is not (0 or 9 or 11 or 13 or 24)) program = 10;
        return (note.Channel == 9 ? -1 : program, note.Pitch);
    }

    // Pitch and instrument must be in the prepared score. Velocity, duration
    // and the moment of impact may all change without rebuilding the bank.
    public void Strike(Note note)
    {
        var tone = bank[Key(note)];
        int slot = 0;
        bool closeHat = note.Channel == 9 && note.Pitch is 42 or 44;
        for (int i = 0; i < active; i++)
        {
            var voice = voices[i];
            if (voice.Channel == note.Channel &&
                ((voice.Pitch == note.Pitch && voice.SameInstrument(tone)) || (closeHat && voice.Pitch == 46)))
                voice.Damp();
            if (voice.Remaining < voices[slot].Remaining) slot = i;
        }
        // Bound callback work on dense MIDI. Reuse a voice near its end first.
        if (active < voices.Length) slot = active++;
        voices[slot].Start(note, tone);
        started = true;
    }

    public void Read(Span<short> stereo)
    {
        if ((stereo.Length & 1) != 0) throw new ArgumentException("需要成对的左右声道采样。", nameof(stereo));
        if (!started)
        {
            stereo.Clear();
            return;
        }

        while (!stereo.IsEmpty)
        {
            var dry = mix.AsSpan(0, Math.Min(Block, stereo.Length / 2));
            dry.Clear();
            int keep = 0;
            for (int i = 0; i < active; i++)
            {
                var voice = voices[i];
                voice.Mix(dry, mono);
                if (voice.Remaining == 0) continue;
                // Preserve summation order across arbitrary callback boundaries.
                voices[i] = voices[keep];
                voices[keep++] = voice;
            }
            active = keep;
            for (int i = 0; i < dry.Length; i++)
            {
                var pair = room.Process(dry[i]);
                float peak = Math.Max(Math.Abs(pair.X), Math.Abs(pair.Y));
                // Instant stereo-linked limiting, with about 100 ms recovery.
                gain += (1 - gain) * .000225f;
                if (peak * gain > .92f) gain = .92f / peak;
                pair *= 32767f * gain;
                stereo[2 * i] = (short)MathF.Round(pair.X);
                stereo[2 * i + 1] = (short)MathF.Round(pair.Y);
            }
            stereo = stereo[(dry.Length * 2)..];
        }
    }

    // Cache attack samples and resonator coefficients for each key. Only the
    // resonators of currently sounding voices advance.
    sealed record Tone(Mode[] Modes, float[] Noise, float[] Kick, float[] Rise, int Length, int Release);

    struct Mode(double a, double b, double x, double prev, int length, bool edge)
    {
        public void SetBrightness(float brightness)
        {
            if (!edge) return;
            x *= brightness;
            prev *= brightness;
        }

        public void Add(Span<float> samples, int position)
        {
            int count = Math.Min(samples.Length, length - position);
            double current = x, previous = prev;
            for (int i = 0; i < count; i++)
            {
                samples[i] += (float)current;
                (previous, current) = (current, a * current - b * previous);
            }
            x = current;
            prev = previous;
        }
    }

    sealed class Voice
    {
        // The guitar has the most resonators (16 harmonics + 3 body modes).
        readonly Mode[] modes = new Mode[19];
        Tone tone = null!;
        Vector2 gains;
        float brightness;
        int position, gate, end;
        public int Pitch { get; private set; }
        public int Channel { get; private set; }
        public int Remaining => end - position;
        public bool SameInstrument(Tone sound)=>ReferenceEquals(tone,sound);

        public void Start(Note note, Tone sound)
        {
            tone = sound;
            Pitch = note.Pitch;
            Channel = note.Channel;
            position = 0;
            gate = Channel == 9 ? tone.Length :
                Frames(Math.Clamp(note.End - note.Start, 0, tone.Length / (double)Rate));
            end = Math.Min(tone.Length, gate + tone.Release);

            float velocity = note.Velocity / 127f;
            brightness = .24f + .76f * velocity;
            float volume = .31f * MathF.Pow(velocity, 1.35f);
            float pan = Channel == 9 ? .05f : Math.Clamp((Pitch - 62) * .013f, -.4f, .4f);
            if (Channel != 9) volume *= Math.Clamp(1 - (Pitch - 65) * .006f, .7f, 1.12f);
            gains = new Vector2(MathF.Sqrt(1 - pan), MathF.Sqrt(1 + pan)) * volume;
            tone.Modes.AsSpan().CopyTo(modes);
            for (int i = 0; i < tone.Modes.Length; i++) modes[i].SetBrightness(brightness);
        }

        public void Damp()
        {
            // Simultaneous unisons belong to the same hit.
            if (position > 0) end = Math.Min(end, position + Fade);
        }

        public void Mix(Span<Vector2> dry, Span<float> scratch)
        {
            var samples = scratch[..Math.Min(dry.Length, Remaining)];
            samples.Clear();
            for (int i = 0; i < tone.Modes.Length; i++) modes[i].Add(samples, position);
            for (int i = 0; i < samples.Length; i++, position++)
            {
                float amp = samples[i];
                if (position < tone.Kick.Length) amp += tone.Kick[position];
                if (position < tone.Noise.Length) amp += brightness * tone.Noise[position];
                if (position < tone.Rise.Length) amp *= tone.Rise[position];
                if (position > gate)
                {
                    float damp = 1 - (position - gate) / (float)tone.Release;
                    amp *= damp * damp;
                }
                if (end - position < Fade) amp *= (end - position) / (float)Fade;
                dry[i] += gains * amp;
            }
        }
    }

    static Tone MakeTone(int program, int pitch)
    {
        int release = Frames(program switch
        {
            0 => .24, 9 => 1.85, 11 => .42, 13 => .5, 24 => .21, _ => 1.2
        });
        double hz = 440 * Math.Pow(2, (pitch - 69) / 12.0);
        double scale = Math.Clamp(Math.Pow(2, (60 - pitch) / 64.0), .55, 1.65);

        double decay = program switch
        {
            -1 => pitch switch
            {
                42 or 44 => .17, 46 => .71, 49 or 51 or 52 or 53 or 55 or 57 or 59 => 2.15,
                35 or 36 => .65, 38 or 39 or 40 => .38, _ => .49
            },
            0 => 5.8 * scale, 9 => 4.3 * scale, 11 => 5.2 * scale,
            13 => .68 * scale, 24 => 3.5 * scale, _ => 2.55 * scale
        };
        int count = Frames(decay * 1.2);
        List<Mode> modes = new(19);
        float[] noise = [], kick = [];

        // Each mode is a damped sinusoid. A second-order recurrence keeps the inner
        // loop free of trig calls. Decay times here are seconds to fall by 60 dB.
        void Resonator(bool edge, double frequency, double level, double t60, double phase = 0)
        {
            if (frequency >= Rate * .45) return;
            double angle = Math.Tau * frequency / Rate;
            double r = Math.Exp(-Math.Log(1000) / (Rate * t60));
            double a = 2 * Math.Cos(angle) * r, b = r * r;
            double x = level * Math.Sin(phase), prev = level * Math.Sin(phase - angle) / r;
            int n = Math.Min(count, Frames(t60 * 1.25));
            modes.Add(new(a, b, x, prev, n, edge));
        }

        void Noise(double level, double t60, double cutoff)
        {
            var random = new Random(pitch + (program == -1 ? 128 : 0) + 173);
            double r = Math.Exp(-Math.Log(1000) / (Rate * t60));
            double low = 0, alpha = 1 - Math.Exp(-Math.Tau * cutoff / Rate);
            int n = Math.Min(count, Frames(t60 * 1.25));
            noise = new float[n];
            for (int i = 0; i < n; i++)
            {
                double sample = 2 * random.NextDouble() - 1;
                low += alpha * (sample - low);
                noise[i] = (float)(level * (sample - low));
                level *= r;
            }
        }

        double attack = .002;
        switch (program)
        {
            case 0: // Piano: stretched overtones, imperfectly matched strings and hammer.
                attack = .0045 * scale;
                double stiffness = .00013 / scale;
                ReadOnlySpan<double> hammer = [1, .55, .31, .19, .13, .07, .032, .052, .06, .05, .036, .02];
                for (int i = 1; i <= hammer.Length; i++)
                {
                    double f = i * hz * Math.Sqrt(1 + stiffness * (i * i - 1));
                    double amp = hammer[i - 1] * (i > 1 ? scale : 1);
                    double life = decay / (1 + .36 * (i - 1));
                    bool bright = i > 2;
                    Resonator(bright, f, amp * .76, life, i * .8);
                    if (i <= 4) Resonator(bright, f * 1.00094, amp * .24, life * .78, i * .8);
                }
                Resonator(true, 157, .11, .095);
                Noise(.095, .058, 730);
                break;
            case 9: // Glockenspiel: inharmonic bending modes of a metal bar.
                attack = .0011;
                Resonator(false, hz, .83, decay);
                Resonator(false, hz * 1.0022, .14, decay * .75);
                Resonator(true, hz * 2.756, .48, decay * .46);
                Resonator(true, hz * 5.405, .27, decay * .21);
                Resonator(true, hz * 8.933, .16, decay * .096);
                Resonator(true, hz * 13.35, .11, .14);
                Noise(.12, .028, 3500);
                break;
            case 11: // Vibraphone: soft mallet, tuned bar and rotating resonator shutters.
                attack = .005;
                // The two sidebands apply the 4.65 Hz tremolo without per-sample trig.
                void Vibrato(double frequency, double level, double life)
                {
                    Resonator(false, frequency, level * .87, life);
                    Resonator(false, frequency - 4.65, level * .065, life);
                    Resonator(false, frequency + 4.65, level * .065, life);
                }
                Vibrato(hz, 1.06, decay);
                Vibrato(hz * 2, .09, decay * .35);
                Resonator(true, hz * 4.004, .25, decay * .19);
                Resonator(true, hz * 9.96, .075, .21);
                Resonator(true, 380, .11, .085);
                break;
            case 13: // Xylophone: short wooden resonance and a hard mallet.
                attack = .0013;
                Resonator(false, hz, 1.12, decay);
                Resonator(true, hz * 3.01, .58, decay * .48);
                Resonator(true, hz * 6.16, .31, decay * .28);
                Resonator(true, hz * 10.4, .12, .068);
                Resonator(true, 485, .24, .077);
                Noise(.19, .05, 820);
                break;
            case 24: // Nylon guitar: pluck position sets the harmonic nulls.
                attack = .0027;
                for (int i = 1; i <= 16; i++)
                {
                    double level = 1.57 * Math.Sin(.21 * Math.PI * i) / Math.Pow(i, 1.35);
                    Resonator(i > 2, hz * i, level, decay / (1 + .52 * (i - 1)), 1.2);
                }
                Resonator(false, 99, .14, .24);
                Resonator(false, 198, .19, .17);
                Resonator(true, 387, .095, .099);
                Noise(.13, .047, 1800);
                break;
            case -1: // GM channel 10 percussion.
                attack = .00065;
                if (pitch is 35 or 36)
                {
                    kick = new float[count];
                    for (int i = 0; i < count; i++)
                    {
                        double t = (double)i / Rate;
                        double cycles = (pitch == 35 ? 48 : 55) * t + 1.93 * (1 - Math.Exp(-52 * t));
                        kick[i] = (float)(1.38 * Math.Sin(Math.Tau * cycles) * Math.Exp(-13 * t));
                    }
                    Noise(.24, .025, 2100);
                }
                else if (pitch is 38 or 39 or 40)
                {
                    Resonator(false, 186, .74, .28);
                    Resonator(false, 333, .33, .19);
                    Noise(.94, decay, 1200);
                }
                else if (pitch is 42 or 44 or 46 or 49 or 51 or 52 or 53 or 55 or 57 or 59)
                {
                    Noise(.53, decay, 5600);
                    Resonator(true, 4527, .062, decay * .64);
                    Resonator(true, 6351, .055, decay * .73);
                }
                else
                {
                    Resonator(false, hz * 1.3, .86, decay);
                    Resonator(true, hz * 1.91, .35, .27);
                    Noise(.29, .13, 940);
                }
                break;
            default: // Music box: plucked steel tongue and a brief mechanical tick.
                Resonator(false, hz, .91, decay);
                Resonator(false, hz * 1.00165, .13, decay * .74);
                Resonator(false, hz * 2.002, .19, decay * .51);
                Resonator(true, hz * 3.012, .12, decay * .34);
                Resonator(true, hz * 4.18, .32, decay * .22);
                Resonator(true, hz * 6.267, .24, decay * .17);
                Resonator(true, hz * 9.49, .089, .115);
                Resonator(true, 1740, .1, .061);
                Noise(.11, .031, 2600);
                break;
        }
        float[] rise = new float[Frames(attack)];
        for (int i = 0; i < rise.Length; i++)
            rise[i] = .5f - .5f * MathF.Cos(MathF.PI * (i + 1) / rise.Length);
        return new Tone(modes.ToArray(), noise, kick, rise, count, release);
    }

    // Four mutually coupled, low-pass filtered delays for a short stereo room tail.
    sealed class Room
    {
        sealed class Delay(int size)
        {
            readonly float[] line = new float[size];
            int pos;
            float low;
            public float Read => line[pos];
            public void Write(float sample)
            {
                low += .53f * (sample - low);
                if (Math.Abs(low) < 1e-15f) low = 0;
                line[pos] = low;
                if (++pos == size) pos = 0;
            }
        }

        readonly Delay a = new(1301), b = new(1699), c = new(2111), d = new(2539);
        public Vector2 Process(Vector2 dry)
        {
            float input = .5f * (dry.X + dry.Y);
            float u = a.Read + b.Read, v = a.Read - b.Read;
            float x = c.Read + d.Read, y = c.Read - d.Read;
            a.Write(input + .31f * (u + x));
            b.Write(input + .31f * (v + y));
            c.Write(input + .31f * (u - x));
            d.Write(input + .31f * (v - y));
            return dry + .066f * new Vector2(u + .4f * y, x - .4f * v);
        }
    }
}
