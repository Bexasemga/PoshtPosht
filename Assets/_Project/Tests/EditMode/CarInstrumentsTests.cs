using NUnit.Framework;
using Posht.Riding;
using UnityEngine;

namespace Posht.Tests.EditMode
{
    /// <summary>Приборы машины: одометр считает метры, стрелка спидометра догоняет скорость, брелок качается от рывка.</summary>
    public class CarInstrumentsTests
    {
        [Test]
        public void Odometer_AddsMeters_AndTripResets()
        {
            var o = new Odometer(87412.3);
            for (int i = 0; i < 1000; i++) o.AddMeters(1.24f); // 1.24 км
            Assert.AreEqual(87413.54, o.TotalKm, 1e-4);
            Assert.AreEqual("087413", o.Digits);
            Assert.AreEqual(5, o.Tenth);
            Assert.AreEqual("1.2", o.Trip);
            o.ResetTrip();
            Assert.AreEqual("0.0", o.Trip);
            Assert.AreEqual(87413.54, o.TotalKm, 1e-4, "сброс суточного не трогает общий пробег");
        }

        [Test]
        public void Odometer_IgnoresBadInput_AndRollsOver()
        {
            var o = new Odometer(999_999.95);
            o.AddMeters(-5f);
            o.AddMeters(float.NaN);
            Assert.AreEqual(999_999.95, o.TotalKm, 1e-6);
            o.AddMeters(100f);
            Assert.AreEqual("000000", o.Digits, "после 999999 — снова с нуля, как барабан");
        }

        [Test]
        public void Odometer_SaveLoad_RoundTrip()
        {
            var o = new Odometer(41205.8, 12.34);
            var back = Odometer.Load(o.Save(), 0);
            Assert.AreEqual(o.TotalKm, back.TotalKm, 1e-9);
            Assert.AreEqual(o.TripKm, back.TripKm, 1e-9);
            Assert.AreEqual(5.0, Odometer.Load("мусор", 5).TotalKm, 1e-9);
            Assert.AreEqual(7.0, Odometer.Load(null, 7).TotalKm, 1e-9);
        }

        [Test]
        public void Speedometer_SettlesWithin3Kmh()
        {
            var n = new NeedleSpring();
            float speed = 0f;
            // разгон 0 → 72 км/ч за 4 с, потом ровно 72 км/ч
            for (float t = 0; t < 6f; t += 1f / 60f)
            {
                speed = Mathf.Min(72f, t * 18f);
                n.Step(speed, 1f / 60f, 2.2f, 0.6f);
            }
            Assert.AreEqual(72f, n.Value, 3f);
            // шкала: угол ↔ показание
            float a = GaugeMath.Angle(n.Value, 160f, -125f, 125f);
            Assert.AreEqual(n.Value, GaugeMath.Reading(a, 160f, -125f, 125f), 0.01f);
            Assert.AreEqual(-125f, GaugeMath.Angle(0f, 160f, -125f, 125f), 1e-4f);
            Assert.AreEqual(125f, GaugeMath.Angle(500f, 160f, -125f, 125f), 1e-4f, "за шкалу стрелка не уходит");
        }

        [Test]
        public void Speedometer_StableOnLongFrames()
        {
            var n = new NeedleSpring();
            for (int i = 0; i < 20; i++) n.Step(100f, 0.25f, 8f, 0.3f); // рывки по 250 мс
            Assert.AreEqual(100f, n.Value, 3f);
            Assert.IsFalse(float.IsNaN(n.Value));
        }

        [Test]
        public void Tachometer_IdleAndRedline()
        {
            Assert.AreEqual(0.9f, GaugeMath.Rpm(0f, 0f, 0f, 7f), 1e-4f);
            Assert.Greater(GaugeMath.Rpm(0f, 0f, 1f, 7f), 2f, "перегазовка на месте");
            Assert.Less(GaugeMath.Rpm(1f, 15f, 1f, 7f), 7f, "в красную зону не уходит");
        }

        [Test]
        public void Plush_SwingsBackOnAcceleration_AndSettles()
        {
            var p = new Pendulum();
            for (int i = 0; i < 30; i++) p.Step(new Vector3(0f, 0f, 6f), 1f / 60f, 0.16f, 0.9f); // разгон
            Assert.Less(p.Angle.x, -0.1f, "при разгоне брелок отклоняется назад");
            for (int i = 0; i < 900; i++) p.Step(Vector3.zero, 1f / 60f, 0.16f, 0.9f);
            Assert.Less(p.Angle.magnitude, 0.01f, "без рывков успокаивается");
            for (int i = 0; i < 30; i++) p.Step(new Vector3(5f, 0f, 0f), 1f / 60f, 0.16f, 0.9f); // поворот (ускорение вправо)
            Assert.Less(p.Angle.y, -0.1f, "в повороте брелок уходит наружу");
        }
    }
}
