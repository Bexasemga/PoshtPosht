using UnityEngine;

namespace Posht.Riding
{
    [CreateAssetMenu(menuName = "Posht/Feel/Walk")]
    public sealed class WalkFeel : ScriptableObject
    {
        [Tooltip("Высота глаз, м"), Range(1.3f, 1.9f)] public float eyeHeight = 1.62f;
        [Tooltip("Покачивание при ходьбе, м"), Range(0f, 0.08f)] public float bobHeight = 0.025f;
        [Tooltip("Частота шагов на бегу, Гц"), Range(0.8f, 3f)] public float stepRate = 1.9f;
        [Tooltip("Дальность «взять», м"), Range(1f, 4f)] public float reach = 2.2f;
        [Tooltip("Руки: вперёд, м"), Range(0.2f, 0.8f)] public float handsForward = 0.42f;
        [Tooltip("Руки: вниз, м"), Range(0f, 0.6f)] public float handsDown = 0.3f;
        [Header("Руки и предметы")]
        [Tooltip("Руки: в стороны, м"), Range(0.05f, 0.4f)] public float handsApart = 0.2f;
        [Tooltip("Покачивание рук на ходу, м"), Range(0f, 0.06f)] public float handBob = 0.018f;
        [Tooltip("Инерция рук при повороте взгляда"), Range(0f, 0.01f)] public float handSway = 0.0025f;
        [Tooltip("Возврат рук на место, 1/с"), Range(2f, 30f)] public float handSpring = 10f;
        [Tooltip("Конус «взять», градусы"), Range(5f, 45f)] public float grabCone = 22f;
        [Tooltip("Рассмотреть: расстояние до глаз, м"), Range(0.2f, 0.8f)] public float inspectDistance = 0.36f;
        [Tooltip("Рассмотреть: скорость вращения"), Range(0.5f, 6f)] public float inspectSpin = 2.5f;
        [Tooltip("Бросок, м/с (если некуда положить)"), Range(0f, 4f)] public float dropSpeed = 1.2f;
    }
}
