using System;

namespace Posht.Gameplay.Economy
{
    /// <summary>Настроение продавца в торге — по нему лицо и реплики.</summary>
    public enum HaggleMood { Friendly, Thinking, Annoyed, Angry, Gone }

    /// <summary>Ход покупателя: назвать цену, похвалить (вернуть терпение), сделать вид, что уходишь.</summary>
    public enum HaggleMove { Ask10, Ask25, Praise, WalkAway }

    /// <summary>
    /// Торг за оплату в несколько ходов. У продавца скрытый потолок (сколько готов добавить) и терпение; цена растёт уступками навстречу.
    /// Просишь больше потолка — терпение тает, кончилось — «Кет!», заказ пропал. Похвала возвращает терпение один раз.
    /// Уход — блеф: если продавец ещё не дошёл до потолка, он окликнет и добавит; если дошёл — отпустит. Чистая логика.
    /// </summary>
    public sealed class HaggleSession
    {
        public const int MaxPatience = 5;

        readonly Random _rng;
        public float Ceiling { get; }
        public float Bonus { get; private set; }
        public int Patience { get; private set; }
        public int Moves { get; private set; }
        public HaggleMood Mood { get; private set; } = HaggleMood.Friendly;
        public bool Praised { get; private set; }
        public bool Bluffed { get; private set; }
        public string Line { get; private set; } = "";
        public bool Over => Mood == HaggleMood.Gone;
        public float Multiplier => 1f + Bonus;

        /// <summary>Уважение и уровень поднимают и потолок, и терпение.</summary>
        public HaggleSession(int seed, int level, int respect)
        {
            _rng = new Random(seed);
            float rep = Math.Min(10, Math.Max(0, level - 1)) * 0.012f + Math.Min(30, Math.Max(0, respect)) * 0.003f;
            Ceiling = 0.10f + (float)_rng.NextDouble() * 0.22f + rep;
            Patience = Math.Min(MaxPatience, 3 + (respect >= 10 ? 1 : 0) + (_rng.NextDouble() < 0.4 ? 1 : 0) + LevelPerks.Patience(level));
        }

        public void Play(HaggleMove move)
        {
            if (Over) return;
            Moves++;
            switch (move)
            {
                case HaggleMove.Praise:
                    if (Praised) { Patience--; Line = Pick(Flattered2); }
                    else { Praised = true; Patience = Math.Min(MaxPatience, Patience + 1); Line = Pick(Flattered); }
                    break;
                case HaggleMove.WalkAway:
                    if (!Bluffed && Bonus < Ceiling - 0.03f)
                    {
                        Bluffed = true;
                        Bonus = Math.Min(Ceiling, Bonus + 0.6f * (Ceiling - Bonus) + 0.02f);
                        Line = Pick(CallBack);
                    }
                    else { Mood = HaggleMood.Gone; Line = Pick(LetGo); return; }
                    break;
                default:
                    float want = Bonus + (move == HaggleMove.Ask10 ? 0.10f : 0.25f);
                    if (want <= Ceiling) { Bonus = want; Patience -= move == HaggleMove.Ask10 ? 0 : 1; Line = Pick(Agree); }
                    else
                    {
                        Bonus = Math.Min(Ceiling, Bonus + (Ceiling - Bonus) * 0.5f);     // уступает навстречу, но злится
                        Patience -= move == HaggleMove.Ask10 ? 1 : 2;
                        Line = Pick(Patience <= 1 ? Angry : Counter);
                    }
                    break;
            }
            Bonus = (float)Math.Round(Bonus, 2);
            Mood = Patience <= 0 ? HaggleMood.Gone : Patience == 1 ? HaggleMood.Angry : Patience == 2 ? HaggleMood.Annoyed
                 : Bonus > Ceiling * 0.6f ? HaggleMood.Thinking : HaggleMood.Friendly;
            if (Over) Line = Pick(Kicked);
        }

        string Pick(string[] a) => a[_rng.Next(a.Length)];

        static readonly string[] Agree = { "Хоп, договорились!", "Ладно, ука, накину.", "Ты умеешь говорить. Добавлю!" };
        static readonly string[] Counter = { "Э, так не пойдёт. Вот моя цена.", "Много просишь! Давай посередине.", "Мне детей кормить, ука. Чуть-чуть добавлю." };
        static readonly string[] Angry = { "Последняя цена! Не зли меня.", "Вой-бў, совесть есть?", "Ещё слово — и отдам другому!" };
        static readonly string[] Kicked = { "Кет! Найду другого возчика.", "Всё, базар окончен!", "Иди, иди. Без тебя довезут." };
        static readonly string[] Flattered = { "Ха-ха, рахмат! Хороший ты парень.", "Приятно слышать. Садись, выпей чаю." };
        static readonly string[] Flattered2 = { "Хватит льстить, говори цену.", "Слова сладкие, а дыни сами себя не довезут." };
        static readonly string[] CallBack = { "Эй, постой! Куда? Накину ещё!", "Ука, вернись! Договоримся!" };
        static readonly string[] LetGo = { "Ну и иди. Рынок большой.", "Хоп, не держу." };
    }
}
