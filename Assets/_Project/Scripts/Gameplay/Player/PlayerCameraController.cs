using Unity.Cinemachine;
using UnityEngine;

namespace Posht.Gameplay.Player
{
    /// <summary>
    /// Управляет орбитой Cinemachine-камеры от нашего ввода (мышь/стик/свайп уже приведены к градусам
    /// в PlayerInputReader). Пока игрок идёт и не крутит камеру — камера плавно заходит за спину.
    /// Столкновения камеры со стенами — CinemachineDeoccluder на той же камере.
    /// Композиция (бриф, «главный игровой кадр»): игрок в центре нижней половины, камера чуть сверху,
    /// над игроком — улица и купол. Пока игрок впряжён в тачку — камера плавно отъезжает, чтобы тачка
    /// с дынями целиком помещалась в кадр.
    /// </summary>
    [RequireComponent(typeof(CinemachineOrbitalFollow))]
    public sealed class PlayerCameraController : MonoBehaviour
    {
        [SerializeField] float zoomStep = 0.1f;
        [SerializeField] float recenterMinSpeed = 1.0f;
        [Tooltip("Во сколько раз дальше камера, когда игрок толкает тачку")]
        [SerializeField] float wideFramingScale = 1.2f;
        [Tooltip("На сколько градусов камера выше, когда игрок толкает тачку (тачку видно поверх плеча)")]
        [SerializeField] float widePitchBoost = 8f;
        [SerializeField] float framingSmoothTime = 0.6f;
        [Tooltip("Смещение точки слежения вправо от игрока (вид «из-за плеча»): тачку перед игроком не закрывает спина")]
        [SerializeField] float shoulderOffset = 0.5f;
        [Tooltip("Плечо с тачкой: тачка выглядывает справа от игрока, купол остаётся в кадре")]
        [SerializeField] float wideShoulderOffset = 1.0f;

        CinemachineOrbitalFollow _orbit;
        PlayerInputReader _input;
        PlayerMotor _motor;
        System.Func<bool> _wideFraming;
        float _baseRadius, _wide, _wideVel, _appliedBoost;
        Transform _target;
        Vector3 _targetBaseLocal;

        public float BaseRadius => _baseRadius;
        public float CurrentRadius => _orbit ? _orbit.Radius : 0f;

        public void Init(PlayerInputReader input, PlayerMotor motor)
        {
            _input = input;
            _motor = motor;
        }

        /// <summary>Условие «широкого» кадра (например, игрок впряжён в тачку).</summary>
        public void SetWideFraming(System.Func<bool> wide) => _wideFraming = wide;

        void Awake()
        {
            _orbit = GetComponent<CinemachineOrbitalFollow>();
            _baseRadius = _orbit.Radius;
            _target = GetComponent<CinemachineCamera>().Target.TrackingTarget;
            if (_target) _targetBaseLocal = _target.localPosition;
        }

        /// <summary>Широкий кадр (с тачкой) и плечо — до LateUpdate, в котором Cinemachine ставит камеру.</summary>
        void UpdateFraming()
        {
            float goal = _wideFraming != null && _wideFraming() ? 1f : 0f;
            _wide = Mathf.SmoothDamp(_wide, goal, ref _wideVel, framingSmoothTime);
            _orbit.Radius = _baseRadius * Mathf.Lerp(1f, wideFramingScale, _wide);

            ref var v = ref _orbit.VerticalAxis;
            float boost = widePitchBoost * _wide;
            v.Value = Mathf.Clamp(v.Value + boost - _appliedBoost, v.Range.x, v.Range.y);
            _appliedBoost = boost;

            if (_target && _target.parent)
            {
                // «право» камеры по её азимуту орбиты (не по transform камеры — без обратной связи)
                var right = Quaternion.Euler(0f, _orbit.HorizontalAxis.Value, 0f) * Vector3.right;
                _target.localPosition = _targetBaseLocal + _target.parent.InverseTransformDirection(right * Mathf.Lerp(shoulderOffset, wideShoulderOffset, _wide));
            }
        }

        void Update()
        {
            UpdateFraming();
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
