namespace Posht.Gameplay.Economy
{
    /// <summary>
    /// Время суток в игре (плейтест 15.12, «базар живой»): утром опт дешевле, к обеду толпа гуще, вечером ряды закрываются.
    /// Чистая логика по игровым минутам от полуночи (часы HUD).
    /// </summary>
    public static class BazaarClock
    {
        public const float OpenAt = 6 * 60 + 30;   // 06:30
        public const float CloseAt = 19 * 60 + 30; // 19:30 — продавцы уходят

        public enum Part { Morning, Noon, Afternoon, Evening, Night }

        public static Part PartOf(float minutes)
        {
            float m = Wrap(minutes);
            if (m < OpenAt || m >= CloseAt + 60) return Part.Night;
            if (m < 10 * 60) return Part.Morning;
            if (m < 15 * 60) return Part.Noon;
            if (m < 18 * 60) return Part.Afternoon;
            return Part.Evening;
        }

        /// <summary>Множитель оптовой цены: утром −20 %, вечером +10 %.</summary>
        public static float WholesaleFactor(float minutes) => PartOf(minutes) switch
        {
            Part.Morning => 0.8f,
            Part.Evening or Part.Night => 1.1f,
            _ => 1f,
        };

        /// <summary>Доля толпы от максимума: пик с 11 до 15, утром и вечером реже, ночью почти никого.</summary>
        public static float CrowdFactor(float minutes)
        {
            float m = Wrap(minutes);
            if (m < OpenAt || m >= CloseAt + 60) return 0.3f;
            if (m < 11 * 60) return Lerp(0.55f, 1f, (m - OpenAt) / (11 * 60 - OpenAt));
            if (m < 15 * 60) return 1f;
            if (m < CloseAt) return Lerp(1f, 0.6f, (m - 15 * 60) / (CloseAt - 15 * 60));
            return 0.45f;
        }

        public static bool RowsOpen(float minutes) { float m = Wrap(minutes); return m >= OpenAt && m < CloseAt; }

        /// <summary>Доля прилавков под брезентом: на рассвете ряды раскрываются один за другим, вечером так же накрываются.</summary>
        public static float Covered(float minutes)
        {
            float m = Wrap(minutes);
            if (m < 5 * 60 + 30 || m >= 19 * 60 + 50) return 1f;
            if (m < OpenAt + 55) return Lerp(1f, 0f, (m - (5 * 60 + 30)) / (OpenAt + 55 - (5 * 60 + 30)));
            return Lerp(0f, 1f, (m - (18 * 60 + 40)) / 70f);
        }

        /// <summary>Короткая строка для игрока (null — нечего сказать).</summary>
        public static string Note(float minutes) => PartOf(minutes) switch
        {
            Part.Morning => "Утро: на оптовке дешевле",
            Part.Noon => "Полдень: в рядах не протолкнуться",
            Part.Evening => RowsOpen(minutes) ? "Вечер: ряды скоро закроются" : "Ряды закрылись до утра",
            Part.Night => "Ночь: базар спит",
            _ => null,
        };

        static float Wrap(float m) { m %= 24 * 60; return m < 0 ? m + 24 * 60 : m; }
        static float Lerp(float a, float b, float t) => a + (b - a) * (t < 0 ? 0 : t > 1 ? 1 : t);
    }
}
