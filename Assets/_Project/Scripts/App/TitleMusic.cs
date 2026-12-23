using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Музыка главного меню, синтез без файлов: тихий гул-бурдон, рубаб с эхом под куполом, най, дойра издалека. Своя мелодия в том же ладу,
    /// что у музыкантов на площади. Петля 45 с, стерео, бесшовная: хвосты нот и эхо заворачиваются в начало. Считается в фоновом потоке —
    /// запуск игры не ждёт. Там же шум ливня под куполом для дождливой сцены заставки.
    /// </summary>
    static class TitleMusic
    {
        const int Rate = 44100, Bars = 24, Beats = 6;
        const float Step = 0.3125f, Tau = 6.2831853f;
        static readonly int N = (int)(Bars * Beats * Step * Rate);

        static Task<float[]> _job;
        static AudioClip _clip, _rain;
        static bool _failed;

        public static void Warm() { if (!_clip) _job ??= Task.Run(Render); }

        /// <summary>Готовая петля или null, пока считается.</summary>
        public static AudioClip Clip
        {
            get
            {
                if (_clip || _failed) return _clip;
                Warm();
                if (!_job.IsCompleted) return null;
                if (_job.IsFaulted) { _failed = true; Debug.LogException(_job.Exception); return null; }
                _clip = AudioClip.Create("title", N, 2, Rate, false);
                _clip.SetData(_job.Result, 0);
                _job = null;
                return _clip;
            }
        }

        public static AudioClip Rain
        {
            get
            {
                if (_rain) return _rain;
                const int rate = 22050, n = rate * 5, fade = rate / 2;
                var rnd = new System.Random(55);
                var raw = new float[(n + fade) * 2];
                for (int ch = 0; ch < 2; ch++)
                {
                    float lp = 0f, slow = 0f, drop = 0f, ph = 0f, f = 900f;
                    for (int i = 0; i < n + fade; i++)
                    {
                        float w = (float)rnd.NextDouble() * 2f - 1f;
                        lp += (w - lp) * 0.38f; slow += (w - slow) * 0.02f;
                        if (rnd.NextDouble() < 26.0 / rate) { drop = 0.1f + 0.35f * (float)rnd.NextDouble(); f = 700f + 1500f * (float)rnd.NextDouble(); ph = 0f; }
                        ph += f / rate; drop *= 0.9965f;
                        raw[i * 2 + ch] = (lp - slow) * 0.32f + slow * 0.8f + Mathf.Sin(ph * Tau) * drop * 0.3f;
                    }
                }
                var d = new float[n * 2];
                for (int i = 0; i < n; i++)
                    for (int ch = 0; ch < 2; ch++)
                    {
                        float v = raw[i * 2 + ch];
                        if (i < fade) { float k = i / (float)fade; v = v * Mathf.Sqrt(k) + raw[(n + i) * 2 + ch] * Mathf.Sqrt(1f - k); }
                        d[i * 2 + ch] = v;
                    }
                _rain = AudioClip.Create("title_rain", n, 2, rate, false);
                _rain.SetData(d, 0);
                return _rain;
            }
        }

        // ------------------------------------------------------------------ всё ниже — в фоновом потоке: только числа
        sealed class Mix
        {
            public readonly float[] Dry = new float[N * 2], Send = new float[N * 2];
            public readonly System.Random R = new(1927);
            public void Add(int i, float v, float pan, float send)
            {
                i = ((i % N) + N) % N;
                float a = (pan + 1f) * 0.25f * MathF.PI, l = v * MathF.Cos(a), r = v * MathF.Sin(a);
                Dry[i * 2] += l; Dry[i * 2 + 1] += r;
                Send[i * 2] += l * send; Send[i * 2 + 1] += r * send;
            }
        }

        static float Hz(float semi) => 146.83f * MathF.Pow(2f, semi / 12f);                // от «ре» малой октавы
        static int At(float beat) => (int)(beat * Step * Rate);

        // доля, полутон, длина в долях; лад с увеличенной секундой: 0 1 4 5 7 8 11 12
        static readonly (float b, int n, float len)[] ThemeA =
        {
            (0, 0, 2), (2, 4, 1), (3, 5, 3), (6, 7, 2), (8, 5, 1), (9, 4, 3), (12, 5, 1), (13, 4, 1), (14, 1, 1), (15, 4, 3), (18, 1, 1), (19, 0, 5),
        };
        static readonly (float b, int n, float len)[] ThemeB =
        {
            (0, 7, 2), (2, 8, 1), (3, 7, 3), (6, 12, 2), (8, 11, 1), (9, 8, 3), (12, 8, 1), (13, 7, 1), (14, 5, 1), (15, 7, 2), (17, 4, 1), (18, 5, 1), (19, 4, 1), (20, 1, 1), (21, 0, 3),
        };

        static float[] Render()
        {
            var m = new Mix();
            Drone(m);
            // шесть частей по 4 такта: рубаб — рубаб и дойра — най — вместе — высокий рубаб — затихание
            for (int part = 0; part < 6; part++)
            {
                float b0 = part * 24;
                bool rubab = part is 0 or 1 or 3 or 4, ney = part is 2 or 3;
                var theme = part is 0 or 2 or 5 ? ThemeA : ThemeB;
                if (rubab)
                    foreach (var (b, n, len) in theme)
                    {
                        float v = part == 0 ? 0.42f : 0.5f;
                        Pluck(m, b0 + b, Hz(n + 12), v, -0.22f, 0.5f);
                        if (len >= 2) { Pluck(m, b0 + b + 1f, Hz(n), v * 0.4f, -0.3f, 0.5f); Pluck(m, b0 + b + 1.5f, Hz(n + 12), v * 0.28f, -0.1f, 0.6f); }
                        if (part == 4) Pluck(m, b0 + b + 0.5f, Hz(n + 24), 0.12f, 0.35f, 0.9f);
                    }
                if (ney)
                    foreach (var (b, n, len) in part == 2 ? ThemeB : ThemeA) Ney(m, b0 + b, Hz(n + 12), len, part == 2 ? 0.2f : 0.13f);
                if (part == 5)                                                             // к началу петли остаётся почти один гул
                    foreach (var (b, n) in new[] { (0f, 7), (3f, 5), (6f, 4), (12f, 1), (15f, 0) }) Pluck(m, b0 + b, Hz(n + 12), 0.34f, 0.1f, 0.9f);
                for (int bar = 0; bar < 4 && part is >= 1 and <= 4; bar++)
                {
                    float t = b0 + bar * 6;
                    Dum(m, t, 0.34f); Tak(m, t + 2f, 0.12f); Dum(m, t + 3f, 0.22f); Tak(m, t + 5f, 0.15f);
                    if (bar == 3) { Tak(m, t + 4f, 0.09f); Tak(m, t + 4.5f, 0.09f); Tak(m, t + 5.5f, 0.11f); }
                }
            }
            Hall(m);
            float peak = 0.01f;
            foreach (var v in m.Dry) peak = MathF.Max(peak, MathF.Abs(v));
            for (int i = 0; i < m.Dry.Length; i++) m.Dry[i] = MathF.Tanh(m.Dry[i] / peak * 1.25f) * 0.78f;
            return m.Dry;
        }

        static void Drone(Mix m)
        {
            // частоты подогнаны к целому числу колебаний на петлю — шов не слышен
            float len = N / (float)Rate;
            foreach (var (f, v, pan) in new[] { (73.4f, 0.16f, -0.1f), (110f, 0.09f, 0.35f), (146.8f, 0.06f, -0.4f), (147.4f, 0.05f, 0.45f), (220f, 0.022f, 0.1f) })
            {
                double w = Math.Round(f * len) / len * Math.PI * 2;
                float swell = MathF.Round(2f + f / 60f) / len * Tau;
                for (int i = 0; i < N; i++)
                {
                    double t = i / (double)Rate;
                    float env = 0.65f + 0.35f * MathF.Sin((float)t * swell + f);
                    float s = (float)(Math.Sin(w * t) + 0.35 * Math.Sin(w * 2 * t) * env + 0.16 * Math.Sin(w * 3 * t));
                    m.Add(i, s * v * env, pan, 0.35f);
                }
            }
        }

        /// <summary>Щипок (Карплус — Стронг); дробная задержка — чтобы высокие ноты не фальшивили.</summary>
        static void Pluck(Mix m, float beat, float f, float v, float pan, float send)
        {
            float period = Rate / f - 0.5f;
            int p = (int)period, start = At(beat) + (int)(m.R.NextDouble() * 0.008 * Rate), n = (int)(2.4f * Rate);
            float frac = period - p, lp = 0f, body = 0f;
            var line = new float[p + 1];
            for (int i = 0; i <= p; i++) { lp += ((float)m.R.NextDouble() * 2f - 1f - lp) * 0.5f; line[i] = lp; }
            float loss = MathF.Pow(0.001f, 1f / (f * 2.6f)), last = 0f;
            for (int i = 0, k = 0; i < n; i++)
            {
                int j = (k + 1) % (p + 1);
                float y = line[k] * frac + line[j] * (1f - frac);
                line[k] = (y + last) * 0.5f * loss; last = y;
                k = j;
                body += (y - body) * 0.25f;
                m.Add(start + i, (y * 0.6f + body * 0.7f) * v * MathF.Min(1f, i / 40f) * MathF.Min(1f, (n - i) / 6000f), pan, send);
            }
        }

        static void Ney(Mix m, float beat, float f, float len, float v)
        {
            int start = At(beat), n = At(len) + Rate / 5; float ph = 0f, air = 0f, air2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, vib = MathF.Min(1f, t * 1.6f) * 0.007f * MathF.Sin(t * Tau * 5.1f), slide = -0.025f * MathF.Exp(-t * 16f);
                ph += f * (1f + vib + slide) / Rate; if (ph > 1f) ph -= 1f;
                float env = MathF.Min(1f, i / (0.09f * Rate)) * MathF.Min(1f, (n - i) / (0.24f * Rate));
                float w = (float)m.R.NextDouble() * 2f - 1f; air += (w - air) * 0.3f; air2 += (air - air2) * 0.06f;
                float s = MathF.Sin(ph * Tau) + 0.28f * MathF.Sin(ph * Tau * 2f) + 0.1f * MathF.Sin(ph * Tau * 3f) + (air - air2) * 0.3f;
                m.Add(start + i, s * v * env * env, 0.28f, 0.95f);
            }
        }

        static void Dum(Mix m, float beat, float v)
        {
            int start = At(beat), n = (int)(0.6f * Rate); float ph = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate; ph += (68f + 52f * MathF.Exp(-t * 34f)) / Rate;
                m.Add(start + i, MathF.Sin(ph * Tau) * MathF.Exp(-t * 8f) * MathF.Min(1f, i / 60f) * v, 0.05f, 0.4f);
            }
        }

        static void Tak(Mix m, float beat, float v)
        {
            int start = At(beat), n = (int)(0.22f * Rate); float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, w = (float)m.R.NextDouble() * 2f - 1f; lp += (w - lp) * 0.35f;
                m.Add(start + i, ((lp + MathF.Sin(t * Tau * 390f) * 0.5f) * MathF.Exp(-t * 55f) + (w - lp) * 0.22f * MathF.Exp(-t * 22f)) * v, 0.18f, 0.7f);
            }
        }

        /// <summary>Эхо большого зала: гребёнки и всечастотные фильтры. Петля проходится дважды — хвост конца звучит в начале.</summary>
        static void Hall(Mix m)
        {
            int[] combs = { 1687, 1871, 2053, 2251, 2389, 2557 }, alls = { 556, 341 };
            for (int ch = 0; ch < 2; ch++)
            {
                var cb = new float[combs.Length][]; var ci = new int[combs.Length]; var cl = new float[combs.Length];
                for (int c = 0; c < combs.Length; c++) cb[c] = new float[combs[c] + ch * 37];
                var ab = new[] { new float[alls[0] + ch * 23], new float[alls[1] + ch * 23] }; var ai = new int[2];
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < N; i++)
                    {
                        float x = m.Send[i * 2 + ch], y = 0f;
                        for (int c = 0; c < cb.Length; c++)
                        {
                            var b = cb[c]; int k = ci[c]; float o = b[k];
                            cl[c] += (o - cl[c]) * 0.62f;
                            b[k] = x + cl[c] * 0.885f + 1e-20f;
                            ci[c] = k + 1 == b.Length ? 0 : k + 1;
                            y += o;
                        }
                        y *= 0.16f;
                        for (int a = 0; a < 2; a++)
                        {
                            var b = ab[a]; int k = ai[a]; float o = b[k], z = y + o * 0.5f;
                            b[k] = z; y = o - z * 0.5f; ai[a] = k + 1 == b.Length ? 0 : k + 1;
                        }
                        if (pass == 1) m.Dry[i * 2 + ch] += y;
                    }
            }
        }
    }
}
