using UnityEngine;
using UnityEngine.InputSystem;

namespace Posht.Riding
{
    /// <summary>
    /// Ввод режимов езды. Карта действий собрана кодом (не трогает PoshtInput.inputactions):
    /// клавиатура/мышь, геймпад и экранные контролы (OnScreenStick/OnScreenButton пишут в виртуальный геймпад).
    /// Клавиши: WASD — движение, Space — рывок/дрифт, Q — «Иа!»/гудок, C — камера 1-е/3-е лицо,
    /// E — сесть/выйти, R/ЛКМ — взять предмет (от первого лица), ПКМ + мышь — обзор.
    /// </summary>
    public sealed class RideInput
    {
        public static RideInput Instance { get; } = new();

        readonly InputActionMap _map;
        readonly InputAction _move, _lookMouse, _lookHold, _lookStick, _boost, _horn, _camera, _mount, _grab;
        Vector2 _touchLook;

        RideInput()
        {
            _map = new InputActionMap("Ride");
            _move = _map.AddAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            _move.AddBinding("<Gamepad>/leftStick");
            _lookMouse = _map.AddAction("LookMouse", InputActionType.Value, "<Mouse>/delta");
            _lookHold = _map.AddAction("LookHold", InputActionType.Button, "<Mouse>/rightButton");
            _lookStick = _map.AddAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick");
            _boost = Button("Boost", "<Keyboard>/space", "<Gamepad>/buttonSouth", "<Gamepad>/rightTrigger");
            _horn = Button("Horn", "<Keyboard>/q", "<Gamepad>/buttonWest");
            _camera = Button("Camera", "<Keyboard>/c", "<Gamepad>/buttonNorth");
            _mount = Button("Mount", "<Keyboard>/e", "<Gamepad>/buttonEast");
            _grab = Button("Grab", "<Keyboard>/r", "<Mouse>/leftButton", "<Gamepad>/rightShoulder");
            _map.Enable();
        }

        InputAction Button(string name, params string[] paths)
        {
            var a = _map.AddAction(name, InputActionType.Button);
            foreach (var p in paths) a.AddBinding(p);
            return a;
        }

        /// <summary>Автопрогон (smoke): подменяет стик, null — обычный ввод.</summary>
        public Vector2? ScriptMove;
        public Vector2 Move => ScriptMove ?? Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
        public bool BoostPressed => _boost.WasPressedThisFrame();
        public bool BoostHeld => _boost.IsPressed();
        public bool BoostReleased => _boost.WasReleasedThisFrame();
        public bool HornPressed => _horn.WasPressedThisFrame();
        public bool CameraPressed => _camera.WasPressedThisFrame();
        public bool MountPressed => _mount.WasPressedThisFrame();
        public bool GrabPressed => _grab.WasPressedThisFrame() && !(Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && UnityEngine.EventSystems.EventSystem.current && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject());

        /// <summary>Свайп по экрану (пиксели, приведённые к высоте 1080) — от RideTouchControls.</summary>
        public void AddTouchLook(Vector2 delta) => _touchLook += delta;

        /// <summary>Поворот камеры за кадр в градусах: x — вправо, y — вверх.</summary>
        public Vector2 ConsumeLookDegrees(float dt, float sensitivity)
        {
            Vector2 deg = _touchLook * 0.18f;
            _touchLook = Vector2.zero;
            if (_lookHold.IsPressed()) deg += _lookMouse.ReadValue<Vector2>() * 0.15f;
            deg += _lookStick.ReadValue<Vector2>() * (160f * dt);
            return deg * sensitivity;
        }
    }
}
