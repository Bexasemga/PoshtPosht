using UnityEngine;

namespace Posht.Gameplay.Cart
{
    /// <summary>Формулы raycast-подвески и трения колеса (чистые функции, покрыты тестами).</summary>
    public static class SuspensionMath
    {
        /// <summary>Сжатие пружины (м): длина луча до земли против полной длины (ход + радиус колеса).</summary>
        public static float Compression(float hitDistance, float rayLength) => Mathf.Max(0f, rayLength - hitDistance);

        /// <summary>Сила пружины+демпфера вдоль оси подвески, Н. Не тянет колесо вниз (только толкает).</summary>
        public static float SpringForce(float compression, float compressionVelocity, float stiffness, float damping)
            => Mathf.Max(0f, compression * stiffness + compressionVelocity * damping);

        /// <summary>
        /// Боковая сила колеса: гасит боковое скольжение, но не больше трения (μ·N) — при перегрузе тачку «сносит».
        /// </summary>
        public static float LateralForce(float lateralSpeed, float massShare, float dt, float grip, float normalForce, float mu)
        {
            float wanted = -lateralSpeed * massShare / dt * grip;
            float limit = mu * normalForce;
            return Mathf.Clamp(wanted, -limit, limit);
        }

        /// <summary>Сопротивление качению, Н (против продольной скорости).</summary>
        public static float RollingResistance(float forwardSpeed, float normalForce, float coefficient)
        {
            if (Mathf.Abs(forwardSpeed) < 0.01f) return 0f;
            return -Mathf.Sign(forwardSpeed) * normalForce * coefficient;
        }
    }
}
