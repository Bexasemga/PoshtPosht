using System;

namespace Posht.Gameplay.Economy
{
    /// <summary>Товар оптовки: цена, розница, как быстро портится, спрос.</summary>
    public sealed class TradeGood
    {
        public string Id, Name, Unit;
        public int Wholesale;        // за единицу утром-днём
        public int Retail;           // «честная» цена в рознице
        public float SpoilPerHour;   // доля партии за игровой час
        public float Demand;         // покупателей в игровой час на ур. 1 при честной цене
        public int MinLevel;
        public float[] Supply;       // сколько привозят весной, летом, осенью, зимой: 0 — нет, 1 — разгар
    }

    /// <summary>
    /// Своя лавка: покупаешь партию на оптовке за свои деньги, ставишь цену, прохожие берут; что не продал — портится.
    /// Уровень лавки: больше места и покупателей. Деньги копятся в кассе, их забирает хозяин. Чистая логика, время — игровые часы.
    /// </summary>
    public sealed class StallBusiness
    {
        public static readonly TradeGood[] Goods =
        {
            new() { Id = "melon", Name = "Дыни", Unit = "шт", Wholesale = 8_000, Retail = 14_000, SpoilPerHour = 0.02f, Demand = 6f, MinLevel = 1, Supply = new[] { 0f, 0.95f, 1f, 0f } },
            new() { Id = "greens", Name = "Зелень", Unit = "пучок", Wholesale = 1_500, Retail = 3_500, SpoilPerHour = 0.07f, Demand = 14f, MinLevel = 1, Supply = new[] { 1f, 0.9f, 0.7f, 0.4f } },
            new() { Id = "dried", Name = "Курага и изюм", Unit = "кг", Wholesale = 30_000, Retail = 45_000, SpoilPerHour = 0f, Demand = 3.2f, MinLevel = 3, Supply = new[] { 0.7f, 0.6f, 0.8f, 1f } },
            new() { Id = "spice", Name = "Специи", Unit = "кг", Wholesale = 55_000, Retail = 85_000, SpoilPerHour = 0f, Demand = 2.4f, MinLevel = 5, Supply = new[] { 0.7f, 0.7f, 0.7f, 0.7f } },
            new() { Id = "strawberry", Name = "Клубника", Unit = "кг", Wholesale = 12_000, Retail = 20_000, SpoilPerHour = 0.1f, Demand = 8f, MinLevel = 1, Supply = new[] { 1f, 0.3f, 0f, 0f } },
            new() { Id = "peach", Name = "Персики", Unit = "кг", Wholesale = 10_000, Retail = 17_000, SpoilPerHour = 0.05f, Demand = 8f, MinLevel = 1, Supply = new[] { 0f, 1f, 0.5f, 0f } },
            new() { Id = "grape", Name = "Виноград", Unit = "кг", Wholesale = 11_000, Retail = 18_000, SpoilPerHour = 0.04f, Demand = 8f, MinLevel = 1, Supply = new[] { 0f, 0.4f, 1f, 0f } },
            new() { Id = "pomegranate", Name = "Гранаты", Unit = "кг", Wholesale = 14_000, Retail = 23_000, SpoilPerHour = 0.01f, Demand = 5f, MinLevel = 2, Supply = new[] { 0f, 0f, 1f, 0.7f } },
            new() { Id = "mandarin", Name = "Мандарины", Unit = "кг", Wholesale = 13_000, Retail = 21_000, SpoilPerHour = 0.015f, Demand = 8f, MinLevel = 1, Supply = new[] { 0.3f, 0f, 0.4f, 1f } },
            new() { Id = "walnut", Name = "Орехи", Unit = "кг", Wholesale = 40_000, Retail = 58_000, SpoilPerHour = 0f, Demand = 3f, MinLevel = 2, Supply = new[] { 0.5f, 0.3f, 1f, 1f } },
        };
        public static readonly int[] LevelPrice = { 60_000, 220_000, 650_000 };       // открыть, расширить, павильон
        public static readonly int[] Capacity = { 0, 40, 90, 200 };
        static readonly float[] Traffic = { 0f, 1f, 1.7f, 2.8f };

