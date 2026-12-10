using UnityEngine;

namespace Posht.Riding
{
    [CreateAssetMenu(menuName = "Posht/Feel/CameraComfort")]
    public sealed class CameraComfort : ScriptableObject
    {
        [Tooltip("FOV от первого лица, °"), Range(70f, 100f)] public float firstPersonFov = 80f;
        [Tooltip("FOV от третьего лица, °"), Range(45f, 90f)] public float thirdPersonFov = 60f;
        [Tooltip("Сила покачивания (0 — нет)"), Range(0f, 1f)] public float bob = 1f;
        [Tooltip("Покачивание от первого лица, доля"), Range(0f, 1f)] public float firstPersonBob = 0.35f;
        [Tooltip("Тряска на скорости"), Range(0f, 1f)] public float shake = 0.6f;
        [Tooltip("FOV-эффект скорости"), Range(0f, 1f)] public float fovEffect = 1f;
        [Tooltip("FOV-эффект от первого лица, доля"), Range(0f, 1f)] public float firstPersonFovEffect = 0.5f;
        [Tooltip("Чувствительность обзора"), Range(0.2f, 3f)] public float lookSensitivity = 1f;
        [Tooltip("Камера сама заходит за спину через, с"), Range(0.3f, 5f)] public float recenterDelay = 1.5f;
        [Tooltip("Переход 1-е ↔ 3-е лицо, с"), Range(0.05f, 1f)] public float switchTime = 0.35f;
    }
}
