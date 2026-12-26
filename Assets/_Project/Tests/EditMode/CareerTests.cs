using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Posht.App;
using Posht.Gameplay.Economy;

namespace Posht.Tests.EditMode
{
    /// <summary>Своя лавка, торг у прилавка, большая цель, награды и новые заказы — чистая логика.</summary>
    public class CareerTests
    {
        sealed class Mem : IKeyValueStore
        {
            readonly Dictionary<string, int> _d = new();
            public int GetInt(string k, int f) => _d.TryGetValue(k, out var v) ? v : f;
            public void SetInt(string k, int v) => _d[k] = v;
            public void Save() { }
        }

        static (Mem, PlayerProgress, StallBusiness, StockRun) Shop(int money = 1_000_000)
        {
            var m = new Mem(); var p = new PlayerProgress(m); p.AddMoney(money); var b = new StallBusiness(m); b.Upgrade(p);
            return (m, p, b, new StockRun(m));
        }

        [Test]
        public void Haul_PaysOnce_AndDamageIsYourLoss()
        {
            var (_, p, b, run) = Shop();
            Assert.AreEqual(5, run.Add(b, p, 0, 5, 9));
            Assert.AreEqual(4, run.Add(b, p, 0, 9, 9), "больше мест в тачке, чем девять, нет");
            int before = p.Money, cost = run.Cost(b, 600f);
            Assert.Greater(cost, 0); Assert.IsTrue(run.Pay(b, p, 600f)); Assert.AreEqual(before - cost, p.Money);
            int got = run.Unload(b, slot => slot < 3 ? 0f : 1f, out int lost);
            Assert.AreEqual(6 * StockRun.CrateUnits, got); Assert.AreEqual(got, b.Stock[0]); Assert.Greater(lost, 0);
            Assert.AreEqual(1, run.Hauls); Assert.AreEqual(0, run.Crates);
        }

        [Test]
        public void Haul_ClosedGame_ReturnsMoney()
        {
            var (m, p, b, run) = Shop();
            run.Add(b, p, 0, 3, 9); int before = p.Money; run.Pay(b, p, 600f);
            var again = new StockRun(m); again.Recover(p);
            Assert.AreEqual(before, p.Money); again.Recover(p); Assert.AreEqual(before, p.Money, "второй раз не возвращает");
        }

        [Test]
        public void Buyer_NeverPaysAboveAsk_AndTalkEnds()
        {
            for (int seed = 0; seed < 300; seed++)
            {
                var s = new BuyerSession(seed, seed % StallBusiness.Goods.Length, 4, StallBusiness.Goods[seed % StallBusiness.Goods.Length].Retail * (90 + seed % 50) / 100, seed % 60);
                for (int i = 0; i < 20 && !s.Agreed && !s.Left; i++) { int was = s.Offer; s.Play(i == 1 ? SellMove.Praise : SellMove.Hold); Assert.GreaterOrEqual(s.Offer, was); Assert.LessOrEqual(s.Offer, s.Ask); Assert.IsNotEmpty(s.Line); }
                Assert.IsTrue(s.Agreed || s.Left, "разговор не бесконечен");
            }
        }

        [Test]
        public void Career_StepsGoInOrder_ToThePlaceUnderTheDome()
        {
            var m = new Mem(); var p = new PlayerProgress(m); var c = new Career(m);
            var f = new CareerFacts { Hauls = 5 };
            Assert.IsNull(c.Check(f, p), "партии без лавки не в счёт: сначала первый шаг");
            f = new CareerFacts { Level = 20, Respect = 60, Stall = 3, Hauls = 3, Deals = 10, RivalWins = 3, Friends = 3, Donkey = true, Arava = true, Van = true, Helper = true };
            int xp = p.Xp; for (int i = 0; i < Career.Steps.Length - 1; i++) Assert.IsNotNull(c.Check(f, p), Career.Steps[i].Id);
            Assert.IsNull(c.Check(f, p)); Assert.IsTrue(c.PlaceReady); Assert.Greater(p.Xp, xp);
            Assert.IsFalse(c.BuyPlace(p), "без денег место не купить");
            p.AddMoney(Career.PlacePrice); int had = p.Money; Assert.IsTrue(c.BuyPlace(p)); Assert.AreEqual(had - Career.PlacePrice, p.Money); Assert.IsFalse(c.BuyPlace(p));
            f.Retired = true; Assert.IsNotNull(c.Check(f, p)); Assert.IsTrue(c.Finished); Assert.IsNull(c.Now);
            var saved = new Career(m); Assert.IsTrue(saved.Finished && saved.Retired);
        }

        [Test]
        public void Perks_EveryLevelGivesSomething_AndLevel20IsReachable()
        {
            Assert.AreEqual(LevelPerks.Final + 1, LevelPerks.Text.Length);
            for (int l = 2; l <= LevelPerks.Final; l++) Assert.IsNotEmpty(LevelPerks.Of(l));
            Assert.AreEqual(LevelPerks.Final, PlayerProgress.LevelFor(int.MaxValue / 2));
            var p = new PlayerProgress(new Mem()); int n = 0;
            while (p.Level < LevelPerks.Final && n < 5000) { p.RecordOrder(n++, 3, 0, LevelPerks.OrderXp(p.Level, 3)); }
            TestContext.WriteLine($"одними заказами до 20 уровня: {n}");
            Assert.Less(n, 700);
            Assert.IsTrue(RespectPerks.All.Zip(RespectPerks.All.Skip(1), (a, b) => a.at < b.at).All(x => x), "пороги уважения по возрастанию");
        }

