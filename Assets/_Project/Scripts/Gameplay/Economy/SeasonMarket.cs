using System;
using System.Collections.Generic;

namespace Posht.Gameplay.Economy
{
    /// <summary>
    /// Товар и время года (чистая логика). Сезон: 0 — весна, 1 — лето, 2 — осень, 3 — зима; −1 — сезонов нет, всё как обычно.
    /// В свой сезон товара много: на оптовке дёшево, в рядах берут охотно. Не в сезон — дорого, а совсем чужого не привозят.
    /// </summary>
    public static class SeasonMarket
    {
        static readonly float[] Heat = { 1f, 1.6f, 0.8f, 0.3f };
        static readonly float[] Walkers = { 1.05f, 0.95f, 1.1f, 0.85f };

        /// <summary>Сколько товара привозят 0..1; 0 — не купить.</summary>
        public static float Supply(TradeGood g, int season) => season < 0 || g.Supply == null ? 0.7f : g.Supply[season & 3];
        public static bool OnSale(TradeGood g, int season) => Supply(g, season) > 0.01f;
        /// <summary>Разгар: товар сезона.</summary>
        public static bool InSeason(TradeGood g, int season) => season >= 0 && Supply(g, season) >= 0.95f;
        public static float WholesaleFactor(TradeGood g, int season) => 1.35f - 0.5f * Supply(g, season);
        public static float DemandFactor(TradeGood g, int season) => 0.51f + 0.7f * Supply(g, season);
        public static float SpoilFactor(int season) => season < 0 ? 1f : Heat[season & 3];
        public static float CrowdFactor(int season) => season < 0 ? 1f : Walkers[season & 3];
    }

    public enum GoalKind { Deliver, Perfect, Sell, Visit }

    /// <summary>Дело сезона: что посчитать, сколько и за сколько.</summary>
    public sealed class SeasonGoal
    {
        public GoalKind Kind; public string Good, Text; public int Need, Pay;
    }

    /// <summary>
    /// Дела сезона: три на каждое время года. Счёт хранится до конца сезона, с новым начинается заново; за каждое платят один раз,
    /// за все три — премия. Чистая логика, хранилище снаружи.
    /// </summary>
    public sealed class SeasonGoals
    {
        public const int Bonus = 40_000;

        static readonly SeasonGoal[][] Table =
        {
            new[]
            {
                new SeasonGoal { Kind = GoalKind.Deliver, Need = 3, Pay = 12_000, Text = "Развези заказы, пока цветёт урюк" },
                new SeasonGoal { Kind = GoalKind.Sell, Good = "strawberry", Need = 15, Pay = 18_000, Text = "Продай в лавке первую клубнику" },
                new SeasonGoal { Kind = GoalKind.Visit, Need = 1, Pay = 8_000, Text = "Приди к котлу с сумаляком на Навруз" },
            },
            new[]
            {
                new SeasonGoal { Kind = GoalKind.Perfect, Need = 2, Pay = 16_000, Text = "Довези по жаре на три звезды" },
                new SeasonGoal { Kind = GoalKind.Sell, Good = "melon", Need = 20, Pay = 22_000, Text = "Продай в лавке дыни с бахчи" },
                new SeasonGoal { Kind = GoalKind.Visit, Need = 1, Pay = 8_000, Text = "Загляни на праздник дыни" },
            },
            new[]
            {
                new SeasonGoal { Kind = GoalKind.Deliver, Need = 4, Pay = 16_000, Text = "Развези урожай по базару" },
                new SeasonGoal { Kind = GoalKind.Sell, Good = "grape", Need = 20, Pay = 22_000, Text = "Продай в лавке виноград" },
                new SeasonGoal { Kind = GoalKind.Visit, Need = 1, Pay = 8_000, Text = "Попробуй плов на празднике урожая" },
            },
            new[]
            {
                new SeasonGoal { Kind = GoalKind.Deliver, Need = 3, Pay = 16_000, Text = "Довези заказы по снегу" },
                new SeasonGoal { Kind = GoalKind.Sell, Good = "mandarin", Need = 20, Pay = 22_000, Text = "Продай в лавке мандарины к столу" },
                new SeasonGoal { Kind = GoalKind.Visit, Need = 1, Pay = 8_000, Text = "Встреть Новый год у арчи" },
            },
        };

        readonly IKeyValueStore _s;
        readonly string _p;
        readonly int[] _have = new int[3];

        /// <summary>Номер сезона с начала игры (год × 4 + сезон).</summary>
        public int Index { get; private set; }
        public int Season => Index & 3;
        public IReadOnlyList<SeasonGoal> Goals => Table[Season];
        public int Have(int i) => Math.Min(_have[i], Goals[i].Need);
        public bool Done(int i) => _have[i] >= Goals[i].Need;
        public int DoneCount { get { int n = 0; for (int i = 0; i < 3; i++) if (Done(i)) n++; return n; } }
        /// <summary>Заработано на делах за сезон, вместе с премией.</summary>
        public int Earned { get { int v = 0; for (int i = 0; i < 3; i++) if (Done(i)) v += Goals[i].Pay; return DoneCount == 3 ? v + Bonus : v; } }

        /// <summary>Дело сделано: какое и сколько заплатили (с премией, если оно последнее).</summary>
        public event Action<SeasonGoal, int> Completed;

        public SeasonGoals(IKeyValueStore store, string prefix = "posht.")
        {
            _s = store; _p = prefix + "year.";
            Index = store.GetInt(_p + "season", 0);
            for (int i = 0; i < 3; i++) _have[i] = store.GetInt(_p + "goal" + i, 0);
        }

        /// <summary>Наступил сезон index; true — прежний закончился, счёт начат заново.</summary>
        public bool Begin(int index)
        {
            if (index == Index) return false;
            Index = index;
            Array.Clear(_have, 0, 3);
            Save();
            return true;
        }

        public void Add(GoalKind kind, int count = 1, string good = null)
        {
            if (count <= 0) return;
            for (int i = 0; i < 3; i++)
            {
                var g = Goals[i];
                if (g.Kind != kind || g.Good != good || Done(i)) continue;
                _have[i] += count;
                bool done = Done(i);
                Save();
                if (done) Completed?.Invoke(g, g.Pay + (DoneCount == 3 ? Bonus : 0));
            }
        }

        void Save()
        {
            _s.SetInt(_p + "season", Index);
            for (int i = 0; i < 3; i++) _s.SetInt(_p + "goal" + i, _have[i]);
            _s.Save();
        }
    }
}
