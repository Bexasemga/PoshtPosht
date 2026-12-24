using System.Collections.Generic;
using NUnit.Framework;
using Posht.Gameplay.Economy;
using Posht.Graphics;
using UnityEngine;

namespace Posht.Tests
{
    /// <summary>Год на Чорсу: календарь, плавность природы, честный прогноз, рынок по сезону, дела сезона, следы.</summary>
    public class YearCycleTests
    {
        sealed class Mem : IKeyValueStore
        {
            readonly Dictionary<string, int> _i = new(); readonly Dictionary<string, string> _s = new();
            public int GetInt(string k, int d) => _i.TryGetValue(k, out var v) ? v : d;
            public void SetInt(string k, int v) => _i[k] = v;
            public string GetString(string k, string d) => _s.TryGetValue(k, out var v) ? v : d;
            public void SetString(string k, string v) => _s[k] = v;
            public void Save() { }
        }

        static float[] Values(YearState y) => new[] { y.Weights.x, y.Weights.y, y.Weights.z, y.Weights.w, y.Blossom, y.Turn, y.Bare, y.Petals, y.Litter, y.Snow, y.Melt };

        [Test]
        public void Nature_ChangesWithoutJumps_AllYearRound()
        {
            var was = Values(YearCycle.At(3.999f));
            for (float u = 0f; u < 4f; u += 0.002f)
            {
                var y = YearCycle.At(u); var now = Values(y);
                for (int i = 0; i < now.Length; i++)
                {
                    Assert.That(now[i], Is.InRange(-1e-4f, 1.0001f), $"величина {i} в точке {u:0.00}");
                    Assert.Less(Mathf.Abs(now[i] - was[i]), 0.04f, $"скачок величины {i} в точке {u:0.00}");
                }
                Assert.AreEqual(1f, y.Weights.x + y.Weights.y + y.Weights.z + y.Weights.w, 1e-3f);
                was = now;
            }
        }

        [Test]
        public void Nature_FollowsTheRealOrder()
        {
            Assert.Greater(YearCycle.At(0.45f).Blossom, 0.95f, "апрель в цвету");
            Assert.Less(YearCycle.At(1.5f).Snow + YearCycle.At(1.5f).Litter + YearCycle.At(1.5f).Bare, 0.01f, "лето зелёное");
            Assert.Greater(YearCycle.At(2.5f).Turn, YearCycle.At(2.5f).Bare, "лист сначала желтеет, потом падает");
            Assert.Greater(YearCycle.At(3.5f).Snow, 0.95f); Assert.Greater(YearCycle.At(3.5f).Bare, 0.95f);
            Assert.Greater(YearCycle.At(3.97f).Melt, 0.5f, "в конце зимы капает");
            Assert.Less(YearCycle.At(0.2f).Snow, 0.01f, "к апрелю снега нет");
        }

        [Test]
        public void Calendar_HasNewYearsEve_ForAnyLength()
        {
            for (int len = YearCycle.MinDays; len <= 12; len++)
                Assert.IsTrue(System.Linq.Enumerable.Any(System.Linq.Enumerable.Range(3 * len, len), d => YearCycle.Date(d, len) == (31, "декабря")), $"длина {len}");
        }

        [Test]
        public void Calendar_DatesGoForward_ForAnyLength()
        {
            var order = new[] { "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря", "января", "февраля" };
            for (int len = YearCycle.MinDays; len <= YearCycle.MaxDays; len++)
            {
                int last = -1;
                for (int d = 0; d < 4 * len; d++)
                {
                    var (n, m) = YearCycle.Date(d, len); int at = System.Array.IndexOf(order, m) * 31 + n;
                    Assert.Greater(at, last, $"день {d}, сезон {len} дн."); last = at;
                    Assert.AreEqual((int)YearCycle.SeasonOf(d, len), System.Array.IndexOf(order, m) / 3);
                }
                Assert.AreEqual(2, YearCycle.YearOf(4 * len, len));
            }
        }

        [Test]
        public void Weather_IsHonest_AndFitsTheSeason()
        {
            for (int d = 0; d < 400; d++)
            {
                var w = YearCycle.WeatherOf(d, 3); var s = YearCycle.SeasonOf(d, 3);
                Assert.AreEqual(w, YearCycle.WeatherOf(d, 3));
                if (w == DayWeather.Heat) Assert.AreEqual(Season.Summer, s);
                if (s == Season.Winter && YearCycle.DayInSeason(d, 3) == 1) Assert.AreEqual(DayWeather.Snowfall, w, "зима начинается со снега");
                if (w is DayWeather.Snowfall or DayWeather.Frost) Assert.AreEqual(Season.Winter, s);
                var r = YearCycle.RainWindow(d, 3);
                Assert.AreEqual(w is DayWeather.Shower or DayWeather.Thunder or DayWeather.Drizzle or DayWeather.Snowfall, r.HasValue);
                if (r is { } q) { Assert.Greater(q.from, YearCycle.DayStart); Assert.Less(q.to, YearCycle.DayEnd); }
            }
        }

