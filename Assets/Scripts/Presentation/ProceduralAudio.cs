// Presentation layer (audio). Every sound effect and music loop is synthesised at runtime, so the game needs no
// imported audio files. Deterministic: the same seed always gives the same clip.

using System;
using System.Collections;
using UnityEngine;

namespace MicroArena.Presentation
{
    /// <summary>Sound effects the audio director can play.</summary>
    public enum Sfx
    {
        Swing1, Swing2, Swing3, Hit, Crit, EnemyDeath, BossDeath, Explosion, Dash, Hurt, SoulBurst, Shoot, Telegraph, Slam,
        Spawn, BossRoar, WaveStart, CardReveal, Victory, Defeat, Revive, UiHover, UiClick, UiOpen, UiBack, UiStart,
    }

    /// <summary>Music loops.</summary>
    public enum MusicTrack
    {
        Menu,
        Combat,
        Boss,
    }

    /// <summary>
    /// Runtime synthesiser: <see cref="CreateSfx"/> renders a one-shot clip, <see cref="RenderMusic"/> renders a
    /// seamless music loop spread over several frames (no hitch).
    /// </summary>
    public static class ProceduralAudio
    {
        /// <summary>Sample rate of the sound effects.</summary>
        public const int SfxRate = 44100;
        /// <summary>Sample rate of the music loops.</summary>
        public const int MusicRate = 32000;

        private const float Tau = Mathf.PI * 2f;

        /// <summary>Renders one sound effect.</summary>
        public static AudioClip CreateSfx(Sfx sfx)
        {
            var random = new System.Random(1000 + (int)sfx);
            float[] data;
            switch (sfx)
            {
                case Sfx.Swing1: data = Whoosh(random, 0.22f, 700f, 3200f, 0.55f); break;
                case Sfx.Swing2: data = Whoosh(random, 0.24f, 500f, 2600f, 0.6f); break;
                case Sfx.Swing3: data = Whoosh(random, 0.2f, 1200f, 5200f, 0.65f); break;
                case Sfx.Hit: data = Hit(random, false); break;
                case Sfx.Crit: data = Hit(random, true); break;
                case Sfx.EnemyDeath: data = Death(random, 0.45f, 320f); break;
                case Sfx.BossDeath: data = Explosion(random, 2.6f, 1.2f); break;
                case Sfx.Explosion: data = Explosion(random, 0.9f, 1f); break;
                case Sfx.Dash: data = Whoosh(random, 0.3f, 300f, 6000f, 0.5f); break;
                case Sfx.Hurt: data = Hurt(random); break;
                case Sfx.SoulBurst: data = SoulBurst(random); break;
                case Sfx.Shoot: data = Zap(0.22f, 1100f, 280f, 0.4f); break;
                case Sfx.Telegraph: data = Alarm(); break;
                case Sfx.Slam: data = Explosion(random, 0.6f, 0.7f); break;
                case Sfx.Spawn: data = Spawn(random); break;
                case Sfx.BossRoar: data = Roar(random); break;
                case Sfx.WaveStart: data = Horn(); break;
                case Sfx.CardReveal: data = Arpeggio(new[] { 76, 79, 83, 88 }, 0.07f, 0.9f, 0.28f); break;
                case Sfx.Victory: data = Fanfare(new[] { 69, 73, 76, 81 }, new[] { 57, 61, 64, 69 }); break;
                case Sfx.Defeat: data = Fanfare(new[] { 69, 68, 65, 62 }, new[] { 50, 49, 46, 45 }); break;
                case Sfx.Revive: data = Arpeggio(new[] { 69, 73, 76, 81, 85, 88 }, 0.09f, 1.6f, 0.3f); break;
                case Sfx.UiHover: data = Blip(0.035f, 1500f, 1500f, 0.18f); break;
                case Sfx.UiClick: data = Blip(0.09f, 900f, 1350f, 0.32f); break;
                case Sfx.UiOpen: data = Blip(0.16f, 500f, 1100f, 0.25f); break;
                case Sfx.UiBack: data = Blip(0.14f, 1000f, 450f, 0.25f); break;
                case Sfx.UiStart: data = Arpeggio(new[] { 57, 64, 69, 76 }, 0.06f, 1.1f, 0.32f); break;
                default: data = new float[1]; break;
            }
            Normalize(data, 0.9f, true);
            AudioClip clip = AudioClip.Create(sfx.ToString(), data.Length, 1, SfxRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Renders a seamless music loop over several frames, then calls <paramref name="done"/> with the clip.
        /// Run it as a coroutine.
        /// </summary>
        public static IEnumerator RenderMusic(MusicTrack track, Action<AudioClip> done)
        {
            var song = new Song(track);
            var buffer = new float[song.Length];
            var budget = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < song.Notes.Count; i++)
            {
                song.Notes[i].Render(buffer);
                if (budget.ElapsedMilliseconds >= 4)
                {
                    yield return null; // a few milliseconds per frame: no hitch while the loop renders
                    budget.Restart();
                }
            }
            SoftClip(buffer);
            Normalize(buffer, 0.8f, false); // no edge fade: the loop must stay seamless
            AudioClip clip = AudioClip.Create($"Music_{track}", buffer.Length, 1, MusicRate, false);
            clip.SetData(buffer, 0);
            done(clip);
        }

        // ------------------------------------------------------------------ sound effects

        private static float[] Whoosh(System.Random random, float seconds, float fromHz, float toHz, float gain)
        {
            var data = new float[(int)(seconds * SfxRate)];
            float low = 0f;
            float band = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / data.Length;
                float cutoff = Mathf.Lerp(fromHz, toHz, Mathf.Sin(t * Mathf.PI * 0.5f));
                float n = Noise(random);
                low += Coefficient(cutoff, SfxRate) * (n - low);
                band += Coefficient(cutoff * 0.35f, SfxRate) * (low - band);
                float shape = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * Mathf.Pow(1f - t, 0.6f);
                data[i] = (low - band) * shape * gain * 3f;
            }
            return data;
        }

