using System;

namespace Posht.Gameplay.Economy
{
    /// <summary>Хранилище «ключ → число» (на устройстве — PlayerPrefs; в тестах — словарь).</summary>
    public interface IKeyValueStore
    {
        int GetInt(string key, int fallback);
        void SetInt(string key, int value);
        void Save();
    }

    /// <summary>Транспорт, который покупает игрок (лестница GDD 0.2: ишак → ишак с аравой → микровэн).</summary>
    public enum OwnedTransport { Donkey, Arava, Van }

    /// <summary>
    /// Прогресс игрока: кошелёк (сумы), опыт и уровень, пройденные заказы, лучшие звёзды учебных уровней, купленный транспорт.
    /// Всё сохраняется между запусками через <see cref="IKeyValueStore"/>. Чистая логика.
    /// </summary>
    public sealed class PlayerProgress
    {
        /// <summary>Стартовый капитал героя (GDD 2.1).</summary>
        public const int StartMoney = 20_000;

        /// <summary>Порог опыта для уровней 1–20 (GDD 1.4).</summary>
        public static readonly int[] XpForLevel =
            { 0, 100, 250, 450, 1000, 1700, 2600, 4500, 5600, 7000, 8600, 10400, 12400, 14600, 17000, 19600, 22400, 25400, 28600, 32000 };

        readonly IKeyValueStore _store;
        readonly string _p;

        public int Money { get; private set; }
        public int Xp { get; private set; }
        public int Respect { get; private set; }
        /// <summary>Сколько заказов выполнено (следующий заказ — Orders.Get(Completed)).</summary>
        public int Completed { get; private set; }
        public event Action Changed;

        public PlayerProgress(IKeyValueStore store, string prefix = "posht.")
        {
            _store = store;
            _p = prefix;
            Money = store.GetInt(_p + "money", StartMoney);
            Xp = store.GetInt(_p + "xp", 0);
            Respect = store.GetInt(_p + "respect", 0);
            Completed = store.GetInt(_p + "completed", 0);
        }

        public int Level => LevelFor(Xp);

        public static int LevelFor(int xp)
        {
            int lvl = 1;
            for (int i = 1; i < XpForLevel.Length; i++) if (xp >= XpForLevel[i]) lvl = i + 1;
            return lvl;
        }

        /// <summary>Доля пути до следующего уровня, 0..1.</summary>
        public float LevelProgress01
        {
            get
            {
                int l = Level;
                if (l >= XpForLevel.Length) return 1f;
                int a = XpForLevel[l - 1], b = XpForLevel[l];
                return (Xp - a) / (float)(b - a);
            }
        }

        /// <summary>Опыт за доставку: 30 + 15 за каждую звезду (в срезе заказы — единственный источник опыта).</summary>
        public static int XpForDelivery(int stars) => stars <= 0 ? 5 : 30 + 15 * stars;

        public int BestStars(int orderIndex) => _store.GetInt(_p + "stars." + orderIndex, 0);
        public bool Owns(OwnedTransport t) => _store.GetInt(_p + "own." + t, 0) == 1;

        /// <summary>Записать итог заказа: деньги, опыт, обрў, звёзды. Провал (0 звёзд) не двигает заказ вперёд.</summary>
        public void RecordOrder(int orderIndex, int stars, int pay, int bonusXp = 0)
        {
            Money += Math.Max(0, pay);
            Xp += XpForDelivery(stars) + Math.Max(0, bonusXp);
            Respect = Math.Max(0, Respect + (stars >= 3 ? 2 : stars >= 2 ? 1 : stars == 0 ? -1 : 0));
            if (stars > BestStars(orderIndex)) _store.SetInt(_p + "stars." + orderIndex, stars);
            if (stars > 0 && orderIndex >= Completed) Completed = orderIndex + 1;     // «другой заказ» пропустил номер — счёт идёт от сданного
            Persist();
        }

        public bool CanAfford(int price) => Money >= price;

        public bool TrySpend(int price)
        {
            if (price < 0 || Money < price) return false;
            Money -= price;
            Persist();
            return true;
        }

        public void Grant(OwnedTransport t)
        {
            _store.SetInt(_p + "own." + t, 1);
            Persist();
        }

        /// <summary>Деньги вне заказов: касса, премии, награды.</summary>
        public void AddMoney(int v)
        {
            Money = Math.Max(0, Money + v);
            Persist();
        }

        /// <summary>Обрў: за помощь людям и большие дела.</summary>
        public void AddRespect(int v)
        {
            Respect = Math.Max(0, Respect + v);
            Persist();
        }

        /// <summary>Опыт за дела вне заказов: поручения, готовка, своя лавка, большие цели.</summary>
        public void AddXp(int v)
        {
            Xp = Math.Max(0, Xp + v);
            Persist();
        }

        /// <summary>Отладка/смоук: начать заново.</summary>
        public void ResetAll()
        {
            Money = StartMoney; Xp = 0; Respect = 0; Completed = 0;
            for (int i = 0; i < 64; i++) _store.SetInt(_p + "stars." + i, 0);
            foreach (OwnedTransport t in Enum.GetValues(typeof(OwnedTransport))) _store.SetInt(_p + "own." + t, 0);
            Persist();
        }

        void Persist()
        {
            _store.SetInt(_p + "money", Money);
            _store.SetInt(_p + "xp", Xp);
            _store.SetInt(_p + "respect", Respect);
            _store.SetInt(_p + "completed", Completed);
            _store.Save();
            Changed?.Invoke();
        }

        /// <summary>Сумма с пробелами-разделителями: «287 450 сум» (GDD 2.1).</summary>
        public static string FormatSum(int v)
        {
            var s = Math.Abs(v).ToString();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && (s.Length - i) % 3 == 0) sb.Append(' ');
                sb.Append(s[i]);
            }
            return (v < 0 ? "−" : "") + sb + " сум";
        }
    }
}
