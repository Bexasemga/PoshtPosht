using System;

namespace Posht.Gameplay.Economy
{
    /// <summary>
    /// Партия для своей лавки: собрал ящики на оптовке, заплатил, повёз сам. В ящике <see cref="CrateUnits"/> единицы товара.
    /// Помял ящик в дороге — часть товара пропала, и это свои деньги. Недовезённая партия (игру закрыли) возвращается деньгами. Чистая логика.
    /// </summary>
    public sealed class StockRun
    {
        public const int CrateUnits = 4;

        readonly IKeyValueStore _s;
        readonly string _p;
        readonly int[] _crates = new int[StallBusiness.Goods.Length];
        readonly int[] _unitCost = new int[StallBusiness.Goods.Length];

        public StockRun(IKeyValueStore store, string prefix = "posht.") { _s = store; _p = prefix + "run."; Hauls = store.GetInt(_p + "hauls", 0); }

        /// <summary>Сколько партий привёз сам за всю игру.</summary>
        public int Hauls { get; private set; }
        /// <summary>Сколько денег уплачено за партию в пути.</summary>
        public int Paid { get; private set; }
        public int Crates { get { int n = 0; foreach (var c in _crates) n += c; return n; } }
        public int Units => Crates * CrateUnits;
        public int Of(int good) => _crates[good];

        /// <summary>Сколько ящиков берёт транспорт за раз.</summary>
        public static int Slots(TransportRef t, bool arava) => t switch { TransportRef.Donkey => arava ? 20 : 8, TransportRef.Van => 40, _ => 9 };

        /// <summary>Добавить ящики: не больше, чем влезет в транспорт (slots) и в лавку. Возвращает, сколько добавил.</summary>
        public int Add(StallBusiness biz, PlayerProgress p, int good, int count, int slots)
        {
            if (Paid > 0 || !biz.CanStock(p, good)) return 0;
            int n = Math.Min(count, Math.Min(slots - Crates, biz.Free / CrateUnits - Crates));
            if (n <= 0) return 0;
            _crates[good] += n;
            return n;
        }

        public void Clear() { Array.Clear(_crates, 0, _crates.Length); Paid = 0; }

        public int Cost(StallBusiness biz, float minutes, float fee = 1f)
        {
            int sum = 0;
            for (int i = 0; i < _crates.Length; i++) if (_crates[i] > 0) sum += _crates[i] * CrateUnits * biz.UnitPrice(i, minutes, fee);
            return sum;
        }

        /// <summary>Заплатить оптовику: дальше партия едет, а деньги уже потрачены.</summary>
        public bool Pay(StallBusiness biz, PlayerProgress p, float minutes)
        {
            int cost = Cost(biz, minutes);
            if (Crates == 0 || Paid > 0 || !p.TrySpend(cost)) return false;
            for (int i = 0; i < _crates.Length; i++) _unitCost[i] = biz.UnitPrice(i, minutes, 1f);
            Paid = cost; _s.SetInt(_p + "paid", Paid); _s.Save();
            return true;
        }

        /// <summary>Товар в ящике номер slot (ящики уложены по порядку товаров); −1 — такого ящика нет.</summary>
        public int GoodAt(int slot)
        {
            for (int i = 0; i < _crates.Length; i++) { if (slot < _crates[i]) return i; slot -= _crates[i]; }
            return -1;
        }

        /// <summary>Сколько единиц уцелело в ящике при состоянии 0..1: лёгкие толчки прощаются.</summary>
        public static int Survived(float condition) => (int)Math.Round(CrateUnits * Math.Min(1f, Math.Max(0f, condition) / 0.85f));

        /// <summary>Разгрузить у лавки. condition(номер ящика) — состояние 0..1, 0 — потерян. lost — сколько денег разбилось.</summary>
        public int Unload(StallBusiness biz, Func<int, float> condition, out int lost)
        {
            int got = 0, total = Crates; lost = 0;
            for (int s = 0; s < total; s++)
            {
                int g = GoodAt(s), n = biz.AddStock(g, Survived(condition(s)));
                got += n; lost += (CrateUnits - n) * _unitCost[g];
            }
            Hauls++; _s.SetInt(_p + "hauls", Hauls);
            Close();
            return got;
        }

        /// <summary>Бросить партию в пути: оптовик забирает товар за полцены.</summary>
        public int Abandon(PlayerProgress p) { int back = Paid / 200 * 100; Close(); p.AddMoney(back); return back; }

        /// <summary>Игру закрыли с партией в пути — вернуть деньги целиком.</summary>
        public int Recover(PlayerProgress p)
        {
            int back = _s.GetInt(_p + "paid", 0);
            if (back <= 0) return 0;
            Close(); p.AddMoney(back);
            return back;
        }

