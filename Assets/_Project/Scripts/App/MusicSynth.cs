using System;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Живая музыка, синтезированная кодом: дойра (бум — низкий удар с падением тона, так — щелчок с звоном колец), рубаб
    /// (щипок Карплюса — Стронга с тремоло), карнай (хриплая медная труба), сурнай. Лады — свои попевки, чужих мелодий нет. Петли бесшовные.
    /// </summary>
    static class MusicSynth
    {
        const int Rate = 22050;
        /// <summary>Восьмая каждой музыки, с: по ней танцуют.</summary>
        public const float DoiraStep = 0.21f, RubabStep = 0.24f, WeddingStep = 0.17f;
        static AudioClip _doira, _rubab, _wedding;
        public static AudioClip Doira => _doira ? _doira : _doira = Make("doira", 8, 6, DoiraStep, (d, bar, beat) => Usul(d, bar, beat, 1f));
        public static AudioClip Rubab => _rubab ? _rubab : _rubab = Make("rubab", 12, 6, RubabStep, (d, bar, beat) => { Usul(d, bar, beat, 0.42f); Melody(d, bar, beat, 0); });
        public static AudioClip Wedding => _wedding ? _wedding : _wedding = Make("wedding", 12, 6, WeddingStep, (d, bar, beat) => { Usul(d, bar, beat, 1f); Melody(d, bar, beat, 1); Karnay(d, bar, beat); });

        sealed class Buf { public float[] D; public int At; public float Step; public System.Random R; }

        static AudioClip Make(string name, int bars, int beats, float step, Action<Buf, int, int> play)
        {
            int n = (int)(bars * beats * step * Rate);
            var b = new Buf { D = new float[n], Step = step, R = new System.Random(name.Length * 77) };
            for (int bar = 0; bar < bars; bar++)
                for (int k = 0; k < beats; k++) { b.At = (int)((bar * beats + k) * step * Rate); play(b, bar, k); }
            float peak = 0.01f; foreach (var v in b.D) peak = Mathf.Max(peak, Mathf.Abs(v));
            for (int i = 0; i < n; i++) b.D[i] = (float)Math.Tanh(b.D[i] / peak * 1.35) * 0.8f;
            var c = AudioClip.Create(name, n, 1, Rate, false); c.SetData(b.D, 0);
            return c;
        }

        /// <summary>Звук длиннее петли заворачивается в начало — шва не слышно.</summary>
        static void Add(Buf b, int offset, float v) { int i = (b.At + offset) % b.D.Length; b.D[i] += v; }

        static void Usul(Buf b, int bar, int beat, float vol)
        {
            // 6/8: бум · так-так бум · так; в каждом четвёртом такте — дробь
            bool fill = bar % 4 == 3;
            if (beat == 0 || beat == 3) Dum(b, vol);
            else if (beat != 1 || fill) Tak(b, vol * (beat == 5 ? 0.8f : 0.55f), 0);
            if (fill && beat >= 3) Tak(b, vol * 0.45f, (int)(b.Step * Rate * 0.5f));
        }

        static void Dum(Buf b, float v)
        {
            float ph = 0; int n = (int)(0.42f * Rate);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate; ph += (72f + 70f * Mathf.Exp(-t * 38f)) / Rate;
                Add(b, i, v * (Mathf.Sin(ph * 6.2832f) * Mathf.Exp(-t * 9f) + ((float)b.R.NextDouble() - 0.5f) * 0.5f * Mathf.Exp(-t * 130f)));
            }
        }

        static void Tak(Buf b, float v, int off)
        {
            int n = (int)(0.16f * Rate); float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, w = (float)b.R.NextDouble() * 2 - 1; lp += (w - lp) * 0.45f;
                float rings = (w - lp) * 0.35f * Mathf.Exp(-t * 26f);                       // кольца дойры
                Add(b, off + i, v * ((lp * 0.9f + Mathf.Sin(t * 6.2832f * 410f) * 0.5f) * Mathf.Exp(-t * 60f) + rings));
            }
        }

        // лад с уменьшённой второй ступенью; числа — полутона от «ре», 99 — пауза
        static readonly int[][] Phrases =
        {
            new[] { 7, 99, 8, 7, 5, 4 }, new[] { 5, 99, 4, 1, 99, 0 }, new[] { 0, 1, 4, 5, 99, 7 }, new[] { 8, 7, 5, 7, 99, 99 },
            new[] { 12, 99, 11, 8, 7, 99 }, new[] { 8, 7, 5, 4, 5, 7 }, new[] { 5, 4, 1, 4, 1, 0 }, new[] { 0, 99, 0, 99, 99, 99 },
        };

        static void Melody(Buf b, int bar, int beat, int kind)
        {
            int p = Phrases[(bar + (bar >= 8 ? 2 : 0)) % Phrases.Length][beat];
            if (p == 99) return;
            float f = 146.83f * Mathf.Pow(2f, p / 12f) * (kind == 1 ? 4f : 2f);
            if (kind == 0) { Pluck(b, f, 0.5f, 0); if (beat % 2 == 0) for (int k = 1; k < 4; k++) Pluck(b, f, 0.26f, (int)(b.Step * Rate * k / 4f)); Pluck(b, f * 0.5f, 0.16f, 0); }
            else Surnay(b, f);
        }

        static void Pluck(Buf b, float f, float v, int off)
        {
            int p = Mathf.Max(2, Mathf.RoundToInt(Rate / f)); var line = new float[p]; float lp = 0;
            for (int i = 0; i < p; i++) { lp += ((float)b.R.NextDouble() * 2 - 1 - lp) * 0.7f; line[i] = lp; }
            int n = (int)(0.75f * Rate);
            for (int i = 0; i < n; i++)
            {
                int k = i % p, j = (k + 1) % p; float y = line[k];
                line[k] = (line[k] + line[j]) * 0.4965f;
                Add(b, off + i, y * v * Mathf.Clamp01((n - i) / 900f));
            }
        }

        static void Surnay(Buf b, float f)
        {
            int n = (int)(b.Step * Rate * 1.05f); float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate; ph += f * (1f + 0.012f * Mathf.Sin(t * 39f)) / Rate;
                float env = Mathf.Clamp01(i / 260f) * Mathf.Clamp01((n - i) / 500f), x = 0;
                for (int h = 1; h <= 7 && f * h < 9000f; h++) x += Mathf.Sin(ph * h * 6.2832f) * (h == 3 || h == 4 ? 0.5f : 0.6f / h);
                Add(b, i, x * env * 0.17f);
            }
        }

        static void Karnay(Buf b, int bar, int beat)
        {
            // длинный зов раз в четыре такта и короткие ответы
            bool call = bar % 4 == 0 && beat == 0, answer = bar % 4 == 2 && (beat == 0 || beat == 3);
            if (!call && !answer) return;
            float f = answer && beat == 3 ? 110f : 73.4f; int n = (int)((call ? 1.7f : 0.45f) * Rate); float ph = 0, lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate; ph += f * (1f - 0.06f * Mathf.Exp(-t * 14f)) / Rate; ph -= Mathf.Floor(ph);
                float saw = ph * 2 - 1, growl = 0.75f + 0.25f * Mathf.Sin(t * 6.2832f * 24f);
                lp += (saw * growl - lp) * (0.12f + 0.2f * Mathf.Clamp01(t * 3f));
                Add(b, i, lp * 0.55f * Mathf.Clamp01(i / 900f) * Mathf.Clamp01((n - i) / 2200f));
            }
        }
    }
}
