using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Звуки езды, синтезированные кодом при первом обращении (ничего не скачано): копыта, ветер, «Иа!»,
    /// мотор (петля, высота — через AudioSource.pitch), визг шин, гудок, «дзынь». Позже можно заменить записями CC0 (SOUND_PLAN).
    /// </summary>
    public static class ProcAudio
    {
        const int Rate = 22050;
        static AudioClip[] _hooves;
        static AudioClip _wind, _bray, _sulk, _engine, _tires, _horn, _ding, _whoosh, _splat;
        static System.Random _rng = new(7);

        /// <summary>Синтез всех звуков заранее (при загрузке сцены), чтобы не было рывка кадра при первом звуке.</summary>
        public static void Warm()
        {
            Hoof(0); _ = Wind; _ = Tires; _ = Bray; _ = Sulk; _ = Engine; _ = Horn; _ = Ding; _ = Whoosh; _ = Splat;
        }

        public static AudioClip Hoof(int i) { _hooves ??= new[] { MakeHoof(0), MakeHoof(1), MakeHoof(2) }; return _hooves[i % 3]; }
        public static AudioClip Wind => _wind ? _wind : _wind = MakeNoiseLoop("wind", 2f, 0.06f, 0.35f);
        public static AudioClip Tires => _tires ? _tires : _tires = MakeNoiseLoop("tires", 1f, 0.55f, 0.5f);
        public static AudioClip Bray => _bray ? _bray : _bray = MakeBray("bray", 2, 1f);
        public static AudioClip Sulk => _sulk ? _sulk : _sulk = MakeBray("sulk", 1, 0.6f);
        public static AudioClip Engine => _engine ? _engine : _engine = MakeEngine();
        public static AudioClip Horn => _horn ? _horn : _horn = MakeHorn();
        public static AudioClip Ding => _ding ? _ding : _ding = MakeDing();
        public static AudioClip Whoosh => _whoosh ? _whoosh : _whoosh = MakeWhoosh();
        /// <summary>«Шмяк» разбитой дыни: глухой удар + мокрый шум.</summary>
        public static AudioClip Splat => _splat ? _splat : _splat = MakeSplat();

        static float Noise() => (float)_rng.NextDouble() * 2f - 1f;

        static AudioClip Clip(string name, float[] data)
        {
            var c = AudioClip.Create(name, data.Length, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        static AudioClip MakeHoof(int v)
        {
            int n = (int)(0.11f * Rate);
            var d = new float[n];
            float f = 190f + v * 35f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                lp += (Noise() - lp) * 0.35f;
                float click = lp * Mathf.Exp(-t * 70f);
                float body = Mathf.Sin(2f * Mathf.PI * f * t * (1f - t * 2f)) * Mathf.Exp(-t * 38f);
                d[i] = (click * 0.9f + body * 0.7f) * 0.8f;
            }
            return Clip("hoof" + v, d);
        }

        /// <summary>Шум с однополюсным НЧ-фильтром (alpha — «яркость»); края сведены для бесшовной петли.</summary>
        static AudioClip MakeNoiseLoop(string name, float seconds, float alpha, float gain)
        {
            int n = (int)(seconds * Rate);
            var d = new float[n];
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                lp += (Noise() - lp) * alpha;
                lp2 += (lp - lp2) * alpha;
                d[i] = (lp - lp2 * (alpha > 0.3f ? 1f : 0f)) * gain * (alpha > 0.3f ? 1f : 3f);
            }
            int fade = Rate / 10;
            for (int i = 0; i < fade; i++)
            {
                float a = i / (float)fade;
                d[i] = d[i] * a + d[n - fade + i] * (1f - a);
            }
            System.Array.Resize(ref d, n - fade);
            return Clip(name, d);
        }

        /// <summary>«И-а»: вдох — высокий хрип, выдох — низкий «гудок»; гармоники пилы, вибрато, шум.</summary>
        static AudioClip MakeBray(string name, int cycles, float pitch)
        {
            float part = 0.32f;
            int n = (int)(cycles * part * 2f * Rate);
            var d = new float[n];
            float ph = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float local = t % (part * 2f);
                bool hee = local < part;
                float u = hee ? local / part : (local - part) / part;
                float f0 = (hee ? Mathf.Lerp(620f, 760f, u) : Mathf.Lerp(330f, 240f, u)) * pitch;
                f0 *= 1f + 0.03f * Mathf.Sin(2f * Mathf.PI * 7f * t);
                ph += f0 / Rate;
                float saw = 0f;
                for (int h = 1; h <= 6; h++) saw += Mathf.Sin(2f * Mathf.PI * ph * h) / h * (hee ? 1f : (h == 1 ? 1.4f : 0.7f));
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(u * 1.15f)) ;
                float rasp = Noise() * (hee ? 0.35f : 0.12f);
                d[i] = (saw * 0.35f + rasp) * env * 0.7f;
            }
            return Clip(name, d);
        }

        static AudioClip MakeEngine()
        {
            const float f = 55f;
            int n = Rate; // ровно 55 периодов — петля без щелчка
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float s = 0f;
                for (int h = 1; h <= 9; h++) s += Mathf.Sin(2f * Mathf.PI * f * h * t + h * 0.7f) * (h % 2 == 1 ? 1f : 0.55f) / h;
                s += 0.25f * Mathf.Sin(2f * Mathf.PI * f * 0.5f * t);
                d[i] = s * 0.4f;
            }
            return Clip("engine", d);
        }

        static AudioClip MakeHorn()
        {
            int n = (int)(0.45f * Rate);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float sq = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 415f * t)) + Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 520f * t));
                float env = Mathf.Clamp01(t * 60f) * Mathf.Clamp01((0.45f - t) * 25f);
                d[i] = sq * 0.18f * env;
            }
            return Clip("horn", d);
        }

        static AudioClip MakeDing()
        {
            int n = (int)(0.5f * Rate);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                d[i] = (Mathf.Sin(2f * Mathf.PI * 880f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 1320f * t)) * Mathf.Exp(-t * 7f) * 0.35f;
            }
            return Clip("ding", d);
        }

        static AudioClip MakeSplat()
        {
            int n = (int)(0.35f * Rate);
            var d = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                lp += (Noise() - lp) * 0.18f;
                float thud = Mathf.Sin(2f * Mathf.PI * 90f * t * (1f - t)) * Mathf.Exp(-t * 22f);
                float wet = lp * Mathf.Exp(-t * 9f) * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 31f * t));
                d[i] = (thud * 0.8f + wet * 1.1f) * 0.8f;
            }
            return Clip("splat", d);
        }

        static AudioClip MakeWhoosh()
        {
            int n = (int)(0.6f * Rate);
            var d = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                float a = Mathf.Lerp(0.05f, 0.4f, Mathf.Sin(u * Mathf.PI));
                lp += (Noise() - lp) * a;
                d[i] = lp * Mathf.Sin(u * Mathf.PI) * 0.9f;
            }
            return Clip("whoosh", d);
        }
    }
}