        [Test]
        public void Orders_AreVaried_AndGatedByLevelAndRespect()
        {
            var fresh = Enumerable.Range(OrderTable.TutorialCount, 40).Select(i => OrderTable.Get(i)).ToArray();
            Assert.GreaterOrEqual(fresh.Select(o => o.GoodsPlural).Distinct().Count(), 4, "новичку — не одни дыни");
            Assert.IsFalse(fresh.Any(o => o.Look is CargoLook.Pottery or CargoLook.Silk), "посуда и шёлк — с 4 уровня");
            Assert.IsFalse(fresh.Any(o => o.PayFactor > 1f));
            var known = Enumerable.Range(OrderTable.TutorialCount, 40).Select(i => OrderTable.Get(i, level: 10, respect: 20)).ToArray();
            Assert.IsTrue(known.Any(o => o.Look == CargoLook.Pottery) && known.Any(o => o.Look == CargoLook.Silk) && known.Any(o => o.PayFactor > 1f));
            foreach (var o in fresh.Concat(known)) { Assert.IsNotEmpty(o.Intro); Assert.IsNotEmpty(o.Thanks); Assert.AreNotEqual(o.GiverSpot, o.TargetSpot, o.Title); if (o.Transport == TransportRef.Cart) Assert.LessOrEqual(o.Units, 9, o.Title); }
        }

        [Test]
        public void SkippedOrder_CountsWhenDelivered()
        {
            var p = new PlayerProgress(new Mem()); for (int i = 0; i < 3; i++) p.RecordOrder(i, 3, 0);
            p.RecordOrder(5, 2, 0); Assert.AreEqual(6, p.Completed);
            p.RecordOrder(2, 3, 0); Assert.AreEqual(6, p.Completed, "повтор старого назад не откатывает");
        }

        [Test]
        public void RivalStory_WaitsForHelp_ThenBecomesPartner()
        {
            var m = new Mem(); var p = new PlayerProgress(m); p.TrySpend(p.Money); var s = new RivalStory(m);
            Assert.IsNull(s.Ready); s.Finish(false); Assert.IsNull(s.Ready);
            for (int i = 0; i < 3; i++) { s.Finish(true); Assert.IsNotNull(s.Ready); Assert.IsTrue(s.Answer(true, p)); }
            s.Finish(true); Assert.IsFalse(s.Answer(false, p), "отказ не закрывает главу"); Assert.IsFalse(s.Answer(true, p), "и без денег тоже");
            p.AddMoney(RivalStory.RepairPrice); Assert.IsTrue(s.Answer(true, p)); Assert.AreEqual(0, p.Money);
            Assert.AreEqual(0.15f, s.Share(true)); s.Finish(true); Assert.IsTrue(s.Answer(true, p));
            Assert.IsTrue(s.Friend); Assert.AreEqual(0.25f, s.Share(true)); Assert.AreEqual(0.05f, s.Share(false)); Assert.IsTrue(new RivalStory(m).Friend);
        }

        [Test]
        public void Friends_HaveUniqueIds_AndEveryErrandHasAPlace()
        {
            var ids = PersonaTable.All.Select(p => p.Id).ToArray(); CollectionAssert.AllItemsAreUnique(ids);
            var places = ids.Concat(new[] { "flour", "coal", "donkey", "feast", "wholesale" }).ToHashSet();
            foreach (var p in PersonaTable.All) foreach (var s in p.Steps)
            {
                Assert.IsTrue(places.Contains(s.To), s.Title);
                if (s.Kind == PersonaTable.Kind.Carry) { Assert.IsTrue(places.Contains(s.From), s.Title); Assert.AreNotEqual(PersonaTable.Thing.None, s.Thing, s.Title); }
            }
        }

        [Test]
        public void NewLines_AreTranslated()
        {
            var table = System.IO.File.ReadAllLines("Assets/_Project/Resources/Loc/strings.txt").Where(l => l.Count(c => c == '|') == 2 && l[0] != '#').Select(l => l.Split('|')[0].Trim()).ToHashSet();
            var need = LevelPerks.Text.Skip(2).Concat(RespectPerks.All.Select(x => x.text)).Concat(Career.Steps.SelectMany(s => new[] { s.Title, s.Words }))
                .Concat(RivalStory.All.SelectMany(c => new[] { c.Title, c.Words, c.Yes, c.No })).Concat(PersonaTable.All.SelectMany(p => p.Steps.SelectMany(s => new[] { p.Name, s.Title, s.Ask, s.Task, s.Reply })))
                .Concat(Enumerable.Range(3, 60).Select(i => OrderTable.Get(i, level: 10, respect: 20)).Where(o => o.Look != CargoLook.Melon).SelectMany(o => new[] { o.Intro, o.Thanks, "{#0} " + o.GoodsPlural }));
            var missing = need.Where(s => !string.IsNullOrEmpty(s) && !table.Contains(s)).Distinct().ToArray();
            Assert.IsEmpty(missing, "нет перевода: " + string.Join(" · ", missing));
        }
    }
}
