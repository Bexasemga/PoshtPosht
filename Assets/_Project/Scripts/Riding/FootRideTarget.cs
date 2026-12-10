using Posht.Gameplay.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Riding
{
    /// <summary>
    /// Игрок пешком как цель RideCamera: глаза на высоте WalkFeel.eyeHeight, мягкое вертикальное покачивание
    /// в такт шагам (ползунок, можно выключить), рыскание от первого лица задаёт обзор — тело поворачивается следом.
    /// От первого лица тело отбрасывает только тень, видны руки (FpvHands).
    /// </summary>
    public sealed class FootRideTarget : MonoBehaviour, IRideCameraTarget
    {
        PlayerMotor _motor;
        Rigidbody _rb;
        Renderer[] _body = System.Array.Empty<Renderer>();
        float _phase;

        public FpvHands Hands { get; set; }
        public bool IsFirstPerson { get; private set; }

        public void Init(PlayerMotor motor, Renderer[] body)
        {
            _motor = motor;
            _rb = motor.GetComponent<Rigidbody>();
            _body = body ?? System.Array.Empty<Renderer>();
        }

        public RideContext Context => RideContext.OnFoot;
        public Transform Body => transform;
        public Vector3 Velocity => _rb ? _rb.linearVelocity : Vector3.zero;
        public Vector3 EyeLocal => new(0f, Feel.Walk.eyeHeight, 0f);
        public float ThirdDistance => 3.6f;
        public float ThirdHeight => 1.65f;
        public float FovBoost => 0f;
        public float BobPhase => _phase;
        public float BobAmplitude => Feel.Walk.bobHeight * Mathf.Clamp01((_motor ? _motor.HorizontalSpeed : 0f) / 2f);
        public float Shake => 0f;
        public bool FreeLookYaw => true;

        public void OnFirstPerson(bool fp)
        {
            IsFirstPerson = fp;
            foreach (var r in _body) if (r) r.shadowCastingMode = fp ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            if (Hands) Hands.gameObject.SetActive(fp);
        }

        void Update()
        {
            float v = _motor ? _motor.HorizontalSpeed : 0f;
            _phase += Time.deltaTime * Feel.Walk.stepRate * Mathf.PI * 2f * Mathf.Clamp(v / 4.2f, 0f, 1.2f);
        }
    }
}
