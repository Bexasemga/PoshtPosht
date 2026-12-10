using UnityEngine;

namespace Posht.Riding
{
    [CreateAssetMenu(menuName = "Posht/Feel/Car")]
    public sealed class CarFeel : ScriptableObject
    {
        [Header("Двигатель")]
        [Tooltip("Макс. скорость, м/с"), Range(8f, 40f)] public float maxSpeed = 19f;
        [Tooltip("Разгон, м/с²"), Range(2f, 25f)] public float acceleration = 8f;
        [Tooltip("Тормоз, м/с²"), Range(4f, 40f)] public float brake = 16f;
        [Tooltip("Назад, м/с"), Range(2f, 12f)] public float reverseSpeed = 6f;
        [Tooltip("Передач"), Range(2, 6)] public int gears = 4;
        [Tooltip("Пинок при переключении, м/с"), Range(0f, 2f)] public float shiftKick = 0.6f;
        [Tooltip("Масса, кг"), Range(500f, 2200f)] public float mass = 1100f;
        [Header("Руль и сцепление")]
        [Tooltip("Руль на месте, °"), Range(10f, 45f)] public float steerLow = 32f;
        [Tooltip("Руль на максимуме, °"), Range(3f, 30f)] public float steerHigh = 12f;
        [Tooltip("Сцепление (гашение заноса, доля/с)"), Range(0.5f, 20f)] public float grip = 8f;
        [Tooltip("Сцепление в дрифте"), Range(0f, 10f)] public float driftGrip = 1.2f;
        [Tooltip("Доворот носа в дрифте, °/с"), Range(0f, 120f)] public float driftYaw = 55f;
        [Tooltip("Мин. скорость дрифта, м/с"), Range(2f, 15f)] public float driftMinSpeed = 7f;
        [Header("Мини-турбо (заряд, с → буст)")]
        [Tooltip("Уровень 1: держать, с"), Range(0.2f, 3f)] public float boost1Time = 0.7f;
        [Tooltip("Уровень 2: держать, с"), Range(0.5f, 4f)] public float boost2Time = 1.5f;
        [Tooltip("Уровень 3: держать, с"), Range(0.8f, 5f)] public float boost3Time = 2.4f;
        [Tooltip("Буст: прибавка, м/с"), Range(1f, 15f)] public float boostSpeed = 5f;
        [Tooltip("Буст ур.1: длит., с"), Range(0.2f, 3f)] public float boost1Duration = 0.7f;
        [Tooltip("Буст ур.2: длит., с"), Range(0.2f, 3f)] public float boost2Duration = 1.2f;
        [Tooltip("Буст ур.3: длит., с"), Range(0.2f, 4f)] public float boost3Duration = 1.8f;
        [Header("Подвеска")]
        [Tooltip("Жёсткость пружин"), Range(5000f, 90000f)] public float spring = 38000f;
        [Tooltip("Демпфер"), Range(500f, 9000f)] public float damper = 3200f;
        [Tooltip("Ход подвески, м"), Range(0.05f, 0.5f)] public float travel = 0.22f;
        [Tooltip("Стабилизатор крена"), Range(0f, 20f)] public float uprightAssist = 6f;
        [Tooltip("Прижим (×скорость²)"), Range(0f, 10f)] public float downforce = 2f;
        [Header("Камера и звук")]
        [Tooltip("FOV на максимуме, +°"), Range(0f, 30f)] public float fovSpeed = 16f;
        [Tooltip("FOV в бусте, +°"), Range(0f, 20f)] public float fovBoost = 6f;
        [Tooltip("Камера сзади, м"), Range(3f, 12f)] public float camDistance = 5.5f;
        [Tooltip("Камера выше, м"), Range(0.5f, 5f)] public float camHeight = 2.1f;
        [Tooltip("Громкость мотора"), Range(0f, 1f)] public float engineVolume = 0.6f;
        [Tooltip("1-е лицо: высота глаз, м"), Range(1f, 1.9f)] public float fpEyeHeight = 1.5f;
        [Tooltip("1-е лицо: глаза вперёд, м"), Range(-0.3f, 0.9f)] public float fpEyeForward = 0.42f;
        [Header("Помощь")]
        [Tooltip("Сброс, если перевернулась, с"), Range(0.5f, 5f)] public float flipResetTime = 1.5f;
        [Tooltip("Сброс, если застряла (газ, стоит), с"), Range(1f, 6f)] public float stuckResetTime = 2.5f;
        [Tooltip("Помощь против заноса"), Range(0f, 1f)] public float stabilityAssist = 0.5f;
        [Header("Салон: приборы, свет, радио, брелок")]
        [Tooltip("Стрелки: частота, Гц (меньше — ленивее)"), Range(0.5f, 8f)] public float needleFreq = 2.2f;
        [Tooltip("Стрелки: затухание (меньше — качаются)"), Range(0.1f, 1.5f)] public float needleDamping = 0.6f;
        [Tooltip("Тахометр: кивок при переключении"), Range(0f, 20f)] public float tachoKick = 9f;
        [Tooltip("Подсветка приборов (яркость)"), Range(0f, 4f)] public float dashGlow = 1.6f;
        [Tooltip("Фары: ближний, яркость"), Range(0f, 30f)] public float headLow = 9f;
        [Tooltip("Фары: дальний, яркость"), Range(0f, 60f)] public float headHigh = 20f;
        [Tooltip("Фары: дальность ближнего, м"), Range(5f, 60f)] public float headRange = 26f;
        [Tooltip("Поворотник: миганий в секунду"), Range(0.5f, 3f)] public float blinkHz = 1.5f;
        [Tooltip("Радио: громкость"), Range(0f, 1f)] public float radioVolume = 0.55f;
        [Tooltip("Ишак-брелок: длина нитки, м (больше — медленнее)"), Range(0.04f, 0.5f)] public float plushLength = 0.16f;
        [Tooltip("Ишак-брелок: затухание"), Range(0.05f, 5f)] public float plushDamping = 0.9f;
        [Tooltip("Ишак-брелок: чувствительность к рывкам"), Range(0f, 3f)] public float plushGain = 1.3f;
        [Tooltip("Дрожь руля на холостых, °"), Range(0f, 2f)] public float idleShake = 0.35f;
        [Tooltip("Солнечная полоса на торпедо (яркость)"), Range(0f, 0.6f)] public float sunStripe = 0.16f;
        [Tooltip("Бензин: расход, доля бака на км"), Range(0f, 0.2f)] public float fuelPerKm = 0.012f;

