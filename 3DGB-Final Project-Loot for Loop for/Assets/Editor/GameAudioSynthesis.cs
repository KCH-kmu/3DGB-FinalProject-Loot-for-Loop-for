using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Synthesizes every music track and sound effect from code into Assets/Resources/Audio.
// Deterministic (fixed seeds): running it again reproduces the same files.
public static class GameAudioSynthesis
{
    const string Root = "Assets/Resources/Audio";
    const string SfxFolder = Root + "/Sfx";
    const string MusicFolder = Root + "/Music";
    const int SfxRate = 44100;
    // 48 kHz matches the usual device output, so Unity plays music without resampling (no high-end grit).
    const int MusicRate = 48000;
    const double Tau = Math.PI * 2;

    static int sr;
    static System.Random rng;

    [MenuItem("Tools/Audio/Generate Game Audio")]
    public static void GenerateAll()
    {
        Directory.CreateDirectory(SfxFolder);
        Directory.CreateDirectory(MusicFolder);
        GenerateSfx();
        GenerateMusic();
        AssetDatabase.Refresh();
        ApplyImportSettings();
        Debug.Log("Game audio generated in " + Root);
    }

    [MenuItem("Tools/Audio/Generate Sound Effects Only")]
    public static void GenerateSfxOnly()
    {
        Directory.CreateDirectory(SfxFolder);
        GenerateSfx();
        AssetDatabase.Refresh();
        ApplyImportSettings();
    }

