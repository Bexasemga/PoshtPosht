using System;

namespace Posht.App
{
    /// <summary>
    /// Звук непогоды, числами и без файлов (2026-12-26): дождь под открытым небом, дробь по навесу, гул ливня по куполу, ветер и гром.
    /// Всё стерео (левый, правый через один) и без Unity — считается в фоновом потоке.
    /// </summary>
    public static class StormSynth
    {
        public const int Rate = 32000;
        const float Tau = 6.2831853f, Sound = 340f;

        static float N(Random r) => (float)r.NextDouble() * 2f - 1f;
        static float U(Random r, float a, float b) => a + (b - a) * (float)r.NextDouble();
        static float Pole(float hz) => 1f - MathF.Exp(-Tau * hz / Rate);

        /// <summary>Шум в полосе low…high, у петли шов заплавлен.</summary>
        static float[] Bed(int n, int seed, float low, float high)
        {
            int cross = Rate / 2; var raw = new float[(n + cross) * 2]; float a = Pole(high), b = Pole(low);
            for (int c = 0; c < 2; c++)
            {
                var r = new Random(seed + c * 101); float l = 0f, l2 = 0f, h = 0f;
                for (int i = 0; i < n + cross; i++) { l += (N(r) - l) * a; l2 += (l - l2) * a; h += (l2 - h) * b; raw[i * 2 + c] = l2 - h; }
            }
            var d = new float[n * 2];
            Array.Copy(raw, d, d.Length);
            for (int i = 0; i < cross; i++)
            {
                float k = i / (float)cross, x = MathF.Sqrt(k), y = MathF.Sqrt(1f - k);
                for (int c = 0; c < 2; c++) d[i * 2 + c] = raw[i * 2 + c] * x + raw[(n + i) * 2 + c] * y;
            }
            return Level(d, 0.2f);
        }

        /// <summary>Капля: затухающий тон, частота к концу уходит на rise. Хвост заворачивается в начало петли.</summary>
        static void Drop(float[] d, int at, float hz, float rise, float decay, float amp, float pan)
        {
            int n = d.Length / 2, len = Math.Min((int)(6f / decay * Rate), Rate);
            float l = amp * MathF.Sqrt(0.5f - 0.5f * pan), r = amp * MathF.Sqrt(0.5f + 0.5f * pan), ph = 0f, env = 1f, k = MathF.Exp(-decay / Rate);
            for (int i = 0; i < len; i++)
            {
                ph += Tau * hz * (1f + rise * i / len) / Rate; env *= k;
                float v = MathF.Sin(ph) * env * MathF.Min(1f, i / 12f); int j = (at + i) % n * 2;
                d[j] += v * l; d[j + 1] += v * r;
            }
        }

        static float[] Level(float[] d, float rms)
        {
            double s = 0; foreach (var v in d) s += v * v;
            float k = rms / MathF.Max(1e-6f, (float)Math.Sqrt(s / d.Length));
            for (int i = 0; i < d.Length; i++) d[i] *= k;
            return d;
        }

        /// <summary>Громкость самого громкого отрезка длиной sec.</summary>
        public static float Loudest(float[] d, float sec)
        {
            int w = (int)(sec * Rate) * 2; float best = 0f;
            for (int a = 0; a + w <= d.Length; a += w / 4) { double s = 0; for (int i = a; i < a + w; i++) s += d[i] * d[i]; best = MathF.Max(best, (float)Math.Sqrt(s / w)); }
            return best;
        }

        static float[] Finish(float[] d, float rms) { Level(d, rms); for (int i = 0; i < d.Length; i++) d[i] = MathF.Tanh(d[i] * 1.1f) * 0.9f; return d; }