        /// <summary>Значения «по умолчанию» для лёгкого хэтча и тяжёлого седана (микровэн — значения полей выше).</summary>
        public void ApplyPreset(string model)
        {
            switch (model)
            {
                case "Hatch": // лёгкий, вёрткий, слабый
                    maxSpeed = 16.5f; acceleration = 6.8f; brake = 17f; gears = 4; shiftKick = 0.4f; mass = 820f;
                    steerLow = 37f; steerHigh = 14f; grip = 8.5f; driftYaw = 64f; driftMinSpeed = 6f;
                    spring = 27000f; damper = 2300f; travel = 0.2f; camDistance = 4.8f; camHeight = 1.8f;
                    engineVolume = 0.55f; stabilityAssist = 0.45f;
                    break;
                case "Sedan": // тяжелее, устойчивый, быстрее
                    maxSpeed = 23f; acceleration = 8.6f; brake = 15f; gears = 5; shiftKick = 0.5f; mass = 1250f;
                    steerLow = 30f; steerHigh = 10f; grip = 10f; driftYaw = 48f; driftMinSpeed = 8f;
                    spring = 42000f; damper = 3700f; travel = 0.2f; camDistance = 6f; camHeight = 1.9f;
                    stabilityAssist = 0.7f; uprightAssist = 7f;
                    break;
            }
        }
    }
}
