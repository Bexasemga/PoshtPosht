using UnityEngine;
using UnityEngine.InputSystem;

namespace Posht.Riding
{
    /// <summary>
    /// Ввод режимов езды. Карта действий собрана кодом (не трогает PoshtInput.inputactions):
    /// клавиатура/мышь, геймпад и экранные контролы (OnScreenStick/OnScreenButton пишут в виртуальный геймпад).
    /// Клавиши: WASD — движение (в машине W/S — газ/тормоз), Space — подгонять/дрифт, Q — «Иа!»/гудок,
    /// C — камера 1-е/3-е лицо, E — сесть/выйти, R/ЛКМ — взять предмет (от первого лица), ПКМ + мышь — обзор.
    /// Экранные слоты (Posht.UI.ControlSlots): ГЛАВНАЯ = South, КРИК = West, ВИД = North, ВЫЙТИ = East,
    /// ГАЗ/ТОРМОЗ = правый/левый курок, стрелки ◀ ▶ = крестовина.
    /// </summary>
    public sealed class RideInput
    {
        public static RideInput Instance { get; } = new();

        readonly InputActionMap _map;
        readonly InputAction _move, _lookMouse, _lookHold, _lookStick, _boost, _horn, _camera, _mount, _grab, _gas, _brake;
        Vector2 _touchLook;

        RideInput()
        {
            _map = new InputActionMap("Ride");
            _move = _map.AddAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            _move.AddBinding("<Gamepad>/leftStick");
            _move.AddBinding("<Gamepad>/dpad"); // экранные стрелки ◀ ▶ в машине
            _lookMouse = _map.AddAction("LookMouse", InputActionType.Value, "<Mouse>/delta");
            _lookHold = _map.AddAction("LookHold", InputActionType.Button, "<Mouse>/rightButton");
            _lookStick = _map.AddAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick");
            _boost = Button("Boost", "<Keyboard>/space", "<Gamepad>/buttonSouth");
            _gas = _map.AddAction("Gas", InputActionType.Value, "<Gamepad>/rightTrigger");
            _brake = _map.AddAction("Brake", InputActionType.Value, "<Gamepad>/leftTrigger");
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
        /// <summary>Педали (экранные ГАЗ/ТОРМОЗ, курки геймпада), 0..1. Клавиатура W/S идёт через Move.y.</summary>
        public float Gas => Live ? _gas.ReadValue<float>() : 0f;
        public float Brake => Live ? _brake.ReadValue<float>() : 0f;
        public bool BoostPressed => Live && _boost.WasPressedThisFrame();
        public bool BoostHeld => Live && _boost.IsPressed();
        public bool BoostReleased => _boost.WasReleasedThisFrame();
        public bool HornPressed => Live && _horn.WasPressedThisFrame();
        public bool CameraPressed => Live && _camera.WasPressedThisFrame();
        public bool MountPressed => Live && _mount.WasPressedThisFrame();
        public bool GrabPressed => Live && _grab.WasPressedThisFrame() && !(Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && UnityEngine.EventSystems.EventSystem.current && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject());

        int _suppressUntil = -1;
        bool Live => Time.frameCount > _suppressUntil;

        /// <summary>
        /// Не отдавать нажатия ближайшие <paramref name="frames"/> кадров: нажатие, которым сели или слезли,
        /// не должно тут же сработать ещё раз (рывок, гудок, выход) — у пешего и ездового ввода общие кнопки.
        /// </summary>
        public void Suppress(int frames = 2) => _suppressUntil = Time.frameCount + frames;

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
