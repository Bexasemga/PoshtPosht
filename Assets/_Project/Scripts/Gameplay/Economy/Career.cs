using System;

namespace Posht.Gameplay.Economy
{
    /// <summary>Что открывает и даёт каждый уровень. Текст показывается при новом уровне и в меню, числа берут лавка, торг и заказы.</summary>
    public static class LevelPerks
    {
        public const int Helper = 8, Final = 20;

        /// <summary>По номеру уровня; [0] и [1] пустые.</summary>
        public static readonly string[] Text =
        {
            "", "",
            "На оптовке продают гранаты и орехи",
            "Можно купить ишака; в лавку — курагу",
            "Заказы с посудой и шёлком",
            "В лавку можно возить специи",
            "В торге терпят на один ход дольше",
            "Можно купить араву",
            "Можно нанять помощника в лавку",
            "Чаевые за отличную доставку +3%",
            "Можно купить микровэн «Карвон»",
            "Оптовые цены для тебя −3%",
            "Навес от солнца: товар портится медленнее",
            "Чаевые ещё +2%",
            "Оптовые цены ещё −3%",
            "Покупателей в лавке +15%",
            "На каждый заказ дают больше времени",
            "Груз на тачке держится крепче",
            "Покупателей в лавке ещё +15%",
            "Оптовые цены ещё −4%",
            "Саид-ака готов передать место под куполом",
        };

        public static string Of(int level) => level >= 2 && level < Text.Length ? Text[level] : "";
        public static float Tip(int l) => (l >= 9 ? 0.03f : 0f) + (l >= 13 ? 0.02f : 0f);
        public static float Discount(int l) => (l >= 11 ? 0.03f : 0f) + (l >= 14 ? 0.03f : 0f) + (l >= 19 ? 0.04f : 0f);
        public static float Spoil(int l) => l >= 12 ? 0.6f : 1f;
        public static float Traffic(int l) => 1f + (l >= 15 ? 0.15f : 0f) + (l >= 18 ? 0.15f : 0f);
        public static float Time(int l) => l >= 16 ? 1.12f : 1f;
        public static float Hold(int l) => l >= 17 ? 1.15f : 1f;
        public static int Patience(int l) => l >= 6 ? 1 : 0;
        /// <summary>Опытному возчику доверяют дела крупнее: за заказ добавка к опыту.</summary>
        public static int OrderXp(int level, int stars) => stars <= 0 ? 0 : (level - 1) * 2 * stars;
    }

    /// <summary>Что открывает уважение (обрў): люди, заказы, места.</summary>
    public static class RespectPerks
    {
        public const int Tailor = 6, Tips = 10, Vip = 14, Singer = 18, Credit = 24, Storage = 30, Doctor = 36, Fame = 50;

        public static readonly (int at, string text)[] All =
        {
            (Tailor, "Мухаббат-опа из тканей заговорит с тобой"),
            (Tips, "Чаевые за отличную доставку +5%"),
            (Vip, "Заказы уважаемых людей: платят на треть больше"),
            (Singer, "Толиб-бобо, старый хафиз, доверит тебе дела"),
            (Credit, "Оптовик знает тебя в лицо: цены −4%"),
            (Storage, "Сосед пустит в кладовую: ещё 40 мест в лавке"),
            (Doctor, "Санобар-хола позовёт в свой травяной ряд"),
            (Fame, "О тебе говорит весь базар: покупателей +20%"),
        };

        public static float Discount(int r) => r >= Credit ? 0.04f : 0f;
        public static int Room(int r) => r >= Storage ? 40 : 0;
        public static float Traffic(int r) => r >= Fame ? 1.2f : 1f;
        /// <summary>Следующая награда уважения или null.</summary>
        public static (int at, string text)? Next(int r) { foreach (var x in All) if (r < x.at) return x; return null; }
    }

    /// <summary>Снимок дел игрока: по нему проверяются большие цели.</summary>
    public struct CareerFacts
    {
        public int Level, Respect, Stall, Hauls, Deals, RivalWins, Friends;
        public bool Donkey, Arava, Van, Helper, Retired;
    }

    /// <summary>
    /// Большая цель: путь от чужой тачки до своего места под куполом. Шаги идут по порядку, за каждый — опыт и уважение;
    /// последний — выкупить место Саид-аки и передать первую тачку ученику. Чистая логика, сохраняется.
    /// </summary>
    public sealed class Career
    {
        public const int HelperPrice = 150_000, PlacePrice = 3_000_000;

        public sealed class Step
        {
            public string Id, Title, Words; public int Xp, Respect;
            public Func<CareerFacts, (int have, int need)> Of;
            public bool Done(CareerFacts f) { var (h, n) = Of(f); return h >= n; }
        }

        static (int, int) Flag(bool b) => (b ? 1 : 0, 1);