        readonly IKeyValueStore _s;
        readonly string _p;
        readonly float[] _spoilAcc = new float[Goods.Length], _saleAcc = new float[Goods.Length];

        public int Level { get; private set; }
        public int Till { get; private set; }
        public readonly int[] Stock = new int[Goods.Length];
        /// <summary>Наценка в процентах к честной цене: −20…+40.</summary>
        public readonly int[] Markup = new int[Goods.Length];
        /// <summary>Время года 0..3 (−1 — без сезонов): ставит игра.</summary>
        public int Season { get; set; } = -1;
        /// <summary>Продано: номер товара и сколько.</summary>
        public event Action<int, int> Sold;
        public int SoldTotal { get; private set; }
        public int SpoiledTotal { get; private set; }

        public StallBusiness(IKeyValueStore store, string prefix = "posht.")
        {
            _s = store; _p = prefix + "stall.";
            Level = store.GetInt(_p + "level", 0);
            Till = store.GetInt(_p + "till", 0);
            for (int i = 0; i < Goods.Length; i++) { Stock[i] = store.GetInt(_p + "stock" + i, 0); Markup[i] = store.GetInt(_p + "markup" + i, 0); }
        }

        public int Used { get { int n = 0; foreach (var v in Stock) n += v; return n; } }
        /// <summary>Место с учётом кладовой соседа.</summary>
        public int Room => Level == 0 ? 0 : Capacity[Level] + ExtraRoom;
        public int Free => Room - Used;
        /// <summary>Награды уровней, уважения и сюжета: ставит игра (App/Career).</summary>
        public int ExtraRoom { get; set; }
        public float Discount { get; set; }
        public float SpoilBonus { get; set; } = 1f;
        public float TrafficBonus { get; set; } = 1f;

        /// <summary>Цена единицы на оптовке для этого хозяина: час, сезон, скидка, доставка.</summary>
        public int UnitPrice(int good, float minutes, float fee = 1f) => (int)Math.Round(BuyPrice(good, minutes, Season) * (1f - Discount) * fee / 100.0) * 100;
        public bool CanStock(PlayerProgress p, int good) => Level > 0 && p.Level >= Goods[good].MinLevel && SeasonMarket.OnSale(Goods[good], Season);

        /// <summary>Разгрузить привезённое: сколько влезло.</summary>
        public int AddStock(int good, int units)
        {
            int n = Math.Max(0, Math.Min(units, Free));
            if (n > 0) { Stock[good] += n; Save(); }
            return n;
        }

        /// <summary>Продать с рук после торга: деньги сразу хозяину.</summary>
        public int SellByHand(PlayerProgress p, int good, int count, int unitPrice)
        {
            int n = Math.Min(count, Stock[good]);
            if (n <= 0) return 0;
            Stock[good] -= n; SoldTotal += n; Save();
            p.AddMoney(n * unitPrice); Sold?.Invoke(good, n);
            return n * unitPrice;
        }
        public int NextPrice => Level < 3 ? LevelPrice[Level] : 0;

        public static int BuyPrice(int good, float minutes, int season = -1) => (int)Math.Round(Goods[good].Wholesale * BazaarClock.WholesaleFactor(minutes) * SeasonMarket.WholesaleFactor(Goods[good], season) / 100.0) * 100;
        public int SellPrice(int good) => (int)Math.Round(Goods[good].Retail * (100 + Markup[good]) / 100.0 / 100.0) * 100;

        public bool Upgrade(PlayerProgress p)
        {
            if (Level >= 3 || !p.TrySpend(LevelPrice[Level])) return false;
            Level++; Save();
            return true;
        }

        /// <summary>Сколько реально купил (хватило денег и места).</summary>
        public int Buy(PlayerProgress p, int good, int count, float minutes, float fee = 1f)
        {
            if (!CanStock(p, good)) return 0;
            int price = UnitPrice(good, minutes, fee);
            int n = Math.Min(count, Math.Min(Free, price > 0 ? p.Money / price : 0));
            if (n <= 0 || !p.TrySpend(n * price)) return 0;
            Stock[good] += n; Save();
            return n;
        }

