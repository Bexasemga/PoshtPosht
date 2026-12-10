using System;
using Posht.Gameplay.Economy;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Торг на карточке заказа (ночь Ф9, п.5): после обучения у заказа три кнопки — «ВЗЯТЬ», «+15%», «+30%».
    /// Ответ продавца — реплика и новая цена; после торга остаётся «ВЗЯТЬ» (и «ДРУГОЙ ЗАКАЗ», если обидели).
    /// Подключается через <see cref="ChorsuOrders.CustomOffer"/>, логика — <see cref="Haggle"/>.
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
            _o.Ui.ShowOffer(order.Title, $"{order.Giver}: «{order.Intro}»", _o.OfferDetails(order),
                ("ВЗЯТЬ", OrderUi.Green, () => _o.Accept()),
                ($"ТОРГ +{Haggle.LittleBonus * 100:0}%", OrderUi.Blue, () => Ask(HaggleAsk.Little)),
                ($"ТОРГ +{Haggle.LotBonus * 100:0}%", OrderUi.Red, () => Ask(HaggleAsk.Lot)));
            return true;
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
