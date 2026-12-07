using UnityEngine;
using UnityEngine.InputSystem;

namespace Posht.DevTools
{
    /// <summary>
    /// F2 — свободная камера (облёт) вкл/выкл. На время облёта отключает перечисленные компоненты
    /// (CinemachineBrain, ввод игрока), чтобы WASD не двигал персонажа.
    /// </summary>
    public sealed class DebugHotkeys : MonoBehaviour
    {
        [SerializeField] DebugFlyCamera flyCamera;
        [SerializeField] Behaviour[] disableWhileFlying;

        void Start() => SetFlying(false);

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f2Key.wasPressedThisFrame)
                SetFlying(!flyCamera.enabled);
        }

        void SetFlying(bool flying)
        {
            if (!flyCamera) return;
            flyCamera.enabled = flying;
            foreach (var b in disableWhileFlying)
                if (b) b.enabled = !flying;
        }
    }
}
