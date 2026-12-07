using UnityEngine;
using UnityEngine.InputSystem;

namespace Posht.DevTools
{
    /// <summary>
    /// Свободная камера для облёта greybox-сцены (только для разработки).
    /// ПКМ (зажать) — осмотр мышью; WASD — движение; Q/E — вниз/вверх;
    /// Shift — быстрее; колесо мыши — базовая скорость.
    /// </summary>
    public sealed class DebugFlyCamera : MonoBehaviour
    {
        [SerializeField] float speed = 12f;
        [SerializeField] float lookSensitivity = 0.15f;

        float _yaw, _pitch;

        void OnEnable()
        {
            var e = transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180 ? e.x - 360 : e.x;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            if (mouse.rightButton.isPressed)
            {
                Vector2 d = mouse.delta.ReadValue() * lookSensitivity;
                _yaw += d.x;
                _pitch = Mathf.Clamp(_pitch - d.y, -89f, 89f);
                transform.rotation = Quaternion.Euler(_pitch, _yaw, 0);
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                speed = Mathf.Clamp(speed * (scroll > 0 ? 1.15f : 1f / 1.15f), 1f, 200f);

            Vector3 move = Vector3.zero;
            if (kb.wKey.isPressed) move += transform.forward;
            if (kb.sKey.isPressed) move -= transform.forward;
            if (kb.dKey.isPressed) move += transform.right;
            if (kb.aKey.isPressed) move -= transform.right;
            if (kb.eKey.isPressed) move += Vector3.up;
            if (kb.qKey.isPressed) move -= Vector3.up;

            float mul = kb.leftShiftKey.isPressed ? 4f : 1f;
            transform.position += move * (speed * mul * Time.unscaledDeltaTime);
        }
    }
}
