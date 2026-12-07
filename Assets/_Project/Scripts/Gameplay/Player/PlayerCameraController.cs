using Unity.Cinemachine;
using UnityEngine;

namespace Posht.Gameplay.Player
{
    /// <summary>
    /// Управляет орбитой Cinemachine-камеры от нашего ввода (мышь/стик/свайп уже приведены к градусам
    /// в PlayerInputReader). Пока игрок идёт и не крутит камеру — камера плавно заходит за спину.
    /// Столкновения камеры со стенами — CinemachineDeoccluder на той же камере.
    /// </summary>
    [RequireComponent(typeof(CinemachineOrbitalFollow))]
    public sealed class PlayerCameraController : MonoBehaviour
    {
        [SerializeField] float zoomStep = 0.1f;
        [SerializeField] float recenterMinSpeed = 1.0f;

        CinemachineOrbitalFollow _orbit;
        PlayerInputReader _input;
        PlayerMotor _motor;

        public void Init(PlayerInputReader input, PlayerMotor motor)
        {
            _input = input;
            _motor = motor;
        }

        void Awake() => _orbit = GetComponent<CinemachineOrbitalFollow>();

        void Update()
        {
            if (_input == null) return;
            Vector2 deg = _input.ConsumeLookDegrees(Time.deltaTime);

            ref var h = ref _orbit.HorizontalAxis;
            ref var v = ref _orbit.VerticalAxis;
            h.Value += deg.x;
            v.Value = Mathf.Clamp(v.Value - deg.y, v.Range.x, v.Range.y);

            float zoom = _input.Zoom;
            if (Mathf.Abs(zoom) > 0.01f)
            {
                ref var r = ref _orbit.RadialAxis;
                r.Value = Mathf.Clamp(r.Value - Mathf.Sign(zoom) * zoomStep, r.Range.x, r.Range.y);
            }

            // Автодоводка за спину — только на ходу
            h.Recentering.Enabled = _motor != null && _motor.HorizontalSpeed > recenterMinSpeed;
        }
    }
}