        [Test]
        public void Grip_SnowIsSlippery_SummerIsNot()
        {
            float summer = YearCycle.Grip(YearCycle.Peak(Season.Summer), 0f, 0f), snow = YearCycle.Grip(YearCycle.Peak(Season.Winter), 0f, 1f), leaves = YearCycle.Grip(YearCycle.Peak(Season.Autumn), 1f, 0f);
            Assert.AreEqual(1f, summer, 1e-4f); Assert.Less(snow, leaves); Assert.Less(leaves, summer); Assert.Greater(snow, 0.4f, "ездить всё равно можно");
            Assert.Less(YearCycle.Temperature(YearCycle.Peak(Season.Winter), DayWeather.Frost, 480f), 0);
            Assert.Greater(YearCycle.Temperature(YearCycle.Peak(Season.Summer), DayWeather.Heat, 900f), 38);
        }

        [Test]
        public void Market_EverySeasonHasItsGoods_AndTheyAreCheaper()
        {
            for (int s = 0; s < 4; s++)
            {
                int inSeason = 0;
                for (int i = 0; i < StallBusiness.Goods.Length; i++)
                {
                    var g = StallBusiness.Goods[i];
                    Assert.AreEqual(4, g.Supply.Length, g.Id);
                    if (!SeasonMarket.InSeason(g, s)) continue;
                    inSeason++;
                    for (int k = 0; k < 4; k++) if (SeasonMarket.OnSale(g, k) && !SeasonMarket.InSeason(g, k)) Assert.Less(StallBusiness.BuyPrice(i, 700, s), StallBusiness.BuyPrice(i, 700, k), g.Id);
                }
                Assert.GreaterOrEqual(inSeason, 2, "в сезоне " + s + " нечем торговать");
            }
            var p = new PlayerProgress(new Mem()); p.AddMoney(1_000_000);
            var b = new StallBusiness(new Mem()) { Season = 3 }; b.Upgrade(p);
            int berry = System.Array.FindIndex(StallBusiness.Goods, g => g.Id == "strawberry");
            Assert.AreEqual(0, b.Buy(p, berry, 5, 700), "клубнику зимой не привозят");
        }

        [Test]
        public void Goals_EverySellGoalIsPossible_PaidOnce_AndResetWithSeason()
        {
            var store = new Mem(); var g = new SeasonGoals(store);
            for (int s = 0; s < 4; s++)
            {
                g.Begin(s + 4);
                foreach (var x in g.Goals)
                    if (x.Kind == GoalKind.Sell) Assert.IsTrue(SeasonMarket.InSeason(System.Array.Find(StallBusiness.Goods, i => i.Id == x.Good), s), x.Text);
            }
            g.Begin(0); int paid = 0, times = 0; g.Completed += (_, sum) => { paid += sum; times++; };
            g.Add(GoalKind.Deliver, 2); Assert.AreEqual(0, times);
            Assert.AreEqual(2, new SeasonGoals(store).Have(0), "счёт переживает перезапуск");
            g.Add(GoalKind.Deliver); g.Add(GoalKind.Deliver); g.Add(GoalKind.Visit); g.Add(GoalKind.Sell, 50, "melon"); Assert.AreEqual(2, times);
            g.Add(GoalKind.Sell, 50, "strawberry");
            Assert.AreEqual(3, times); Assert.AreEqual(g.Earned, paid);
            Assert.IsTrue(g.Begin(1)); Assert.AreEqual(0, g.DoneCount); Assert.IsFalse(g.Begin(1));
        }

        [Test]
        public void Tracks_StampStays_AndSnowFillsIt()
        {
            var root = new GameObject("t");
            try
            {
                var f = TrackField.Create(root.transform); var p = new Vector3(100.3f, 0f, -57.2f);
                f.Tick(p, 0f, 0.016f); f.Stamp(p, Vector3.forward, 0.14f, 0.055f, 1f);
                Assert.Greater(f.At(p), 0.9f); Assert.Less(f.At(p + Vector3.right * 0.4f), 0.01f);
                f.Tick(p + Vector3.right * 10f, 0f, 0.016f); Assert.Greater(f.At(p), 0.9f, "карта сдвинулась, след на месте");
                for (int i = 0; i < 600; i++) f.Tick(p, 0.25f, 0.016f);
                Assert.Less(f.At(p), 0.05f, "замело");
                f.Stamp(p, Vector3.forward, 0.14f, 0.055f, 1f);
                f.Tick(p + Vector3.right * 30f, 0f, 0.016f); f.Tick(p, 0f, 0.016f); Assert.Less(f.At(p), 0.01f, "далеко ушли — след забыт");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ChosenSeason_KeepsSeason_ButDaysDiffer()
        {
            for (int s = 0; s < 4; s++)
            {
                var seen = new System.Collections.Generic.HashSet<DayWeather>();
                for (int day = 0; day < 40; day++)
                {
                    int d = YearCycle.DayWithin((Season)s, day, 3);
                    Assert.AreEqual((Season)s, YearCycle.SeasonOf(d, 3));
                    seen.Add(YearCycle.WeatherOf(d, 3));
                }
                Assert.Greater(seen.Count, 1, "погода меняется и в выбранном сезоне");
            }
        }
    }
}
