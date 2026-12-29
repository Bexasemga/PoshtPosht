using System;
using System.Collections.Generic;
using Posht.Audio;
using Posht.Core;
using Posht.Core.Events;
using Posht.Gameplay.Economy;
using Posht.Graphics;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// События игры на слух (2026-12-29): деньги пришли или ушли, новый уровень, обрў, заказ взят и сдан, дело сезона, праздник, новый день. Слушает сами события, поэтому новая покупка
    /// или награда звучит без отдельного вызова. Кнопки и меню — <see cref="UiSound"/>.
    /// </summary>
    public sealed class GameSound : MonoBehaviour
    {
        PlayerProgress _p; ChorsuOrders _o; int _money, _level, _respect, _best; float _moneyAt = -1f, _born; int _gain, _tick; readonly List<IDisposable> _subs = new();
        public static GameSound Current { get; private set; }

        public static GameSound Install(EventBus events, ChorsuOrders orders, Atmosphere atm)
        {
            if (!Sound.On) return null;
            var s = new GameObject("[GameSound]").AddComponent<GameSound>(); Current = s; s._o = orders; s._born = Time.unscaledTime;
            s._subs.Add(events.Subscribe<HintMessage>(_ => { if (Time.unscaledTime - s._born > 2f) Sound.Ui("ui_hint"); }));
            s._subs.Add(events.Subscribe<HallEventEnded>(e => { if (e.Success && e.Kind != HallEventKind.Delivery) Sting("st_task", 0.3f); }));
            if (orders)
            {
                s._p = orders.Progress; s._money = s._p.Money; s._level = s._p.Level; s._respect = s._p.Respect; s._p.Changed += s.Counted;
                orders.Accepted += s.Took; orders.Finished += s.Handed;
            }
            Seasons.Changed += s.Turned; Seasons.DayChanged += s.Dawned; return s;
        }

        void OnDestroy()
        {
            foreach (var x in _subs) x.Dispose(); if (_p != null) _p.Changed -= Counted; if (_o) { _o.Accepted -= Took; _o.Finished -= Handed; }
            Seasons.Changed -= Turned; Seasons.DayChanged -= Dawned; if (Current == this) Current = null;
        }

        void Counted()
        {
            _gain += _p.Money - _money; if (_p.Money != _money) _moneyAt = Time.unscaledTime + 0.06f; _money = _p.Money;                                    // награда приходит частями — звенит один раз
            if (_p.Level > _level) Sting("st_level", 0.9f); else if (_p.Respect >= _respect + 2) Sting("st_respect", 0.5f);
            _level = _p.Level; _respect = _p.Respect;
        }

        void Took(OrderDef o) { Sound.Ui("ui_confirm"); _tick = 0; }
        void Handed(OrderDef o, int stars) { string c = stars >= 3 ? "st_order_best" : stars > 0 ? "st_order_done" : "st_fail"; Sound.Ui(c); Sound.Duck("итог", Bus.Ambience, -5f, 2.4f); Sound.Duck("итог", Bus.Music, -8f, 3f); }
        void Turned(Season s) { if (Time.unscaledTime - _born > 5f) Sting("st_season", 0.2f); }
        void Dawned(int day) { if (Time.unscaledTime - _born > 5f) Sting("st_day", 0.1f); }

        readonly List<(float at, string cue)> _wait = new();
        /// <summary>Короткая музыкальная фраза чуть позже, чтобы не лечь на предыдущую; одна и та же дважды не играет.</summary>
        public static void Sting(string cue, float delay = 0f) { if (Current && !Current._wait.Exists(w => w.cue == cue)) Current._wait.Add((Time.unscaledTime + delay, cue)); }

        void Update()
        {
            float now = Time.unscaledTime;
            if (_moneyAt > 0f && now >= _moneyAt) { _moneyAt = -1f; if (now - _born > 2f) Sound.Ui(_gain >= 0 ? "ui_pay" : "ui_spend"); _gain = 0; }
            if (_o && _o.State == ChorsuOrders.Phase.Active && !_o.Order.OwnStall && _o.Limit > 25f)
            {
                float left = _o.Limit - _o.Elapsed; int n = Mathf.CeilToInt(left); if (left > 0f && n <= 10 && n != _tick) { _tick = n; Sound.Ui("ui_tick", n <= 3 ? 1f : 0.7f, n <= 3 ? 1.15f : 1f); }   // срок выходит
            }
            for (int i = _wait.Count - 1; i >= 0; i--) if (now >= _wait[i].at) { Sound.Ui(_wait[i].cue); Sound.Duck("фраза", Bus.Music, -7f, 2f); _wait.RemoveAt(i); }
        }
    }
}
