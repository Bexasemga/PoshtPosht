using Posht.Core;
using UnityEngine;

namespace Posht.Riding
{
    public enum RideContext { OnFoot, Donkey, Car }

    /// <summary>Что камере нужно от того, за кем она следит (игрок пешком, ишак, машина).</summary>
    public interface IRideCameraTarget
    {
        RideContext Context { get; }
        /// <summary>Интерполированный transform (Rigidbody.interpolation = Interpolate) — без дрожания.</summary>
        Transform Body { get; }
        Vector3 Velocity { get; }
        /// <summary>Глаза от первого лица — в локальных координатах Body.</summary>
        Vector3 EyeLocal { get; }
        float ThirdDistance { get; }
        float ThirdHeight { get; }
        /// <summary>Прибавка FOV от скорости/рывка, градусы (до настроек комфорта).</summary>
        float FovBoost { get; }
        /// <summary>Фаза (радианы) и амплитуда (м) вертикального покачивания — в такт шагу/аллюру.</summary>
        float BobPhase { get; }
        float BobAmplitude { get; }
        /// <summary>Тряска 0..1 (скорость, кочки).</summary>
        float Shake { get; }
        /// <summary>От первого лица пешком рыскание задаёт обзор, а тело поворачивается следом.</summary>
        bool FreeLookYaw { get; }
        /// <summary>Спрятать/показать то, что мешает виду от первого лица (своё тело, наездника).</summary>
        void OnFirstPerson(bool firstPerson);
    }

