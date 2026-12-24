using System;
using System.Collections;
using Posht.Gameplay.Player;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Сидя, от первого лица: в вагоне метро, в кабинке колеса, у тандыра. Камера привязана к сиденью и едет вместе с ним, осматриваться —
    /// свайпом, мышью и стиком, как пешком. Сам игрок на это время невидим, неподвижен и следует за сиденьем. Пересадка — через короткое затемнение.
    /// </summary>
    [DefaultExecutionOrder(20000)]
    public sealed class SeatView : MonoBehaviour
    {
        const float Fade = 0.28f;

        Camera _cam; PlayerInputReader _input; PlayerMotor _motor; PlayerCameraController _follow; CinemachineBrain _brain; Rigidbody _body;
        CinemachineOrbitalFollow _orbit;
        Collider[] _cols; Renderer[] _skins; bool[] _shown;
        Transform _seat; Vector3 _eye; Vector3 _swing; float _yaw, _pitch, _yaw0, _limit, _fov, _wasFov;
        Image _veil; Coroutine _move;

        public static SeatView Current { get; private set; }
        public bool Seated => _seat;
        public bool Busy => _move != null;
        /// <summary>Затемнение снаружи (тоннель), 0..1 — добавляется к своему.</summary>
        public float Dark { get; set; }
        float _dark;

        public static SeatView Install(Camera cam, PlayerInputReader input, PlayerMotor motor, PlayerCameraController follow)
        {
            var v = new GameObject("[SeatView]").AddComponent<SeatView>();
            v._cam = cam; v._input = input; v._motor = motor; v._follow = follow; v._brain = cam.GetComponent<CinemachineBrain>(); v._body = motor.GetComponent<Rigidbody>();
            v._orbit = follow ? follow.GetComponent<CinemachineOrbitalFollow>() : null;
            var canvas = Ui.Canvas("SeatVeil", 400, v.transform);
            v._veil = Ui.Fill(canvas, "Veil", Color.clear, false).GetComponent<Image>();
            v._veil.raycastTarget = false;
            Current = v;
            return v;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        /// <summary>Сесть: seat — что везёт, eye — глаза в его осях, yaw — куда смотреть, limit — насколько можно повернуть голову.</summary>
        public void Sit(Transform seat, Vector3 eye, float yaw, float pitch = 0f, float limit = 150f, float fov = 66f, Action then = null)
        {
            if (Busy) return;
            _move = StartCoroutine(Swap(() =>
            {
                if (!_seat) Hold(true);
                _seat = seat; _eye = eye; _yaw0 = _yaw = yaw; _pitch = pitch; _limit = limit; _fov = fov;
                then?.Invoke();
            }));
        }

        /// <summary>Встать в точку at лицом по курсу yaw.</summary>
        public void Stand(Vector3 at, float yaw, Action then = null)
        {
            if (Busy || !_seat) return;
            _move = StartCoroutine(Swap(() =>
            {
                _seat = null;
                var rot = Quaternion.Euler(0f, yaw, 0f);
                _motor.transform.SetPositionAndRotation(at + Vector3.up * 0.05f, rot);
                _body.position = at + Vector3.up * 0.05f; _body.rotation = rot;
                Hold(false);
                Physics.SyncTransforms();
                if (_orbit) { _orbit.HorizontalAxis.Value = yaw; _orbit.VerticalAxis.Value = 14f; }
                then?.Invoke();
            }));
        }

        IEnumerator Swap(Action act)
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Fade) { _dark = t; yield return null; }
            _dark = 1f; act();
            yield return null; yield return null;                                   // новая камера успевает встать
            for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime / Fade) { _dark = t; yield return null; }
            _dark = 0f; _move = null;
        }

        void Hold(bool on)
        {
            _cols ??= _motor.GetComponentsInChildren<Collider>(true);
            if (on)
            {
                _skins = _motor.GetComponentsInChildren<Renderer>(true); _shown = new bool[_skins.Length];
                for (int i = 0; i < _skins.Length; i++) { _shown[i] = _skins[i].enabled; _skins[i].enabled = false; }
                _body.linearVelocity = Vector3.zero; _wasFov = _cam.fieldOfView;
            }
            else
            {
                for (int i = 0; i < _skins.Length; i++) if (_skins[i]) _skins[i].enabled = _shown[i];
                _cam.fieldOfView = _wasFov;
            }
            _body.isKinematic = on; _motor.enabled = !on;
            foreach (var c in _cols) if (c) c.enabled = !on;
            if (_follow) _follow.enabled = !on;
            if (_brain) _brain.enabled = !on;
        }

        void LateUpdate()
        {
            float dark = Mathf.Clamp01(Mathf.Max(_dark, Dark));
            var veil = new Color(0.02f, 0.015f, 0.02f, Mathf.SmoothStep(0f, 1f, dark));
            if (_veil.color != veil) { _veil.color = veil; _veil.enabled = dark > 0.001f; }
            if (!_seat) return;
            var d = _input.ConsumeLookDegrees(Time.deltaTime);
            _yaw = Mathf.Clamp(_yaw + d.x, _yaw0 - _limit, _yaw0 + _limit);
            _pitch = Mathf.Clamp(_pitch - d.y, -55f, 60f);
            var eye = _seat.TransformPoint(_eye);
            _cam.transform.SetPositionAndRotation(eye, _seat.rotation * Quaternion.Euler(_pitch, _yaw, 0f));
            _cam.fieldOfView = _fov;
            var feet = eye - Vector3.up * 1.18f;
            _motor.transform.position = feet; _body.position = feet;
        }
    }
}
