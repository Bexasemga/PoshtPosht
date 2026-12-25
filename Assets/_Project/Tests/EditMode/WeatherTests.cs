using NUnit.Framework;
using Posht.Graphics;
using UnityEngine;

namespace Posht.Tests
{
    /// <summary>Графика по ТЗ: погода — старт ясный, ливень по расписанию, после дождя мокро и постепенно сохнет.</summary>
    public class WeatherTests
    {
        static void Run(Weather w, float minutes, float seconds)
        {
            for (float t = 0; t < seconds; t += 0.1f) w.Tick(minutes, 0.1f);
        }

        [Test]
        public void StartsClear_AndStaysClearOutsideSchedule()
        {
            var w = new Weather();
            Assert.AreEqual(0f, w.Rain); Assert.AreEqual(0f, w.Wet); Assert.AreEqual(0f, w.Overcast);
            Run(w, 7 * 60 + 35, 60f);
            Assert.AreEqual(0f, w.Rain, "утром дождя нет");
            Assert.AreEqual(0f, w.Wet);
        }

        [Test]
        public void Shower_CloudsFirst_ThenRain_ThenDries()
        {
            var w = new Weather();
            float inShower = w.showerStart + 5f;
            Run(w, inShower, 3f);
            Assert.Greater(w.Overcast, 0f, "тучи набегают");
            Assert.AreEqual(0f, w.Rain, "дождь не раньше туч");
            Run(w, inShower, 30f);
            Assert.AreEqual(1f, w.Rain, 1e-3, "ливень");
            Assert.Greater(w.Wet, 0.3f, "земля намокает");
            float wet = w.Wet;
            Run(w, w.showerEnd + 5f, 20f);
            Assert.AreEqual(0f, w.Rain, 1e-3, "дождь кончился");
            Assert.Less(w.Wet, wet, "сохнет");
            Assert.Greater(w.Wet, 0f, "но не мгновенно");
            Run(w, w.showerEnd + 5f, w.drySeconds + 10f);
            Assert.AreEqual(0f, w.Wet, 1e-3, "высохло");
        }

        [Test]
        public void Forced_OverridesSchedule()
        {
            var w = new Weather { Forced = true };
            Assert.IsTrue(w.WantsRain(8 * 60));
            w.Forced = false;
            Assert.IsFalse(w.WantsRain(w.showerStart + 1f));
            w.Snap(true);
            Assert.AreEqual(1f, w.Rain); Assert.AreEqual(1f, w.Wet);
        }

        static SkyLook SkyOf(DayWeather kind, float minutes, (float, float)? rain = null)
        {
            var w = new Weather(); w.SetDay(kind, rain); w.Tick(minutes, 0.1f);
            return w.Sky;
        }

        [Test]
        public void Sky_DependsOnDayWeather()
        {
            float noon = 13 * 60;
            Assert.Less(SkyOf(DayWeather.Heat, noon).Cover, SkyOf(DayWeather.Clear, noon).Cover, "в жару небо чище");
            Assert.Less(SkyOf(DayWeather.Frost, noon).Cover, 0.15f, "мороз — ясно");
            Assert.Greater(SkyOf(DayWeather.Drizzle, noon).Cover, 0.65f, "морось — сплошная пелена");
            Assert.Greater(SkyOf(DayWeather.Snowfall, noon).Cover, 0.65f);
            Assert.Less(SkyOf(DayWeather.Drizzle, noon).Type, 0.3f, "слоистые");
        }

        [Test]
        public void Sky_StormGrowsBeforeRain_WithoutOvercast()
        {
            var rain = (16f * 60, 17f * 60);
            SkyLook early = SkyOf(DayWeather.Thunder, 12 * 60, rain), late = SkyOf(DayWeather.Thunder, 15 * 60 + 55, rain);
            Assert.Greater(late.Cover, early.Cover + 0.1f, "облака растут заранее");
            Assert.Greater(late.Type, 0.9f, "и вырастают в башни");
        }

        [Test]
        public void Sky_IsSmooth_AndSnapJumps()
        {
            var w = new Weather(); w.SetDay(DayWeather.Clear, null); w.Tick(600, 0.1f);
            float was = w.Sky.Cover;
            w.SetDay(DayWeather.Drizzle, null); w.Tick(600, 0.1f);
            Assert.AreEqual(was, w.Sky.Cover, 0.02f, "смена погоды не дёргает небо");
            w.Snap(true); w.Tick(600, 0.1f);
            Assert.Greater(w.Sky.Cover, 0.9f, "ливень — небо закрыто");
            w.Snap(false); w.Tick(600, 0.1f);
            Assert.Greater(w.Sky.Cover, 0.6f, "Snap сразу даёт небо дня");
        }

        [Test]
        public void Lightning_OnlyInThunder_AndGlowsFarAwayBeforeRain()
        {
            foreach (var kind in new[] { DayWeather.Thunder, DayWeather.Shower })
            {
                var w = new Weather(); w.SetDay(kind, (15 * 60f, 16 * 60f));
                int far = 0, near = 0; float top = 0f;
                w.Lightning += d => { if (d > 2100f) far++; else near++; };
                for (int i = 0; i < 6000; i++)                                     // полтора часа до дождя и сам дождь
                {
                    w.Tick(14 * 60f + 20f + i * 0.015f, 0.05f);
                    top = Mathf.Max(top, w.Flash);
                    Assert.That(w.Flash, Is.InRange(0f, 1f));
                }
                if (kind == DayWeather.Thunder) { Assert.Greater(far, 0, "зарницы до дождя"); Assert.Greater(near, 0, "молнии в дождь"); Assert.Greater(top, 0.4f); }
                else { Assert.AreEqual(0, far + near, "в обычный ливень молний нет"); Assert.AreEqual(0f, w.Storm); }
            }
        }
    }
}