    /// <summary>
    /// Камера режимов езды: третье лицо (на пружине, сама заходит за спину) и первое лицо (горизонт без крена,
    /// покачивание только по вертикали), плавный переход, режим запоминается для каждого контекста.
    /// Обновляется в LateUpdate: все Rigidbody интерполированы, поэтому позиция цели гладкая каждый кадр
    /// (камера в FixedUpdate дёргалась бы на кадрах без шага физики).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class RideCamera : MonoBehaviour
    {
        const float BasePitch = 12f;
        static readonly int CollisionMask = ~((1 << ProjectLayers.Player) | (1 << ProjectLayers.Triggers) | (1 << ProjectLayers.NPC)
                                              | (1 << ProjectLayers.Cart) | (1 << ProjectLayers.Cargo) | (1 << 2));

        Camera _cam;
        IRideCameraTarget _target;
        bool _first;
        float _blend;               // 0 — третье лицо, 1 — первое
        float _yaw, _yawVel, _lookYaw, _lookPitch, _fpYaw, _lastLook;
        float _dist, _fov;
        Vector3 _kick, _kickVel;
        bool _snap;

        public bool FirstPerson => _first;
        public IRideCameraTarget Target => _target;
        /// <summary>Рыскание вида (для движения пешком относительно камеры).</summary>
        public float ViewYaw => _blend > 0.5f && _target != null && _target.FreeLookYaw ? _fpYaw : transform.eulerAngles.y;

        void Awake() => _cam = GetComponent<Camera>();
        void OnDisable() => SsaoGuard.Want(false);

        public void SetTarget(IRideCameraTarget target, bool snap = true)
        {
            _target?.OnFirstPerson(false);
            _target = target;
            if (target == null) return;
            _first = PlayerPrefs.GetInt(Key(target.Context), 0) == 1;
            _blend = _first ? 1f : 0f;
            _yaw = _fpYaw = target.Body.eulerAngles.y;
            _lookYaw = _lookPitch = 0f;
            _dist = target.ThirdDistance;
            _snap = snap;
            _wasFp = _first;
            target.OnFirstPerson(_first);
        }

        static string Key(RideContext c) => "ride.cam." + c;

        public void ToggleView()
        {
            if (_target == null) return;
            _first = !_first;
            PlayerPrefs.SetInt(Key(_target.Context), _first ? 1 : 0);
            if (_first) _fpYaw = transform.eulerAngles.y;
            _lookPitch = 0f;
        }

        /// <summary>Толчок камеры (в локальных осях цели: z&lt;0 — назад). Пружина вернёт её на место.</summary>
        public void Kick(Vector3 localImpulse) => _kickVel += localImpulse;

        void LateUpdate()
        {
            if (_target == null || !_target.Body) return;
            var comfort = Feel.Comfort;
            float dt = Time.deltaTime;
            var body = _target.Body;

            // ---- ввод обзора
            Vector2 look = RideInput.Instance.ConsumeLookDegrees(dt, comfort.lookSensitivity);
            if (look.sqrMagnitude > 0.0001f) _lastLook = Time.time;
            _lookPitch = Mathf.Clamp(_lookPitch - look.y, -60f, 70f);
            if (_first && _target.FreeLookYaw) _fpYaw += look.x;
            else _lookYaw += look.x;
            float speed = new Vector2(_target.Velocity.x, _target.Velocity.z).magnitude;
            if (Time.time - _lastLook > comfort.recenterDelay && speed > 0.8f)
            {
                float k = 1f - Mathf.Exp(-2.5f * dt);
                _lookYaw = Mathf.LerpAngle(_lookYaw, 0f, k);
                if (!_first) _lookPitch = Mathf.Lerp(_lookPitch, 0f, k);
            }

            // ---- пружина толчка
            _kickVel += (-60f * _kick - 11f * _kickVel) * dt;
            _kick += _kickVel * dt;

            float heading = body.eulerAngles.y;
            _yaw = _snap ? heading : Mathf.SmoothDampAngle(_yaw, heading, ref _yawVel, 0.22f);

            // ---- третье лицо
            float pitch3 = BasePitch + _lookPitch;
            var rot3 = Quaternion.Euler(pitch3, _yaw + _lookYaw, 0f);
            var pivot = body.position + Vector3.up * _target.ThirdHeight;
            float want = _target.ThirdDistance;
            if (Physics.SphereCast(pivot, 0.25f, rot3 * Vector3.back, out var hit, want, CollisionMask, QueryTriggerInteraction.Ignore))
                want = Mathf.Max(0.8f, hit.distance - 0.1f);
            _dist = want < _dist || _snap ? want : Mathf.Lerp(_dist, want, 1f - Mathf.Exp(-4f * dt));
            float bob = Mathf.Sin(_target.BobPhase) * _target.BobAmplitude * comfort.bob;
            var shake = ShakeOffset(comfort.shake * _target.Shake);
            var flatRot = Quaternion.Euler(0f, _yaw, 0f);
            var pos3 = pivot + rot3 * Vector3.back * _dist + Vector3.up * bob + flatRot * _kick + rot3 * shake;

            // ---- первое лицо: горизонт без крена, покачивание только вертикальное
            float yaw1 = _target.FreeLookYaw ? _fpYaw : heading + _lookYaw;
            var rot1 = Quaternion.Euler(_lookPitch * 0.9f, yaw1, 0f);
            var pos1 = body.TransformPoint(_target.EyeLocal) + Vector3.up * (bob * comfort.firstPersonBob)
                       + flatRot * (_kick * 0.35f) + rot1 * (shake * 0.3f);

            // ---- переход
            float goal = _first ? 1f : 0f;
            _blend = _snap ? goal : Mathf.MoveTowards(_blend, goal, dt / Mathf.Max(0.01f, comfort.switchTime));
            float b = Mathf.SmoothStep(0f, 1f, _blend);
            transform.SetPositionAndRotation(Vector3.Lerp(pos3, pos1, b), Quaternion.Slerp(rot3, rot1, b));
            bool fpNow = _blend > 0.5f;
            if (fpNow != _wasFp) { _target.OnFirstPerson(fpNow); _wasFp = fpNow; }

            // ---- FOV
            float baseFov = Mathf.Lerp(comfort.thirdPersonFov, comfort.firstPersonFov, b);
            float boost = _target.FovBoost * comfort.fovEffect * Mathf.Lerp(1f, comfort.firstPersonFovEffect, b);
            float fov = baseFov + boost;
            _fov = _snap ? fov : Mathf.Lerp(_fov, fov, 1f - Mathf.Exp(-6f * dt));
            _cam.fieldOfView = _fov;
            _cam.nearClipPlane = b > 0.5f ? 0.05f : 0.2f;
            SsaoGuard.Want(b > 0.5f && _target.Context != RideContext.OnFoot);
            _snap = false;
        }

        bool _wasFp;

        static Vector3 ShakeOffset(float amount)
        {
            if (amount <= 0.001f) return Vector3.zero;
            float t = Time.time * 18f;
            return new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * (0.06f * amount);
        }
    }
}
