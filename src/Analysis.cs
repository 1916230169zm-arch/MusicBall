using System;
using System.Collections.Generic;
using System.Threading;

namespace MusicBall;

public readonly record struct Hit(double Time, double Strength);

/// <summary>Transient analysis. Only the waveform and ranked peaks outlive the input buffer.</summary>
public sealed class Analysis
{
    public double Duration { get; }
    public float[] Waveform { get; }
    private readonly record struct Peak(Hit Hit, double Contrast);
    private readonly Peak[] peaks;

    private Analysis(double duration, float[] waveform, Peak[] peaks) =>
        (Duration, Waveform, this.peaks) = (duration, waveform, peaks);

    public static Analysis ForScore(Score score) => new(score.Duration, new float[1800], []);

    public static Analysis Analyze(float[] mono, int sampleRate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mono);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ct.ThrowIfCancellationRequested();
        double duration = (double)mono.Length / sampleRate;
        float[] waveform = new float[1800];
        float peak = 0, tallest = 0;
        for (int i = 0, a = 0; i < waveform.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            int b = (int)((long)(i + 1) * mono.Length / waveform.Length);
            if (a == b) continue;
            float max = 0, energy = 0;
            for (int j = a; j < b; j++)
            {
                float v = mono[j];
                max = Math.Max(max, Math.Abs(v));
                energy += v * v;
            }
            peak = Math.Max(peak, max);
            waveform[i] = 0.35f * max + MathF.Sqrt(energy / (b - a));
            tallest = Math.Max(tallest, waveform[i]);
            a = b;
        }
        if (!float.IsFinite(peak) || peak < 1e-5f)
            return new Analysis(duration, new float[waveform.Length], []);
        for (int i = 0; i < waveform.Length; i++)
            waveform[i] = MathF.Sqrt(waveform[i] / tallest);

        // Centered Hann windows every 5 ms. Compare log magnitudes 10 ms apart
        // so a new note is visible even over the long decay of the preceding one.
        int hop = Math.Max(1, sampleRate / 200);
        double step = (double)hop / sampleRate;
        var transform = new Spectrum(sampleRate, peak);
        float[] flux = new float[1 + (mono.Length - 1) / hop];
        float strongest = 0;
        for (int i = 0; i < flux.Length; i++)
        {
            if ((i & 31) == 0) ct.ThrowIfCancellationRequested();
            flux[i] = transform.Measure(mono, i * hop);
            strongest = Math.Max(strongest, flux[i]);
        }

