using System;
using Posht.Gameplay.Economy;
using Posht.Gameplay.NPC;
using Posht.UI;

namespace Posht.App
{
    /// <summary>
    /// Торг на карточке заказа: после обучения — разговор в несколько ходов (<see cref="HaggleSession"/>): просишь +10% или +25%, хвалишь товар,
    /// делаешь вид, что уходишь. У продавца терпение (чашки чая на карточке) и настроение — его видно по лицу на портрете.
    /// Кончилось терпение — заказ пропал. Старый одношаговый торг (<see cref="Haggle"/>) остаётся для автопрогона.
    /// </summary>
    public sealed class OrderHaggle
    {
        readonly ChorsuOrders _o;
        readonly System.Random _rng = new();
        /// <summary>Подмена броска (smoke): 0 — продавец согласен, 0.99 — отказ.</summary>
        public Func<double> Roll;
        public int Attempts { get; private set; }
        public int Agreed { get; private set; }
        public string LastLine { get; private set; }
        public HaggleSession Session { get; private set; }

        OrderHaggle(ChorsuOrders o) => _o = o;

        public static OrderHaggle Install(ChorsuOrders orders)
        {
            var h = new OrderHaggle(orders);
            orders.CustomOffer = h.Offer;
            return h;
        }

        bool Offer(OrderDef order)
        {
            if (order.Tutorial) return false; // в обучении без торга
            Session = new HaggleSession(_rng.Next(), _o.Progress.Level, _o.Progress.Respect);
            Show(order.Intro);
            return true;
        }

        void Show(string line)
        {
            var order = _o.Order; var s = Session;
            string cups = new string('●', Math.Max(0, s.Patience)) + new string('○', Math.Max(0, HaggleSession.MaxPatience - s.Patience));
            string price = s.Bonus > 0.001f ? $" · цена +{s.Bonus * 100f:0}%" : "";
            string body = $"{order.Giver}: «{line}»\nТерпение {cups}{price}";
            if (s.Over)
            {
                _o.Ui.ShowOffer(order.Title, body, "Заказ ушёл другому возчику.", ("ДРУГОЙ ЗАКАЗ", UiSkin.Blue, () => _o.Skip()));
                return;
            }
            _o.Ui.ShowOffer(order.Title, body, _o.OfferDetails(order, s.Multiplier),
                ("ПО РУКАМ!", UiSkin.Leaf, () => _o.Accept()),
                ("ПРОШУ +10%", UiSkin.Blue, () => Play(HaggleMove.Ask10)),
                ("ПРОШУ +25%", UiSkin.Brick, () => Play(HaggleMove.Ask25)),
                ("ПОХВАЛИТЬ", UiSkin.Teal, () => Play(HaggleMove.Praise)),
                ("УЙТИ…", new UnityEngine.Color(0.35f, 0.36f, 0.42f), () => Play(HaggleMove.WalkAway)));
        }

        public void Play(HaggleMove move)
        {
            if (Session == null || _o.State != ChorsuOrders.Phase.Offer) return;
            float before = Session.Bonus;
            Session.Play(move);
            Attempts++;
            if (Session.Bonus > before) Agreed++;
            LastLine = Session.Line;
            _o.PriceMultiplier = Session.Multiplier;
            var face = _o.Giver ? _o.Giver.GetComponentInChildren<FaceAnimator>() : null;
            if (face)
            {
                PeopleSound.Word(face, Session.Mood != HaggleMood.Gone, Session.Mood switch { HaggleMood.Friendly => new[] { "mayli", "xop", "ha" }, HaggleMood.Annoyed => new[] { "obbo", "ey" }, HaggleMood.Angry or HaggleMood.Gone => new[] { "yoqyoq" }, _ => new[] { "obbo", "ha", "voy" } });
                face.Speak(2.2f);
                face.Express(Session.Mood switch
                {
                    HaggleMood.Friendly => FaceAnimator.Mood.Smile, HaggleMood.Annoyed => FaceAnimator.Mood.Sad,
                    HaggleMood.Angry or HaggleMood.Gone => FaceAnimator.Mood.Angry, _ => FaceAnimator.Mood.Surprise,
                }, 6f);
            }
            Show(Session.Line);
        }

        public void Ask(HaggleAsk ask)
        {
            var order = _o.Order;
            if (order == null || _o.State != ChorsuOrders.Phase.Offer) return;
            Attempts++;
            double roll = Roll?.Invoke() ?? _rng.NextDouble();
            _o.PriceMultiplier = Haggle.Resolve(ask, roll, _o.Progress.Level, out bool agreed);
            if (agreed) Agreed++;
            LastLine = Haggle.Line(agreed, Attempts + order.Index);
            string price = agreed ? $"Цена +{(_o.PriceMultiplier - 1f) * 100f:0}%" : $"Цена −{(1f - _o.PriceMultiplier) * 100f:0}%";
            if (agreed)
                _o.Ui.ShowOffer(order.Title, $"{order.Giver}: «{LastLine}»\n{price}", _o.OfferDetails(order, _o.PriceMultiplier),
                    ("ВЗЯТЬ ЗАКАЗ", OrderUi.Green, () => _o.Accept()));
            else
                _o.Ui.ShowOffer(order.Title, $"{order.Giver}: «{LastLine}»\n{price}", _o.OfferDetails(order, _o.PriceMultiplier),
                    ("ВЗЯТЬ ЗАКАЗ", OrderUi.Green, () => _o.Accept()),
                    ("ДРУГОЙ ЗАКАЗ", OrderUi.Blue, () => _o.Skip()));
        }
    }
}
