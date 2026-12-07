using NUnit.Framework;
using Posht.Gameplay.Player;
using UnityEngine;

namespace Posht.Tests
{
    public class LocomotionMathTests
    {
        [Test]
        public void CameraRelative_Yaw0_UpIsNorth()
        {
            var d = LocomotionMath.CameraRelative(Vector2.up, 0f);
            Assert.AreEqual(0f, d.x, 1e-4f);
            Assert.AreEqual(1f, d.z, 1e-4f);
        }

        [Test]
        public void CameraRelative_Yaw90_UpIsEast()
        {
            var d = LocomotionMath.CameraRelative(Vector2.up, 90f);
            Assert.AreEqual(1f, d.x, 1e-4f);
            Assert.AreEqual(0f, d.z, 1e-4f);
        }

        [Test]
        public void CameraRelative_DiagonalKeys_ClampedToUnit()
        {
            var d = LocomotionMath.CameraRelative(new Vector2(1, 1), 0f);
            Assert.AreEqual(1f, d.magnitude, 1e-4f);
            Assert.AreEqual(0f, d.y);
        }

        [TestCase(0.05f, false, 0f)]     // мёртвая зона
        [TestCase(1f, false, 4.2f)]      // полный стик — бег
        [TestCase(1f, true, 1.6f)]       // с «шагом» — не быстрее шага
        [TestCase(0.55f, false, 1.6f)]   // середина хода — шаг
        public void SpeedForInput(float mag, bool walk, float expected)
        {
            Assert.AreEqual(expected, LocomotionMath.SpeedForInput(mag, walk, 1.6f, 4.2f), 0.01f);
        }

        [Test]
        public void SpeedForInput_IsMonotonic()
        {
            float prev = -1;
            for (float m = 0; m <= 1f; m += 0.05f)
            {
                float s = LocomotionMath.SpeedForInput(m, false, 1.6f, 4.2f);
                Assert.GreaterOrEqual(s, prev);
                prev = s;
            }
        }

        [Test]
        public void Accelerate_LimitsChangePerStep()
        {
            var v = LocomotionMath.Accelerate(Vector3.zero, new Vector3(0, 0, 10), 0.5f);
            Assert.AreEqual(0.5f, v.magnitude, 1e-4f);
        }
    }
}
