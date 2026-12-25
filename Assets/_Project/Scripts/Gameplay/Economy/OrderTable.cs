namespace Posht.Gameplay.Economy
{
    /// <summary>
    /// Заказ: кто даёт, кому везти, что и сколько, каким транспортом. Точки (откуда/куда) — имена,
    /// координаты им даёт сцена (App/OrderSpots). Чистые данные.
    /// </summary>
    public sealed class OrderDef
    {
        public int Index;
        public string Title;
        public string Giver;          // продавец, который даёт заказ
        public string Customer;       // кому везём
        public string GiverSpot;      // где стоит продавец (там же старт)
        public string TargetSpot;     // куда везти
        public string Goods;          // «дыня», «мешок специй»
        public string GoodsPlural;    // «дынь», «мешков специй»
        public string GoodsFew;       // 2–4: «дыни», «мешка специй»

        /// <summary>«9 дынь», «4 мешка специй», «1 дыня».</summary>
        public string Amount
        {
            get
            {
                int n = Units % 100, d = n % 10;
                string w = n is >= 11 and <= 14 ? GoodsPlural : d == 1 ? Goods : d is >= 2 and <= 4 ? (GoodsFew ?? GoodsPlural) : GoodsPlural;
                return $"{Units} {w}";
            }
        }
        public int Units;
        public int WholesalePrice;    // за единицу — для штрафа за потерю
        public OrderKind Kind;
        public TransportRef Transport;
        /// <summary>Транспорт дают на время (свой не нужен): уровень 3 — ишак Карим-аки.</summary>
        public bool LentTransport;
        /// <summary>Груз тает в пути (лёд): состояние падает со временем.</summary>
        public bool Melts;
        public string Intro;          // реплика продавца при выдаче
        public string Thanks;         // реплика покупателя
        /// <summary>Своя партия с оптовки в свою лавку: никто не платит, потерянное — свои деньги.</summary>
        public bool OwnStall;
        /// <summary>Как выглядит и ведёт себя груз на тачке.</summary>
        public CargoLook Look;
        public bool Tutorial => !OwnStall && Index < OrderTable.TutorialCount;
    }

    /// <summary>Вид груза на тачке: дыни, ящик, мешок, корзина с хлебом, посуда, шёлк.</summary>
    public enum CargoLook { Melon, Crate, Sack, Basket, Pottery, Silk }

    /// <summary>
    /// Таблица заказов: 3 учебных уровня вертикального среза (растущая сложность: близко → через толпу, хрупкое → на ишаке, срочно),
    /// дальше — бесконечные повторяемые заказы, которые становятся длиннее и используют купленный транспорт.
    /// </summary>
    public static class OrderTable
    {
        public const int TutorialCount = 3;
        public const int MelonWholesale = 8_000;
        public const int SpiceWholesale = 12_000;

        /// <summary>Точки сцены (их координаты знает App/OrderSpots).</summary>
        public static class Spots
        {
            public const string Metro = "metro";            // выход из метро, старт с тачкой
            public const string SaidStall = "said";         // прилавок Саид-аки у северного портала купола
            public const string FruitRows = "fruit";        // глубоко во фруктовых рядах
            public const string DonkeyPost = "donkey";      // где привязан ишак
            public const string Textiles = "textiles";      // ряды тканей (запад)
            public const string Dishes = "dishes";          // ряды посуды (юго-восток)
            public const string Bread = "bread";            // хлебные ряды (восток)
            public const string Wholesale = "wholesale";    // оптовка (северо-запад)
            public const string VanStreet = "vanstreet";    // улица у оптовки, где стоит микровэн
            public const string Kukeldash = "kukeldash";    // площадь у медресе (юг)
            public const string Crafts = "crafts";          // ряд ремесленников (восток)
            public const string Mahalla = "mahalla";        // ворота двора махалли (север)
            public const string Bakery = "bakery";          // нонвойхона (восток, за хлебными рядами)
            public const string FoodRow = "food";           // ряд уличной еды (юго-восток)
            public const string Domes = "domes";            // малые купола (запад)
            public const string MyStall = "mystall";        // своя лавка (место узнаёт App/MyStall)
        }

        public static OrderDef Get(int index, bool ownsDonkey = false, bool ownsArava = false, bool ownsVan = false, bool morning = false)
        {
            switch (index)
            {
                case 0:
                    return new OrderDef
                    {
                        Index = 0, Title = "Уровень 1 · Первая доставка", Giver = "Карим-ака", Customer = "Саид-ака",
                        GiverSpot = Spots.Metro, TargetSpot = Spots.SaidStall, Goods = "дыня", GoodsPlural = "дынь", GoodsFew = "дыни",
                        Units = 9, WholesalePrice = MelonWholesale, Kind = OrderKind.Normal, Transport = TransportRef.Cart,
                        Intro = "Ассалому алейкум, ука! Отвези эти 9 дынь Саид-аке — он торгует в куполе, в рядах. Шагом — дыни нежные, а внутри тесно!",
                        Thanks = "Молодец, ука! Вот твои деньги. Завтра приходи ещё.",
                    };
                case 1:
                    return new OrderDef
                    {
                        Index = 1, Title = "Уровень 2 · Сквозь толпу", Giver = "Карим-ака", Customer = "Нигора-хола",
                        GiverSpot = Spots.Metro, TargetSpot = Spots.FruitRows, Goods = "дыня", GoodsPlural = "дынь", GoodsFew = "дыни",
                        Units = 9, WholesalePrice = MelonWholesale, Kind = OrderKind.Fragile, Transport = TransportRef.Cart,
                        Intro = "Нигора-хола ждёт спелые дыни во фруктовых рядах. Там толпа — кричи «Пошт!», не толкай людей.",
                        Thanks = "Вой, какие дыни! Спасибо, болам.",
                    };
                case 2:
                    return new OrderDef
                    {
                        Index = 2, Title = "Уровень 3 · Срочно, на ишаке", Giver = "Карим-ака", Customer = "Анвар-ака",
                        GiverSpot = Spots.DonkeyPost, TargetSpot = Spots.Textiles, Goods = "мешок специй", GoodsPlural = "мешков специй", GoodsFew = "мешка специй",
                        Units = 4, WholesalePrice = SpiceWholesale, Kind = OrderKind.Urgent, Transport = TransportRef.Donkey, LentTransport = true,
                        Intro = "Анвар-ака в рядах тканей остался без зиры! Бери моего ишака, хурджун уже на нём. Быстро, но не гони по толпе.",
                        Thanks = "Вовремя, ука! Зира пахнет — значит, плов будет.",
                    };
            }
            return Generated(index, ownsDonkey, ownsArava, ownsVan, morning);
        }

        static readonly (string spot, string customer)[] CartTargets =
        {
            (Spots.SaidStall, "Саид-ака"), (Spots.FruitRows, "Нигора-хола"), (Spots.Bread, "Шерзод-тандирчи"),
            (Spots.Dishes, "Гончар Риштана"), (Spots.Textiles, "Анвар-ака"),
        };

        static readonly (string title, string giver, string customer, string spot, string one, string few, string many, int units, int price, OrderKind kind, bool melts, string intro, string thanks)[] Cargo =
        {
            ("Горячие лепёшки", "Шерзод-тандирчи", "Ҳасан-бобо", Spots.Kukeldash, "лепёшка", "лепёшки", "лепёшек", 40, 4_000, OrderKind.Urgent, false,
             "Лепёшки только из тандыра! Вези к чайхане, пока горячие.", "Ещё горячие! Рахмат, ука!"),
            ("Уголь для кузницы", "Карим-ака", "Уста Темир", Spots.Crafts, "мешок угля", "мешка угля", "мешков угля", 6, 5_000, OrderKind.Normal, false,
             "У кузнеца горн остывает! Шесть мешков угля — в ряд мастеров, за хлебными рядами.", "Слышишь звон? Это твой уголь работает. Рахмат!"),
            ("Бешик для внука", "Карим-ака", "Мавлюда-хола", Spots.Mahalla, "бешик", "бешика", "бешиков", 2, 90_000, OrderKind.Fragile, false,
             "У Мавлюды-холы внук родился! Два расписных бешика — во двор махалли. Не тряси, лак свежий.", "Ой, какая красота! Пусть малыш спит сладко. Рахмат, болам!"),
            ("Риштанские блюда", "Гончар Риштана", "Анвар-ака", Spots.Textiles, "блюдо", "блюда", "блюд", 12, 25_000, OrderKind.Fragile, false,
             "Двенадцать ляганов, кобальт по белому. Галопом нельзя — одни черепки привезёшь!", "Ни одной трещинки! Мастер ты, ука."),
            ("Ковры для свадьбы", "Анвар-ака", "Бахтиёр-ака", Spots.Kukeldash, "ковёр", "ковра", "ковров", 6, 60_000, OrderKind.Normal, false,
             "Ковры на свадьбу — самые красивые, хивинские. Не урони в пыль!", "Вот это ковры! Теперь и свадьба — свадьба."),
            ("Лёд тает!", "Карим-ака", "Нигора-хола", Spots.FruitRows, "кусок льда", "куска льда", "кусков льда", 8, 6_000, OrderKind.Urgent, true,
             "Лёд для шербета! Солнце не ждёт: чем дольше едешь, тем меньше привезёшь.", "Холодненький! Успел, ука."),
            ("Рис для ошпаза", "Карим-ака", "Ҳасан-бобо", Spots.FoodRow, "мешок риса", "мешка риса", "мешков риса", 5, 15_000, OrderKind.Normal, false,
             "В ряду еды казан уже греется, а рис кончился! Пять мешков девзиры — ошпазу.", "Девзира! Теперь плов будет как надо. Рахмат!"),
            ("Курага под купол", "Карим-ака", "Нигора-хола", Spots.Domes, "ящик кураги", "ящика кураги", "ящиков кураги", 6, 20_000, OrderKind.Normal, false,
             "Под малыми куполами ждут курагу. Шесть ящиков — не рассыпь по дороге!", "Сладкая, как мёд! Рахмат, болам."),
        };

        /// <summary>Утренние заказы нонвойхоны (до 10:00): хлеб развозят, пока горячий, муку везут к печам.</summary>
        static readonly (string title, string giver, string customer, string spot, string one, string few, string many, int units, int price, OrderKind kind, bool melts, string intro, string thanks)[] Morning =
        {
            ("Утренние лепёшки", "Шерзод-тандирчи", "Ҳасан-бобо", Spots.FoodRow, "лепёшка", "лепёшки", "лепёшек", 40, 4_000, OrderKind.Urgent, false,
             "Первая партия из тандыра! Вези в ряд еды, пока народ завтракать не сел.", "Горячие, хрустят! Рахмат, ука!"),
            ("Мука для нонвойхоны", "Карим-ака", "Шерзод-тандирчи", Spots.Bakery, "мешок муки", "мешка муки", "мешков муки", 6, 9_000, OrderKind.Normal, false,
             "У Шерзода тесто на исходе, а печи горячие. Шесть мешков муки — в нонвойхону!", "Успел до второй закладки! Держи лепёшку в дорогу."),
        };

        static readonly (string spot, string customer)[] DonkeyTargets =
        {
            (Spots.Textiles, "Анвар-ака"), (Spots.Dishes, "Гончар Риштана"), (Spots.Kukeldash, "Ҳасан-бобо"), (Spots.Bread, "Шерзод-тандирчи"), (Spots.Crafts, "Уста Темир"),
        };

        /// <summary>
        /// Повторяемые заказы после обучения: каждый третий — на машине (если куплена), каждый второй — на ишаке (если есть),
        /// иначе тачка. Чем дальше — тем чаще хрупкое и срочное.
        /// </summary>
        static OrderDef Generated(int index, bool ownsDonkey, bool ownsArava, bool ownsVan, bool morning)
        {
            int k = index - TutorialCount;
            var kind = (k % 4) switch { 1 => OrderKind.Fragile, 3 => OrderKind.Urgent, _ => OrderKind.Normal };
            if (ownsVan && k % 3 == 2)
                return new OrderDef
                {
                    Index = index, Title = $"Заказ {index + 1} · Свадебный котёл", Giver = "Бахтиёр-ака", Customer = "Ҳасан-бобо",
                    GiverSpot = Spots.VanStreet, TargetSpot = Spots.Kukeldash, Goods = "мешок риса", GoodsPlural = "мешков риса", GoodsFew = "мешка риса",
                    Units = 20, WholesalePrice = 15_000, Kind = OrderKind.Bulk, Transport = TransportRef.Van,
                    Intro = "Свадьба! 20 мешков риса к чайхане у Кукельдаша. Микровэн — по улице, в ряды не заезжай.",
                    Thanks = "Плов будет на всю махаллю! Рахмат!",
                };
            // особый груз на ишаке: каждый четвёртый заказ — хлеб, блюда, ковры, лёд (ишака дают, если своего нет)
            if (k % 4 == 2)
            {
                var c4 = morning ? Morning[(k / 4) % Morning.Length] : Cargo[(k / 4) % Cargo.Length];
                return new OrderDef
                {
                    Index = index, Title = $"Заказ {index + 1} · {c4.title}", Giver = c4.giver, Customer = c4.customer,
                    GiverSpot = Spots.DonkeyPost, TargetSpot = c4.spot, Goods = c4.one, GoodsPlural = c4.many, GoodsFew = c4.few,
                    Units = c4.units, WholesalePrice = c4.price, Kind = c4.kind, Transport = TransportRef.Donkey, LentTransport = !ownsDonkey && !ownsArava,
                    Melts = c4.melts, Intro = c4.intro, Thanks = c4.thanks,
                };
            }
            if ((ownsDonkey || ownsArava) && k % 2 == 1)
            {
                var t = DonkeyTargets[(k / 2) % DonkeyTargets.Length];
                int units = ownsArava ? 12 : 4;
                return new OrderDef
                {
                    Index = index, Title = $"Заказ {index + 1} · {(ownsArava ? "На араве" : "На ишаке")}", Giver = "Карим-ака", Customer = t.customer,
                    GiverSpot = Spots.DonkeyPost, TargetSpot = t.spot, Goods = "мешок", GoodsPlural = "мешков", GoodsFew = "мешка",
                    Units = units, WholesalePrice = SpiceWholesale, Kind = kind, Transport = TransportRef.Donkey,
                    Intro = $"{t.customer} ждёт {units} мешков. Садись на ишака и вези!",
                    Thanks = "Рахмат, ука!",
                };
            }
            var c = CartTargets[k % CartTargets.Length];
            return new OrderDef
            {
                Index = index, Title = $"Заказ {index + 1} · Тачка", Giver = "Карим-ака", Customer = c.customer,
                GiverSpot = Spots.Metro, TargetSpot = c.spot, Goods = "дыня", GoodsPlural = "дынь", GoodsFew = "дыни",
                Units = 9, WholesalePrice = MelonWholesale, Kind = kind, Transport = TransportRef.Cart,
                Intro = kind == OrderKind.Fragile ? $"Спелые дыни для: {c.customer}. Не растряси!"
                      : kind == OrderKind.Urgent ? $"Срочно! {c.customer} ждёт дыни." : $"9 дынь — {c.customer}.",
                Thanks = "Рахмат!",
            };
        }
    }
}
