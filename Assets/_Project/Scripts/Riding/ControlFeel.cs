using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Вкладка «Управление» в панели настроек: варианты экранного управления (дизайн 2026-12-13).
    /// Применяются при следующей посадке / следующем запуске сцены.
    /// </summary>
    [CreateAssetMenu(menuName = "Posht/Feel/Controls")]
    public sealed class ControlFeel : ScriptableObject
    {
        [Header("Стик")]
        [Tooltip("Плавающий стик: кольцо появляется под пальцем (выкл — стоит на месте)")] public bool floatingStick = true;
        [Header("Машина")]
        [Tooltip("Руль стрелками ◀ ▶ (выкл — стиком)")] public bool carArrows = true;
        [Tooltip("Отдельная кнопка ДРИФТ (выкл — дрифт: тормоз на повороте при газе)")] public bool driftButton = false;
        [Tooltip("Газ сам (как в Mario Kart Tour): тормоз — назад")] public bool autoGas = false;
    }
}