        private static float[] Hit(System.Random random, bool critical)
        {
            float seconds = critical ? 0.45f : 0.2f;
            var data = new float[(int)(seconds * SfxRate)];
            float phase = 0f;
            float low = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                float frequency = Mathf.Lerp(170f, 55f, Mathf.Clamp01(t / 0.12f));
                phase += Tau * frequency / SfxRate;
                float body = Mathf.Sin(phase) * Mathf.Exp(-t / 0.07f);
                float n = Noise(random);
                low += Coefficient(3000f, SfxRate) * (n - low);
                float crack = low * Mathf.Exp(-t / 0.018f);
                float sample = body * 0.9f + crack * 0.8f;
                if (critical)
                {
                    float ring = Mathf.Sin(Tau * 1760f * t) * 0.35f + Mathf.Sin(Tau * 2637f * t) * 0.25f + Mathf.Sin(Tau * 3520f * t) * 0.12f;
                    sample += ring * Mathf.Exp(-t / 0.16f) * 0.7f;
                }
                data[i] = sample;
            }
            return data;
        }

        private static float[] Death(System.Random random, float seconds, float startHz)
        {
            var data = new float[(int)(seconds * SfxRate)];
            float phase = 0f;
            float low = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                float k = t / seconds;
                phase += Tau * Mathf.Lerp(startHz, 50f, Mathf.Sqrt(k)) / SfxRate;
                float tone = (Mathf.Sin(phase) + 0.4f * Mathf.Sign(Mathf.Sin(phase * 0.5f))) * Mathf.Exp(-t / 0.12f);
                low += Coefficient(Mathf.Lerp(2400f, 200f, k), SfxRate) * (Noise(random) - low);
                data[i] = tone * 0.6f + low * Mathf.Exp(-t / 0.15f) * 1.4f;
            }
            return data;
        }

        private static float[] Explosion(System.Random random, float seconds, float weight)
        {
            var data = new float[(int)(seconds * SfxRate)];
            float low = 0f;
            float sub = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                float k = t / seconds;
                low += Coefficient(Mathf.Lerp(5000f, 120f, Mathf.Pow(k, 0.4f)), SfxRate) * (Noise(random) - low);
                sub += Tau * Mathf.Lerp(90f, 32f, k) / SfxRate;
                float envelope = Mathf.Exp(-t / (0.22f * weight + seconds * 0.12f));
                data[i] = (low * 1.8f + Mathf.Sin(sub) * 0.9f * Mathf.Exp(-t / (0.3f * weight))) * envelope;
            }
            return data;
        }

        private static float[] Hurt(System.Random random)
        {
            const float seconds = 0.22f;
            var data = new float[(int)(seconds * SfxRate)];
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                phase += Tau * Mathf.Lerp(260f, 120f, t / seconds) / SfxRate;
                float square = Mathf.Sign(Mathf.Sin(phase)) * 0.5f + Mathf.Sin(phase * 1.5f) * 0.3f;
                data[i] = (square + Noise(random) * 0.3f) * Mathf.Exp(-t / 0.08f);
            }
            return data;
        }

        private static float[] SoulBurst(System.Random random)
        {
            const float seconds = 1.6f;
            var data = new float[(int)(seconds * SfxRate)];
            float sub = 0f;
            float low = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                sub += Tau * Mathf.Lerp(70f, 28f, t / seconds) / SfxRate;
                low += Coefficient(Mathf.Lerp(6000f, 200f, Mathf.Pow(t / seconds, 0.5f)), SfxRate) * (Noise(random) - low);
                float boom = Mathf.Sin(sub) * Mathf.Exp(-t / 0.45f) * 1.2f + low * Mathf.Exp(-t / 0.3f) * 1.4f;
                float shimmer = 0f;
                float[] chord = { 440f, 659.3f, 880f, 1318.5f };
                for (int c = 0; c < chord.Length; c++)
                {
                    shimmer += Mathf.Sin(Tau * chord[c] * (1f + 0.02f * t) * t) * 0.18f;
                }
                shimmer *= Mathf.Clamp01(t * 6f) * Mathf.Exp(-t / 0.6f);
                data[i] = boom + shimmer;
            }
            return data;
        }

        private static float[] Zap(float seconds, float fromHz, float toHz, float vibrato)
        {
            var data = new float[(int)(seconds * SfxRate)];
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                float k = t / seconds;
                float frequency = Mathf.Lerp(fromHz, toHz, k) * (1f + vibrato * 0.1f * Mathf.Sin(Tau * 38f * t));
                phase += Tau * frequency / SfxRate;
                data[i] = (Mathf.Sin(phase) + 0.3f * Mathf.Sin(phase * 2.01f)) * Mathf.Exp(-t / (seconds * 0.45f)) * Mathf.Clamp01(t * 200f);
            }
            return data;
        }

        private static float[] Alarm()
        {
            const float seconds = 0.42f;
            var data = new float[(int)(seconds * SfxRate)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                float frequency = t < 0.14f ? 587.3f : t < 0.28f ? 440f : 587.3f;
                float local = t % 0.14f;
                float envelope = Mathf.Clamp01(local * 120f) * Mathf.Exp(-local / 0.07f);
                data[i] = (Mathf.Sin(Tau * frequency * t) + 0.25f * Mathf.Sin(Tau * frequency * 3f * t)) * envelope * 0.6f;
            }
            return data;
        }

        private static float[] Spawn(System.Random random)
        {
            const float seconds = 0.5f;
            var data = new float[(int)(seconds * SfxRate)];
            float low = 0f;
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                float k = t / seconds;
                low += Coefficient(Mathf.Lerp(300f, 2500f, k), SfxRate) * (Noise(random) - low);
                phase += Tau * Mathf.Lerp(120f, 320f, k) / SfxRate;
                float envelope = Mathf.Sin(k * Mathf.PI) * k;
                data[i] = (low * 1.2f + Mathf.Sin(phase) * 0.4f) * envelope;
            }
            return data;
        }

        private static float[] Roar(System.Random random)
        {
            const float seconds = 1.8f;
            var data = new float[(int)(seconds * SfxRate)];
            float phase = 0f;
            float low = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                float k = t / seconds;
                float frequency = Mathf.Lerp(95f, 55f, k) * (1f + 0.06f * Mathf.Sin(Tau * 7f * t) + 0.03f * (float)(random.NextDouble() - 0.5));
                phase += Tau * frequency / SfxRate;
                float saw = Saw(phase) + 0.6f * Saw(phase * 1.007f) + 0.4f * Saw(phase * 0.5f);
                low += Coefficient(Mathf.Lerp(900f, 400f, k), SfxRate) * (saw + Noise(random) * 0.6f - low);
                float envelope = Mathf.Clamp01(t * 5f) * Mathf.Clamp01((seconds - t) * 2.5f);
                data[i] = low * envelope * 1.4f;
            }
            return data;
        }

        private static float[] Horn()
        {
            const float seconds = 1.3f;
            var data = new float[(int)(seconds * SfxRate)];
            float[] chord = { Midi(45), Midi(52), Midi(57), Midi(64) };
            var phases = new float[chord.Length];
            float low = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                float sample = 0f;
                for (int c = 0; c < chord.Length; c++)
                {
                    phases[c] += Tau * chord[c] * (1f + 0.004f * Mathf.Sin(Tau * 5f * t)) / SfxRate;
                    sample += Saw(phases[c]);
                }
                low += Coefficient(Mathf.Lerp(400f, 1800f, Mathf.Clamp01(t * 3f)), SfxRate) * (sample - low);
                float envelope = Mathf.Clamp01(t * 10f) * Mathf.Clamp01((seconds - t) * 2f);
                data[i] = low * envelope * 0.35f;
            }
            return data;
        }

        private static float[] Arpeggio(int[] notes, float step, float seconds, float gain)
        {
            var data = new float[(int)(seconds * SfxRate)];
            for (int n = 0; n < notes.Length; n++)
            {
                float frequency = Midi(notes[n]);
                int start = (int)(n * step * SfxRate);
                for (int i = start; i < data.Length; i++)
                {
                    float t = (float)(i - start) / SfxRate;
                    float tone = Mathf.Sin(Tau * frequency * t) + 0.3f * Mathf.Sin(Tau * frequency * 2f * t) + 0.1f * Mathf.Sin(Tau * frequency * 3f * t);
                    data[i] += tone * Mathf.Exp(-t / 0.35f) * Mathf.Clamp01(t * 300f) * gain;
                }
            }
            return data;
        }

        private static float[] Fanfare(int[] melody, int[] bass)
        {
            const float seconds = 3f;
            const float step = 0.32f;
            var data = new float[(int)(seconds * SfxRate)];
            for (int n = 0; n < melody.Length; n++)
            {
                bool last = n == melody.Length - 1;
                float duration = last ? seconds - n * step : step * 1.1f;
                AddVoice(data, Midi(melody[n]), n * step, duration, 0.3f, 0.5f);
                AddVoice(data, Midi(bass[n]), n * step, duration, 0.22f, 0.9f);
                if (last)
                {
                    AddVoice(data, Midi(melody[n] - 5), n * step, duration, 0.18f, 0.6f);
                }
            }
            return data;
        }

        private static void AddVoice(float[] data, float frequency, float start, float duration, float gain, float softness)
        {
            int from = (int)(start * SfxRate);
            int to = Mathf.Min(data.Length, from + (int)(duration * SfxRate));
            float phase = 0f;
            float low = 0f;
            for (int i = from; i < to; i++)
            {
                float t = (float)(i - from) / SfxRate;
                phase += Tau * frequency * (1f + 0.003f * Mathf.Sin(Tau * 5.5f * t)) / SfxRate;
                float raw = Saw(phase) * 0.6f + Mathf.Sin(phase) * 0.6f;
                low += Coefficient(1400f * (1.2f - softness * 0.5f), SfxRate) * (raw - low);
                float envelope = Mathf.Clamp01(t * 25f) * Mathf.Clamp01((duration - t) * 4f);
                data[i] += low * envelope * gain;
            }
        }

        private static float[] Blip(float seconds, float fromHz, float toHz, float gain)
        {
            var data = new float[(int)(seconds * SfxRate)];
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / SfxRate;
                phase += Tau * Mathf.Lerp(fromHz, toHz, t / seconds) / SfxRate;
                data[i] = (Mathf.Sin(phase) + 0.2f * Mathf.Sin(phase * 2f)) * Mathf.Exp(-t / (seconds * 0.4f)) * Mathf.Clamp01(t * 600f) * gain;
            }
            return data;
        }

        // ------------------------------------------------------------------ music

        private sealed class Song
        {
            public readonly System.Collections.Generic.List<Note> Notes = new System.Collections.Generic.List<Note>();
            public readonly int Length;

            public Song(MusicTrack track)
            {
                switch (track)
                {
                    case MusicTrack.Menu:
                        Length = BuildMenu();
                        break;
                    case MusicTrack.Boss:
                        Length = BuildBattle(140f, new[] { 45, 46, 45, 43, 45, 46, 48, 47 }, true);
                        break;
                    default:
                        Length = BuildBattle(124f, new[] { 45, 45, 41, 41, 38, 38, 40, 40 }, false);
                        break;
                }
                foreach (Note note in Notes)
                {
                    note.LoopLength = Length;
                }
            }

            // 8 bars of 4/4. bassRoots: one MIDI root per bar.
            private int BuildBattle(float bpm, int[] bassRoots, bool boss)
            {
                float beat = 60f / bpm;
                int bars = bassRoots.Length;
                int length = Mathf.RoundToInt(bars * 4 * beat * MusicRate);
                for (int bar = 0; bar < bars; bar++)
                {
                    int root = bassRoots[bar];
                    bool minorThird = true;
                    int[] chord = { root + 12, root + 12 + (minorThird ? 3 : 4), root + 19, root + 24 };
                    float barStart = bar * 4 * beat;
                    // Pad: the whole bar.
                    for (int c = 0; c < 3; c++)
                    {
                        Notes.Add(new Note(Voice.Pad, Midi(chord[c]), barStart, 4 * beat, boss ? 0.07f : 0.06f));
                    }
                    for (int sixteenth = 0; sixteenth < 16; sixteenth++)
                    {
                        float time = barStart + sixteenth * beat * 0.25f;
                        bool onBeat = sixteenth % 4 == 0;
                        bool eighth = sixteenth % 2 == 0;
                        // Drums.
                        if (onBeat || (boss && sixteenth % 4 == 2 && bar % 2 == 1))
                        {
                            Notes.Add(new Note(Voice.Kick, 0f, time, 0.4f, 0.9f));
                        }
                        if (sixteenth == 4 || sixteenth == 12)
                        {
                            Notes.Add(new Note(Voice.Snare, 0f, time, 0.3f, 0.45f));
                        }
                        if (eighth && !onBeat)
                        {
                            Notes.Add(new Note(Voice.Hat, 0f, time, 0.12f, 0.16f));
                        }
                        else if (boss && !eighth)
                        {
                            Notes.Add(new Note(Voice.Hat, 0f, time, 0.05f, 0.07f));
                        }
                        // Bass: eighths (boss: sixteenths with octave jumps).
                        if (boss || eighth)
                        {
                            int note = root - 12 + (boss && sixteenth % 4 == 3 ? 12 : 0);
                            Notes.Add(new Note(Voice.Bass, Midi(note), time, beat * (boss ? 0.24f : 0.45f), 0.32f));
                        }
                        // Arpeggio: sixteenths over the chord, from bar 3 on (an intro without it).
                        if ((bar >= 2 && !boss) || (boss && bar % 2 == 1))
                        {
                            int[] order = { 0, 1, 2, 3, 2, 1, 2, 3 };
                            Notes.Add(new Note(Voice.Pluck, Midi(chord[order[sixteenth % order.Length]] + 12), time, beat * 0.3f, 0.07f));
                        }
                    }
                    if (boss && bar % 2 == 0)
                    {
                        Notes.Add(new Note(Voice.Brass, Midi(root), barStart, beat * 1.5f, 0.16f));
                        Notes.Add(new Note(Voice.Brass, Midi(root + 7), barStart, beat * 1.5f, 0.1f));
                    }
                }
                return length;
            }

            private int BuildMenu()
            {
                const float bpm = 70f;
                float beat = 60f / bpm;
                int[] roots = { 45, 41, 38, 40 };
                int length = Mathf.RoundToInt(roots.Length * 8 * beat * MusicRate);
                var random = new System.Random(7);
                for (int chordIndex = 0; chordIndex < roots.Length; chordIndex++)
                {
                    int root = roots[chordIndex];
                    float start = chordIndex * 8 * beat;
                    bool major = root == 40;
                    int[] chord = { root + 12, root + 12 + (major ? 4 : 3), root + 19, root + 24 };
                    Notes.Add(new Note(Voice.Pad, Midi(root), start, 8 * beat, 0.08f));
                    for (int c = 0; c < 3; c++)
                    {
                        Notes.Add(new Note(Voice.Pad, Midi(chord[c]), start, 8 * beat, 0.055f));
                    }
                    for (int b = 0; b < 8; b++)
                    {
                        if (random.NextDouble() < 0.75)
                        {
                            int pick = chord[random.Next(chord.Length)] + 12;
                            Notes.Add(new Note(Voice.Bell, Midi(pick), start + b * beat + (b % 2 == 1 ? beat * 0.5f : 0f), 2.5f, 0.09f));
                        }
                    }
                    Notes.Add(new Note(Voice.Kick, 0f, start, 0.6f, 0.35f));
                    Notes.Add(new Note(Voice.Kick, 0f, start + 4 * beat, 0.6f, 0.25f));
                }
                return length;
            }
        }

        private enum Voice
        {
            Pad, Bass, Pluck, Bell, Brass, Kick, Snare, Hat,
        }

        private sealed class Note
        {
            private readonly Voice _voice;
            private readonly float _frequency;
            private readonly float _start;
            private readonly float _duration;
            private readonly float _gain;
            public int LoopLength;

            public Note(Voice voice, float frequency, float start, float duration, float gain)
            {
                _voice = voice;
                _frequency = frequency;
                _start = start;
                _duration = duration;
                _gain = gain;
            }

            public void Render(float[] buffer)
            {
                float release = _voice == Voice.Pad ? 0.9f : _voice == Voice.Bell ? 0f : 0.05f;
                int count = (int)((_duration + release) * MusicRate);
                int from = (int)(_start * MusicRate);
                var random = new System.Random(from ^ (int)(_frequency * 10f) ^ ((int)_voice << 20));
                float phaseA = 0f;
                float phaseB = (float)random.NextDouble() * Tau;
                float phaseC = (float)random.NextDouble() * Tau;
                float low = 0f;
                float low2 = 0f;
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / MusicRate;
                    float sample;
                    switch (_voice)
                    {
                        case Voice.Pad:
                        {
                            phaseA += Tau * _frequency * 0.997f / MusicRate;
                            phaseB += Tau * _frequency * 1.003f / MusicRate;
                            phaseC += Tau * _frequency * 0.5f / MusicRate;
                            float raw = Saw(phaseA) + Saw(phaseB) + 0.5f * Mathf.Sin(phaseC);
                            low += Coefficient(900f + 300f * Mathf.Sin(t * 0.7f), MusicRate) * (raw - low);
                            float attack = Mathf.Clamp01(t / 0.8f);
                            float tail = t > _duration ? Mathf.Clamp01(1f - (t - _duration) / 0.9f) : 1f;
                            sample = low * attack * tail;
                            break;
                        }
                        case Voice.Bass:
                        {
                            phaseA += Tau * _frequency / MusicRate;
                            float raw = Saw(phaseA) * 0.7f + Mathf.Sign(Mathf.Sin(phaseA * 0.5f)) * 0.3f;
                            low += Coefficient(Mathf.Lerp(1400f, 260f, Mathf.Clamp01(t / 0.12f)), MusicRate) * (raw - low);
                            float envelope = Mathf.Clamp01(t * 400f) * (t < _duration ? 1f : Mathf.Clamp01(1f - (t - _duration) / 0.05f));
                            sample = low * envelope;
                            break;
                        }
                        case Voice.Pluck:
                        {
                            phaseA += Tau * _frequency / MusicRate;
                            float raw = Mathf.Sin(phaseA) > 0.5f ? 1f : -0.6f;
                            low += Coefficient(Mathf.Lerp(3500f, 600f, Mathf.Clamp01(t / 0.15f)), MusicRate) * (raw - low);
                            sample = low * Mathf.Exp(-t / 0.12f) * Mathf.Clamp01(t * 500f);
                            break;
                        }
                        case Voice.Bell:
                        {
                            sample = (Mathf.Sin(Tau * _frequency * t) + 0.4f * Mathf.Sin(Tau * _frequency * 2.76f * t) * Mathf.Exp(-t / 0.3f))
                                * Mathf.Exp(-t / 0.9f) * Mathf.Clamp01(t * 300f);
                            break;
                        }
                        case Voice.Brass:
                        {
                            phaseA += Tau * _frequency * (1f + 0.004f * Mathf.Sin(Tau * 5f * t)) / MusicRate;
                            phaseB += Tau * _frequency * 1.005f / MusicRate;
                            float raw = Saw(phaseA) + Saw(phaseB);
                            low += Coefficient(Mathf.Lerp(300f, 1500f, Mathf.Clamp01(t * 4f)), MusicRate) * (raw - low);
                            float envelope = Mathf.Clamp01(t * 12f) * Mathf.Clamp01((_duration - t) * 3f + 0.0001f);
                            sample = low * envelope;
                            break;
                        }
                        case Voice.Kick:
                        {
                            phaseA += Tau * Mathf.Lerp(150f, 42f, Mathf.Clamp01(t / 0.11f)) / MusicRate;
                            sample = Mathf.Sin(phaseA) * Mathf.Exp(-t / 0.18f) * Mathf.Clamp01(t * 2000f);
                            break;
                        }
                        case Voice.Snare:
                        {
                            float n = (float)(random.NextDouble() * 2.0 - 1.0);
                            low += Coefficient(5000f, MusicRate) * (n - low);
                            low2 += Coefficient(900f, MusicRate) * (low - low2);
                            phaseA += Tau * 190f / MusicRate;
                            sample = ((low - low2) * 1.4f * Mathf.Exp(-t / 0.09f)) + Mathf.Sin(phaseA) * 0.5f * Mathf.Exp(-t / 0.05f);
                            break;
                        }
                        default: // Hat
                        {
                            float n = (float)(random.NextDouble() * 2.0 - 1.0);
                            low += Coefficient(7000f, MusicRate) * (n - low);
                            sample = (n - low) * Mathf.Exp(-t / (_duration * 0.35f));
                            break;
                        }
                    }
                    int index = (from + i) % LoopLength;
                    buffer[index] += sample * _gain;
                }
            }
        }

        // ------------------------------------------------------------------ helpers

        private static float Midi(int note)
        {
            return 440f * Mathf.Pow(2f, (note - 69) / 12f);
        }

        private static float Saw(float phase)
        {
            float cycle = phase / Tau;
            return 2f * (cycle - Mathf.Floor(cycle + 0.5f));
        }

        private static float Noise(System.Random random)
        {
            return (float)(random.NextDouble() * 2.0 - 1.0);
        }

        private static float Coefficient(float cutoff, int rate)
        {
            return 1f - Mathf.Exp(-Tau * Mathf.Min(cutoff, rate * 0.45f) / rate);
        }

        private static void SoftClip(float[] data)
        {
            float peak = 0f;
            foreach (float sample in data)
            {
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }
            if (peak <= 0f)
            {
                return;
            }
            for (int i = 0; i < data.Length; i++)
            {
                float x = data[i] / peak * 1.6f;
                data[i] = x / (1f + Mathf.Abs(x));
            }
        }

        private static void Normalize(float[] data, float target, bool fadeEdges)
        {
            float peak = 0f;
            foreach (float sample in data)
            {
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }
            if (peak <= 0.0001f)
            {
                return;
            }
            float scale = target / peak;
            for (int i = 0; i < data.Length; i++)
            {
                data[i] *= scale;
            }
            if (!fadeEdges)
            {
                return;
            }
            // Click-free end of a one-shot.
            int fade = Mathf.Min(64, data.Length / 4);
            for (int i = 0; i < fade; i++)
            {
                float k = (float)i / fade;
                data[data.Length - 1 - i] *= k;
            }
        }
    }
}