        public static readonly Step[] Steps =
        {
            new() { Id = "stall", Title = "Открой свою лавку", Xp = 150, Respect = 1, Of = f => (Math.Min(1, f.Stall), 1), Words = "Чужие дыни возить — хлеб. А свой прилавок — дом. Накопи и открой лавку, место у дороги я тебе придержал." },
            new() { Id = "hauls", Title = "Привези в лавку три партии", Xp = 250, Respect = 1, Of = f => (f.Hauls, 3), Words = "Прилавок без товара — доска. Бери на оптовке сам и вези сам: что разобьёшь, то твоё." },
            new() { Id = "donkey", Title = "Купи своего ишака", Xp = 350, Respect = 1, Of = f => Flag(f.Donkey), Words = "Спина у тебя одна, ука. Возьми ишака: упрямый, зато честный." },
            new() { Id = "deals", Title = "Сторгуйся с десятью покупателями", Xp = 500, Respect = 2, Of = f => (f.Deals, 10), Words = "Кто не торгуется, того базар не помнит. Постой у прилавка сам, поговори с людьми." },
            new() { Id = "stall2", Title = "Расширь лавку", Xp = 700, Respect = 2, Of = f => (f.Stall, 2), Words = "Тесно у тебя стало — хороший знак. Расширяйся." },
            new() { Id = "rival", Title = "Обгони Ойбека три раза", Xp = 700, Respect = 2, Of = f => (f.RivalWins, 3), Words = "Ойбек хвастает, что быстрее его тачки нет. Мальчик добрый, но нос задрал. Покажи ему." },
            new() { Id = "helper", Title = "Найми помощника", Xp = 1000, Respect = 2, Of = f => Flag(f.Helper), Words = "Один хозяин — полхозяина. Жасур ищет работу, парень толковый. Возьми его в лавку." },
            new() { Id = "arava", Title = "Купи араву", Xp = 1000, Respect = 2, Of = f => Flag(f.Arava), Words = "Ишаку скучно с пустой спиной. Арава — вот что ему нужно." },
            new() { Id = "friends", Title = "Помоги до конца трём знакомым", Xp = 1500, Respect = 4, Of = f => (f.Friends, 3), Words = "Деньги считают вечером, а людей — всю жизнь. Кому ты помог до конца?" },
            new() { Id = "stall3", Title = "Построй павильон", Xp = 2000, Respect = 3, Of = f => (f.Stall, 3), Words = "Пора строить настоящий павильон. Чтобы из метро видно было!" },
            new() { Id = "van", Title = "Купи «Карвон»", Xp = 2000, Respect = 3, Of = f => Flag(f.Van), Words = "Свадьбы ждать не любят. С машиной и двадцать мешков — одна дорога." },
            new() { Id = "respect", Title = "Заслужи уважение 60", Xp = 3000, Respect = 0, Of = f => (f.Respect, 60), Words = "Товар можно купить. Уважение — нельзя. Его на базаре взвешивают каждый день." },
            new() { Id = "level", Title = "Стань мастером: уровень 20", Xp = 0, Respect = 0, Of = f => (f.Level, LevelPerks.Final), Words = "Осталось немного, ука. Работай, как работал. Я подожду." },
            new() { Id = "place", Title = "Выкупи место Саид-аки под куполом", Xp = 0, Respect = 10, Of = f => Flag(f.Retired), Words = "Сорок лет я стою под этим куполом. Ноги просят покоя, а место просит хозяина. Хочу, чтобы это был ты." },
        };

        readonly IKeyValueStore _s; readonly string _p;
        public int Index { get; private set; }
        public bool Helper { get; private set; }
        public bool Retired { get; private set; }
        public bool Finished => Index >= Steps.Length;
        public Step Now => Finished ? null : Steps[Index];
        /// <summary>Все шаги, кроме последнего, пройдены: Саид-ака готов уйти на покой.</summary>
        public bool PlaceReady => Index == Steps.Length - 1;

        public Career(IKeyValueStore store, string prefix = "posht.")
        {
            _s = store; _p = prefix + "career.";
            Index = Math.Min(Steps.Length, Math.Max(0, store.GetInt(_p + "step", 0))); Helper = store.GetInt(_p + "helper", 0) == 1; Retired = store.GetInt(_p + "retired", 0) == 1;
        }

        /// <summary>Если текущий шаг выполнен — награда и следующий. Возвращает закрытый шаг или null.</summary>
        public Step Check(CareerFacts f, PlayerProgress p)
        {
            var s = Now; if (s == null || !s.Done(f)) return null;
            Index++; Save();
            if (s.Xp > 0) p.AddXp(s.Xp);
            if (s.Respect > 0) p.AddRespect(s.Respect);
            return s;
        }

        public string HelperBlock(PlayerProgress p) => Helper ? "уже работает" : p.Level < LevelPerks.Helper ? $"с ур. {LevelPerks.Helper}" : null;
        public bool HireHelper(PlayerProgress p)
        {
            if (HelperBlock(p) != null || !p.TrySpend(HelperPrice)) return false;
            Helper = true; Save(); return true;
        }

        public bool BuyPlace(PlayerProgress p)
        {
            if (Retired || !PlaceReady || !p.TrySpend(PlacePrice)) return false;
            Retired = true; Save(); return true;
        }

        void Save() { _s.SetInt(_p + "step", Index); _s.SetInt(_p + "helper", Helper ? 1 : 0); _s.SetInt(_p + "retired", Retired ? 1 : 0); _s.Save(); }
        public void Reset() { Index = 0; Helper = Retired = false; Save(); }
        /// <summary>Проверка финала: сразу к последнему шагу.</summary>
        public void SkipToPlace() { Index = Steps.Length - 1; Save(); }
    }
}
