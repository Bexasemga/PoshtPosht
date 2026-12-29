using System;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Economy;
using Posht.Gameplay.NPC;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Покупатели у своей лавки: пока хозяин рядом, время от времени подходит человек и торгуется (<see cref="BuyerSession"/>).
    /// Сторговался — деньги сразу в кошелёк; лавка без хозяина продаёт сама, но без торга и в кассу.
    /// </summary>
    public sealed class StallBuyers : MonoBehaviour
    {
        const float TalkRadius = 2.4f, Near = 26f;

        MyStall _stall; ChorsuOrders _o; EventBus _events; Transform _player, _buyer; PlayerCartController _cart; MobileHud _hud; SeatView _seat;
        OrderUi _ui; BuyerSession _s; Vector3 _at; float _next; readonly System.Random _rng = new();

        public BuyerSession Session => _s;
        public bool Talking => _ui && _ui.OfferVisible;
        /// <summary>Сделок с рук за игру (для больших целей).</summary>
        public int Deals { get; private set; }
        public event Action Sold;
        string Key => _o.SavePrefix + "stall.deals";

        public static StallBuyers Install(MyStall stall, ChorsuOrders o, EventBus events, Transform player, PlayerCartController cart, MobileHud hud, SeatView seat, FootContext foot)
        {
            if (!stall || !stall.Site || !foot || !hud) return null;
            var b = new GameObject("[StallBuyers]").AddComponent<StallBuyers>();
            b._stall = stall; b._o = o; b._events = events; b._player = player; b._cart = cart; b._hud = hud; b._seat = seat;
            b._at = stall.Site.TransformPoint(0.3f, 0f, 2.6f);
            foreach (var f in stall.Site.GetComponentsInChildren<FaceAnimator>(true))
            {
                bool buyer = false; for (var t = f.transform; t && t != stall.Site; t = t.parent) buyer |= t.name.Contains("Buyer");
                if (buyer) b._buyer = f.transform;
            }
            if (o.SavePrefix.Contains("smoke")) PlayerPrefs.DeleteKey(b.Key);
            b.Deals = PlayerPrefs.GetInt(b.Key, 0);
            foot.Uses.Insert(0, b.Use);
            if (SpeakerPortrait.Current) { var was = SpeakerPortrait.Current.Other; SpeakerPortrait.Current.Other = () => b.Talking && b._buyer ? b._buyer : was?.Invoke(); }
            b._next = Time.time + 8f;
            return b;
        }

        FootUse? Use()
        {
            if (_s == null || Talking || _cart.Carried || _cart.IsHarnessed || _seat && (_seat.Busy || _seat.Seated)) return null;
            return Far(TalkRadius) ? null : new FootUse("ТОРГОВАТЬСЯ", GameIcon.Stall, Open);
        }

        bool Far(float r) { var d = _player.position - _at; d.y = 0f; return d.sqrMagnitude > r * r; }

        void Update()
        {
            if (_s != null && !Talking && (Far(Near * 1.6f) || _stall.Biz.Stock[_s.Good] < _s.Count)) _s = null;
            if (Talking && Far(6f)) Close();
            if (Time.time < _next) return;
            _next = Time.time + 1f;
            if (_s != null || Talking || Far(Near) || _o.State == ChorsuOrders.Phase.Active || !BazaarClock.RowsOpen(_hud.GameMinutes)) return;
            if (Invite()) _events.Publish(new HintMessage("К твоей лавке подошёл покупатель"));
        }

        /// <summary>Позвать покупателя сейчас (и для автопрогона). Нет товара — некому и продавать.</summary>
        public bool Invite(int seed = -1)
        {
            var biz = _stall.Biz; if (biz.Level == 0) return false;
            int good = -1, seen = 0;
            for (int i = 0; i < StallBusiness.Goods.Length; i++) if (biz.Stock[i] > 1 && _rng.Next(++seen) == 0) good = i;
            if (good < 0) return false;
            _s = new BuyerSession(seed < 0 ? _rng.Next() : seed, good, Mathf.Min(biz.Stock[good], _rng.Next(3, 9)), biz.SellPrice(good), _o.Progress.Respect);
            return true;
        }

        public void Open()
        {
            if (_s == null) return;
            if (!_ui)
            {
                _ui = OrderUi.Create(transform); _ui.OfferToggled += () => { if (_ui.OfferCollapsed) Close(); };
                if (SpeakerPortrait.Current) _ui.SetPortrait(SpeakerPortrait.Current.Picture);
            }
            if (_o.Ui.OfferVisible) _o.Ui.CollapseOffer();
            Show(); if (_buyer) PeopleSound.Word(_buyer, true, "qanchaturadi", "assalomualaykum");
        }

        void Show()
        {
            var g = StallBusiness.Goods[_s.Good];
            string title = Loc.T("Покупатель") + " · " + Loc.T(g.Name) + " × " + _s.Count, cups = new string('●', Mathf.Max(0, _s.Patience)) + new string('○', BuyerSession.MaxPatience - Mathf.Max(0, _s.Patience));
            string body = "«" + Loc.T(_s.Line) + "»\n" + Loc.T("Терпение") + " " + cups;
            string details = $"Даёт: {PlayerProgress.FormatSum(_s.Offer)} · твоя цена: {PlayerProgress.FormatSum(_s.Ask)}\nЗа всё: {PlayerProgress.FormatSum(_s.Offer * _s.Count)}";
            if (_s.Agreed) _ui.ShowOffer(title, body, details, ("ПО РУКАМ!", UiSkin.Leaf, Deal));
            else if (_s.Left) { _ui.ShowOffer(title, body, "Покупатель ушёл.", ("ЛАДНО", UiSkin.Blue, Close)); }
            else _ui.ShowOffer(title, body, details, ($"ОТДАТЬ ЗА {PlayerProgress.FormatSum(_s.Offer * _s.Count)}", UiSkin.Leaf, Deal), ("ДЕРЖАТЬ ЦЕНУ", UiSkin.Brick, () => Play(SellMove.Hold)), ("УСТУПИТЬ", UiSkin.Blue, () => Play(SellMove.Soften)), ("ПОХВАЛИТЬ ТОВАР", UiSkin.Teal, () => Play(SellMove.Praise)));
        }

        public void Play(SellMove m)
        {
            if (_s == null) return;
            _s.Play(m);
            var face = _buyer ? _buyer.GetComponent<FaceAnimator>() : null;
            if (face) { PeopleSound.Word(face, !_s.Agreed, _s.Agreed ? new[] { "mayli", "rahmat", "xop" } : _s.Left ? new[] { "yoqyoq" } : new[] { "qimmatku", "ozginatushiring" }); face.Speak(2f); face.Express(_s.Agreed ? FaceAnimator.Mood.Smile : _s.Left ? FaceAnimator.Mood.Angry : _s.Patience <= 1 ? FaceAnimator.Mood.Sad : FaceAnimator.Mood.Surprise, 5f); }
            Show();
        }

        /// <summary>Отдать по цене, до которой дошли.</summary>
        public void Deal()
        {
            if (_s == null) return;
            int sum = _stall.Biz.SellByHand(_o.Progress, _s.Good, _s.Count, _s.Offer);
            if (sum > 0)
            {
                Deals++; PlayerPrefs.SetInt(Key, Deals); PlayerPrefs.Save();
                _o.Progress.AddXp(8); Sold?.Invoke();
                _events.Publish(new HintMessage($"Продано: +{PlayerProgress.FormatSum(sum)}"));
            }
            Close();
        }

        void Close() { if (_ui) _ui.HideOffer(); _s = null; _next = Time.time + 14f + (float)_rng.NextDouble() * 18f; }
    }
}
