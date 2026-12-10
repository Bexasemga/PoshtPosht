using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Звуки салона, синтезированные кодом (ничего не скачано): «тик-так» поворотника, щелчок кнопки,
    /// шум эфира и три выдуманные радиостанции — дойра с дутаром, бормотание новостей, най в чайхане.
    /// Станции синтезируются при первом включении (≈10 с петли, 22 кГц моно).
    /// </summary>
    public static class CarSounds
    {
        const int Rate = 22050;
        static AudioClip _tick, _tock, _click, _static;
        static readonly AudioClip[] _stations = new AudioClip[3];

        public sealed class Station
        {
            public string Name, Freq;
            public Station(string freq, string name) { Freq = freq; Name = name; }
        }

        /// <summary>Выдуманные станции: частота и название на экране магнитолы.</summary>
        public static readonly Station[] Stations =
        {
            new("101.4", "ДОЙРА FM"),
            new("104.2", "БОЗОР ХАБАР"),
            new("98.6", "ЧОЙХОНА"),
        };

        public static AudioClip Tick => _tick ? _tick : _tick = MakeClick("tick", 2600f, 0.9f);
        public static AudioClip Tock => _tock ? _tock : _tock = MakeClick("tock", 1900f, 0.8f);
        public static AudioClip Button => _click ? _click : _click = MakeClick("button", 3400f, 0.5f);
        public static AudioClip Static => _static ? _static : _static = MakeStatic();

        public static AudioClip StationClip(int i)
        {
            i = ((i % 3) + 3) % 3;
            if (_stations[i]) return _stations[i];
            _stations[i] = i switch { 0 => MakeDoiraFm(), 1 => MakeNews(), _ => MakeChoyxona() };
            return _stations[i];
        }

        // ------------------------------------------------------------ общее

        static System.Random _rng = new(11);
        static float Noise() => (float)_rng.NextDouble() * 2f - 1f;

        static AudioClip Clip(string name, float[] d, bool loop)
        {
            if (loop) // края петли сведены (20 мс), без щелчка на стыке
            {
                int f = Mathf.Min(d.Length / 4, (int)(0.02f * Rate));
                for (int i = 0; i < f; i++)
                {
                    float k = i / (float)f;
                    d[i] = d[i] * k + d[d.Length - f + i] * (1f - k);
                }
                System.Array.Resize(ref d, d.Length - f);
            }
            float peak = 1e-4f;
            foreach (var x in d) peak = Mathf.Max(peak, Mathf.Abs(x));
            float g = 0.85f / peak;
            for (int i = 0; i < d.Length; i++) d[i] *= g;
            var c = AudioClip.Create(name, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        static AudioClip MakeClick(string name, float f, float gain)
        {
            int n = (int)(0.035f * Rate);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                d[i] = (Mathf.Sin(2f * Mathf.PI * f * t) * 0.6f + Noise() * 0.4f) * Mathf.Exp(-t * 160f) * gain;
            }
            return Clip(name, d, false);
        }

        /// <summary>Эфир между станциями: шум с полосой и потрескиванием.</summary>
        static AudioClip MakeStatic()
        {
            int n = (int)(1.5f * Rate);
            var d = new float[n];
            float lp = 0f, hp = 0f;
            for (int i = 0; i < n; i++)
            {
                float x = Noise();
                lp += (x - lp) * 0.45f;
                hp = lp - hp * 0.2f;
                float crackle = _rng.NextDouble() < 0.0015 ? Noise() * 3f : 0f;
                d[i] = hp * 0.5f + crackle + Mathf.Sin(i * 0.31f) * 0.03f;
            }
            return Clip("static", d, true);
        }

        /// <summary>Щипок струны (Карплус — Стронг): похоже на дутар.</summary>
        static void Pluck(float[] d, int start, float freq, float dur, float amp)
        {
            int period = Mathf.Max(2, Mathf.RoundToInt(Rate / freq));
            var buf = new float[period];
            for (int i = 0; i < period; i++) buf[i] = Noise();
            int n = Mathf.Min(d.Length - start, (int)(dur * Rate));
            int idx = 0;
            for (int i = 0; i < n; i++)
            {
                int nx = (idx + 1) % period;
                float v = buf[idx];
                buf[idx] = 0.5f * (buf[idx] + buf[nx]) * 0.996f;
                idx = nx;
                float env = Mathf.Min(1f, i / 30f);
                d[start + i] += v * amp * env;
            }
        }

        /// <summary>Дойра: «дум» (низ с падением высоты), «так» (звонкий край), бубенцы.</summary>
        static void Doira(float[] d, int start, char kind, float amp)
        {
            int n = Mathf.Min(d.Length - start, (int)(0.35f * Rate));
            float ph = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float v;
                if (kind == 'D')
                {
                    ph += 2f * Mathf.PI * (75f + 70f * Mathf.Exp(-t * 30f)) / Rate;
                    v = Mathf.Sin(ph) * Mathf.Exp(-t * 9f) + Noise() * 0.15f * Mathf.Exp(-t * 60f);
                }
                else if (kind == 'T')
                {
                    lp += (Noise() - lp) * 0.7f;
                    v = (lp * 0.8f + Mathf.Sin(2f * Mathf.PI * 690f * t) * 0.4f) * Mathf.Exp(-t * 45f);
                }
                else // бубенцы
                    v = Noise() * Mathf.Exp(-t * 25f) * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 5200f * t));
                d[start + i] += v * amp;
            }
        }

        // ------------------------------------------------------------ станции

        // лад: ре с увеличенной секундой (ми-бемоль — фа-диез), как в узбекских напевах
        static readonly float[] DScale = { 293.7f, 311.1f, 370f, 392f, 440f, 466.2f, 523.3f, 587.3f };

        static AudioClip MakeDoiraFm()
        {
            const float bpm = 132f;
            float beat = 60f / bpm / 2f; // восьмые
            int bars = 6, steps = 6 * bars; // размер 6/8
            int n = (int)(steps * beat * Rate);
            var d = new float[n];
            string usul = "D.TjT.";
            var rnd = new System.Random(3);
            int note = 4;
            for (int s = 0; s < steps; s++)
            {
                int at = (int)(s * beat * Rate);
                char k = usul[s % 6];
                if (k == 'D') Doira(d, at, 'D', 0.9f);
                else if (k == 'T') Doira(d, at, 'T', 0.55f);
                else if (k == 'j') Doira(d, at, 'j', 0.25f);
                // мелодия дутара: шаги по ладу, иногда пауза
                if (rnd.NextDouble() < 0.78)
                {
                    note = Mathf.Clamp(note + rnd.Next(-2, 3), 0, DScale.Length - 1);
                    Pluck(d, at, DScale[note], beat * 2.2f, 0.42f);
                    if (s % 6 == 0) Pluck(d, at, DScale[0] / 2f, beat * 5f, 0.3f); // бурдон ре
                }
            }
            return Clip("radio_doira", d, true);
        }

        /// <summary>Новости: «слоги» — импульсы голоса через две форманты, согласные — шумом; заставка — три ноты.</summary>
        static AudioClip MakeNews()
        {
            int n = (int)(10f * Rate);
            var d = new float[n];
            // заставка
            for (int k = 0; k < 3; k++)
            {
                int at = (int)(k * 0.16f * Rate);
                for (int i = 0; i < 0.3f * Rate && at + i < n; i++)
                {
                    float t = i / (float)Rate;
                    d[at + i] += Mathf.Sin(2f * Mathf.PI * new[] { 784f, 659f, 988f }[k] * t) * Mathf.Exp(-t * 7f) * 0.5f;
                }
            }
            float[][] vowels = { new[] { 700f, 1200f }, new[] { 500f, 900f }, new[] { 300f, 2200f }, new[] { 350f, 800f }, new[] { 450f, 1900f } };
            var rnd = new System.Random(5);
            int pos = (int)(0.7f * Rate);
            float f0 = 125f, ph = 0f;
            float y1a = 0, y2a = 0, y1b = 0, y2b = 0;
            while (pos < n - Rate / 2)
            {
                int words = rnd.Next(4, 9);
                for (int w = 0; w < words && pos < n - Rate / 2; w++)
                {
                    int syl = rnd.Next(1, 4);
                    for (int sy = 0; sy < syl; sy++)
                    {
                        var v = vowels[rnd.Next(vowels.Length)];
                        int len = (int)((0.09f + rnd.NextDouble() * 0.1f) * Rate);
                        float pitch = f0 * (1f + (float)(rnd.NextDouble() - 0.5) * 0.25f);
                        // резонаторы-форманты
                        float ra = 0.97f, rb = 0.95f;
                        float ca = 2f * ra * Mathf.Cos(2f * Mathf.PI * v[0] / Rate), cb = 2f * rb * Mathf.Cos(2f * Mathf.PI * v[1] / Rate);
                        for (int i = 0; i < len && pos + i < n; i++)
                        {
                            float t = i / (float)len;
                            float env = Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.2f));
                            ph += pitch * (1f - 0.15f * t) / Rate;
                            float src = ph % 1f < 0.08f ? 1f : 0f; // голосовая щель
                            if (i < len / 5 && sy == 0) src += Noise() * 0.3f; // согласная
                            float ya = src + ca * y1a - ra * ra * y2a; y2a = y1a; y1a = ya;
                            float yb = src + cb * y1b - rb * rb * y2b; y2b = y1b; y1b = yb;
                            d[pos + i] += (ya * 0.05f + yb * 0.035f) * env;
                        }
                        pos += len;
                    }
                    pos += (int)((0.04f + rnd.NextDouble() * 0.08f) * Rate);
                }
                pos += (int)((0.3f + rnd.NextDouble() * 0.3f) * Rate);
                f0 = 115f + (float)rnd.NextDouble() * 25f;
            }
            // «телефонная» полоса и тихий фон студии
            float hp = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                hp = 0.92f * (hp + d[i] - prev);
                prev = d[i];
                d[i] = hp + Noise() * 0.004f;
            }
            return Clip("radio_news", d, true);
        }

        /// <summary>Чайхана: протяжный най с вибрато, тихая дойра, бурдон.</summary>
        static AudioClip MakeChoyxona()
        {
            float beat = 60f / 84f;
            int n = (int)(beat * 16 * Rate);
            var d = new float[n];
            float[] scale = { 220f, 246.9f, 261.6f, 311.1f, 329.6f, 349.2f, 415.3f, 440f };
            var rnd = new System.Random(9);
            int note = 4;
            float t0 = 0f;
            while (t0 < beat * 16f - 0.2f)
            {
                float dur = beat * (rnd.NextDouble() < 0.5 ? 1f : rnd.NextDouble() < 0.5 ? 2f : 0.5f);
                note = Mathf.Clamp(note + rnd.Next(-2, 3), 0, scale.Length - 1);
                float f = scale[note] * 2f;
                int at = (int)(t0 * Rate), len = Mathf.Min(n - at, (int)(dur * Rate));
                float ph = 0f;
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)Rate;
                    float env = Mathf.Min(1f, t * 12f) * Mathf.Min(1f, (len - i) / (0.05f * Rate));
                    float vib = 1f + 0.012f * Mathf.Sin(2f * Mathf.PI * 5.2f * t) * Mathf.Min(1f, t * 3f);
                    ph += f * vib / Rate;
                    d[at + i] += (Mathf.Sin(2f * Mathf.PI * ph) + 0.25f * Mathf.Sin(4f * Mathf.PI * ph) + Noise() * 0.06f) * env * 0.35f;
                }
                t0 += dur;
            }
            for (int b = 0; b < 16; b++)
            {
                int at = (int)(b * beat * Rate);
                Doira(d, at, b % 4 == 0 ? 'D' : b % 2 == 1 ? 'T' : 'j', b % 4 == 0 ? 0.5f : 0.22f);
            }
            for (int i = 0; i < n; i++) d[i] += Mathf.Sin(2f * Mathf.PI * 110f * i / Rate) * 0.06f; // бурдон ля
            return Clip("radio_choyxona", d, true);
        }
    }
}
