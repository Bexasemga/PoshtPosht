using System;

namespace Posht.Gameplay.Economy
{
    /// <summary>
    /// Правила мини-игр у огня (чистая логика): насколько удачно снято с огня и сколько звёзд за работу.
    /// Готовность: 0 — сырое, 1 — в самый раз, 2 — уголь.
    /// </summary>
    public static class CookLogic
    {
        public const float Raw = 0.72f, Low = 0.90f, High = 1.18f, Burnt = 1.60f;

        /// <summary>Качество 0…1: полка «в самый раз» между Low и High, дальше спад до сырого и горелого.</summary>
        public static float Quality(float bake)
        {
            if (bake <= 0.45f || bake >= Burnt) return 0f;
            if (bake < Low) return (bake - 0.45f) / (Low - 0.45f) * (bake < Raw ? 0.6f : 1f);
            if (bake <= High) return 1f;
            return 1f - (bake - High) / (Burnt - High);
        }

        /// <summary>Две стороны шампура: недожаренная сторона портит всё.</summary>
        public static float Quality(float a, float b) => Math.Min(Quality(a), Quality(b)) * 0.7f + (Quality(a) + Quality(b)) * 0.15f;

        public static int Stars(float average) => average >= 0.86f ? 3 : average >= 0.6f ? 2 : average >= 0.3f ? 1 : 0;

        /// <summary>Слово повара о снятом.</summary>
        public static string Word(float bake) => bake < Raw ? "Сыровато" : bake < Low ? "Чуть раньше" : bake <= High ? "В самый раз!" : bake < Burnt ? "Подгорело" : "Уголь…";

        // ---------------------------------------------------------------- плов

        /// <summary>Порядок закладки: масло, лук, мясо, морковь, специи, вода, рис.</summary>
        public static readonly string[] Plov = { "масло", "лук", "мясо", "морковь", "специи", "вода", "рис" };
        /// <summary>Сколько секунд до готовности после закладки каждого.</summary>
        public static readonly float[] PlovTime = { 7f, 9f, 11f, 9f, 6f, 10f, 13f };

        /// <summary>Оценка закладки: тот ли продукт и вовремя ли (ready — готовность того, что уже в казане).</summary>
        public static float PlovStep(int expected, int put, float ready) => expected != put ? 0f : expected == 0 ? 1f : Quality(ready);
    }
}
