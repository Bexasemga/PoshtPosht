using NUnit.Framework;
using Posht.Graphics;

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
    }
}
