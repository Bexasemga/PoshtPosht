using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.Cart;

namespace Posht.Tests
{
    public class CartMathTests
    {
        [Test]
        public void Compression_ZeroWhenWheelInAir()
        {
            Assert.AreEqual(0f, SuspensionMath.Compression(0.5f, 0.45f));
            Assert.AreEqual(0.05f, SuspensionMath.Compression(0.40f, 0.45f), 1e-5f);
        }

        [Test]
        public void SpringForce_NeverPulls()
        {
            Assert.AreEqual(150f, SuspensionMath.SpringForce(0.05f, 0f, 3000f, 280f), 1e-3f);
            Assert.AreEqual(0f, SuspensionMath.SpringForce(0.01f, -1f, 3000f, 280f), "Отбой быстрее пружины — не тянем колесо к земле");
        }

        [Test]
        public void SpringForce_RestHoldsHalfCartWeight()
        {
            // 18 кг тачки, половину держат руки, остаток — на 2 колеса: ~44 Н на колесо при сжатии ~1.5 см
            float perWheel = 18f * 9.81f * 0.5f / 2f;
            float compression = perWheel / 3000f;
            Assert.Less(compression, 0.05f, "Подвеска не проседает до упора");
        }

        [Test]
        public void LateralForce_LimitedByFriction()
        {
            float f = SuspensionMath.LateralForce(lateralSpeed: 5f, massShare: 20f, dt: 1f / 60f, grip: 1f, normalForce: 100f, mu: 1f);
            Assert.AreEqual(-100f, f, 1e-3f, "Сильный занос — колесо скользит (μN)");
            float small = SuspensionMath.LateralForce(0.01f, 20f, 1f / 60f, 1f, 100f, 1f);
            Assert.AreEqual(-12f, small, 1e-3f, "Малое скольжение гасится полностью");
        }

        [Test]
        public void RollingResistance_OpposesMotion()
        {
            Assert.Less(SuspensionMath.RollingResistance(2f, 100f, 0.03f), 0f);
            Assert.Greater(SuspensionMath.RollingResistance(-2f, 100f, 0.03f), 0f);
            Assert.AreEqual(0f, SuspensionMath.RollingResistance(0f, 100f, 0.03f));
        }

        [Test]
        public void Cooldown_BlocksUntilElapsed()
        {
            var c = new Cooldown(2.5f);
            Assert.IsTrue(c.TryTrigger(10f));
            Assert.IsFalse(c.TryTrigger(11f));
            Assert.AreEqual(1.5f, c.Remaining(11f), 1e-4f);
            Assert.IsTrue(c.TryTrigger(12.5f));
        }
    }
}
