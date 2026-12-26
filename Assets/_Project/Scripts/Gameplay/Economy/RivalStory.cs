using System;

namespace Posht.Gameplay.Economy
{
    /// <summary>
    /// История соперника Ойбека: от насмешек до дружбы. Главы открываются победами; предпоследняя ждёт, пока игрок ему поможет.
    /// Друг делится выручкой: премия за победу больше, и проигравшему тоже достаётся доля. Чистая логика, сохраняется.
    /// </summary>
    public sealed class RivalStory
    {
        public const int RepairPrice = 40_000;

        public sealed class Chapter
        {
            public int Wins; public string Title, Words, Yes, No; public int Cost, Respect;
            /// <summary>Отказ оставляет главу открытой: он подойдёт ещё раз после следующей гонки.</summary>
            public bool Waits;
        }

        public static readonly Chapter[] All =
        {
            new() { Wins = 1, Title = "Повезло тебе", Yes = "ЕЩЁ УВИДИМСЯ", Words = "Один раз и сломанные часы правы, ука. Я просто шнурок завязывал. Завтра посмотрим, кто на базаре первый!" },
            new() { Wins = 2, Title = "Кто тебя учил?", Yes = "САИД-АКА", Words = "Опять ты! Я с шести лет в этих рядах, каждую яму знаю. Кто тебя так ездить научил, а?" },
            new() { Wins = 3, Title = "Не для хвастовства", Yes = "НЕ ЗНАЛ. УДАЧИ!", No = "ВСЁ РАВНО ОБГОНЮ", Respect = 1, Words = "Думаешь, я ради смеха спешу? Мама болеет, дома трое младших. Каждая премия — это лекарства. Поэтому и злюсь, когда проигрываю." },
            new() { Wins = 4, Title = "Сломанное колесо", Yes = "ПОЧИНИМ ВМЕСТЕ", No = "НЕ СЕЙЧАС", Cost = RepairPrice, Respect = 4, Waits = true, Words = "Колесо треснуло. Без тачки я никто, а просить не умею. Уста Темир берёт сорок тысяч. Верну, честное слово!" },
            new() { Wins = 5, Title = "Напарники", Yes = "ПО РУКАМ, ДРУГ!", Respect = 3, Words = "Маме лучше. Она сказала: приведи того, кто помог, я плов сварю. Давай так: гоняемся по-прежнему, а выручкой делимся. Напарники?" },
        };

        readonly IKeyValueStore _s; readonly string _p;
        public int Wins { get; private set; }
        public int Losses { get; private set; }
        public int Step { get; private set; }
        public bool Friend => Step >= All.Length;

        public RivalStory(IKeyValueStore store, string prefix = "posht.")
        {
            _s = store; _p = prefix + "rival.";
            Wins = Math.Max(0, store.GetInt(_p + "wins", 0)); Losses = Math.Max(0, store.GetInt(_p + "losses", 0));
            Step = Math.Min(All.Length, Math.Max(0, store.GetInt(_p + "step", 0)));
        }

        /// <summary>Глава, которая ждёт разговора, или null.</summary>
        public Chapter Ready => !Friend && Wins >= All[Step].Wins ? All[Step] : null;

        /// <summary>Доля от оплаты заказа: победителю 15% (другу 25%), другу и за второе место 5%.</summary>
        public float Share(bool won) => won ? Friend ? 0.25f : 0.15f : Friend ? 0.05f : 0f;

        public void Finish(bool won) { if (won) Wins++; else Losses++; Save(); }

        /// <summary>Ответ игрока. false — глава не закрыта (отказал или не хватило денег).</summary>
        public bool Answer(bool yes, PlayerProgress p)
        {
            var c = Ready; if (c == null) return false;
            if (!yes && c.Waits) return false;
            if (yes && c.Cost > 0 && !p.TrySpend(c.Cost)) return false;
            Step++; Save();
            if (yes && c.Respect > 0) p.AddRespect(c.Respect);
            return true;
        }

        public void Reset() { Wins = Losses = Step = 0; Save(); }
        void Save() { _s.SetInt(_p + "wins", Wins); _s.SetInt(_p + "losses", Losses); _s.SetInt(_p + "step", Step); _s.Save(); }
    }
}
