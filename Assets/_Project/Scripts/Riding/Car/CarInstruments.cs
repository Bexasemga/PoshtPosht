using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Стрелка прибора с инерцией: пружина к цели (частота, затухание), импульс — для «кивка» тахометра.</summary>
    public sealed class NeedleSpring
    {
        public float Value, Vel;

        /// <summary>freq — собственная частота, Гц; damping 1 — без перелёта, меньше — с качанием.</summary>
        public float Step(float target, float dt, float freq, float damping, float targetVel = 0f)
        {
            float w = 2f * Mathf.PI * Mathf.Max(0.1f, freq);
            // полунеявный Эйлер, шаги не больше 1/120 с — устойчиво при любом кадре
            int n = Mathf.Max(1, Mathf.CeilToInt(dt * 120f));
            float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                Vel += (w * w * (target - Value) + 2f * damping * w * (targetVel - Vel)) * h;
                Value += Vel * h;
            }
            return Value;
        }

        public void Kick(float v) => Vel += v;
    }

    /// <summary>Шкала прибора: значение ↔ угол стрелки (градусы от «вверх», по часовой, как в Blender).</summary>
    public static class GaugeMath
    {
        public static float Angle(float value, float max, float minDeg, float maxDeg) =>
            Mathf.Lerp(minDeg, maxDeg, Mathf.Clamp01(value / Mathf.Max(1e-3f, max)));

        public static float Reading(float angleDeg, float max, float minDeg, float maxDeg) =>
            Mathf.InverseLerp(minDeg, maxDeg, angleDeg) * max;

        /// <summary>Обороты, тыс./мин: холостые ~0.9, на передаче — от 1.2 до 85% шкалы; газ на месте — перегазовка.</summary>
        public static float Rpm(float rpm01, float speed, float throttle, float rpmMax)
        {
            float top = rpmMax * 0.85f;
            if (Mathf.Abs(speed) < 0.6f) return Mathf.Lerp(0.9f, 2.6f, Mathf.Clamp01(Mathf.Abs(throttle)));
            return Mathf.Lerp(1.2f, top, Mathf.Clamp01(rpm01)) + Mathf.Abs(throttle) * 0.3f;
        }
    }

    /// <summary>
    /// Одометр: общий пробег (км, 6 цифр + десятые на барабане) и суточный (сброс). Хранение — снаружи
    /// (строка Save/Load для PlayerPrefs), здесь только счёт.
    /// </summary>
    public sealed class Odometer
    {
        public double TotalKm { get; private set; }
        public double TripKm { get; private set; }

        public Odometer(double totalKm = 0, double tripKm = 0) { TotalKm = totalKm; TripKm = tripKm; }

        public void AddMeters(float m)
        {
            if (m <= 0f || float.IsNaN(m)) return;
            TotalKm += m / 1000.0;
            TripKm += m / 1000.0;
            if (TotalKm >= 1_000_000) TotalKm -= 1_000_000; // барабан перевалил за 999999
            if (TripKm >= 1000) TripKm -= 1000;
        }

        public void ResetTrip() => TripKm = 0;

        /// <summary>Шесть целых цифр («087412»).</summary>
        public string Digits => ((long)System.Math.Floor(TotalKm)).ToString("000000");

        /// <summary>Десятые километра (цифра на барабане) и доля её поворота к следующей (0..1).</summary>
        public int Tenth => (int)(System.Math.Floor(TotalKm * 10) % 10);
        public float Roll => (float)(TotalKm * 10 - System.Math.Floor(TotalKm * 10));

        public string Trip => TripKm.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        public string Save() => FormattableString(TotalKm) + ";" + FormattableString(TripKm);

        public static Odometer Load(string s, double fallbackTotal)
        {
            if (!string.IsNullOrEmpty(s))
            {
                var p = s.Split(';');
                if (p.Length == 2 && double.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)
                    && double.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tr))
                    return new Odometer(t, tr);
            }
            return new Odometer(fallbackTotal);
        }

        static string FormattableString(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Брелок на нитке: двумерный маятник, раскачивается от ускорений машины (в осях машины).</summary>
    public sealed class Pendulum
    {
        public Vector2 Angle, Vel; // x — вперёд/назад (рад), y — вбок (рад)

        /// <summary>accel — ускорение машины в её осях (x — вправо, z — вперёд), м/с².</summary>
        public void Step(Vector3 accel, float dt, float length, float damping)
        {
            float g = 9.81f, L = Mathf.Max(0.02f, length);
            int n = Mathf.Max(1, Mathf.CeilToInt(dt * 240f));
            float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                // в системе машины на грузик действует сила инерции −a: разгон отклоняет назад, поворот — наружу
                var acc = new Vector2(
                    (-g * Mathf.Sin(Angle.x) - accel.z * Mathf.Cos(Angle.x)) / L,
                    (-g * Mathf.Sin(Angle.y) - accel.x * Mathf.Cos(Angle.y)) / L) - Vel * damping;
                Vel += acc * h;
                Angle += Vel * h;
            }
            Angle.x = Mathf.Clamp(Angle.x, -1.2f, 1.2f);
            Angle.y = Mathf.Clamp(Angle.y, -1.2f, 1.2f);
        }
    }
}
