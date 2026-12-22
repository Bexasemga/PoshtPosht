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
    }

    /// <summary>
    /// Своя лавка: покупаешь партию на оптовке за свои деньги, ставишь цену, прохожие берут; что не продал — портится.
    /// Уровень лавки: больше места и покупателей. Деньги копятся в кассе, их забирает хозяин. Чистая логика, время — игровые часы.
    /// </summary>
    public sealed class StallBusiness
    {
        public static readonly TradeGood[] Goods =
        {
            new() { Id = "melon", Name = "Дыни", Unit = "шт", Wholesale = 8_000, Retail = 14_000, SpoilPerHour = 0.02f, Demand = 6f, MinLevel = 1 },
            new() { Id = "greens", Name = "Зелень", Unit = "пучок", Wholesale = 1_500, Retail = 3_500, SpoilPerHour = 0.07f, Demand = 14f, MinLevel = 1 },
            new() { Id = "dried", Name = "Курага и изюм", Unit = "кг", Wholesale = 30_000, Retail = 45_000, SpoilPerHour = 0f, Demand = 3.2f, MinLevel = 3 },
            new() { Id = "spice", Name = "Специи", Unit = "кг", Wholesale = 55_000, Retail = 85_000, SpoilPerHour = 0f, Demand = 2.4f, MinLevel = 5 },
        };
        public static readonly int[] LevelPrice = { 60_000, 220_000, 650_000 };       // открыть, расширить, павильон
        public static readonly int[] Capacity = { 0, 40, 90, 200 };
        static readonly float[] Traffic = { 0f, 1f, 1.7f, 2.8f };

        readonly IKeyValueStore _s;
        readonly string _p;
        readonly float[] _spoilAcc = new float[4], _saleAcc = new float[4];

        public int Level { get; private set; }
        public int Till { get; private set; }
        public readonly int[] Stock = new int[4];
        /// <summary>Наценка в процентах к честной цене: −20…+40.</summary>
        public readonly int[] Markup = new int[4];
        public int SoldTotal { get; private set; }
        public int SpoiledTotal { get; private set; }

        public StallBusiness(IKeyValueStore store, string prefix = "posht.")
        {
            _s = store; _p = prefix + "stall.";
            Level = store.GetInt(_p + "level", 0);
            Till = store.GetInt(_p + "till", 0);
            for (int i = 0; i < 4; i++) { Stock[i] = store.GetInt(_p + "stock" + i, 0); Markup[i] = store.GetInt(_p + "markup" + i, 0); }
        }

        public int Used { get { int n = 0; foreach (var v in Stock) n += v; return n; } }
        public int Free => Capacity[Level] - Used;
        public int NextPrice => Level < 3 ? LevelPrice[Level] : 0;

        public static int BuyPrice(int good, float minutes) => (int)Math.Round(Goods[good].Wholesale * BazaarClock.WholesaleFactor(minutes) / 100.0) * 100;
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
            if (Level == 0 || p.Level < Goods[good].MinLevel) return 0;
            int price = (int)Math.Round(BuyPrice(good, minutes) * fee / 100.0) * 100;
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
            float crowd = BazaarClock.RowsOpen(minutes) ? BazaarClock.CrowdFactor(minutes) : 0f;
            for (int i = 0; i < 4; i++)
            {
                if (Stock[i] <= 0) { _saleAcc[i] = 0f; continue; }
                _spoilAcc[i] += Stock[i] * Goods[i].SpoilPerHour * hours;
                int bad = Math.Min(Stock[i], (int)_spoilAcc[i]);
                if (bad > 0) { _spoilAcc[i] -= bad; Stock[i] -= bad; SpoiledTotal += bad; dirty = true; }
                _saleAcc[i] += Goods[i].Demand * Traffic[Level] * crowd * PriceFactor(Markup[i]) * (1f + Math.Min(40, Math.Max(0, respect)) * 0.01f) * hours;
                int n = Math.Min(Stock[i], (int)_saleAcc[i]);
                if (n <= 0) continue;
                _saleAcc[i] -= n; Stock[i] -= n; Till += n * SellPrice(i); sold += n; SoldTotal += n; dirty = true;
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
            for (int i = 0; i < 4; i++) { _s.SetInt(_p + "stock" + i, Stock[i]); _s.SetInt(_p + "markup" + i, Markup[i]); }
            _s.Save();
        }

        public void Reset() { Level = 0; Till = 0; Array.Clear(Stock, 0, 4); Array.Clear(Markup, 0, 4); Save(); }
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