        /// <summary>Ливень вокруг: ровный шелест, тысячи мелких шлепков по плитке и редкие «бульки» в лужах.</summary>
        public static float[] Rain()
        {
            int n = Rate * 9; var r = new Random(301); var d = Bed(n, 11, 450f, 6500f);
            for (int i = 0; i < d.Length; i++) d[i] *= 0.55f * (1f + 0.16f * MathF.Sin(Tau * 2f * i / d.Length) + 0.10f * MathF.Sin(Tau * 5f * i / d.Length + 1f));
            for (int i = 0; i < 9 * 420; i++) { float a = U(r, 0f, 1f); Drop(d, r.Next(n), U(r, 1500f, 6200f), 0f, U(r, 380f, 1300f), 0.05f + 0.55f * a * a * a * a, N(r)); }
            for (int i = 0; i < 9 * 26; i++) { float a = U(r, 0f, 1f); Drop(d, r.Next(n), U(r, 620f, 1900f), U(r, 0.2f, 0.9f), U(r, 45f, 110f), 0.05f + 0.30f * a * a, N(r)); }
            return Finish(d, 0.15f);
        }

        /// <summary>Дробь по навесу или крыше фургона: каждая капля бьёт в натянутую кожу барабана.</summary>
        public static float[] Roof()
        {
            int n = Rate * 7; var r = new Random(302); var d = Bed(n, 21, 160f, 1500f);
            for (int i = 0; i < d.Length; i++) d[i] *= 0.5f;
            for (int i = 0; i < 7 * 150; i++)
            {
                float a = U(r, 0f, 1f), g = 0.08f + 0.75f * a * a * a, pan = N(r) * 0.8f; int at = r.Next(n);
                Drop(d, at, U(r, 190f, 620f), -0.25f, U(r, 40f, 95f), g, pan); Drop(d, at, U(r, 1400f, 3000f), 0f, U(r, 400f, 900f), g * 0.35f, pan);
            }
            return Finish(d, 0.15f);
        }

        /// <summary>Ливень по куполу, каким его слышно в зале: далёкий низкий гул, капель не различить.</summary>
        public static float[] Dome()
        {
            int n = Rate * 8; var d = Bed(n, 31, 90f, 620f);
            for (int i = 0; i < d.Length; i++) d[i] *= 1f + 0.22f * MathF.Sin(Tau * i / d.Length) + 0.12f * MathF.Sin(Tau * 3f * i / d.Length + 2f);
            return Finish(d, 0.15f);
        }

        /// <summary>Порыв ветра: шум, у которого гуляет высота, слева и справа по-разному.</summary>
        public static float[] Wind()
        {
            int n = Rate * 11; var d = Bed(n, 41, 60f, 2400f); 
            for (int c = 0; c < 2; c++)
            {
                float z1 = 0f, z2 = 0f;
                for (int pass = 0; pass < 2; pass++)                      // первый проход разгоняет фильтр: у петли нет щелчка на шве
                    for (int i = pass == 0 ? n - Rate / 2 : 0; i < n; i++)
                    {
                        float t = Tau * i / n, hz = 380f + 170f * MathF.Sin(t * 2f + c) + 90f * MathF.Sin(t * 5f + c * 2f), rr = MathF.Exp(-MathF.PI * 190f / Rate);
                        float y = d[i * 2 + c] * (1f - rr) + 2f * rr * MathF.Cos(Tau * hz / Rate) * z1 - rr * rr * z2; z2 = z1; z1 = y;
                        if (pass == 1) d[i * 2 + c] = d[i * 2 + c] * 0.12f + y * (0.75f + 0.25f * MathF.Sin(t * 3f + c));
                    }
            }
            return Finish(d, 0.15f);
        }

