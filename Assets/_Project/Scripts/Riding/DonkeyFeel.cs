using UnityEngine;

namespace Posht.Riding
{
    [CreateAssetMenu(menuName = "Posht/Feel/Donkey")]
    public sealed class DonkeyFeel : ScriptableObject
    {
        [Header("Аллюры, м/с")]
        [Tooltip("Шаг, м/с"), Range(0.5f, 4f)] public float walkSpeed = 1.6f;
        [Tooltip("Рысь, м/с"), Range(1.5f, 7f)] public float trotSpeed = 3.6f;
        [Tooltip("Галоп, м/с"), Range(3f, 12f)] public float gallopSpeed = 7.0f;
        [Tooltip("Галоп включается после полного стика, с"), Range(0f, 2f)] public float gallopDelay = 0.6f;
        [Tooltip("Разгон, м/с²"), Range(1f, 25f)] public float acceleration = 6f;
        [Tooltip("Торможение, м/с²"), Range(1f, 30f)] public float deceleration = 9f;
        [Header("Длина шага (м на цикл ног)")]
        [Tooltip("Шаг: длина шага, м"), Range(0.4f, 2f)] public float strideWalk = 0.9f;
        [Tooltip("Рысь: длина шага, м"), Range(0.6f, 3f)] public float strideTrot = 1.4f;
        [Tooltip("Галоп: длина шага, м"), Range(1f, 4f)] public float strideGallop = 2.2f;
        [Tooltip("Рывок: длина шага, м"), Range(1f, 5f)] public float strideDash = 3.2f;
        [Header("Поворот")]
        [Tooltip("Поворот на шаге, °/с"), Range(30f, 360f)] public float turnRateSlow = 140f;
        [Tooltip("Поворот в галопе, °/с"), Range(20f, 240f)] public float turnRateFast = 75f;
        [Tooltip("Наклон в поворот, °"), Range(0f, 25f)] public float leanMax = 9f;
        [Tooltip("Огибать мелкие препятствия"), Range(0f, 1f)] public float avoidStrength = 0.7f;
        [Header("Рывок")]
        [Tooltip("Морковок (рывков)"), Range(1, 6)] public int carrots = 3;
        [Tooltip("Восстановление морковки шагом, с"), Range(0.5f, 10f)] public float carrotRegenWalk = 2.5f;
        [Tooltip("Восстановление морковки рысью, с"), Range(0.5f, 15f)] public float carrotRegenTrot = 4f;
        [Tooltip("Рывок: скорость, м/с"), Range(5f, 20f)] public float dashSpeed = 11.5f;
        [Tooltip("Рывок: длительность, с"), Range(0.3f, 4f)] public float dashTime = 1.6f;
        [Tooltip("Идеальный: скорость, м/с"), Range(5f, 22f)] public float perfectSpeed = 12.5f;
        [Tooltip("Идеальный: длительность, с"), Range(0.3f, 5f)] public float perfectTime = 2.2f;
        [Tooltip("Мимо такта: скорость, м/с"), Range(4f, 18f)] public float weakSpeed = 9.5f;
        [Tooltip("Мимо такта: длительность, с"), Range(0.2f, 3f)] public float weakTime = 1.0f;
        [Header("Такт копыт")]
        [Tooltip("Окно «идеально», мс"), Range(10f, 200f)] public float perfectWindowMs = 60f;
        [Tooltip("Окно «хорошо», мс"), Range(30f, 300f)] public float goodWindowMs = 150f;
        [Tooltip("Сдвиг такта (задержка экрана), мс"), Range(-150f, 150f)] public float beatOffsetMs = 0f;
        [Header("Характер")]
        [Tooltip("Нажатий для обиды"), Range(2, 10)] public int spamPresses = 4;
        [Tooltip("За сколько секунд эти нажатия"), Range(0.3f, 3f)] public float spamWindow = 1.2f;
        [Tooltip("Обида длится, с"), Range(0.3f, 4f)] public float sulkTime = 1.4f;
        [Tooltip("Доверие на старте (0–100)"), Range(0f, 100f)] public float startTrust = 20f;
        [Header("Ощущения")]
        [Tooltip("Отход камеры при рывке, м"), Range(0f, 1.5f)] public float dashKick = 0.4f;
        [Tooltip("FOV в галопе, +°"), Range(0f, 20f)] public float fovGallop = 7f;
        [Tooltip("FOV в рывке, +°"), Range(0f, 25f)] public float fovDash = 12f;
        [Tooltip("Покачивание в галопе, м"), Range(0f, 0.2f)] public float bobGallop = 0.05f;
        [Tooltip("Камера сзади, м"), Range(2f, 9f)] public float camDistance = 4.2f;
        [Tooltip("Камера выше, м"), Range(0.5f, 4f)] public float camHeight = 1.9f;
        [Tooltip("1-е лицо: высота глаз, м"), Range(0.8f, 2.2f)] public float fpEyeHeight = 1.9f;
        [Tooltip("1-е лицо: глаза вперёд от седла, м"), Range(-0.6f, 0.6f)] public float fpEyeForward = -0.3f;
        [Tooltip("Громкость копыт"), Range(0f, 1f)] public float hoofVolume = 0.7f;
        [Tooltip("Вибрация"), Range(0f, 1f)] public float vibration = 1f;
    }
}
