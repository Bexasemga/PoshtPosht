using System.Collections.Generic;
using Posht.Audio;
using Posht.Core.Events;
using Posht.Gameplay.Economy;
using Posht.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Своя лавка на площади (<see cref="StallBusiness"/>): место ставит генератор («[MyStall]», дети Level0..3), вид растёт с уровнем.
    /// Панель: купить партию (на оптовке дешевле, издалека — плюс доставка 12%), наценка, касса, расширение. Там же — улучшения тачки.
    /// </summary>
    public sealed class MyStall : MonoBehaviour
    {
        ChorsuOrders _o;
        MobileHud _hud;
        EventBus _events;
        Transform _site, _player;
        Posht.Gameplay.Cart.CartPhysics _cart;
        Posht.Gameplay.Cart.PlayerCartController _cartCtl;
        float _k0, _d0, _r0, _s0, _g0;
        RectTransform _panel;
        Text _head, _upLabel, _tillLabel;
        Button _up, _till;
        readonly List<(Text info, Text price, Button b1, Button b10)> _rows = new();
        readonly List<(Text info, Button b)> _parts = new();
        float _lastMin = -1f, _next;

        public StallBusiness Biz { get; private set; }
        public CartUpgrades Upgrades { get; private set; }
        /// <summary>Партия, которую собирают на оптовке или уже везут.</summary>
        public StockRun Run { get; private set; }
        /// <summary>Помощник нанят: привозит партию сам, за доставку +12% (Career может снять плату).</summary>
        public bool Helper { get; set; }
        public float HelperFee { get; set; } = 1.12f;
        /// <summary>Нанять помощника (ставит CareerMode); HireBlock — почему нельзя.</summary>
        public System.Func<bool> Hire { get; set; }
        public System.Func<string> HireBlock { get; set; }
        public bool Visible => _panel && _panel.gameObject.activeSelf;
        public Transform Site => _site;

        public static MyStall Install(ChorsuOrders o, MobileHud hud, EventBus events, Transform player, Posht.Gameplay.Cart.CartPhysics cart, Posht.Gameplay.Cart.PlayerCartController ctl)
        {
            var m = new GameObject("[MyStallLogic]").AddComponent<MyStall>();
            m._o = o; m._hud = hud; m._events = events; m._player = player; m._cart = cart; m._cartCtl = ctl;
            var store = new PlayerPrefsStore();
            m.Biz = new StallBusiness(store, o.SavePrefix);
            m.Upgrades = new CartUpgrades(store, o.SavePrefix);
            m.Run = new StockRun(store, o.SavePrefix);
            if (o.SavePrefix.Contains("smoke")) { m.Biz.Reset(); m.Upgrades.Reset(); m.Run.Reset(); }
            int back = m.Run.Recover(o.Progress);
            if (back > 0) Debug.Log($"[MyStall] партия осталась в пути — вернули {back}");
            var g = GameObject.Find("[MyStall]"); m._site = g ? g.transform : null;
            if (m._site) OrderSpots.Set(OrderTable.Spots.MyStall, m._site.TransformPoint(0f, 0f, 3.4f));
            m._k0 = cart.stiffness; m._d0 = cart.damping; m._r0 = cart.rollingResistance; m._s0 = ctl.slowdownPerKg; m._g0 = cart.antiRollStiffness;
            m.Upgrades.Changed += m.ApplyCart;
            m.ApplyCart(); m.ApplyLook(); m.Build();
            o.Progress.Changed += m.Refresh;
            return m;
        }

        /// <summary>Рессоры — мягче и лучше гасят, колёса — легче катятся, борта — меньше крен (груз не сползает).</summary>
        void ApplyCart()
        {
            int w = Upgrades.Level(CartUpgrades.Part.Wheels), s = Upgrades.Level(CartUpgrades.Part.Springs), b = Upgrades.Level(CartUpgrades.Part.Sides);
            _cart.rollingResistance = _r0 * (1f - 0.2f * w);
            _cartCtl.slowdownPerKg = _s0 * (1f - 0.16f * w);
            _cart.damping = _d0 * (1f + 0.12f * s);
            _cart.stiffness = _k0 * (1f - 0.05f * s);
            _cart.antiRollStiffness = _g0 * (1f + 0.18f * b);
        }

        void ApplyLook()
        {
            if (!_site) return;
            for (int i = 0; i < _site.childCount; i++)
            {
                var c = _site.GetChild(i);
                if (c.name.StartsWith("Level")) c.gameObject.SetActive(c.name == "Level" + Biz.Level);
                else if (c.name == "People") c.gameObject.SetActive(Biz.Level > 0);
            }
        }

        void Build()
        {
            var open = _o.Ui.MakeChip(_o.Ui.Safe, "МОЯ ЛАВКА", GameIcon.Stall, new Color(0.42f, 0.86f, 0.8f), Toggle, 21);
            OrderUi.Place((RectTransform)open.transform, Vector2.one, new Vector2(-268f, -168f), new Vector2(222f, 52f), Vector2.one);
            var root = Ui.Canvas("MyStallCanvas", 40, transform);
            var dim = Ui.Fill(root, "Dim", new Color(0, 0, 0, 0.7f), true);
            _panel = dim;
            Vector2 C = new(0.5f, 0.5f), TL = new(0, 1), TR = Vector2.one, TC = new(0.5f, 1), BC = new(0.5f, 0);
            var back = Ui.Rect(dim, "Back", C, C, Vector2.zero, new Vector2(1336, 916));       // глухая подложка: карточка заказа не просвечивает
            var backImg = back.gameObject.AddComponent<Image>(); backImg.color = new Color(0.08f, 0.09f, 0.125f, 1f); backImg.raycastTarget = false;
            var card = Ui.Panel(dim, "Card", C, C, Vector2.zero, new Vector2(1360, 940));
            Ui.Label(card, "МОЯ ЛАВКА", 42, TextAnchor.MiddleCenter, UiSkin.Gold, TC, TC, new Vector2(0, -38), new Vector2(700, 56), true);
            _head = Ui.Label(card, "", 25, TextAnchor.MiddleCenter, UiSkin.Cream, TC, TC, new Vector2(0, -96), new Vector2(1200, 40));
            float y = -150;
            for (int i = 0; i < PerPage; i++, y -= 90)
            {
                int k = i;
                var row = Ui.Rect(card, "Row" + i, TL, TL, new Vector2(60, y), new Vector2(1240, 84)); row.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.06f);
                var info = Ui.Label(row, "", 25, TextAnchor.MiddleLeft, Color.white, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(20, 0), new Vector2(560, 80));
                Vector2 R = new(1, 0.5f);
                var b10 = Ui.Button(row, "+3", UiSkin.Leaf, () => Load(At(k), 3), R, R, new Vector2(-12, 0), new Vector2(96, 66), 26);
                var b1 = Ui.Button(row, "+1", UiSkin.Leaf, () => Load(At(k), 1), R, R, new Vector2(-116, 0), new Vector2(96, 66), 26);
                Ui.Button(row, "+", UiSkin.Blue, () => { Biz.ChangeMarkup(At(k), 5); Refresh(); }, R, R, new Vector2(-270, 0), new Vector2(64, 64), 32);
                var price = Ui.Label(row, "", 24, TextAnchor.MiddleCenter, UiSkin.Gold, R, R, new Vector2(-344, 0), new Vector2(240, 84));
                Ui.Button(row, "−", UiSkin.Blue, () => { Biz.ChangeMarkup(At(k), -5); Refresh(); }, R, R, new Vector2(-594, 0), new Vector2(64, 64), 32);
                _rows.Add((info, price, b1, b10));
            }
            y -= 4;
            _way = Ui.Button(card, "ТАЧКА", UiSkin.Blue, NextTransport, TL, TL, new Vector2(60, y), new Vector2(300, 70), 24); _wayLabel = _way.GetComponentInChildren<Text>();
            _empty = Ui.Button(card, "УБРАТЬ", UiSkin.Brick, Empty, TL, TL, new Vector2(372, y), new Vector2(170, 70), 24); _emptyLabel = _empty.GetComponentInChildren<Text>();
            _send = Ui.Button(card, "ПОМОЩНИК", UiSkin.Teal, SendHelper, TR, TR, new Vector2(-60, y), new Vector2(330, 70), 24); _sendLabel = _send.GetComponentInChildren<Text>();
            _haul = Ui.Button(card, "ВЕЗТИ", UiSkin.Leaf, Haul, TR, TR, new Vector2(-402, y), new Vector2(404, 70), 25); _haulLabel = _haul.GetComponentInChildren<Text>();
            y -= 82;
            _till = Ui.Button(card, "КАССА", UiSkin.Gold, () => { int t = Biz.Collect(_o.Progress); if (t > 0) { _events.Publish(new HintMessage($"Из кассы: +{PlayerProgress.FormatSum(t)}")); } Refresh(); }, TL, TL, new Vector2(60, y), new Vector2(600, 76), 27);
            _tillLabel = _till.GetComponentInChildren<Text>();
            _up = Ui.Button(card, "ОТКРЫТЬ", UiSkin.Teal, Upgrade, TR, TR, new Vector2(-60, y), new Vector2(600, 76), 27);
            _upLabel = _up.GetComponentInChildren<Text>();
            y -= 86;
            Ui.Label(card, "УЛУЧШЕНИЯ ТАЧКИ", 26, TextAnchor.MiddleLeft, UiSkin.Gold, TL, TL, new Vector2(64, y), new Vector2(600, 36), true);
            y -= 40;
            for (int i = 0; i < 3; i++)
            {
                var part = (CartUpgrades.Part)i;
                var cell = Ui.Rect(card, "Part" + i, TL, TL, new Vector2(60 + i * 416, y), new Vector2(408, 176)); cell.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.06f);
                var info = Ui.Label(cell, "", 21, TextAnchor.UpperLeft, Color.white, TL, TL, new Vector2(16, -10), new Vector2(380, 100));
                var b = Ui.Button(cell, "КУПИТЬ", UiSkin.Leaf, () => { if (Upgrades.Buy(_o.Progress, part)) GameSound.Sting("st_task", 0.25f); else UiSound.Error(); Refresh(); }, BC, BC, new Vector2(0, 10), new Vector2(370, 56), 23);
                _parts.Add((info, b));
            }
            _more = Ui.Button(card, "ЕЩЁ ТОВАРЫ", UiSkin.Blue, () => { _page++; Refresh(); }, TL, TL, new Vector2(60, -34), new Vector2(250, 60), 23);
            Ui.Button(card, "X", UiSkin.Brick, Toggle, TR, TR, new Vector2(-34, -34), new Vector2(66, 60), 28);
            _panel.gameObject.SetActive(false);
        }

        const int PerPage = 4;
        int _page; Button _more;
        readonly List<int> _shown = new();
        int At(int row) => _shown[Mathf.Min(_page * PerPage + row, _shown.Count - 1)];

        /// <summary>Что показать: товар сезона вперёд, дальше остальное, что есть на оптовке или ещё лежит в лавке.</summary>
        void Pick()
        {
            _shown.Clear();
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < StallBusiness.Goods.Length; i++)
                {
                    var g = StallBusiness.Goods[i];
                    if (SeasonMarket.InSeason(g, Biz.Season) != (pass == 0) || !(SeasonMarket.OnSale(g, Biz.Season) || Biz.Stock[i] > 0)) continue;
                    _shown.Add(i);
                }
            if (_page * PerPage >= _shown.Count) _page = 0;
        }

        /// <summary>Время года для торговли: 0..3.</summary>
        public void SetSeason(int season) { if (Biz.Season == season) return; Biz.Season = season; _page = 0; Refresh(); }

        public void Toggle() { _panel.gameObject.SetActive(!Visible); Sound.Ui(Visible ? "ui_open" : "ui_close"); Refresh(); }

        // ------------------------------------------------------------------ партия: собрал, заплатил, повёз
        Button _way, _empty, _send, _haul; Text _wayLabel, _emptyLabel, _sendLabel, _haulLabel;
        TransportRef _by = TransportRef.Cart;

        bool Arava => _o.Progress.Owns(OwnedTransport.Arava);
        int Slots => StockRun.Slots(_by, Arava);
        bool OnTheWay => _o.State == ChorsuOrders.Phase.Active && _o.Order is { OwnStall: true };
        bool Has(TransportRef t) => t switch { TransportRef.Donkey => _o.Progress.Owns(OwnedTransport.Donkey), TransportRef.Van => _o.Progress.Owns(OwnedTransport.Van), _ => true };

        /// <summary>Чем везти: следующий свой транспорт. Лишние ящики не влезут — партия собирается заново.</summary>
        public void NextTransport()
        {
            if (OnTheWay) return;
            var order = new[] { TransportRef.Cart, TransportRef.Donkey, TransportRef.Van }; int i = System.Array.IndexOf(order, _by);
            do i = (i + 1) % 3; while (!Has(order[i]));
            _by = order[i];
            if (Run.Crates > Slots) Run.Clear();
            Refresh();
        }

        public int Load(int good, int crates)
        {
            int n = OnTheWay ? 0 : Run.Add(Biz, _o.Progress, good, crates, Slots);
            if (n == 0) _events.Publish(new HintMessage(OnTheWay ? "Сначала довези партию" : Run.Crates >= Slots ? "Больше не увезти" : "В лавке нет места"));
            Refresh();
            return n;
        }

        void Empty()
        {
            if (OnTheWay) { int back = _o.AbandonHaul(); _events.Publish(new HintMessage($"Оптовик забрал партию: вернул {PlayerProgress.FormatSum(back)}")); }
            else Run.Clear();
            Refresh();
        }

        /// <summary>Заплатить и везти самому: старт у оптовки.</summary>
        public void Haul()
        {
            if (_o.State == ChorsuOrders.Phase.Active) { _events.Publish(new HintMessage("Сначала довези заказ")); return; }
            if (Run.Crates == 0) { _events.Publish(new HintMessage("Добавь ящики кнопками +1 и +3")); return; }
            if (!Run.Pay(Biz, _o.Progress, _hud.GameMinutes)) { UiSound.Error(); _events.Publish(new HintMessage("Не хватает денег")); return; }
            _panel.gameObject.SetActive(false);
            _o.StartHaul(Run, Biz, _by);
        }

        /// <summary>Помощник привозит партию сам: сразу на прилавок, но дороже.</summary>
        public void SendHelper()
        {
            if (!Helper) { if (Hire == null || !Hire()) _events.Publish(new HintMessage(HireBlock?.Invoke() ?? "Не хватает денег")); Refresh(); return; }
            if (OnTheWay || Run.Crates == 0) return;
            if (!_o.Progress.CanAfford(Run.Cost(Biz, _hud.GameMinutes, HelperFee))) { UiSound.Error(); _events.Publish(new HintMessage("Не хватает денег")); return; }
            int got = 0;
            for (int g = 0; g < StallBusiness.Goods.Length; g++) if (Run.Of(g) > 0) got += Biz.Buy(_o.Progress, g, Run.Of(g) * StockRun.CrateUnits, _hud.GameMinutes, HelperFee);
            Run.Clear();
            _events.Publish(new HintMessage($"Помощник привёз товар: {got}"));
            Refresh();
        }

        public void Upgrade()
        {
            if (!Biz.Upgrade(_o.Progress)) { UiSound.Error(); _events.Publish(new HintMessage("Не хватает денег")); return; }
            GameSound.Sting("st_goal", 0.3f);
            ApplyLook(); Refresh();
            _events.Publish(new HintMessage(Biz.Level == 1 ? "Лавка открыта! Закупи товар" : "Лавка стала больше!"));
        }

        void Refresh()
        {
            if (!Visible) return;
            var p = _o.Progress; float min = _hud.GameMinutes;
            _head.text = $"В кошельке: {PlayerProgress.FormatSum(p.Money)} · место {Biz.Used}/{Biz.Room} · в ящике {StockRun.CrateUnits}";
            Pick();
            _more.gameObject.SetActive(_shown.Count > PerPage);
            for (int n = 0; n < _rows.Count; n++)
            {
                bool any = _page * PerPage + n < _shown.Count;
                var r = _rows[n]; r.info.transform.parent.gameObject.SetActive(any);
                if (!any) continue;
                int i = At(n); var g = StallBusiness.Goods[i];
                bool sale = SeasonMarket.OnSale(g, Biz.Season);
                bool open = p.Level >= g.MinLevel;
                r.info.text = open ? $"{g.Name}: {Biz.Stock[i]} {g.Unit}{(Run.Of(i) > 0 ? $" · в партии ящиков: {Run.Of(i)}" : "")}\n{(sale ? $"опт {PlayerProgress.FormatSum(Mathf.RoundToInt(Biz.UnitPrice(i, min) / 100f) * 100)}" : "не сезон")}{(SeasonMarket.InSeason(g, Biz.Season) ? " · разгар сезона" : g.SpoilPerHour > 0 ? " · портится" : "")}" : $"{g.Name}\nс ур. {g.MinLevel}";
                r.price.text = $"{PlayerProgress.FormatSum(Biz.SellPrice(i))}\nнаценка {Biz.Markup[i]:+0;−0;0}%";
                r.b1.interactable = r.b10.interactable = open && sale && Biz.Level > 0 && !OnTheWay;
            }
            bool way = OnTheWay; int cost = Run.Cost(Biz, min);
            _wayLabel.text = $"{(_by == TransportRef.Van ? "МИКРОВЭН" : _by == TransportRef.Donkey ? Arava ? "АРАВА" : "ИШАК" : "ТАЧКА")} {Run.Crates}/{Slots}";
            _way.interactable = !way && (Has(TransportRef.Donkey) || Has(TransportRef.Van));
            _emptyLabel.text = way ? "БРОСИТЬ" : "УБРАТЬ"; _empty.interactable = way || Run.Crates > 0;
            _haulLabel.text = way ? "ПАРТИЯ В ПУТИ" : Run.Crates == 0 ? "СОБЕРИ ПАРТИЮ" : $"ВЕЗТИ САМОМУ {PlayerProgress.FormatSum(cost)}";
            _haul.interactable = !way && Run.Crates > 0 && p.CanAfford(cost);
            _sendLabel.text = !Helper ? HireBlock?.Invoke() is { } block ? $"ПОМОЩНИК {block}" : $"НАНЯТЬ ЖАСУРА {PlayerProgress.FormatSum(Career.HelperPrice)}" : Run.Crates == 0 ? "ПОМОЩНИК ЖДЁТ" : $"ПОМОЩНИК {PlayerProgress.FormatSum(Run.Cost(Biz, min, HelperFee))}";
            _send.interactable = Helper ? !way && Run.Crates > 0 : HireBlock?.Invoke() == null && p.CanAfford(Career.HelperPrice);
            _tillLabel.text = $"ЗАБРАТЬ ИЗ КАССЫ {PlayerProgress.FormatSum(Biz.Till)}";
            _till.interactable = Biz.Till > 0;
            _upLabel.text = Biz.Level == 0 ? $"ОТКРЫТЬ ЛАВКУ {PlayerProgress.FormatSum(Biz.NextPrice)}" : Biz.Level < 3 ? $"РАСШИРИТЬ {PlayerProgress.FormatSum(Biz.NextPrice)}" : "САМАЯ БОЛЬШАЯ ЛАВКА";
            _up.interactable = Biz.Level < 3 && p.CanAfford(Biz.NextPrice);
            for (int i = 0; i < 3; i++)
            {
                var part = (CartUpgrades.Part)i; int l = Upgrades.Level(part);
                _parts[i].info.text = $"{CartUpgrades.Names[i]} {new string('★', l)}{new string('☆', 3 - l)}\n{CartUpgrades.Blurbs[i]}";
                _parts[i].b.interactable = l < 3 && p.CanAfford(Upgrades.NextPrice(part));
                _parts[i].b.GetComponentInChildren<Text>().text = l < 3 ? $"КУПИТЬ {PlayerProgress.FormatSum(Upgrades.NextPrice(part))}" : "ЛУЧШЕ НЕ БЫВАЕТ";
            }
        }

        void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.5f;
            float m = _hud.GameMinutes;
            if (_lastMin < 0f || Mathf.Abs(m - _lastMin) > 30f) { _lastMin = m; return; }     // часы перевели — это не торговля
            float dh = (m - _lastMin) / 60f; _lastMin = m;
            if (dh <= 0f) return;
            int sold = Biz.Tick(dh, m, _o.Progress.Respect);
            if (sold > 0) Refresh();
        }
    }
}
