namespace Posht.Gameplay.Economy
{
    /// <summary>Сколько просим сверху за заказ.</summary>
    public enum HaggleAsk { Little, Lot }

    /// <summary>
    /// Торг за оплату заказа (ночь Ф9, п.5) — чистая логика. «Немного» (+15%) продавец почти всегда даёт,
    /// «много» (+30%) — реже; не вышло — обиделся, платит 90%. С уровнем игрока (репутацией) шанс растёт.
    /// </summary>
    public static class Haggle
    {
        public const float LittleBonus = 0.15f, LotBonus = 0.30f, FailMultiplier = 0.9f;

        public static float Chance(HaggleAsk ask, int level)
        {
            float lv = System.Math.Min(System.Math.Max(level - 1, 0), 10) * 0.02f;
            return ask == HaggleAsk.Little ? 0.7f + lv : 0.35f + lv;
        }

        /// <summary>Итоговый множитель оплаты. roll — случайное 0..1 (меньше шанса = согласился).</summary>
        public static float Resolve(HaggleAsk ask, double roll, int level, out bool agreed)
        {
            agreed = roll < Chance(ask, level);
            if (!agreed) return FailMultiplier;
            return 1f + (ask == HaggleAsk.Little ? LittleBonus : LotBonus);
        }

        static readonly string[] Yes =
        {
            "Ладно, ука, договорились. Только довези целым!",
            "Ох, торгуешься как мой дед. Хоп, будь по-твоему!",
            "Ну ты хитрый! Ладно, добавлю — только быстро.",
        };
        static readonly string[] No =
        {
            "Э, совести нет? Тогда за девяносто процентов, и не спорь!",
            "Вой-бў! За такие слова — меньше заплачу.",
            "Иди-иди, торговец нашёлся. Ладно, вези, но со скидкой.",
        };

        public static string Line(bool agreed, int seed)
        {
            var arr = agreed ? Yes : No;
            return arr[(seed % arr.Length + arr.Length) % arr.Length];
        }
    }
}
