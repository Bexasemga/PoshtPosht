using System.Collections.Generic;
using NUnit.Framework;
using Posht.Gameplay.Economy;

namespace Posht.Tests.EditMode
{
    public class TradeTests
    {
        sealed class Mem : IKeyValueStore
        {
            readonly Dictionary<string, int> _d = new();
            public int GetInt(string k, int f) => _d.TryGetValue(k, out var v) ? v : f;
            public void SetInt(string k, int v) => _d[k] = v;
            public void Save() { }
        }

        [Test]
        public void Haggle_NeverExceedsCeiling_AndEndsWhenPatienceRunsOut()
        {
            for (int seed = 0; seed < 200; seed++)
            {
                var h = new HaggleSession(seed, 1 + seed % 12, seed % 30);
                for (int i = 0; i < 12 && !h.Over; i++)
                {
                    h.Play(HaggleMove.Ask25);
                    Assert.LessOrEqual(h.Bonus, h.Ceiling + 0.006f);
                    Assert.GreaterOrEqual(h.Bonus, 0f);
                    Assert.IsNotEmpty(h.Line);
                }
                Assert.IsTrue(h.Over, "жадный торг всегда кончается отказом");
            }
        }

        [Test]
        public void Haggle_BluffWorksOnce()
        {
            var h = new HaggleSession(3, 5, 5);
            h.Play(HaggleMove.WalkAway);
            Assert.IsFalse(h.Over); Assert.Greater(h.Bonus, 0f);
            h.Play(HaggleMove.WalkAway);
            Assert.IsTrue(h.Over);
        }

        [Test]
        public void Haggle_PraiseRestoresPatienceOnce()
        {
            var h = new HaggleSession(9, 1, 0);
            int p = h.Patience;
            h.Play(HaggleMove.Praise); Assert.GreaterOrEqual(h.Patience, p);
            int q = h.Patience;
            h.Play(HaggleMove.Praise); Assert.Less(h.Patience, q);
        }

        [Test]
        public void Stall_BuySellSpoilCollect()
        {
            var store = new Mem();
            var p = new PlayerProgress(store); p.AddMoney(1_000_000);
            var s = new StallBusiness(store);
            Assert.AreEqual(0, s.Buy(p, 0, 10, 700), "без лавки товар класть некуда");
            Assert.IsTrue(s.Upgrade(p));
            int before = p.Money;
            Assert.AreEqual(20, s.Buy(p, 0, 20, 700));
            Assert.AreEqual(before - 20 * StallBusiness.BuyPrice(0, 700), p.Money);
            Assert.AreEqual(20, s.Buy(p, 1, 100, 700), "не больше вместимости");
            int sold = 0;
            for (int i = 0; i < 40; i++) sold += s.Tick(0.1f, 12 * 60, 0);
            Assert.Greater(sold, 5); Assert.Greater(s.Till, 0); Assert.Greater(s.SpoiledTotal, 0);
            int till = s.Till, m = p.Money;
            Assert.AreEqual(till, s.Collect(p)); Assert.AreEqual(m + till, p.Money);
            var again = new StallBusiness(store);
            Assert.AreEqual(1, again.Level); Assert.AreEqual(s.Used, again.Used);
        }

        [Test]
        public void Stall_NightAndHighPriceSellLess()
        {
            Assert.Less(StallBusiness.PriceFactor(40), 0.2f);
            var store = new Mem(); var p = new PlayerProgress(store); p.AddMoney(500_000);
            var s = new StallBusiness(store); s.Upgrade(p); s.Buy(p, 0, 20, 700);
            Assert.AreEqual(0, s.Tick(3f, 22 * 60, 0));
        }

        [Test]
        public void CartUpgrades_ThreeSteps()
        {
            var store = new Mem(); var p = new PlayerProgress(store); p.AddMoney(1_000_000);
            var c = new CartUpgrades(store);
            for (int i = 0; i < 3; i++) Assert.IsTrue(c.Buy(p, CartUpgrades.Part.Wheels));
            Assert.IsFalse(c.Buy(p, CartUpgrades.Part.Wheels)); Assert.AreEqual(3, c.Level(CartUpgrades.Part.Wheels));
        }
    }
}
