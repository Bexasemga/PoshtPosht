using System;
using System.Collections.Generic;
using Posht.Core.Events;
using Posht.Core.Input;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Posht.Gameplay.Player
{
    /// <summary>
    /// Читает карту действий Player из PoshtInput.inputactions и отдаёт удобные значения:
    /// движение, обзор в градусах (мышь/стик/свайп сведены к одному масштабу), нажатия кнопок.
    /// </summary>
    public sealed class PlayerInputReader : MonoBehaviour, IMoveInput
    {
        [SerializeField] InputActionAsset actions;
        [Header("Обзор, градусов")]
        [SerializeField] float mouseDegreesPerPixel = 0.15f;
        [SerializeField] float touchDegreesPerPixel = 0.18f;
        [SerializeField] float stickDegreesPerSecond = 160f;

        InputAction _move, _walk, _lookDelta, _lookHold, _lookStick, _zoom;
        readonly List<ILookDeltaSource> _lookSources = new();

        public event Action<PlayerButton> ButtonPressed;

        public Vector2 Move => isActiveAndEnabled && _move != null ? Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f) : Vector2.zero;
        public bool WalkHeld => isActiveAndEnabled && _walk != null && _walk.IsPressed();
        /// <summary>Прокрутка колеса в этом кадре (для зума камеры).</summary>
        public float Zoom => isActiveAndEnabled && _zoom != null ? _zoom.ReadValue<float>() : 0f;

        public void AddLookSource(ILookDeltaSource source)
        {
            if (source != null && !_lookSources.Contains(source)) _lookSources.Add(source);
        }

        void Awake()
        {
            var map = actions.FindActionMap("Player", throwIfNotFound: true);
            _move = map.FindAction("Move", true);
            _walk = map.FindAction("Walk", true);
            _lookDelta = map.FindAction("LookDelta", true);
            _lookHold = map.FindAction("LookHold", true);
            _lookStick = map.FindAction("LookStick", true);
            _zoom = map.FindAction("Zoom", true);
            Bind(map, "Grab", PlayerButton.Grab);
            Bind(map, "Posht", PlayerButton.Posht);
            Bind(map, "Action", PlayerButton.Action);
            Bind(map, "Photo", PlayerButton.Photo);
        }

        void OnEnable() => actions.FindActionMap("Player").Enable();
        void OnDisable() => actions.FindActionMap("Player")?.Disable();

        void Bind(InputActionMap map, string name, PlayerButton button)
            => map.FindAction(name, true).performed += _ => ButtonPressed?.Invoke(button);

        /// <summary>Поворот камеры за кадр: x — рыскание (вправо +), y — тангаж (вверх +).</summary>
        public Vector2 ConsumeLookDegrees(float deltaTime)
        {
            Vector2 deg = Vector2.zero;
            foreach (var s in _lookSources) deg += s.ConsumeDelta() * touchDegreesPerPixel; // свайп всегда, даже если ридер выключен — сбрасываем накопление
            if (!isActiveAndEnabled) return Vector2.zero;
            if (_lookHold.IsPressed()) deg += _lookDelta.ReadValue<Vector2>() * mouseDegreesPerPixel;
            deg += _lookStick.ReadValue<Vector2>() * (stickDegreesPerSecond * deltaTime);
            return deg;
        }
    }
}