        void Close() { Clear(); _s.SetInt(_p + "paid", 0); _s.Save(); }
        public void Reset() { Hauls = 0; _s.SetInt(_p + "hauls", 0); Close(); }

        /// <summary>Опыт за свою партию: важно довезти целым.</summary>
        public static int Xp(int stars) => 15 + 15 * Math.Max(0, stars);
        /// <summary>Звёзды партии: 3 — всё цело, 2 — от 80 %, 1 — хоть что-то.</summary>
        public static int Stars(int got, int units) => got <= 0 || units <= 0 ? 0 : got >= units ? 3 : got * 10 >= units * 8 ? 2 : 1;
    }

    /// <summary>Ход хозяина лавки в торге с покупателем.</summary>
    public enum SellMove { Hold, Soften, Praise }

    /// <summary>
    /// Покупатель у прилавка: хочет несколько штук и называет свою цену, у него есть скрытый предел и терпение.
    /// Держишь цену — он подтягивается, но злится; уступаешь — довольнее; похвала товара один раз поднимает предел. Чистая логика.
    /// </summary>
    public sealed class BuyerSession
    {
        public const int MaxPatience = 4;
        readonly Random _rng;
        readonly float _limit0;
        float _limit;

        public int Good { get; }
        public int Count { get; }
        public int Ask { get; private set; }
        public int Offer { get; private set; }
        public int Limit => Round(_limit);
        public int Patience { get; private set; }
        public bool Praised { get; private set; }
        public bool Agreed { get; private set; }
        public bool Left => Patience <= 0 && !Agreed;
        public string Line { get; private set; }

        public BuyerSession(int seed, int good, int count, int price, int respect)
        {
            _rng = new Random(seed); Good = good; Count = count; Ask = price;
            float honest = StallBusiness.Goods[good].Retail;
            _limit0 = _limit = honest * (0.92f + 0.30f * (float)_rng.NextDouble() + Math.Min(30, Math.Max(0, respect)) * 0.003f);
            Offer = Math.Min(Ask, Round(_limit * (0.70f + 0.10f * (float)_rng.NextDouble())));
            Patience = 3 + (_rng.NextDouble() < 0.4 ? 1 : 0);
            Line = Pick(Hello);
            Check();
        }

        public void Play(SellMove m)
        {
            if (Agreed || Left) return;
            switch (m)
            {
                case SellMove.Hold: Up(0.55f); Patience--; Line = Pick(Patience <= 1 ? Tired : Dear); break;
                case SellMove.Soften: Ask = Math.Max(Offer, Round(Ask * 0.94f)); Up(0.4f); Line = Pick(Nice); break;
                default:
                    if (Praised) { Patience--; Line = Pick(Enough); }
                    else { Praised = true; _limit += _limit0 * 0.05f; Up(0.35f); Patience = Math.Min(MaxPatience, Patience + 1); Line = Pick(Tasty); }
                    break;
            }
            Check();
            if (Left) Line = Pick(Bye);
        }

        void Up(float k) { float top = Math.Min(_limit, Ask); if (top > Offer) Offer = Math.Min(Ask, Round(Offer + (top - Offer) * k)); }
        void Check() { if (Offer >= Ask * 0.985f) { Offer = Ask; Agreed = true; Line = Pick(Deal); } }
        static int Round(float v) => (int)Math.Round(v / 100f) * 100;
        string Pick(string[] a) => a[_rng.Next(a.Length)];

        static readonly string[] Hello = { "Ассалому алейкум! Почём отдашь?", "Хороший товар. А цена хорошая будет?", "Возьму сразу несколько, если уступишь." };
        static readonly string[] Dear = { "Дорого! В соседнем ряду дешевле.", "Э, хозяин, побойся людей!", "Чуть добавлю. Но и ты уступи." };
        static readonly string[] Tired = { "Последнее слово. Дальше ухожу!", "Мне ещё полбазара обойти. Решай!" };
        static readonly string[] Nice = { "Вот это разговор!", "Уже ближе. Ещё немного?" };
        static readonly string[] Tasty = { "М-м, пахнет и правда хорошо.", "Попробовал — сладко! Ладно, добавлю." };
        static readonly string[] Enough = { "Хвалить все умеют. Цену говори!" };
        static readonly string[] Deal = { "По рукам! Барака топинг!", "Хоп, беру. Приду ещё!" };
        static readonly string[] Bye = { "Нет, хозяин. Пойду дальше.", "Базар большой, найду дешевле." };
    }
}