        public void ChangeMarkup(int good, int delta) { Markup[good] = Math.Min(40, Math.Max(-20, Markup[good] + delta)); Save(); }

        /// <summary>Спрос от цены: дешевле — берут охотнее, +40% — почти никто.</summary>
        public static float PriceFactor(int markup) => (float)Math.Exp(-markup / 22.0);

        /// <summary>Прошло hours игровых часов. respect приводит покупателей. Возвращает число продаж.</summary>
        public int Tick(float hours, float minutes, int respect)
        {
            if (Level == 0 || hours <= 0f) return 0;
            int sold = 0; bool dirty = false;
            float crowd = BazaarClock.RowsOpen(minutes) ? BazaarClock.CrowdFactor(minutes) * SeasonMarket.CrowdFactor(Season) : 0f;
            for (int i = 0; i < Goods.Length; i++)
            {
                if (Stock[i] <= 0) { _saleAcc[i] = 0f; continue; }
                _spoilAcc[i] += Stock[i] * Goods[i].SpoilPerHour * SeasonMarket.SpoilFactor(Season) * SpoilBonus * hours;
                int bad = Math.Min(Stock[i], (int)_spoilAcc[i]);
                if (bad > 0) { _spoilAcc[i] -= bad; Stock[i] -= bad; SpoiledTotal += bad; dirty = true; }
                _saleAcc[i] += Goods[i].Demand * SeasonMarket.DemandFactor(Goods[i], Season) * Traffic[Level] * TrafficBonus * crowd * PriceFactor(Markup[i]) * (1f + Math.Min(40, Math.Max(0, respect)) * 0.01f) * hours;
                int n = Math.Min(Stock[i], (int)_saleAcc[i]);
                if (n <= 0) continue;
                _saleAcc[i] -= n; Stock[i] -= n; Till += n * SellPrice(i); sold += n; SoldTotal += n; dirty = true; Sold?.Invoke(i, n);
            }
            if (dirty) Save();
            return sold;
        }

        public int Collect(PlayerProgress p)
        {
            int t = Till;
            if (t <= 0) return 0;
            Till = 0; Save(); p.AddMoney(t);
            return t;
        }

        void Save()
        {
            _s.SetInt(_p + "level", Level); _s.SetInt(_p + "till", Till);
            for (int i = 0; i < Goods.Length; i++) { _s.SetInt(_p + "stock" + i, Stock[i]); _s.SetInt(_p + "markup" + i, Markup[i]); }
            _s.Save();
        }

        public void Reset() { Level = 0; Till = 0; Array.Clear(Stock, 0, Stock.Length); Array.Clear(Markup, 0, Markup.Length); Save(); }
    }

    /// <summary>Улучшения тачки: колёса (легче катится), рессоры (мягче), борта (груз не сползает). По три ступени.</summary>
    public sealed class CartUpgrades
    {
        public enum Part { Wheels, Springs, Sides }
        public static readonly string[] Names = { "Колёса на подшипниках", "Рессоры", "Высокие борта" };
        public static readonly string[] Blurbs = { "Тачка легче катится и меньше тормозит с грузом.", "Мягче на бордюрах: дыни не подпрыгивают.", "Груз не сползает на поворотах." };
        static readonly int[] Price = { 45_000, 120_000, 280_000 };

        readonly IKeyValueStore _s;
        readonly string _p;
        public event Action Changed;

        public CartUpgrades(IKeyValueStore store, string prefix = "posht.") { _s = store; _p = prefix + "cart."; }
        public int Level(Part part) => _s.GetInt(_p + part, 0);
        public int NextPrice(Part part) { int l = Level(part); return l >= 3 ? 0 : Price[l]; }
        public bool Buy(PlayerProgress p, Part part)
        {
            int l = Level(part);
            if (l >= 3 || !p.TrySpend(Price[l])) return false;
            _s.SetInt(_p + part, l + 1); _s.Save(); Changed?.Invoke();
            return true;
        }
        public void Reset() { foreach (Part p in Enum.GetValues(typeof(Part))) _s.SetInt(_p + p, 0); _s.Save(); }
    }
}
