using System;
using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>Погода одного дня: что и когда. Минуты — от полуночи.</summary>
    public enum DayWeather { Clear, Shower, Thunder, Drizzle, Fog, Dust, Heat, Snowfall, Frost }

    /// <summary>
    /// Природа в одной точке года. Каждая величина 0..1 живёт сама по себе: снег сходит раньше, чем зацветает урюк, а лист желтеет раньше, чем падает.
    /// Веса сезонов (сумма 1) — для неба, света и цвета кадра.
    /// </summary>
    public struct YearState
    {
        public Vector4 Weights;     // весна, лето, осень, зима
        public float Blossom;       // урюк и миндаль в цвету
        public float Turn;          // лист пожелтел
        public float Bare;          // ветки голые: 0.5 — листопад в разгаре, 1 — зима
        public float Petals;        // лепестки на земле
        public float Litter;        // листья на земле
        public float Snow;          // снежный покров
        public float Melt;          // снег тает: капель, ручьи, каша
    }

    /// <summary>
    /// Год Чорсу (чистая логика, без сцены). Время года — число 0..4: 0 — начало весны, 1 — лета, 2 — осени, 3 — зимы, дальше по кругу.
    /// Сезон длится несколько игровых дней и меняется ночью; природа меняется каждую минуту. Погода дня определяется номером дня:
    /// один и тот же день всегда одинаков, поэтому прогноз на завтра честный.
    /// </summary>
    public static class YearCycle
    {
        public const int MinDays = 1, MaxDays = 12, DefaultDays = 3;
        /// <summary>Игровой день: 06:30 — 22:30 (часы HUD ходят по кругу между ними).</summary>
        public const float DayStart = 390f, DayEnd = 1350f;

        static readonly string[] Months = { "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря", "января", "февраля" };
        static readonly int[] MonthDays = { 31, 30, 31, 30, 31, 31, 30, 31, 30, 31, 31, 28 };

        /// <summary>Точка года 0..4 для дня (с нуля) и минут от полуночи.</summary>
        public static float Position(int day, float minutes, int daysPerSeason)
        {
            float d = Mathf.Max(0, day) + Mathf.Clamp01((minutes - DayStart) / (DayEnd - DayStart));
            return Mathf.Repeat(d / Mathf.Max(MinDays, daysPerSeason), 4f);
        }

        public static Season SeasonOf(int day, int daysPerSeason) => (Season)(Mathf.Max(0, day) / Mathf.Max(MinDays, daysPerSeason) & 3);
        /// <summary>Какой это день сезона, с единицы.</summary>
        public static int DayInSeason(int day, int daysPerSeason) => Mathf.Max(0, day) % Mathf.Max(MinDays, daysPerSeason) + 1;
        public static int YearOf(int day, int daysPerSeason) => Mathf.Max(0, day) / (4 * Mathf.Max(MinDays, daysPerSeason)) + 1;

        /// <summary>Число и месяц: год начинается 1 марта, сезон — три месяца, сколько бы игровых дней он ни длился.</summary>
        public static (int day, string month) Date(int day, int daysPerSeason)
        {
            int per = Mathf.Max(MinDays, daysPerSeason), s = (int)SeasonOf(day, per), into = Mathf.Max(0, day) % per;
            int span = 0; for (int m = 0; m < 3; m++) span += MonthDays[s * 3 + m];
            int N(int i) => Mathf.RoundToInt((i + 0.5f) / per * span - 0.5f);
            int n = N(into);
            if (s == 3)     // Новый год наступает 31 декабря при любой длине сезона: ближайший к нему день и есть 31-е
            {
                int best = 0;
                for (int i = 1; i < per; i++) if (Mathf.Abs(N(i) - 30) < Mathf.Abs(N(best) - 30)) best = i;
                if (into == best) n = 30;
            }
            for (int m = 0; m < 3; m++) { int len = MonthDays[s * 3 + m]; if (n < len) return (n + 1, Months[s * 3 + m]); n -= len; }
            return (MonthDays[s * 3 + 2], Months[s * 3 + 2]);
        }

        // ------------------------------------------------------------------ природа
        /// <summary>Подъём от a до b и спад от c до d по кругу года.</summary>
        static float Hump(float u, float a, float b, float c, float d)
        {
            float x = Mathf.Repeat(u - a, 4f), up = b - a, top = c - a, end = d - a;
            if (x < up) return Mathf.SmoothStep(0f, 1f, x / up);
            if (x < top) return 1f;
            return x < end ? 1f - Mathf.SmoothStep(0f, 1f, (x - top) / (end - top)) : 0f;
        }

        public static YearState At(float u)
        {
            u = Mathf.Repeat(u, 4f);
            const float k = 0.14f;                                                   // половина перехода между сезонами
            var w = new Vector4(Hump(u, -k, k, 1f - k, 1f + k), Hump(u, 1f - k, 1f + k, 2f - k, 2f + k), Hump(u, 2f - k, 2f + k, 3f - k, 3f + k), Hump(u, 3f - k, 3f + k, 4f - k, 4f + k));
            w /= Mathf.Max(0.001f, w.x + w.y + w.z + w.w);
            return new YearState
            {
                Weights = w,
                Blossom = Hump(u, 0.04f, 0.26f, 0.6f, 0.86f),
                Petals = Hump(u, 0.3f, 0.55f, 0.85f, 1.08f),
                Turn = Hump(u, 2.08f, 2.5f, 3.05f, 3.2f),
                Bare = Hump(u, 2.3f, 3.02f, 4.1f, 4.62f),
                Litter = Hump(u, 2.28f, 2.65f, 3.1f, 3.35f),
                Snow = Hump(u, 3.06f, 3.3f, 3.82f, 4.12f),
                Melt = Hump(u, 3.8f, 3.94f, 4.06f, 4.2f),
            };
        }

        /// <summary>Сезон «как на открытке» — выбор игрока, съёмка и тесты: числа, под которые подбирались кадры.</summary>
        public static YearState Peak(Season s) => s switch
        {
            Season.Spring => new YearState { Weights = new Vector4(1, 0, 0, 0), Blossom = 1f, Petals = 0.9f },
            Season.Summer => new YearState { Weights = new Vector4(0, 1, 0, 0) },
            Season.Autumn => new YearState { Weights = new Vector4(0, 0, 1, 0), Turn = 1f, Bare = 0.5f, Litter = 1f },
            _ => new YearState { Weights = new Vector4(0, 0, 0, 1), Bare = 1f, Snow = 1f },
        };

        // ------------------------------------------------------------------ погода
        static float Hash(int n) { uint h = (uint)n * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xFFFFFF) / 16777216f; }

        static readonly (DayWeather w, float p)[][] Odds =
        {
            new[] { (DayWeather.Clear, 0.3f), (DayWeather.Shower, 0.3f), (DayWeather.Thunder, 0.25f), (DayWeather.Fog, 0.15f) },
            new[] { (DayWeather.Heat, 0.45f), (DayWeather.Clear, 0.25f), (DayWeather.Dust, 0.2f), (DayWeather.Thunder, 0.1f) },
            new[] { (DayWeather.Clear, 0.35f), (DayWeather.Fog, 0.25f), (DayWeather.Drizzle, 0.3f), (DayWeather.Shower, 0.1f) },
            new[] { (DayWeather.Snowfall, 0.45f), (DayWeather.Frost, 0.35f), (DayWeather.Fog, 0.2f) },
        };

        /// <summary>День с тем же местом внутри сезона, но в сезоне s; каждый круг дней — новый год, поэтому погода не повторяется.</summary>
        public static int DayWithin(Season s, int day, int daysPerSeason) => (day / daysPerSeason * 4 + (int)s) * daysPerSeason + day % daysPerSeason;

        public static DayWeather WeatherOf(int day, int daysPerSeason)
        {
            var s = SeasonOf(day, daysPerSeason);
            if (s == Season.Winter && DayInSeason(day, daysPerSeason) == 1) return DayWeather.Snowfall;      // зима начинается с первого снега
            float r = Hash(day + 11);
            var o = Odds[(int)s];
            foreach (var (w, p) in o) { if (r < p) return w; r -= p; }
            return o[0].w;
        }

        /// <summary>Окно осадков дня, минуты; null — сухо.</summary>
        public static (float from, float to)? RainWindow(int day, int daysPerSeason)
        {
            float r = Hash(day * 7 + 3);
            switch (WeatherOf(day, daysPerSeason))
            {
                case DayWeather.Shower: { float a = 13f * 60f + r * 180f; return (a, a + 45f); }
                case DayWeather.Thunder: { float a = 15f * 60f + r * 120f; return (a, a + 60f); }
                case DayWeather.Drizzle: { float a = 9f * 60f + r * 120f; return (a, a + 240f); }
                case DayWeather.Snowfall: { float a = 8f * 60f + r * 90f; return (a, a + 330f); }
                default: return null;
            }
        }

        // ------------------------------------------------------------------ сцепление и температура
        /// <summary>Сцепление с землёй 0..1 под открытым небом: снег, лёд после оттепели, мокрые листья, дождь.</summary>
        public static float Grip(in YearState y, float wet, float freshSnow)
        {
            float g = 1f;
            g = Mathf.Min(g, Mathf.Lerp(1f, 0.5f, y.Snow * (0.8f + 0.2f * freshSnow)));
            g = Mathf.Min(g, Mathf.Lerp(1f, 0.72f, y.Litter * wet));
            return Mathf.Min(g, Mathf.Lerp(1f, 0.85f, Mathf.Max(wet, y.Melt)));
        }

        /// <summary>Температура воздуха, °C: сезон, время дня и погода.</summary>
        public static int Temperature(in YearState y, DayWeather w, float minutes)
        {
            float mean = y.Weights.x * 16f + y.Weights.y * 33f + y.Weights.z * 15f + y.Weights.w * -1f;
            float swing = 6f * Mathf.Sin((minutes - 540f) / 1440f * 2f * Mathf.PI);                    // теплее всего к трём часам дня
            float add = w switch { DayWeather.Heat => 6f, DayWeather.Frost => -7f, DayWeather.Snowfall => -1f, DayWeather.Drizzle => -4f, DayWeather.Fog => -2f, DayWeather.Shower or DayWeather.Thunder => -2f, _ => 0f };
            return Mathf.RoundToInt(mean + swing + add);
        }
    }
}