    static void ApplyImportSettings()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { Root }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetImporter.GetAtPath(path) is not AudioImporter importer) continue;
            bool music = path.StartsWith(MusicFolder);
            var settings = importer.defaultSampleSettings;
            // Music stays compressed in memory: streaming from disk can stutter when the editor or a scene load hitches.
            settings.loadType = music ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = music ? .75f : .8f;
            settings.preloadAudioData = !music;
            importer.defaultSampleSettings = settings;
            importer.forceToMono = !music;
            importer.loadInBackground = music;
            importer.SaveAndReimport();
        }
    }

    // ───────────────────────────── DSP building blocks ─────────────────────────────

    sealed class Biquad
    {
        public enum Kind { LowPass, HighPass, BandPass }
        readonly Kind kind;
        double b0, b1, b2, a1, a2, z1, z2;
        public Biquad(Kind kind, double frequency, double q = .707) { this.kind = kind; Set(frequency, q); }
        public void Set(double frequency, double q = .707)
        {
            double w = Tau * Math.Clamp(frequency, 10, sr * .45) / sr, c = Math.Cos(w), s = Math.Sin(w), alpha = s / (2 * q);
            double a0 = 1 + alpha;
            switch (kind)
            {
                case Kind.LowPass: b0 = (1 - c) / 2; b1 = 1 - c; b2 = (1 - c) / 2; break;
                case Kind.HighPass: b0 = (1 + c) / 2; b1 = -(1 + c); b2 = (1 + c) / 2; break;
                default: b0 = alpha; b1 = 0; b2 = -alpha; break;
            }
            b0 /= a0; b1 /= a0; b2 /= a0; a1 = -2 * c / a0; a2 = (1 - alpha) / a0;
        }
        public double Run(double x)
        {
            double y = b0 * x + z1;
            z1 = b1 * x - a1 * y + z2;
            z2 = b2 * x - a2 * y;
            return y;
        }
    }

    static double Noise() => rng.NextDouble() * 2 - 1;
    static int Samples(double seconds) => (int)Math.Round(seconds * sr);
    static double Env(double t, double attack, double decay) => t < 0 ? 0 : t < attack ? t / attack : Math.Exp(-(t - attack) / decay);
    static double MidiHz(double note) => 440 * Math.Pow(2, (note - 69) / 12);

    // Band-limited sawtooth (polyBLEP).
    static double Blep(double t, double dt)
    {
        if (t < dt) { t /= dt; return t + t - t * t - 1; }
        if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; }
        return 0;
    }
    static double Saw(double phase, double dt) => 2 * phase - 1 - Blep(phase, dt);

    static void Add(float[] target, int at, float[] source, double gain = 1)
    {
        for (int i = 0; i < source.Length; i++)
        {
            int index = at + i;
            if (index >= 0 && index < target.Length) target[index] += (float)(source[i] * gain);
        }
    }

    static float[] Normalize(float[] buffer, double peak)
    {
        double max = 1e-9;
        foreach (var v in buffer) max = Math.Max(max, Math.Abs(v));
        double gain = peak / max;
        for (int i = 0; i < buffer.Length; i++) buffer[i] = (float)(buffer[i] * gain);
        return buffer;
    }

    static float[] Saturate(float[] buffer, double drive)
    {
        double norm = Math.Tanh(drive);
        for (int i = 0; i < buffer.Length; i++) buffer[i] = (float)(Math.Tanh(buffer[i] * drive) / norm);
        return buffer;
    }

    // Short fades so no clip starts or ends with a click.
    static float[] Fade(float[] buffer, double fadeIn = .001, double fadeOut = .02)
    {
        int a = Math.Max(1, Samples(fadeIn)), b = Math.Max(1, Samples(fadeOut));
        for (int i = 0; i < Math.Min(a, buffer.Length); i++) buffer[i] *= (float)i / a;
        for (int i = 0; i < Math.Min(b, buffer.Length); i++) buffer[buffer.Length - 1 - i] *= (float)i / b;
        return buffer;
    }

    // Small Schroeder/Freeverb-style reverb.
    sealed class Comb
    {
        readonly float[] line; int index; double store; readonly double feedback, damp;
        public Comb(int size, double feedback, double damp) { line = new float[size]; this.feedback = feedback; this.damp = damp; }
        public double Run(double x)
        {
            double y = line[index];
            store = y * (1 - damp) + store * damp;
            line[index] = (float)(x + store * feedback);
            if (++index >= line.Length) index = 0;
            return y;
        }
    }
    sealed class AllPass
    {
        readonly float[] line; int index;
        public AllPass(int size) { line = new float[size]; }
        public double Run(double x)
        {
            double buffered = line[index];
            line[index] = (float)(x + buffered * .5);
            if (++index >= line.Length) index = 0;
            return buffered - x;
        }
    }
    sealed class Reverb
    {
        readonly Comb[] combs; readonly AllPass[] passes;
        public Reverb(double room, double damp, int spread)
        {
            int[] combSizes = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
            int[] passSizes = { 556, 441, 341, 225 };
            double scale = sr / 44100.0;
            combs = new Comb[combSizes.Length];
            for (int i = 0; i < combs.Length; i++) combs[i] = new Comb((int)((combSizes[i] + spread) * scale), room, damp);
            passes = new AllPass[passSizes.Length];
            for (int i = 0; i < passes.Length; i++) passes[i] = new AllPass((int)((passSizes[i] + spread) * scale));
        }
        public double Run(double x)
        {
            double sum = 0;
            foreach (var comb in combs) sum += comb.Run(x * .015);
            foreach (var pass in passes) sum = pass.Run(sum);
            return sum;
        }
    }

    static float[] WithReverb(float[] dry, double mix, double room = .82, double damp = .3, double tail = 1.2)
    {
        var output = new float[dry.Length + Samples(tail)];
        var reverb = new Reverb(room, damp, 0);
        for (int i = 0; i < output.Length; i++)
        {
            double x = i < dry.Length ? dry[i] : 0;
            output[i] = (float)(x * (1 - mix * .5) + reverb.Run(x) * mix);
        }
        return output;
    }

    // ───────────────────────────── Sound effect recipes ─────────────────────────────

    static float[] Gunshot(double length, double crack, double bodyDecay, double brightness,
        double thumpHz, double thumpDecay, double tailDecay, double tailLevel, double drive)
    {
        var b = new float[Samples(length)];
        var bodyFilter = new Biquad(Biquad.Kind.LowPass, 6000, .9);
        var crackFilter = new Biquad(Biquad.Kind.HighPass, 2500);
        var tailFilter = new Biquad(Biquad.Kind.LowPass, 700);
        var tailHigh = new Biquad(Biquad.Kind.HighPass, 90);
        double phase = 0;
        for (int i = 0; i < b.Length; i++)
        {
            double t = (double)i / sr;
            if ((i & 15) == 0) bodyFilter.Set(250 + brightness * Math.Exp(-t / (bodyDecay * .5)), .9);
            double n = Noise();
            double body = bodyFilter.Run(n) * Env(t, .0008, bodyDecay);
            double snap = crackFilter.Run(n) * Math.Exp(-t / .0035) * crack;
            double f = thumpHz * (1 + 2.2 * Math.Exp(-t / .012));
            phase += Tau * f / sr;
            double thump = Math.Sin(phase) * Env(t, .001, thumpDecay) * .9;
            double tail = tailHigh.Run(tailFilter.Run(n)) * Env(t - .012, .03, tailDecay) * tailLevel;
            b[i] = (float)(body + snap + thump + tail);
        }
        return Fade(Normalize(Saturate(Normalize(b, 1), drive), .95), .0003, .05);
    }

    // A metallic click: a filtered noise tick plus a couple of inharmonic rings.
    static void Click(float[] b, double at, double freq, double decay, double amp, double noiseAmp = 1)
    {
        var filter = new Biquad(Biquad.Kind.BandPass, freq * 2.2, 1.4);
        int start = Samples(at), length = Samples(decay * 7 + .01);
        double p1 = 0, p2 = 0, p3 = 0;
        for (int i = 0; i < length && start + i < b.Length; i++)
        {
            double t = (double)i / sr;
            double tick = filter.Run(Noise()) * Math.Exp(-t / (decay * .35)) * noiseAmp * 2.5;
            p1 += Tau * freq / sr; p2 += Tau * freq * 2.71 / sr; p3 += Tau * freq * 4.13 / sr;
            double ring = (Math.Sin(p1) * .6 + Math.Sin(p2) * .3 + Math.Sin(p3) * .2) * Math.Exp(-t / decay);
            b[start + i] += (float)((tick + ring) * amp);
        }
    }

    static void Thud(float[] b, double at, double startHz, double endHz, double decay, double amp, double noiseCut = 900)
    {
        var filter = new Biquad(Biquad.Kind.LowPass, noiseCut);
        int start = Samples(at), length = Samples(decay * 6);
        double phase = 0;
        for (int i = 0; i < length && start + i < b.Length; i++)
        {
            double t = (double)i / sr;
            double f = endHz + (startHz - endHz) * Math.Exp(-t / (decay * .4));
            phase += Tau * f / sr;
            double tone = Math.Sin(phase) * Env(t, .002, decay);
            double grit = filter.Run(Noise()) * Env(t, .001, decay * .45) * .8;
            b[start + i] += (float)((tone + grit) * amp);
        }
    }

    // Noise swept through a band-pass filter: whooshes, rustles, swishes.
    static void Sweep(float[] b, double at, double length, double fromHz, double toHz, double q, double amp, double attackShare = .35)
    {
        var filter = new Biquad(Biquad.Kind.BandPass, fromHz, q);
        int start = Samples(at), count = Samples(length);
        for (int i = 0; i < count && start + i < b.Length; i++)
        {
            double progress = (double)i / count;
            if ((i & 15) == 0) filter.Set(fromHz * Math.Pow(toHz / fromHz, progress), q);
            double env = progress < attackShare ? progress / attackShare : Math.Pow(1 - (progress - attackShare) / (1 - attackShare), 2);
            b[start + i] += (float)(filter.Run(Noise()) * env * amp);
        }
    }

    // FM bell/chime note.
    static void Bell(float[] b, double at, double freq, double decay, double amp, double ratio = 3.5, double index = 2.2)
    {
        int start = Samples(at), length = Samples(decay * 5);
        double carrier = 0, modulator = 0;
        for (int i = 0; i < length && start + i < b.Length; i++)
        {
            double t = (double)i / sr;
            modulator += Tau * freq * ratio / sr;
            carrier += Tau * freq / sr;
            double env = Env(t, .002, decay);
            b[start + i] += (float)(Math.Sin(carrier + index * Math.Exp(-t / (decay * .3)) * Math.Sin(modulator)) * env * amp);
        }
    }

    static void Blip(float[] b, double at, double freq, double length, double amp, double endFreq = -1, bool triangle = false)
    {
        if (endFreq < 0) endFreq = freq;
        int start = Samples(at), count = Samples(length);
        double phase = 0;
        for (int i = 0; i < count && start + i < b.Length; i++)
        {
            double progress = (double)i / count, t = (double)i / sr;
            phase += (freq + (endFreq - freq) * progress) / sr;
            double frac = phase - Math.Floor(phase);
            double wave = triangle ? 1 - 4 * Math.Abs(frac - .5) : Math.Sin(Tau * frac);
            double env = Math.Min(1, t / .003) * Math.Pow(1 - progress, 2);
            b[start + i] += (float)(wave * env * amp);
        }
    }

    // A voiced, formant-filtered grunt; enough to read as "hurt".
    static void Grunt(float[] b, double at, double length, double fromHz, double toHz, double amp)
    {
        var f1 = new Biquad(Biquad.Kind.BandPass, 650, 4);
        var f2 = new Biquad(Biquad.Kind.BandPass, 1080, 5);
        var f3 = new Biquad(Biquad.Kind.BandPass, 2500, 6);
        int start = Samples(at), count = Samples(length);
        double phase = 0;
        for (int i = 0; i < count && start + i < b.Length; i++)
        {
            double progress = (double)i / count;
            double f = fromHz * Math.Pow(toHz / fromHz, progress) * (1 + .02 * Math.Sin(i * .004));
            phase += f / sr; phase -= Math.Floor(phase);
            double source = Saw(phase, f / sr) + Noise() * .25;
            double voice = f1.Run(source) * 1.0 + f2.Run(source) * .55 + f3.Run(source) * .2;
            double env = Math.Min(1, progress / .08) * Math.Pow(1 - progress, 1.6);
            b[start + i] += (float)(voice * env * amp);
        }
    }

    static float[] Make(double seconds) => new float[Samples(seconds)];

    static void GenerateSfx()
    {
        sr = SfxRate;
        var sounds = new Dictionary<string, float[]>();
        void Put(string name, Func<float[]> build, int seed) { rng = new System.Random(seed); sounds[name] = build(); }

        // Weapons
        Put("shot_revolver", () => Gunshot(.9, 1.0, .11, 7000, 95, .12, .32, .35, 2.4), 11);
        Put("shot_rifle", () => Gunshot(.75, 1.3, .075, 9000, 120, .08, .26, .3, 2.8), 12);
        Put("shot_smg", () => Gunshot(.45, .9, .045, 8000, 140, .05, .14, .22, 2.6), 13);
        Put("shot_shotgun", () => Gunshot(1.3, 1.1, .18, 5500, 70, .2, .45, .45, 2.2), 14);
        Put("enemy_shot", () =>
        {
            var b = Gunshot(.8, .6, .08, 3500, 110, .09, .3, .4, 2.2);
            var lp = new Biquad(Biquad.Kind.LowPass, 2800);
            for (int i = 0; i < b.Length; i++) b[i] = (float)lp.Run(b[i]);
            return Fade(Normalize(b, .9));
        }, 15);
        Put("reload_start", () =>
        {
            var b = Make(.5);
            Click(b, .0, 1500, .012, .7);
            Sweep(b, .05, .22, 1800, 900, 2.5, .35);
            Click(b, .26, 900, .02, .8, .6);
            return Fade(Normalize(b, .85));
        }, 21);
        Put("reload_end", () =>
        {
            var b = Make(.55);
            Click(b, .0, 700, .025, 1.0, .8);
            Thud(b, .0, 160, 90, .03, .4, 1500);
            Click(b, .2, 1800, .01, .6);
            Sweep(b, .23, .08, 1200, 2600, 3, .3);
            Click(b, .31, 1300, .015, .9);
            return Fade(Normalize(b, .85));
        }, 22);
        Put("reload_shell", () =>
        {
            var b = Make(.25);
            Sweep(b, 0, .07, 900, 1800, 2, .35);
            Click(b, .07, 1100, .018, 1.0, .9);
            Thud(b, .07, 140, 90, .02, .3, 1200);
            return Fade(Normalize(b, .8));
        }, 23);
        Put("dry_fire", () =>
        {
            var b = Make(.15);
            Click(b, 0, 2400, .008, 1.0, 1.2);
            Click(b, .012, 1100, .006, .5, .6);
            return Fade(Normalize(b, .7));
        }, 24);
        Put("equip", () =>
        {
            var b = Make(.4);
            Sweep(b, 0, .12, 700, 1600, 1.6, .4);
            Click(b, .1, 1000, .02, .9, .8);
            Click(b, .17, 1600, .012, .5);
            return Fade(Normalize(b, .75));
        }, 25);

        // Combat
        Put("hit_enemy", () =>
        {
            var b = Make(.3);
            Thud(b, 0, 220, 70, .045, 1.0, 1400);
            Sweep(b, 0, .05, 3000, 1200, 1.2, .5, .1);
            return Fade(Normalize(Saturate(b, 1.8), .85));
        }, 31);
        Put("enemy_death", () =>
        {
            var b = Make(1.0);
            Grunt(b, 0, .28, 150, 95, .6);
            Thud(b, .3, 120, 45, .09, 1.0, 700);
            Click(b, .32, 600, .03, .25, .8);
            Thud(b, .44, 95, 40, .07, .6, 600);
            Click(b, .47, 900, .02, .2, .6);
            return Fade(Normalize(WithReverb(b, .18, .7, .4, .4), .9));
        }, 32);
        Put("enemy_alert", () =>
        {
            var b = Make(.45);
            Blip(b, 0, 880, .09, .5, 940, true);
            Blip(b, .1, 1320, .16, .55, 1300, true);
            return Fade(Normalize(WithReverb(b, .2, .6, .4, .3), .7));
        }, 33);
        Put("player_hurt", () =>
        {
            var b = Make(.45);
            Thud(b, 0, 180, 60, .05, .9, 1100);
            Grunt(b, .01, .2, 170, 120, .9);
            return Fade(Normalize(Saturate(b, 1.4), .9));
        }, 34);
        Put("player_death", () =>
        {
            var b = Make(2.6);
            Thud(b, 0, 140, 40, .12, 1.0, 600);
            Grunt(b, .02, .45, 160, 80, .7);
            // A falling, darkening drone: the "defeat" sting.
            var lp = new Biquad(Biquad.Kind.LowPass, 1500);
            double phase1 = 0, phase2 = 0;
            for (int i = Samples(.15); i < b.Length; i++)
            {
                double t = (double)i / sr - .15, progress = t / 2.4;
                double f = 110 * Math.Pow(.5, progress);
                phase1 += f / sr; phase2 += f * 1.498 / sr;
                phase1 -= Math.Floor(phase1); phase2 -= Math.Floor(phase2);
                if ((i & 31) == 0) lp.Set(1500 * Math.Pow(.15, progress));
                double env = Math.Min(1, t / .3) * Math.Pow(Math.Max(0, 1 - progress), 1.5);
                b[i] += (float)(lp.Run(Saw(phase1, f / sr) + Saw(phase2, f * 1.5 / sr) * .6) * env * .35);
            }
            return Fade(Normalize(WithReverb(b, .35, .85, .4, 1.5), .9), .001, .3);
        }, 35);
        Put("punch_swing", () =>
        {
            var b = Make(.3);
            Sweep(b, 0, .22, 400, 1500, 1.8, 1.0, .55);
            return Fade(Normalize(b, .6));
        }, 36);
        Put("punch_hit", () =>
        {
            var b = Make(.35);
            Thud(b, 0, 160, 55, .06, 1.0, 1800);
            Sweep(b, 0, .04, 2500, 900, 1, .6, .1);
            return Fade(Normalize(Saturate(b, 2.2), .9));
        }, 37);

        // World
        for (int v = 1; v <= 4; v++)
        {
            int variant = v;
            Put("footstep_" + v, () =>
            {
                var b = Make(.2);
                double cut = 500 + rng.NextDouble() * 500;
                Thud(b, 0, 90 + variant * 8, 50, .025, .6, cut);
                // Grit: a few sparse crunchy clicks of leaves and dirt.
                var hp = new Biquad(Biquad.Kind.HighPass, 2500);
                for (int i = 0; i < Samples(.09); i++)
                {
                    double t = (double)i / sr;
                    double grain = rng.NextDouble() < .08 ? Noise() : 0;
                    b[i] += (float)(hp.Run(grain + Noise() * .15) * Math.Exp(-t / .03) * .35);
                }
                return Fade(Normalize(b, .8));
            }, 40 + v);
        }
        Put("container_open", () =>
        {
            var b = Make(.9);
            Click(b, 0, 800, .02, .8, .8);
            // Wooden creak: a jittery low saw through a resonant band-pass.
            var bp = new Biquad(Biquad.Kind.BandPass, 900, 6);
            double phase = 0;
            int start = Samples(.06), count = Samples(.42);
            for (int i = 0; i < count; i++)
            {
                double progress = (double)i / count;
                double f = 70 + 35 * progress + 10 * Math.Sin(progress * 40) + Noise() * 8;
                phase += f / sr; phase -= Math.Floor(phase);
                double pulse = phase < .12 ? 1 : 0;
                double env = Math.Sin(Math.PI * progress);
                b[start + i] += (float)(bp.Run(pulse) * env * 2.2);
            }
            Thud(b, .5, 130, 70, .05, .7, 900);
            Sweep(b, .5, .2, 1500, 700, 1.2, .25, .1);
            return Fade(Normalize(WithReverb(b, .12, .6, .5, .3), .85));
        }, 51);
        Put("item_take", () =>
        {
            var b = Make(.3);
            Sweep(b, 0, .14, 1200, 3000, 1.2, .5, .3);
            Thud(b, .1, 150, 90, .03, .45, 900);
            return Fade(Normalize(b, .7));
        }, 52);
        Put("item_use", () =>
        {
            var b = Make(.8);
            // Wrapper crinkle followed by a soft healing shimmer.
            var hp = new Biquad(Biquad.Kind.HighPass, 1800);
            for (int i = 0; i < Samples(.3); i++)
            {
                double t = (double)i / sr;
                double grain = rng.NextDouble() < .05 ? Noise() * 2 : Noise() * .1;
                b[i] += (float)(hp.Run(grain) * Math.Sin(Math.PI * t / .3) * .6);
            }
            Bell(b, .28, MidiHz(76), .25, .25, 2, 1.0);
            Bell(b, .36, MidiHz(81), .3, .22, 2, 1.0);
            return Fade(Normalize(WithReverb(b, .25, .7, .4, .4), .75));
        }, 53);
        Put("extraction_tick", () =>
        {
            var b = Make(.2);
            Blip(b, 0, 1046, .1, .6, 1046, true);
            Blip(b, 0, 2093, .06, .12);
            return Fade(Normalize(b, .6));
        }, 54);
        Put("extraction_done", () =>
        {
            var b = Make(1.6);
            Sweep(b, 0, 1.0, 300, 3000, 1.2, .35, .7);
            double[] notes = { 72, 76, 79, 84 };
            for (int i = 0; i < notes.Length; i++) Bell(b, .2 + i * .09, MidiHz(notes[i]), .45, .3, 2, 1.2);
            return Fade(Normalize(WithReverb(b, .3, .8, .35, 1.0), .85), .002, .2);
        }, 55);
        Put("travel", () =>
        {
            var b = Make(1.4);
            Sweep(b, 0, 1.3, 150, 900, .9, 1.0, .6);
            Thud(b, .05, 70, 40, .35, .5, 300);
            return Fade(Normalize(WithReverb(b, .25, .8, .4, .8), .75), .05, .2);
        }, 56);

        // Interface
        Put("ui_click", () =>
        {
            var b = Make(.08);
            Blip(b, 0, 1900, .035, .6, 1500);
            Click(b, 0, 3000, .003, .25, 1);
            return Fade(Normalize(b, .55));
        }, 61);
        Put("ui_open", () =>
        {
            var b = Make(.35);
            Sweep(b, 0, .2, 500, 2200, 1.4, .55, .6);
            Thud(b, .02, 140, 90, .03, .3, 900);
            Blip(b, .14, 660, .12, .2, 700, true);
            return Fade(Normalize(b, .6));
        }, 62);
        Put("ui_close", () =>
        {
            var b = Make(.3);
            Sweep(b, 0, .18, 2000, 500, 1.4, .55, .3);
            Thud(b, .12, 130, 80, .03, .35, 800);
            return Fade(Normalize(b, .55));
        }, 63);
        Put("ui_error", () =>
        {
            var b = Make(.3);
            var lp = new Biquad(Biquad.Kind.LowPass, 1400);
            double phase = 0;
            for (int i = 0; i < b.Length; i++)
            {
                double t = (double)i / sr;
                double f = t < .12 ? 220 : 175;
                phase += f / sr; phase -= Math.Floor(phase);
                double square = phase < .5 ? 1 : -1;
                double env = (t < .1 ? Math.Min(1, t / .004) : t < .12 ? 0 : Math.Min(1, (t - .12) / .004)) * Math.Exp(-(t < .12 ? t : t - .12) / .09);
                b[i] = (float)(lp.Run(square) * env * .5);
            }
            return Fade(Normalize(b, .45));
        }, 64);
        Put("dialogue_open", () =>
        {
            var b = Make(.3);
            Blip(b, 0, 587, .08, .5, 600, true);
            Blip(b, .07, 880, .12, .5, 890, true);
            return Fade(Normalize(WithReverb(b, .15, .5, .5, .2), .55));
        }, 65);
        Put("coin_buy", () =>
        {
            var b = Make(.7);
            Bell(b, 0, 2093, .12, .5, 2.76, 1.5);
            Bell(b, .07, 2637, .16, .5, 2.76, 1.5);
            Click(b, 0, 3200, .004, .2);
            return Fade(Normalize(WithReverb(b, .15, .6, .5, .3), .7));
        }, 66);
        Put("coin_sell", () =>
        {
            var b = Make(.9);
            Bell(b, 0, 2349, .08, .35, 2.76, 1.5);
            Bell(b, .05, 2794, .08, .35, 2.76, 1.5);
            Bell(b, .1, 2349, .08, .3, 2.76, 1.5);
            Bell(b, .2, MidiHz(84), .35, .5, 2, 1.2);
            Bell(b, .2, MidiHz(91), .35, .25, 2, 1.0);
            return Fade(Normalize(WithReverb(b, .2, .7, .45, .4), .75));
        }, 67);
        Put("quest_accept", () =>
        {
            var b = Make(1.0);
            Bell(b, 0, MidiHz(72), .35, .5, 2, 1.4);
            Bell(b, .14, MidiHz(79), .5, .5, 2, 1.4);
            return Fade(Normalize(WithReverb(b, .3, .8, .4, .7), .75), .001, .1);
        }, 68);
        Put("quest_complete", () =>
        {
            var b = Make(1.8);
            double[] notes = { 72, 76, 79, 84 };
            for (int i = 0; i < notes.Length; i++)
            {
                Bell(b, i * .11, MidiHz(notes[i]), i == 3 ? .7 : .3, .5, 2, 1.4);
                Bell(b, i * .11, MidiHz(notes[i] - 12), i == 3 ? .7 : .3, .2, 1, .5);
            }
            Bell(b, .33, MidiHz(88), .8, .25, 3, .8);
            return Fade(Normalize(WithReverb(b, .35, .85, .35, 1.2), .8), .001, .3);
        }, 69);

        foreach (var pair in sounds) WriteWav(Path.Combine(SfxFolder, pair.Key + ".wav"), new[] { pair.Value }, SfxRate);
    }

    // ───────────────────────────── Music ─────────────────────────────

    sealed class Track
    {
        public readonly float[] L, R;
        public readonly int Length;
        public readonly double Beat;
        public Track(double bpm, int bars)
        {
            Beat = 60.0 / bpm;
            Length = Samples(Beat * 4 * bars);
            L = new float[Length]; R = new float[Length];
        }
        public int At(double beats) => Samples(beats * Beat);
        // Notes wrap around the loop end so the seam stays continuous.
        public void Mix(int at, float[] mono, double gain, double pan)
        {
            double left = Math.Cos((pan + 1) * Math.PI / 4) * gain, right = Math.Sin((pan + 1) * Math.PI / 4) * gain;
            for (int i = 0; i < mono.Length; i++)
            {
                int index = ((at + i) % Length + Length) % Length;
                L[index] += (float)(mono[i] * left);
                R[index] += (float)(mono[i] * right);
            }
        }
    }

    static float[] PadVoice(double note, double seconds, double attack, double release, double cutoff, double detuneCents)
    {
        var b = new float[Samples(seconds + release)];
        var lp = new Biquad(Biquad.Kind.LowPass, cutoff, .8);
        double f = MidiHz(note);
        double[] ratios = { 1, Math.Pow(2, detuneCents / 1200), Math.Pow(2, -detuneCents / 1200) };
        var phases = new double[] { rng.NextDouble(), rng.NextDouble(), rng.NextDouble() };
        for (int i = 0; i < b.Length; i++)
        {
            double t = (double)i / sr, sum = 0;
            for (int v = 0; v < 3; v++)
            {
                double hz = f * ratios[v];
                phases[v] += hz / sr; phases[v] -= Math.Floor(phases[v]);
                sum += Saw(phases[v], hz / sr);
            }
            double env = t < attack ? t / attack : t < seconds ? 1 : Math.Max(0, 1 - (t - seconds) / release);
            env = env * env * (3 - 2 * env);
            if ((i & 63) == 0) lp.Set(cutoff * (.85 + .15 * Math.Sin(t * 1.3)), .8);
            b[i] = (float)(lp.Run(sum / 3) * env);
        }
        return b;
    }

    static float[] BellVoice(double note, double decay, double ratio, double index)
    {
        var b = new float[Samples(decay * 5)];
        Bell(b, 0, MidiHz(note), decay, 1, ratio, index);
        return Taper(b);
    }

    // Every voice ends at exactly zero; a cut-off tail clicks, and dozens per bar read as crackle.
    static float[] Taper(float[] b, double seconds = .03)
    {
        int count = Math.Min(b.Length, Samples(seconds));
        for (int i = 0; i < count; i++) b[b.Length - 1 - i] *= (float)i / count;
        return b;
    }

    // Soft electric piano: sine with a gentle FM bite and a tine overtone.
    static float[] KeysVoice(double note, double seconds)
    {
        var b = new float[Samples(seconds + .6)];
        double f = MidiHz(note), c = 0, m = 0, tine = 0;
        for (int i = 0; i < b.Length; i++)
        {
            double t = (double)i / sr;
            m += Tau * f / sr; c += Tau * f / sr; tine += Tau * f * 7 / sr;
            double env = Env(t, .004, 1.2) * (t < seconds ? 1 : Math.Max(0, 1 - (t - seconds) / .6));
            double tone = Math.Sin(c + .9 * Math.Exp(-t / .25) * Math.Sin(m)) + Math.Sin(tine) * .08 * Math.Exp(-t / .05);
            b[i] = (float)(tone * env);
        }
        return b;
    }

    static float[] BassVoice(double note, double seconds, double cutoff, double pluck)
    {
        var b = new float[Samples(seconds + .08)];
        var lp = new Biquad(Biquad.Kind.LowPass, cutoff, 1.1);
        double f = MidiHz(note), phase = 0, sine = 0;
        for (int i = 0; i < b.Length; i++)
        {
            double t = (double)i / sr;
            phase += f / sr; phase -= Math.Floor(phase); sine += Tau * f / sr;
            if ((i & 15) == 0) lp.Set(cutoff * (1 + pluck * Math.Exp(-t / .08)), 1.1);
            double env = Math.Min(1, t / .006) * (t < seconds ? 1 : Math.Max(0, 1 - (t - seconds) / .08));
            b[i] = (float)((lp.Run(Saw(phase, f / sr)) * .6 + Math.Sin(sine) * .7) * env);
        }
        return b;
    }

    static float[] Kick(double startHz, double decay)
    {
        var b = new float[Samples(decay * 6)];
        double phase = 0;
        for (int i = 0; i < b.Length; i++)
        {
            double t = (double)i / sr;
            phase += Tau * (45 + (startHz - 45) * Math.Exp(-t / .03)) / sr;
            b[i] = (float)(Math.Sin(phase) * Env(t, .002, decay));
        }
        return Taper(b, .01);
    }

    // Hats are band-limited (cutoff..10 kHz) so they tick softly instead of fizzing like static.
    static float[] NoiseHit(double decay, double cutoff, bool high, double attack = .001)
    {
        var b = new float[Samples(decay * 6)];
        var filter = new Biquad(high ? Biquad.Kind.HighPass : Biquad.Kind.BandPass, cutoff, high ? .707 : .8);
        var smooth = new Biquad(Biquad.Kind.LowPass, high ? 10000 : 8000);
        for (int i = 0; i < b.Length; i++) b[i] = (float)(smooth.Run(filter.Run(Noise())) * Env((double)i / sr, Math.Max(attack, .002), decay));
        return Taper(b, .005);
    }

    // Reverb runs over two passes of the loop; the second pass is kept so the tail wraps seamlessly.
    static void FinishTrack(Track track, string name, double mix, double room, double damp, double peak)
    {
        var left = new Reverb(room, damp, 0);
        var right = new Reverb(room, damp, 23);
        var outL = new float[track.Length];
        var outR = new float[track.Length];
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < track.Length; i++)
            {
                double l = left.Run(track.L[i]), r = right.Run(track.R[i]);
                if (pass == 0) continue;
                outL[i] = (float)(track.L[i] + l * mix);
                outR[i] = (float)(track.R[i] + r * mix);
            }
        // Headroom: Vorbis encoding overshoots peaks, and a clipped decode crackles.
        peak = Math.Min(peak, .7);
        double max = 1e-9;
        for (int i = 0; i < outL.Length; i++) max = Math.Max(max, Math.Max(Math.Abs(outL[i]), Math.Abs(outR[i])));
        for (int i = 0; i < outL.Length; i++) { outL[i] = (float)(outL[i] / max * peak); outR[i] = (float)(outR[i] / max * peak); }
        WriteWav(Path.Combine(MusicFolder, name + ".wav"), new[] { outL, outR }, MusicRate);
    }

    static void GenerateMusic()
    {
        sr = MusicRate;
        TitleTheme();
        HideoutTheme();
        RaidTheme();
    }

    // Title: slow, wistful A minor with pads, a bell arpeggio and a sparse melody.
    static void TitleTheme()
    {
        rng = new System.Random(101);
        var track = new Track(72, 16);
        int[][] chords =
        {
            new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 48, 52, 55, 60 }, new[] { 55, 59, 62 },
            new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 50, 53, 57 }, new[] { 52, 56, 59 },
        };
        int[] roots = { 45, 41, 48, 43, 45, 41, 38, 40 };
        int[] arp = { 0, 1, 2, 1, 3, 2, 1, 2 };
        for (int bar = 0; bar < 16; bar++)
        {
            var chord = chords[bar % 8];
            double barBeat = bar * 4;
            double seconds = track.Beat * 4;
            for (int n = 0; n < chord.Length; n++)
                track.Mix(track.At(barBeat), PadVoice(chord[n], seconds, 1.2, 1.4, 1100, 9), .16, (n - 1) * .45);
            track.Mix(track.At(barBeat), PadVoice(roots[bar % 8], seconds, .6, 1.0, 500, 4), .3, 0);
            if (bar >= 2)
                for (int step = 0; step < 8; step++)
                {
                    int index = arp[step] % chord.Length;
                    double note = chord[index] + 12 + (arp[step] >= chord.Length ? 12 : 0);
                    track.Mix(track.At(barBeat + step * .5), BellVoice(note, .5, 3.0, 1.1), .07, step % 2 == 0 ? -.5 : .5);
                }
        }
        // Melody: (beat within the 8 melody bars, note, length in beats)
        double[,] melody =
        {
            { 0, 76, 2 }, { 2, 72, 2 }, { 4, 69, 2 }, { 6, 72, 1 }, { 7, 74, 1 },
            { 8, 76, 2 }, { 10, 79, 2 }, { 12, 74, 4 },
            { 16, 76, 2 }, { 18, 72, 1 }, { 19, 69, 1 }, { 20, 72, 2 }, { 22, 69, 2 },
            { 24, 65, 2 }, { 26, 69, 1 }, { 27, 74, 1 }, { 28, 71, 2 }, { 30, 68, 2 },
        };
        for (int i = 0; i < melody.GetLength(0); i++)
        {
            double beat = 32 + melody[i, 0];
            track.Mix(track.At(beat), BellVoice(melody[i, 1], .9 + melody[i, 2] * .25, 2.0, 1.6), .2, .1);
            track.Mix(track.At(beat), BellVoice(melody[i, 1] - 12, .9, 1.0, .6), .08, -.1);
        }
        FinishTrack(track, "music_title", .9, .86, .35, .8);
    }

    // Hideout: warm, cozy jazz-tinged loop with soft keys, round bass and brushed drums.
    static void HideoutTheme()
    {
        rng = new System.Random(202);
        var track = new Track(84, 16);
        int[][] chords =
        {
            new[] { 53, 57, 60, 64 }, new[] { 52, 55, 59, 62 }, new[] { 50, 53, 57, 60 }, new[] { 48, 52, 55, 59 },
            new[] { 53, 57, 60, 64 }, new[] { 52, 55, 59, 62 }, new[] { 50, 53, 57, 60 }, new[] { 48, 52, 55, 59 },
        };
        int[] roots = { 41, 40, 38, 36, 41, 40, 38, 36 };
        int[] fifths = { 48, 47, 45, 43, 48, 47, 45, 43 };
        double swing = .08;
        for (int bar = 0; bar < 16; bar++)
        {
            var chord = chords[bar % 8];
            double barBeat = bar * 4;
            // Bar 7 of each phrase turns to G7 halfway for a cadence.
            bool cadence = bar % 8 == 6;
            foreach (var hit in new[] { 0.0, 1.5 + swing, 2.5 + swing })
            {
                var voicing = cadence && hit > 2 ? new[] { 53, 55, 59, 62 } : chord;
                double length = hit == 0 ? 1.4 : .9;
                for (int n = 0; n < voicing.Length; n++)
                    track.Mix(track.At(barBeat + hit + n * .012), KeysVoice(voicing[n], length * track.Beat), hit == 0 ? .1 : .075, (n - 1.5) * .25);
            }
            int root = cadence ? 43 : roots[bar % 8];
            track.Mix(track.At(barBeat), BassVoice(root, track.Beat * 1.8, 260, 1.5), .32, 0);
            track.Mix(track.At(barBeat + 2), BassVoice(cadence ? 38 : fifths[bar % 8] - 12, track.Beat * 1.2, 260, 1.5), .26, 0);
            track.Mix(track.At(barBeat + 3.5 + swing), BassVoice(root + 2, track.Beat * .45, 260, 1.5), .18, 0);
            // Drums
            track.Mix(track.At(barBeat), Kick(110, .12), .32, 0);
            track.Mix(track.At(barBeat + 2.5 + swing), Kick(110, .1), .22, 0);
            track.Mix(track.At(barBeat + 1), NoiseHit(.09, 2200, false, .01), .12, .1);
            track.Mix(track.At(barBeat + 3), NoiseHit(.09, 2200, false, .01), .12, .1);
            for (int e = 0; e < 8; e++)
                track.Mix(track.At(barBeat + e * .5 + (e % 2 == 1 ? swing : 0)), NoiseHit(e % 2 == 0 ? .03 : .018, 6000, true), e % 2 == 0 ? .03 : .018, .35);
        }
        double[,] melody =
        {
            { 0, 72, 1.5 }, { 1.5, 74, .5 }, { 2, 76, 2 }, { 4, 74, 1.5 }, { 5.5, 72, .5 }, { 6, 71, 2 },
            { 8, 69, 1.5 }, { 9.5, 72, .5 }, { 10, 77, 2 }, { 12, 76, 3 },
            { 16, 72, 1 }, { 17, 76, 1 }, { 18, 79, 2 }, { 20, 77, 1.5 }, { 21.5, 76, .5 }, { 22, 74, 2 },
            { 24, 72, 1 }, { 25, 74, 1 }, { 26, 77, 1 }, { 27, 74, 1 }, { 28, 72, 4 },
        };
        for (int i = 0; i < melody.GetLength(0); i++)
            track.Mix(track.At(32 + melody[i, 0]), BellVoice(melody[i, 1], .5 + melody[i, 2] * .2, 1.0, .9), .12, -.15);
        FinishTrack(track, "music_hideout", .45, .78, .45, .78);
    }

    // Raid: tense D minor pulse with a dark drone, ticking hats and distant dissonant bells.
    static void RaidTheme()
    {
        rng = new System.Random(303);
        var track = new Track(96, 16);
        int[] roots = { 38, 38, 34, 34, 31, 31, 33, 33 };
        for (int bar = 0; bar < 16; bar++)
        {
            double barBeat = bar * 4;
            int root = roots[bar % 8];
            double seconds = track.Beat * 4;
            if (bar % 2 == 0)
            {
                track.Mix(track.At(barBeat), PadVoice(root, seconds * 2, 1.5, 1.5, 420, 12), .22, -.3);
                track.Mix(track.At(barBeat), PadVoice(root + 7, seconds * 2, 1.5, 1.5, 380, 12), .16, .3);
                track.Mix(track.At(barBeat), PadVoice(root + 15, seconds * 2, 2.0, 1.5, 700, 7), .07, 0);
            }
            for (int e = 0; e < 8; e++)
            {
                bool accent = e % 4 == 0 || e == 6;
                track.Mix(track.At(barBeat + e * .5), BassVoice(root - 12 + (e == 7 ? 12 : 0), track.Beat * .38, 140, accent ? 5 : 2.5), accent ? .3 : .2, 0);
            }
            for (int s = 0; s < 16; s++)
            {
                double gain = s % 4 == 2 ? .025 : .01;
                track.Mix(track.At(barBeat + s * .25), NoiseHit(.015, 6000, true), gain, s % 2 == 0 ? .4 : -.4);
            }
            if (bar >= 4)
            {
                track.Mix(track.At(barBeat), Kick(90, .18), .3, 0);
                track.Mix(track.At(barBeat + .75), Kick(90, .14), .18, 0);
            }
            if (bar >= 8) track.Mix(track.At(barBeat + 2), NoiseHit(.14, 1800, false, .002), .14, 0);
            if (bar % 2 == 0 && bar >= 2) track.Mix(track.At(barBeat), Kick(160, .35), .14, 0);
        }
        // Distant, uneasy high bells.
        double[,] stings = { { 6, 86 }, { 14.5, 87 }, { 22, 81 }, { 30, 86 }, { 38, 87 }, { 46.5, 89 }, { 54, 86 }, { 62, 85 } };
        for (int i = 0; i < stings.GetLength(0); i++)
            track.Mix(track.At(stings[i, 0]), BellVoice(stings[i, 1], 1.4, 1.41, 2.5), .06, i % 2 == 0 ? -.6 : .6);
        FinishTrack(track, "music_raid", .55, .84, .4, .78);
    }

    // ───────────────────────────── WAV writer ─────────────────────────────

    static void WriteWav(string path, float[][] channels, int rate)
    {
        int frames = channels[0].Length, count = channels.Length;
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var writer = new BinaryWriter(stream);
        int dataBytes = frames * count * 2;
        writer.Write(new[] { 'R', 'I', 'F', 'F' });
        writer.Write(36 + dataBytes);
        writer.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)count);
        writer.Write(rate);
        writer.Write(rate * count * 2);
        writer.Write((short)(count * 2));
        writer.Write((short)16);
        writer.Write(new[] { 'd', 'a', 't', 'a' });
        writer.Write(dataBytes);
        for (int i = 0; i < frames; i++)
            for (int c = 0; c < count; c++)
                writer.Write((short)Math.Round(Math.Clamp(channels[c][i], -1f, 1f) * 32767));
    }
}
