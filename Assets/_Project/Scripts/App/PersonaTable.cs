namespace Posht.App
{
    /// <summary>Поручения постоянных персонажей: собирает scratch-таблица, правится и руками. Русский текст — ключ для Resources/Loc/strings.txt.</summary>
    public static class PersonaTable
    {
        public enum Kind { Carry, Cook }
        public enum Thing { None, Flour, Coal, Basket, Hook, Shoes, Lantern, Teapot, Bundle }

        /// <summary>From и To — персонаж или место (см. Personas.Where); Seconds — срок, 0 — без срока.</summary>
        public sealed class Step
        {
            public string Title, Ask, Task, Reply, From, To; public Kind Kind; public Thing Thing; public Dish Dish; public float Seconds; public int Pay;
        }

        public sealed class Persona { public string Id, Name; public Step[] Steps; }

        public static readonly Persona[] All =
        {
            new() { Id = "baker", Name = "Тохир-ака, пекарь", Steps = new Step[]
            {
                new() { Title = "Мука с утра", Kind = Kind.Carry, Thing = Thing.Flour, From = "flour", To = "baker", Seconds = 0f, Pay = 6000,
                    Ask = "Ука, ты вовремя! Тандыр горячий, а мука кончилась. Мешок ждёт у ряда еды — принеси, а?",
                    Task = "Принеси мешок муки в нонвойхону",
                    Reply = "Вот это плечи! Садись, отдышись. Лепёшка с меня." },
                new() { Title = "Первая партия", Kind = Kind.Cook, Dish = Dish.Bread, From = "", To = "baker", Seconds = 0f, Pay = 8000,
                    Ask = "Мой помощник проспал. Встань к тандыру: лепёшку на стенку, жди румянца — и снимай. Покажи, на что способен!",
                    Task = "Испеки лепёшки хотя бы на две звезды",
                    Reply = "Румяные, как закат над Чорсу! Рука у тебя лёгкая." },
                new() { Title = "Пока горячие", Kind = Kind.Carry, Thing = Thing.Basket, From = "baker", To = "elder", Seconds = 180f, Pay = 9000,
                    Ask = "Хошим-бобо в чайхане ест только горячие. Три минуты — и лепёшка уже не та. Бегом!",
                    Task = "Отнеси горячие лепёшки Хошим-бобо в чайхану",
                    Reply = "Ещё пар идёт! Рахмат, сынок, и Тохиру поклон." },
                new() { Title = "Новый крюк", Kind = Kind.Carry, Thing = Thing.Hook, From = "smith", To = "baker", Seconds = 0f, Pay = 15000,
                    Ask = "Крюк, которым я снимаю лепёшки, служил ещё отцу — и вчера треснул. Уста Карим выковал новый. Принеси его, и я покажу, что такое праздничный хлеб.",
                    Task = "Забери у кузнеца крюк и принеси пекарю",
                    Reply = "Легла в руку, как отцовский. Смотри: этот стол с праздничным хлебом — в твою честь. Он теперь всегда здесь." },
            } },
            new() { Id = "smith", Name = "Уста Карим, кузнец", Steps = new Step[]
            {
                new() { Title = "Уголь для горна", Kind = Kind.Carry, Thing = Thing.Coal, From = "coal", To = "smith", Seconds = 0f, Pay = 6000,
                    Ask = "Горн остывает, а бросить молот не могу. Мешок угля оставили у нонвойхоны. Дотащишь?",
                    Task = "Принеси мешок угля в кузницу",
                    Reply = "Слышишь, как загудело? Это горн тебе спасибо говорит." },
                new() { Title = "Подковы на удачу", Kind = Kind.Carry, Thing = Thing.Shoes, From = "smith", To = "donkey", Seconds = 0f, Pay = 8000,
                    Ask = "Семь подков для ишаков у фруктовых рядов. Неси осторожно: говорят, уронишь — удача убежит.",
                    Task = "Отнеси подковы к стоянке ишака",
                    Reply = "Подковы на месте. Теперь ишаки цокают в такт дойре!" },
                new() { Title = "Обед для кузницы", Kind = Kind.Cook, Dish = Dish.Kebab, From = "", To = "smith", Seconds = 0f, Pay = 9000,
                    Ask = "Подмастерья машут молотами с рассвета. Пожарь им шашлык как следует: снаружи корочка, внутри сок.",
                    Task = "Пожарь шашлык хотя бы на две звезды",
                    Reply = "Съели — и молчат. У кузнецов это высшая похвала!" },
                new() { Title = "Фонарь для чайханы", Kind = Kind.Carry, Thing = Thing.Lantern, From = "smith", To = "elder", Seconds = 0f, Pay = 15000,
                    Ask = "Сорок вечеров ковал этот фонарь для Хошим-бобо: он учил меня читать. Донеси бережно — и такие же я поставлю у кузницы, чтобы ты видел дорогу.",
                    Task = "Отнеси фонарь Хошим-бобо в чайхану",
                    Reply = "Карим… Мальчишка, который путал буквы. Какая работа! Скажи ему: горит ярче звёзд." },
            } },
            new() { Id = "elder", Name = "Хошим-бобо", Steps = new Step[]
            {
                new() { Title = "Чайник с историей", Kind = Kind.Carry, Thing = Thing.Teapot, From = "elder", To = "smith", Seconds = 0f, Pay = 7000,
                    Ask = "Из этого чайника пил ещё мой дед. Носик шатается. Отнеси кузнецу, только не беги: ему сто лет, а мне и того больше кажется.",
                    Task = "Отнеси чайник кузнецу",
                    Reply = "Знаю этот чайник! За ним я мальчишкой слушал сказки. Починю к вечеру." },
                new() { Title = "Чай без чайника", Kind = Kind.Carry, Thing = Thing.Teapot, From = "smith", To = "elder", Seconds = 0f, Pay = 8000,
                    Ask = "Карим прислал сказать: готово! Без своего чайника чай — просто горячая вода. Принеси его, сынок.",
                    Task = "Забери чайник у кузнеца и принеси в чайхану",
                    Reply = "Ни капли мимо! Садись, расскажу, как этот базар стоял без купола, под одним небом." },
                new() { Title = "Плов для правнучки", Kind = Kind.Cook, Dish = Dish.Plov, From = "", To = "elder", Seconds = 0f, Pay = 10000,
                    Ask = "Правнучка моя замуж выходит! Повар просит помощи у казана. Секрет простой: лук до золота, морковь не ломай, рис не торопи.",
                    Task = "Приготовь свадебный плов хотя бы на две звезды",
                    Reply = "Рис к рису, как гости за столом! Дед мой сказал бы: этот человек умеет ждать." },
                new() { Title = "Подарок невесте", Kind = Kind.Carry, Thing = Thing.Bundle, From = "elder", To = "feast", Seconds = 0f, Pay = 20000,
                    Ask = "В этом узле — шёлк, который моя Зухра хранила пятьдесят лет. Отнеси на свадебную площадку. Самому мне не дойти: ноги старые, а сердце там.",
                    Task = "Отнеси узел с подарком на свадебную площадку",
                    Reply = "Невеста плакала от счастья. Хошим-бобо накрыл для тебя дастархан у чайханы: приходи в любой день." },
            } },
        };
    }
}
