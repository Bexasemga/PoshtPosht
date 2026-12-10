using NUnit.Framework;
using Posht.Riding;
using UnityEngine;

namespace Posht.Tests.EditMode
{
    public sealed class CarLogicTests
    {
        static CarFeel Feel() => ScriptableObject.CreateInstance<CarFeel>();

        static int Drift(DriftCharge d, float seconds, float steer = 1f, float speed = 12f)
        {
            int fired = 0;
            for (float t = 0; t < seconds; t += 0.02f) fired = Mathf.Max(fired, d.Tick(0.02f, true, steer, speed, true));
            return Mathf.Max(fired, d.Tick(0.02f, false, steer, speed, true));
        }

        [TestCase(0.5f, 0)]
        [TestCase(1.0f, 1)]
        [TestCase(1.8f, 2)]
        [TestCase(2.7f, 3)]
        public void DriftChargeGivesTurboLevel(float hold, int level)
        {
            var d = new DriftCharge(Feel());
            Assert.AreEqual(level, Drift(d, hold));
            Assert.AreEqual(level > 0, d.Boosting);
        }

        [Test]
        public void HigherTurboLastsLongerAndIsFaster()
        {
            var f = Feel();
            var a = new DriftCharge(f); a.Fire(1);
            var b = new DriftCharge(f); b.Fire(3);
            Assert.Greater(b.BoostTimer, a.BoostTimer);
            Assert.Greater(b.BoostExtra, a.BoostExtra);
            Assert.AreEqual(f.boost1Duration, a.BoostTimer, 1e-4f);
        }

        [Test]
        public void NoDriftWhenSlowOrStraightOrAirborne()
        {
            var f = Feel();
            var d = new DriftCharge(f);
            d.Tick(0.02f, true, 1f, f.driftMinSpeed - 1f, true);
            Assert.IsFalse(d.Drifting, "медленно");
            d.Tick(0.02f, true, 0f, 12f, true);
            Assert.IsFalse(d.Drifting, "без руля");
            d.Tick(0.02f, true, 1f, 12f, false);
            Assert.IsFalse(d.Drifting, "в воздухе");
            d.Tick(0.02f, true, -1f, 12f, true);
            Assert.IsTrue(d.Drifting);
            Assert.AreEqual(-1, d.Dir);
        }

        [Test]
        public void CountersteerChargesSlowerAndStallCancels()
        {
            var f = Feel();
            var into = new DriftCharge(f);
            var counter = new DriftCharge(f);
            into.Tick(0.02f, true, 1f, 12f, true);
            counter.Tick(0.02f, true, 1f, 12f, true);
            for (int i = 0; i < 50; i++) { into.Tick(0.02f, true, 1f, 12f, true); counter.Tick(0.02f, true, -1f, 12f, true); }
            Assert.Greater(into.Charge, counter.Charge * 1.5f);
            // скорость упала — занос гаснет без турбо
            for (int i = 0; i < 100; i++) into.Tick(0.02f, true, 1f, 12f, true);
            Assert.AreEqual(0, into.Tick(0.02f, true, 1f, 1f, true));
            Assert.IsFalse(into.Drifting);
            Assert.IsFalse(into.Boosting);
        }

        [Test]
        public void BoostTimesOut()
        {
            var d = new DriftCharge(Feel());
            d.Fire(2);
            for (int i = 0; i < 200; i++) d.Tick(0.02f, false, 0f, 15f, true);
            Assert.IsFalse(d.Boosting);
            Assert.AreEqual(0f, d.BoostExtra);
        }

        [Test]
        public void GearboxShiftsUpFourTimesAndDown()
        {
            var g = new FakeGearbox();
            int ups = 0;
            for (float v = 0; v <= 19f; v += 0.1f) if (g.Tick(v, 19f, 4)) ups++;
            Assert.AreEqual(3, ups, "1→2→3→4");
            Assert.AreEqual(4, g.Gear);
            for (float v = 19f; v >= 0f; v -= 0.1f) g.Tick(v, 19f, 4);
            Assert.AreEqual(1, g.Gear);
        }

        [Test]
        public void GearboxRpmRisesWithinGearAndDropsOnShift()
        {
            var g = new FakeGearbox();
            g.Tick(2f, 19f, 4); float low = g.Rpm01;
            g.Tick(4.5f, 19f, 4); float high = g.Rpm01;
            Assert.Greater(high, low);
            g.Tick(5f, 19f, 4);
            Assert.AreEqual(2, g.Gear);
            Assert.Less(g.Rpm01, 0.2f);
        }

        [Test]
        public void GearboxNoHuntingAtBoundary()
        {
            var g = new FakeGearbox();
            int changes = 0, last = 1;
            for (int i = 0; i < 200; i++)
            {
                g.Tick(4.75f + Mathf.Sin(i) * 0.3f, 19f, 4);
                if (g.Gear != last) { changes++; last = g.Gear; }
            }
            Assert.LessOrEqual(changes, 1);
        }
    }
}