        var candidates = new List<Peak>();
        for (int i = 0; i < flux.Length; i++)
        {
            if ((i & 1023) == 0) ct.ThrowIfCancellationRequested();
            float value = flux[i];
            if (value <= .08f || i > 0 && value <= flux[i - 1] ||
                i + 1 < flux.Length && value < flux[i + 1]) continue;

            // Estimate the background and the loudest neighbouring attack separately.
            // This follows quiet verses and prevents cymbal tails from retriggering.
            double sum = 0, localMax = 0;
            for (int j = Math.Max(0, i - 125); j <= Math.Min(flux.Length - 1, i + 125); j++)
            {
                localMax = Math.Max(localMax, flux[j]);
                if (Math.Abs(i - j) <= 75) sum += flux[j];
            }
            double mean = sum / 151;
            double contrast = (value - 1.1 * mean - .03 * strongest - .08) /
                              (.22 * localMax + .45 * mean);
            if (contrast < .25) continue;

            // Reject spectral leakage at cuts into silence. Keep very short
            // clicks if both sides are quiet and the center contains a pulse.
            int center = i * hop;
            float before = 0, after = 0;
            for (int j = Math.Max(0, center - 3 * hop); j < center - hop; j++)
                before = Math.Max(before, Math.Abs(mono[j]));
            for (int j = center + hop; j < Math.Min(mono.Length, center + 3 * hop); j++)
                after = Math.Max(after, Math.Abs(mono[j]));
            if (before > peak * .002f && after < before * .015f) continue;

            double prev = i > 0 ? flux[i - 1] : 0;
            double next = i + 1 < flux.Length ? flux[i + 1] : 0;
            double offset = .5 * (next - prev) / (2 * value - prev - next);
            double seconds = Math.Clamp((i + offset) * step - .002, 0, duration);
            double strength = Math.Sqrt(value / (.6 * localMax + .4 * strongest));
            candidates.Add(new Peak(new Hit(seconds, strength), contrast));
        }
        candidates.Sort((a, b) => b.Hit.Strength.CompareTo(a.Hit.Strength));
        return new Analysis(duration, waveform, candidates.ToArray());
    }

    /// <summary>Changing density reuses the actual onsets; silence never generates filler beats.</summary>
    public Hit[] SelectHits(double density)
    {
        density = Math.Clamp(density, 0, 1);
        double threshold = 1.45 - 1.2 * density;
        double gap = .044 + .305 * Math.Pow(1 - density, 2);
        double quickGap = .028 + Math.Max(0, .5 - density) * .64;
        var selected = new List<Hit>();
        // At most one accepted point per 25 ms bucket. Strongest attacks get
        // priority, and only distinct high-contrast attacks allow rapid rolls.
        var occupied = new double[1 + (int)(Duration * 40)];
        foreach (var p in peaks)
        {
            if (p.Contrast < threshold) continue;
            double distance = p.Contrast >= threshold + .13 ? quickGap : gap;
            int slot = (int)(p.Hit.Time * 40);
            int radius = (int)Math.Ceiling(40 * distance);
            bool skip = false;
            for (int j = Math.Max(0, slot - radius); j <= Math.Min(occupied.Length - 1, slot + radius); j++)
                if (occupied[j] > 0 && Math.Abs(occupied[j] - (p.Hit.Time + 1)) < distance)
                {
                    skip = true;
                    break;
                }
            if (skip) continue;
            occupied[slot] = p.Hit.Time + 1;
            selected.Add(p.Hit);
        }
        selected.Sort((a, b) => a.Time.CompareTo(b.Time));
        return selected.ToArray();
    }

    // Reuse all FFT storage for the entire track.
    private sealed class Spectrum
    {
        private readonly int[] reversed;
        private readonly float[] window, cosine, sine, real, imag;
        private readonly int bassLimit;
        private float[] current, previous, older;

        public Spectrum(int sampleRate, float peak)
        {
            int n = 128;
            while (n < sampleRate / 55 && n < 8192) n <<= 1;
            int bins = Math.Min(n / 2, 2 + 12000 * n / sampleRate);
            bassLimit = Math.Max(2, n * 220 / sampleRate);
            current = new float[bins];
            previous = new float[bins];
            older = new float[bins];
            real = new float[n];
            imag = new float[n];
            window = new float[n];
            reversed = new int[n];
            cosine = new float[n / 2];
            sine = new float[n / 2];
            for (int i = 0; i < n; i++)
            {
                reversed[i] = (reversed[i >> 1] >> 1) | ((i & 1) * (n >> 1));
                window[i] = (float)((.5 - .5 * Math.Cos(Math.Tau * i / n)) * 480 / (peak * n));
                if (i >= n / 2) continue;
                cosine[i] = (float)Math.Cos(Math.Tau * i / n);
                sine[i] = (float)-Math.Sin(Math.Tau * i / n);
            }
        }

        public float Measure(float[] mono, int center)
        {
            int n = real.Length;
            Array.Clear(imag);
            for (int i = 0, j = center - n / 2; i < n; i++, j++)
                real[reversed[i]] = (uint)j < (uint)mono.Length ? mono[j] * window[i] : 0;
            for (int half = 1; half < n; half *= 2)
            {
                int stride = n / (2 * half);
                for (int block = 0; block < n; block += 2 * half)
                for (int a = block, k = 0; a < block + half; a++, k += stride)
                {
                    int b = a + half;
                    float re = real[b] * cosine[k] - imag[b] * sine[k];
                    float im = real[b] * sine[k] + imag[b] * cosine[k];
                    real[b] = real[a] - re;
                    imag[b] = imag[a] - im;
                    real[a] += re;
                    imag[a] += im;
                }
            }
            float total = 0;
            for (int i = 0; i < current.Length; i++)
            {
                float m = MathF.Log(1 + MathF.Sqrt(real[i] * real[i] + imag[i] * imag[i]));
                current[i] = m;
                if (i == 0 || i == current.Length - 1) continue;
                // Suppress small pitch slides and vibrato. Weight the kick range
                // because a low fundamental occupies very few linear FFT bins.
                float reference = Math.Max(older[i], .95f * Math.Max(older[i - 1], older[i + 1]));
                float rise = Math.Max(0, m - reference);
                total += rise * rise * (i < bassLimit ? 2.56f : 1);
            }
            (older, previous, current) = (previous, current, older);
            return MathF.Sqrt(total);
        }
    }

    /// <summary>Original twelve-bar music-box etude. Eighth-note grid at 120 BPM.</summary>
    public static float[] CreateDemo(int sampleRate,List<Note>? written=null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        float[] samples = new float[sampleRate * 25];
        int[][] tune =
        [
            [79, 0, 74, 71, 0, 74, 81, 79],
            [78, 0, 76, 74, 0, 69, 74, 0],
            [71, 76, 79, 0, 83, 81, 79, 76],
            [79, 0, 76, 72, 0, 0, 0, 0],
            [79, 0, 74, 71, 0, 74, 81, 83],
            [81, 0, 78, 74, 0, 76, 78, 0],
            [79, 76, 72, 76, 81, 79, 76, 0],
            [78, 0, 74, 0, 0, 0, 0, 0],
            [83, 0, 81, 79, 0, 76, 79, 0],
            [78, 0, 74, 71, 0, 74, 78, 0],
            [76, 79, 81, 84, 83, 81, 78, 74],
            [79, 0, 0, 0, 0, 0, 0, 0]
        ];
        int[][] chords =
        [
            [43, 55, 59, 62], [42, 54, 57, 62], [40, 55, 59, 64], [36, 55, 60, 64],
            [43, 55, 59, 62], [42, 54, 57, 62], [36, 55, 60, 64], [38, 54, 57, 62],
            [40, 55, 59, 64], [35, 54, 59, 62], [36, 55, 60, 64], [43, 55, 59, 62]
        ];
        void Note(double beat, int pitch, double gain, bool bell)
        {
            double at=.24+beat*.25;
            written?.Add(new(at,at+(bell?.28:.82),pitch,(int)(gain*123)+17,bell?0:1));
            int start = (int)(at * sampleRate);
            double frequency = 440 * Math.Pow(2, (pitch - 69) / 12.0);
            int length = Math.Min(samples.Length - start, sampleRate * 2);
            void Partial(double ratio, double amp, double decay)
            {
                if (frequency * ratio >= sampleRate * .46) return;
                double delta = Math.Tau * frequency * ratio / sampleRate;
                double damp = Math.Exp(-decay / sampleRate);
                double c = Math.Cos(delta) * damp, s = Math.Sin(delta) * damp;
                double x = gain * amp, y = 0;
                double attack = sampleRate * (bell ? .0025 : .009);
                for (int i = 0; i < length; i++)
                {
                    samples[start + i] += (float)(y * Math.Min(1, i / attack) * Math.Min(1, (length - i) / 512.0));
                    (x, y) = (x * c - y * s, y * c + x * s);
                }
            }
            if (bell)
            {
                Partial(1, 1, 4.4);
                Partial(1.0017, .22, 3.9);
                Partial(2.004, .22, 8);
                Partial(3.012, .12, 14);
                Partial(4.183, .31, 22);
                Partial(6.254, .17, 38);
                Partial(9.48, .11, 65);
            }
            else
            {
                Partial(1, 1, 3.1);
                Partial(2, .38, 4.8);
                Partial(3, .12, 6);
                Partial(5.002, .065, 14);
            }
        }
        for (int bar = 0; bar < tune.Length; bar++)
        {
            int t = bar * 8;
            int[] chord = chords[bar];
            Note(t, chord[0], .42, false);
            for (int i = 1; i <= 3; i++)
                Note(t, chord[i], .16, false);
            if (bar != 3 && bar != 7 && bar != 11)
            {
                if (bar == 10) chord = [38, 54, 57, 62];
                Note(t + 4, chord[0] + 12, .27, false);
                Note(t + 4, chord[2], .18, false);
                Note(t + 4, chord[3], .16, false);
            }
            for (int i = 0; i < 8; i++)
                if (tune[bar][i] != 0) Note(t + i, tune[bar][i], i % 4 == 0 ? .72 : .54, true);
        }
        int[] rise = [72, 74, 76, 79, 81, 83, 86, 83];
        for (int i = 0; i < rise.Length; i++) Note(28 + .5 * i, rise[i], .42, true);
        int[] fall = [86, 84, 83, 81, 79, 78, 76, 74, 72, 71, 69, 66];
        for (int i = 0; i < fall.Length; i++) Note(60 + .25 * i, fall[i], .39 + .016 * i, true);

        // A small room tail. A short fade and final peak normalization keep the
        // synthesized signal click-free and leave room for lossy encoding.
        float[] room = new float[samples.Length];
        foreach (double delay in new[] { .0317, .0439, .0593, .0797 })
        {
            int tap = Math.Max(1, (int)(delay * sampleRate));
            for (int i = tap; i < room.Length; i++)
                room[i] += .041f * (samples[i - tap] + 3.2f * room[i - tap]);
        }
        float max = .001f;
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] += room[i];
            max = Math.Max(max, Math.Abs(samples[i]));
        }
        for (int i = 0; i < samples.Length; i++) samples[i] *= .89f / max;
        return samples;
    }
}