        /// <summary>
        /// Гром от разряда в dist метрах. Канал молнии — ломаная от земли до туч и дальше внутри них; щёлкает она вся сразу, но до слушателя
        /// куски доходят по очереди: близкие — треском, дальние — раскатом. Высокие частоты съедает воздух: чем дальше, тем глуше.
        /// </summary>
        public static float[] Thunder(float dist, int seed)
        {
            var r = new Random(seed); int n = Rate * 10; var d = new float[n * 2]; int lead = Rate / 8;
            float near = MathF.Exp(-dist / 700f), first = MathF.Sqrt(dist * dist);
            void Walk(float x, float y, float z, float dx, float dy, float dz, float length, float gain)
            {
                float jx = 0f, jy = 0f, jz = 0f; const float step = 4f;
                for (float s = 0f; s < length; s += step)
                {
                    jx = jx * 0.86f + N(r) * 0.55f; jy = jy * 0.86f + N(r) * 0.4f; jz = jz * 0.86f + N(r) * 0.55f;
                    float vx = dx + jx, vy = dy + jy, vz = dz + jz, vl = MathF.Sqrt(vx * vx + vy * vy + vz * vz) + 1e-4f;
                    vx /= vl; vy /= vl; vz /= vl; x += vx * step; y += vy * step; z += vz * step;
                    float rng = MathF.Sqrt(x * x + y * y + z * z), along = (vx * x + vy * y + vz * z) / rng, side = 1f - along * along;
                    float amp = gain * U(r, 0.35f, 1f) * side * MathF.Pow(dist / rng, 1.15f), pan = Math.Clamp(z / rng * 1.3f, -0.9f, 0.9f);
                    int at = lead + (int)(MathF.Max(0f, rng - first) / Sound * Rate), w = (int)((0.0035f + rng * 0.0000045f) * Rate);
                    float l = amp * MathF.Sqrt(0.5f - 0.5f * pan), q = amp * MathF.Sqrt(0.5f + 0.5f * pan);
                    for (int i = 0; i < w && at + i < n; i++) { float v = 1f - 2f * i / w; d[(at + i) * 2] += v * l; d[(at + i) * 2 + 1] += v * q; }   // «N-волна»: сжатие и разрежение
                }
            }
            Walk(dist, 0f, 0f, 0f, 1f, 0f, 1000f, 1f);
            Walk(dist, 1000f, 0f, U(r, 0.2f, 0.9f), 0.12f, 1f, 1500f, 0.75f);
            Walk(dist, 950f, 0f, U(r, -0.8f, 0.3f), 0.15f, -1f, 1100f, 0.75f);
            if (dist < 700f)                                                    // перед ударом — сухой треск, будто рвут ткань
                for (int k = 0; k < 26; k++) { int at = (int)(lead * U(r, 0f, 1f)); float g = U(r, 0.4f, 1.6f) * near, p = N(r) * 0.4f; for (int i = 0; i < 90; i++) { float v = N(r) * g * MathF.Exp(-i / 22f); d[(at + i) * 2] += v * (1f - p); d[(at + i) * 2 + 1] += v * (1f + p); } }

            int[] taps = { 3607, 5021, 6751, 8929 };
            for (int c = 0; c < 2; c++)
            {
                float a1 = 0f, a2 = 0f, hp = 0f, sm = 0f; var line = new float[4][]; for (int k = 0; k < 4; k++) line[k] = new float[taps[k] + c * 211]; var lp = new float[4];
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, a = Pole(170f + 9500f * near * MathF.Exp(-t * 1.1f) + 420f * MathF.Exp(-t * 0.5f));
                    a1 += (d[i * 2 + c] - a1) * a; a2 += (a1 - a2) * a; float v = a2, wet = 0f;
                    for (int k = 0; k < 4; k++) { var b = line[k]; int j = i % b.Length; lp[k] += (b[j] - lp[k]) * 0.10f; wet += lp[k]; b[j] = v + lp[k] * 0.72f; }   // эхо от домов
                    v += wet * 0.16f; sm += (v - sm) * 0.0055f; hp = v - sm;
                    d[i * 2 + c] = hp;
                }
            }
            // Громкость — по самой громкой половине секунды, а не по пику: у близкого удара один щелчок съел бы весь запас, и грохот вышел бы тише дальнего.
            // Мягкая перегрузка сама убавляет громкость, поэтому усиление подбирается по готовому звуку
            float want = 0.27f + 0.12f * near, drive = want / MathF.Max(1e-6f, Loudest(d, 0.5f)); var probe = new float[d.Length];
            for (int k = 0; k < 8; k++)
            {
                for (int i = 0; i < d.Length; i++) probe[i] = MathF.Tanh(d[i] * drive) * 0.88f;
                drive *= Math.Clamp(want / MathF.Max(1e-6f, Loudest(probe, 0.5f)), 0.5f, 2f);
            }
            for (int i = 0; i < n; i++) { float fade = MathF.Min(1f, (n - i) / (Rate * 2.5f)); for (int c = 0; c < 2; c++) d[i * 2 + c] = MathF.Tanh(d[i * 2 + c] * drive) * 0.88f * fade * fade; }
            return d;
        }
    }
}
