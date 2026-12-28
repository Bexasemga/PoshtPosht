using System;
using System.Collections.Generic;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Голоса и шумы базара — кодом, без файлов (2026-12-24). Выкрик продавца собирается как в речевом синтезаторе: голосовые связки (импульсы
    /// с дрожанием), четыре форманты, переезжающие от звука к звуку, шум для «ш», «с», «к», «т». Запись звуков: буквы — фонемы, «:» — тянуть,
    /// «^» и «_» — выше и ниже, пробел — пауза. Считается числами без Unity — можно в фоновом потоке.
    /// </summary>
    public static class BazaarVoices
    {
        public const int Rate = 22050;

        readonly struct Ph
        {
            public readonly float F1, F2, F3, Voice, Noise, NoiseF, Len;
            public Ph(float f1, float f2, float f3, float voice, float noise, float nf, float len) { F1 = f1; F2 = f2; F3 = f3; Voice = voice; Noise = noise; NoiseF = nf; Len = len; }
        }

        // узбекские гласные: «о» открытая (O), «ў» (o), «э» (e)
        static readonly Dictionary<char, Ph> Sounds = new()
        {
            ['a'] = new(760, 1280, 2550, 1f, 0.02f, 2500, 0.13f), ['O'] = new(600, 960, 2500, 1f, 0.02f, 2500, 0.14f), ['o'] = new(440, 820, 2400, 1f, 0.02f, 2500, 0.12f),
            ['e'] = new(500, 1880, 2560, 1f, 0.02f, 2500, 0.12f), ['i'] = new(330, 2250, 2950, 0.9f, 0.02f, 3000, 0.09f), ['u'] = new(350, 860, 2300, 0.9f, 0.02f, 2500, 0.10f),
            ['m'] = new(270, 1000, 2200, 0.40f, 0f, 0, 0.075f), ['n'] = new(280, 1500, 2500, 0.42f, 0f, 0, 0.07f), ['N'] = new(290, 1900, 2500, 0.40f, 0f, 0, 0.08f),
            ['l'] = new(370, 1300, 2650, 0.55f, 0f, 0, 0.06f), ['r'] = new(440, 1350, 1750, 0.50f, 0.03f, 2000, 0.045f), ['y'] = new(300, 2200, 2900, 0.65f, 0f, 0, 0.055f), ['v'] = new(330, 850, 2200, 0.40f, 0.05f, 2500, 0.055f),
            ['z'] = new(300, 1700, 2600, 0.28f, 0.22f, 5200, 0.075f), ['j'] = new(300, 1900, 2500, 0.28f, 0.22f, 3000, 0.075f), ['b'] = new(250, 900, 2300, 0.20f, 0f, 0, 0.055f), ['d'] = new(260, 1700, 2600, 0.20f, 0.02f, 3500, 0.05f),
            ['g'] = new(260, 1500, 2300, 0.20f, 0.03f, 2000, 0.055f), ['s'] = new(400, 1700, 2600, 0f, 0.42f, 5600, 0.10f), ['S'] = new(400, 1800, 2500, 0f, 0.55f, 3000, 0.11f), ['x'] = new(600, 1300, 2500, 0f, 0.35f, 1500, 0.08f),
            ['h'] = new(600, 1300, 2500, 0.05f, 0.18f, 1800, 0.06f), ['k'] = new(400, 1700, 2500, 0f, 0f, 1900, 0.075f), ['q'] = new(450, 1100, 2400, 0f, 0f, 1300, 0.08f), ['t'] = new(400, 1700, 2600, 0f, 0f, 4200, 0.07f),
            ['p'] = new(400, 900, 2300, 0f, 0f, 900, 0.07f), ['C'] = new(400, 1800, 2500, 0f, 0.45f, 3200, 0.10f),
        };

        /// <summary>Выкрик: f0 — высота голоса, Гц; tract — длина голосового тракта (женский ≈ 1.16, детский ≈ 1.3), rough — хрипотца 0..1.</summary>
        public static float[] Call(string text, float f0, float tract, float rough, int seed)
        {
            var rng = new System.Random(seed);
            var seq = new List<(Ph p, char c, float len, float pitch)>();
            float lift = 0f;
            foreach (char c in text)
            {
                if (c == '^') { lift += 0.13f; continue; }
                if (c == '_') { lift -= 0.13f; continue; }
                if (c == ':' && seq.Count > 0) { var q = seq[^1]; seq[^1] = (q.p, q.c, q.len + 0.17f, q.pitch); continue; }
                if (c == ' ') { seq.Add((new Ph(500, 1400, 2500, 0, 0, 0, 0), ' ', 0.13f, lift)); continue; }
                if (Sounds.TryGetValue(c, out var p)) seq.Add((p, c, p.Len, lift));
            }
            float total = 0.25f; foreach (var q in seq) total += q.len;
            int n = (int)(total * Rate);
            var d = new float[n];
            float a1 = 500, a2 = 1400, a3 = 2500, av = 0, an = 0, af = 2500, ph = 0f, f = f0, wob = 0f;
            var r = new float[8];                                                  // по два состояния на резонатор
            float n1 = 0, n2 = 0, low = 0, was = 0;
            int k = 0; float left = seq.Count > 0 ? seq[0].len : 0f, inside = 0f;
            for (int i = 0; i < n; i++)
            {
                const float dt = 1f / Rate;
                while (k < seq.Count && left <= 0f) { k++; inside = 0f; if (k < seq.Count) left += seq[k].len; }
                left -= dt; inside += dt;
                float tv = 0, tn = 0, tf = af, t1 = a1, t2 = a2, t3 = a3, tp = 0f;
                if (k < seq.Count)
                {
                    var q = seq[k]; tp = q.pitch;
                    if (q.c != ' ') { t1 = q.p.F1; t2 = q.p.F2; t3 = q.p.F3; tv = q.p.Voice; tn = q.p.Noise; if (q.p.NoiseF > 0) tf = q.p.NoiseF; }
                    // взрывные: тишина, потом щелчок шума
                    if (q.c is 'k' or 'q' or 't' or 'p') { tn = left < 0.022f ? 0.75f : 0f; an = tn; af = tf; }
                    else if (q.c == 'C' && inside < 0.035f) tn = 0f;
                    else if (q.c == 'r') tv *= 0.55f + 0.45f * Mathf.Sin(inside * 6.2832f * 26f);
                }
                float s = 1f - Mathf.Exp(-dt / 0.016f), sv = 1f - Mathf.Exp(-dt / 0.009f);
                a1 += (t1 * tract - a1) * s; a2 += (t2 * tract - a2) * s; a3 += (t3 * tract - a3) * s; av += (tv - av) * sv; an += (tn - an) * sv; af += (tf - af) * s;
                // высота: общий спад фразы, подъёмы из записи, вибрато на тянущихся, дрожание
                wob += ((float)rng.NextDouble() * 2f - 1f - wob) * 0.004f;
                float vib = inside > 0.16f ? 0.018f * Mathf.Sin(6.2832f * 5.4f * inside) : 0f;
                float goal = f0 * (1f + tp + vib + wob * (0.5f + rough) - 0.10f * i / n);
                f += (goal - f) * (1f - Mathf.Exp(-dt / 0.045f));
                ph += f * dt; if (ph >= 1f) ph -= 1f;
                // импульс связок: плавный подъём, резкое смыкание
                float g = ph < 0.42f ? 0.5f - 0.5f * Mathf.Cos(Mathf.PI * ph / 0.42f) : ph < 0.58f ? Mathf.Cos(Mathf.PI * 0.5f * (ph - 0.42f) / 0.16f) : 0f;
                float white = (float)rng.NextDouble() * 2f - 1f;
                float src = (g - low) * av; low = g;                              // производная: ярче, как у кричащего
                src = src * 9f + white * g * av * (0.05f + 0.22f * rough);
                float x = src;
                x = Res(x, a1, 75f + 40f * rough, r, 0); x = Res(x, a2, 95f, r, 2); x = Res(x, a3, 140f, r, 4); x = Res(x, 3500f * tract, 210f, r, 6);
                float hiss = 0f;
                if (an > 0.001f) { float bw = af * 0.42f; hiss = Band(white * an, af, bw, ref n1, ref n2); }
                float bright = x - 0.86f * was; was = x;                        // крик ярче речи: верхние форманты слышны издалека
                d[i] = (x * 0.22f + bright) * 1.6f + hiss * 0.9f;

            }
            // эхо рядов: два коротких отражения
            for (int i = n - 1; i >= 0; i--) d[i] += (i > 1650 ? d[i - 1650] * 0.16f : 0f) + (i > 3400 ? d[i - 3400] * 0.09f : 0f);
            Normalize(d, 0.8f);
            return d;
        }

        static float Res(float x, float fr, float bw, float[] z, int o)
        {
            float rr = Mathf.Exp(-Mathf.PI * bw / Rate), b = 2f * rr * Mathf.Cos(6.2832f * Mathf.Min(fr, 9800f) / Rate), c = -rr * rr, a = 1f - b - c;
            float y = a * x + b * z[o] + c * z[o + 1]; z[o + 1] = z[o]; z[o] = y;
            return y;
        }

        static float Band(float x, float fr, float bw, ref float z1, ref float z2)
        {
            float rr = Mathf.Exp(-Mathf.PI * bw / Rate), b = 2f * rr * Mathf.Cos(6.2832f * fr / Rate);
            float y = x * (1f - rr) * 2.2f + b * z1 - rr * rr * z2; z2 = z1; z1 = y;
            return y;
        }

        public static void Normalize(float[] d, float to)
        {
            float peak = 1e-4f; foreach (var v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
            for (int i = 0; i < d.Length; i++) d[i] *= to / peak;
            int fade = Mathf.Min(d.Length / 4, Rate / 60);
            for (int i = 0; i < fade; i++) { d[i] *= i / (float)fade; d[d.Length - 1 - i] *= i / (float)fade; }
        }

        // ------------------------------------------------------------------ шумы мест

        static float[] Fill(float len, int seed, Func<float, float, float> f, float to = 0.8f)
        {
            int n = (int)(len * Rate); var d = new float[n]; var r = new System.Random(seed);
            for (int i = 0; i < n; i++) d[i] = f(i / (float)Rate, (float)r.NextDouble() * 2f - 1f);
            Normalize(d, to); return d;
        }

        /// <summary>Петля без шва: хвост вплавлен в начало.</summary>
        static float[] Loop(float[] d, float cross = 0.25f)
        {
            int f = (int)(cross * Rate), n = d.Length - f; var o = new float[n];
            Array.Copy(d, o, n);
            for (int i = 0; i < f; i++) { float k = i / (float)f; o[i] = d[i] * Mathf.Sqrt(k) + d[n + i] * Mathf.Sqrt(1f - k); }
            return o;
        }

        /// <summary>Нож по доске: стук дерева и звон лезвия.</summary>
        public static float[] Knife() => Fill(0.14f, 3, (t, w) => Mathf.Sin(6.2832f * (240f + 160f * Mathf.Exp(-t * 90f)) * t) * Mathf.Exp(-t * 48f)
            + w * 0.55f * Mathf.Exp(-t * 170f) + Mathf.Sin(6.2832f * 4100f * t) * 0.10f * Mathf.Exp(-t * 55f));

        /// <summary>Топор мясника по колоде.</summary>
        public static float[] Cleaver() => Fill(0.3f, 4, (t, w) => Mathf.Sin(6.2832f * (110f + 120f * Mathf.Exp(-t * 60f)) * t) * Mathf.Exp(-t * 20f) + w * 0.5f * Mathf.Exp(-t * 90f)
            + Mathf.Sin(6.2832f * 2700f * t) * 0.12f * Mathf.Exp(-t * 28f));

        /// <summary>Шипение жира на углях: ровный верхний шум и частый треск.</summary>
        public static float[] Sizzle()
        {
            float l1 = 0, l2 = 0, pop = 0, popF = 0, env = 0.5f; var r = new System.Random(8);
            return Loop(Fill(3.4f, 5, (t, w) =>
            {
                l1 += (w - l1) * 0.55f; l2 += (l1 - l2) * 0.35f; float high = w - l1 + (l1 - l2) * 0.4f;
                env += ((float)r.NextDouble() - env) * 0.0012f;
                if (r.NextDouble() < 26.0 / Rate) { pop = 0.5f + (float)r.NextDouble(); popF = 1800f + 3600f * (float)r.NextDouble(); }
                pop *= 0.990f;
                return high * (0.16f + 0.5f * env) + pop * w * 0.8f + pop * 0.35f * Mathf.Sin(6.2832f * popF * t);
            }, 0.6f));
        }

        /// <summary>Гул огня в тандыре: низкий шум с дыханием, редкий треск дров.</summary>
        public static float[] Fire()
        {
            float a = 0, b = 0, pop = 0, breath = 0; var r = new System.Random(18);
            return Loop(Fill(4.2f, 6, (t, w) =>
            {
                a += (w - a) * 0.14f; b += (a - b) * 0.10f; breath += ((float)r.NextDouble() * 2f - 1f - breath) * 0.0006f;
                if (r.NextDouble() < 7.0 / Rate) pop = 0.4f + (float)r.NextDouble() * 0.6f;
                pop *= 0.985f;
                return b * (2.2f + 26f * breath) + pop * w * 0.5f;
            }, 0.6f), 0.4f);
        }

        /// <summary>Воркование: «гу-ру-у-у» — низкий чистый тон с дрожью горла.</summary>
        public static float[] Coo(int v)
        {
            float ph = 0f; float f0 = 300f + 45f * v;
            return Fill(1.25f, 30 + v, (t, w) =>
            {
                float Bump(float a, float b) => t < a || t > b ? 0f : Mathf.Sin(Mathf.PI * (t - a) / (b - a));
                float e = 0.55f * Bump(0.02f, 0.2f) + Bump(0.24f, 0.78f) + 0.6f * Bump(0.84f, 1.2f);
                float f = f0 * (1f + 0.32f * Bump(0.24f, 0.7f) + 0.05f * Bump(0.84f, 1.2f));
                ph += f / Rate;
                float roll = 0.62f + 0.38f * Mathf.Sin(6.2832f * 27f * t);
                return e * roll * (Mathf.Sin(6.2832f * ph) + 0.16f * Mathf.Sin(12.566f * ph) + 0.05f * Mathf.Sin(18.85f * ph) + w * 0.02f);
            }, 0.7f);
        }

        /// <summary>Крылья взлетающей стаи.</summary>
        public static float[] Wings()
        {
            float l = 0, l2 = 0;
            return Fill(1.5f, 9, (t, w) => { l += (w - l) * 0.32f; l2 += (l - l2) * 0.08f; float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(6.2832f * (9.5f * t - 0.9f * t * t))), 3f); return (l - l2) * beat * Mathf.Exp(-t * 1.4f); }, 0.7f);
        }

        /// <summary>Воробьи: короткие «чив» вразнобой.</summary>
        public static float[] Sparrows()
        {
            var r = new System.Random(12); var ch = new List<(float t, float f, float g, float len)>();
            for (int i = 0; i < 26; i++) ch.Add(((float)r.NextDouble() * 5f, 3100f + 1700f * (float)r.NextDouble(), 0.25f + 0.75f * (float)r.NextDouble(), 0.05f + 0.06f * (float)r.NextDouble()));
            return Loop(Fill(5.4f, 7, (t, w) =>
            {
                float s = 0f;
                foreach (var c in ch) { float u = (t - c.t) / c.len; if (u < 0f || u > 1f) continue; float f = c.f * (1f + 0.10f * Mathf.Sin(2.2f * u)); s += c.g * Mathf.Sin(Mathf.PI * u) * Mathf.Sin(6.2832f * f * (t - c.t) + 1.5f * Mathf.Sin(6.2832f * 70f * (t - c.t))); }
                return s;
            }, 0.6f));
        }

        /// <summary>Сверчки летнего вечера.</summary>
        public static float[] Crickets() => Loop(Fill(3.3f, 11, (t, w) =>
        {
            float One(float f, float rate, float off) { float u = Mathf.Repeat(t * rate + off, 1f); float tr = u < 0.45f ? Mathf.Abs(Mathf.Sin(6.2832f * 14f * u)) * Mathf.Sin(Mathf.PI * u / 0.45f) : 0f; return tr * Mathf.Sin(6.2832f * f * t); }
            return One(4300f, 1.33f, 0f) + 0.6f * One(4720f, 1.0f, 0.4f) + 0.4f * One(3950f, 1.67f, 0.7f);
        }, 0.5f), 0.3f);

        /// <summary>Вода: струи из сотен пузырьков разной высоты.</summary>
        public static float[] Water()
        {
            var r = new System.Random(13); const float len = 4.4f; int n = (int)(len * Rate); var d = new float[n];
            for (int b = 0; b < 1500; b++)
            {
                int at = r.Next(n - 1400); float f = 380f + 2600f * Mathf.Pow((float)r.NextDouble(), 1.7f), g = 0.1f + (float)r.NextDouble() * 0.5f, up = 1f + 0.5f * (float)r.NextDouble(); int m = 300 + r.Next(1000);
                for (int i = 0; i < m; i++) { float t = i / (float)Rate, u = i / (float)m; d[at + i] += g * Mathf.Sin(6.2832f * f * t * (1f + (up - 1f) * u)) * Mathf.Sin(Mathf.PI * u) * (1f - u); }
            }
            float l = 0; for (int i = 0; i < n; i++) { l += ((float)r.NextDouble() * 2f - 1f - l) * 0.4f; d[i] += l * 0.55f; }
            Normalize(d, 0.6f); return Loop(d, 0.4f);
        }

        /// <summary>Шумовка по казану: скребок железа и звон.</summary>
        public static float[] Ladle() { float a = 0, b = 0; return Fill(0.55f, 14, (t, w) =>
        {
            float scrape = Band(w, 2600f + 900f * Mathf.Sin(t * 9f), 500f, ref a, ref b) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.4f)) * 0.8f;
            float u = t - 0.38f; float hit = u > 0 ? Mathf.Exp(-u * 24f) * (Mathf.Sin(6.2832f * 1180f * u) + 0.6f * Mathf.Sin(6.2832f * 2730f * u) + 0.4f * Mathf.Sin(6.2832f * 3890f * u)) : 0f;
            return scrape + hit * 0.7f;
        }, 0.7f); }

        /// <summary>Чай льётся в пиалу: звук поднимается, пока она наполняется.</summary>
        public static float[] Tea() { float a = 0, b = 0; return Fill(1.5f, 15, (t, w) => Band(w, 700f + 650f * t, 260f, ref a, ref b) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 1.5f)) * (0.7f + 0.3f * Mathf.Sin(t * 120f + 3f * Mathf.Sin(t * 31f))), 0.6f); }

        /// <summary>Метла по камню.</summary>
        public static float[] Broom() { float a = 0, b = 0; return Fill(0.62f, 16, (t, w) => Band(w, 3300f - 1700f * t, 2300f, ref a, ref b) * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.6f))), 1.6f) * (0.75f + 0.25f * Mathf.Sin(t * 340f)), 0.6f); }

        /// <summary>Ящик поставили на прилавок.</summary>
        /// <summary>Снег под ногой: россыпь мелких щелчков, сжатие и отпускание. wet — каша оттепели, глуше и с чавканьем.</summary>
        public static float[] Crunch(int v, bool wet)
        {
            float a = 0, b = 0, c = 0, d = 0; var r = new System.Random(70 + v); float grain = 0f;
            return Fill(0.34f, 60 + v, (t, w) =>
            {
                if (r.NextDouble() < (wet ? 0.004 : 0.016)) grain = (float)r.NextDouble();
                grain *= wet ? 0.97f : 0.9f;
                float press = Mathf.Exp(-Mathf.Pow((t - 0.07f) / 0.05f, 2f)) + 0.6f * Mathf.Exp(-Mathf.Pow((t - 0.21f) / 0.045f, 2f));
                return (Band(w * grain, wet ? 700f : 2600f, wet ? 500f : 2200f, ref a, ref b) * 2f + Band(w, wet ? 320f : 900f, 500f, ref c, ref d) * 0.5f) * press;
            });
        }
        /// <summary>Сухие листья под ногой.</summary>
        public static float[] Rustle(int v)
        {
            float a = 0, b = 0, g = 0; var r = new System.Random(80 + v);
            return Fill(0.42f, 66 + v, (t, w) => { if (r.NextDouble() < 0.01) g = 0.3f + 0.7f * (float)r.NextDouble(); g *= 0.985f; return Band(w * g, 4200f, 3400f, ref a, ref b) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.42f)); });
        }
        /// <summary>Капля в лужу: пузырёк с быстро растущим тоном.</summary>
        public static float[] Drip() => Fill(0.16f, 72, (t, w) => Mathf.Sin(6.2832f * (900f * t + 5200f * t * t)) * Mathf.Exp(-t * 32f) + w * 0.12f * Mathf.Exp(-t * 200f));
        /// <summary>Шлепок по луже: удар воды, шипение брызг и несколько пузырьков.</summary>
        public static float[] Splash(int v)
        {
            float a = 0, b = 0, c = 0, d = 0; var r = new System.Random(90 + v); float ph = 0f, f = 0f, amp = 0f;
            return Fill(0.45f, 74 + v, (t, w) =>
            {
                if (t > 0.05f && r.NextDouble() < 0.0006) { f = 700f + 900f * (float)r.NextDouble(); amp = 0.5f; }
                f *= 1.00012f; amp *= 0.9985f; ph += 6.2832f * f / Rate;
                return Band(w, 480f, 420f, ref a, ref b) * Mathf.Exp(-t * 26f) * 2f + Band(w, 3100f, 2600f, ref c, ref d) * Mathf.Min(1f, t * 60f) * Mathf.Exp(-t * 11f) + Mathf.Sin(ph) * amp * 0.25f;
            });
        }
        /// <summary>Цикады в полдень: сухой треск волнами.</summary>
        public static float[] Cicadas()
        {
            float a = 0, b = 0;
            return Loop(Fill(4.1f, 74, (t, w) => Band(w, 5200f, 900f, ref a, ref b) * Mathf.Pow(Mathf.Abs(Mathf.Sin(6.2832f * 43f * t)), 3f) * (0.35f + 0.65f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(6.2832f * 0.55f * t), 2f))));
        }
        public static float[] Boom() { float l = 0; return Fill(1.6f, 78, (t, w) => { l += (w - l) * 0.05f; return l * 3f * Mathf.Exp(-t * 4.5f) + Mathf.Sin(6.2832f * (52f + 60f * Mathf.Exp(-t * 14f)) * t) * Mathf.Exp(-t * 6f) + w * 0.12f * Mathf.Exp(-Mathf.Abs(t - 0.6f) * 6f) * (w > 0.6f ? 1f : 0f); }); }

        public static float[] Crate() => Fill(0.26f, 17, (t, w) => Mathf.Sin(6.2832f * (150f + 90f * Mathf.Exp(-t * 50f)) * t) * Mathf.Exp(-t * 26f) + w * 0.4f * Mathf.Exp(-t * 60f)
            + (t > 0.07f ? 0.5f * Mathf.Sin(6.2832f * 210f * t) * Mathf.Exp(-(t - 0.07f) * 45f) : 0f));

        /// <summary>Полог хлопнул, расправляясь.</summary>
        public static float[] Tarp() { float l = 0, l2 = 0; return Fill(0.6f, 19, (t, w) => { l += (w - l) * 0.22f; l2 += (l - l2) * 0.02f; return (l - l2) * (Mathf.Exp(-t * 9f) + 0.7f * Mathf.Exp(-Mathf.Pow((t - 0.28f) * 16f, 2f))); }, 0.7f); }
    }
}
