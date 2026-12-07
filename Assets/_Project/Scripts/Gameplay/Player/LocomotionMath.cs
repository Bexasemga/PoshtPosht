using UnityEngine;

namespace Posht.Gameplay.Player
{
    /// <summary>Чистая математика передвижения (без состояния) — покрыта EditMode-тестами.</summary>
    public static class LocomotionMath
    {
        public const float DeadZone = 0.1f;

        /// <summary>Ввод стика/клавиш → направление в мире относительно курса камеры (длина ≤ 1).</summary>
        public static Vector3 CameraRelative(Vector2 input, float cameraYawDeg)
        {
            input = Vector2.ClampMagnitude(input, 1f);
            var rot = Quaternion.Euler(0f, cameraYawDeg, 0f);
            return rot * new Vector3(input.x, 0f, input.y);
        }

        /// <summary>
        /// Скорость по отклонению стика: до половины — шаг (0…walk), дальше — до бега (walk…run).
        /// С зажатым «шагом» (Ctrl) — максимум walk. Мёртвая зона → 0.
        /// </summary>
        public static float SpeedForInput(float magnitude, bool walkHeld, float walkSpeed, float runSpeed)
        {
            magnitude = Mathf.Clamp01(magnitude);
            if (magnitude < DeadZone) return 0f;
            float t = (magnitude - DeadZone) / (1f - DeadZone);
            if (walkHeld) return walkSpeed * t;
            return t < 0.5f
                ? Mathf.Lerp(0f, walkSpeed, t / 0.5f)
                : Mathf.Lerp(walkSpeed, runSpeed, (t - 0.5f) / 0.5f);
        }

        /// <summary>Горизонтальный разгон/торможение к целевой скорости с ограничением изменения за шаг.</summary>
        public static Vector3 Accelerate(Vector3 current, Vector3 target, float maxDelta)
            => Vector3.MoveTowards(current, target, maxDelta);
    }
}
