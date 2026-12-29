using System;
using UnityEngine;

namespace Posht.Audio
{
    /// <summary>
    /// Уши игрока. Стоят не на камере, а на треть пути от головы героя к ней: шаги и тачка звучат рядом, хотя камера в пяти метрах за спиной, а поворот камеры всё равно ведёт звук.
    /// От первого лица, в кабине и на заставке уши там же, где камера. Единственный AudioListener сцены — здесь.
    /// </summary>
    sealed class Ear : MonoBehaviour
    {
        public static Vector3 Pos { get; private set; }
        public static Vector3 Right { get; private set; } = Vector3.right;
        public static Vector3 Fwd { get; private set; } = Vector3.forward;
        public static int Space { get; private set; }
        /// <summary>Камера прыгнула (смена кадра, посадка в вагон): голоса встают на место сразу, без «свиста» от скорости.</summary>
        public static bool Cut { get; private set; }

        Camera _cam; Func<Vector3?> _body; float _k = 1f; Vector3 _last; AudioListener _old;

        public static Ear Create(Transform parent, Camera cam, Func<Vector3?> body)
        {
            var go = new GameObject("[Ear]"); go.transform.SetParent(parent, false); var e = go.AddComponent<Ear>(); e._cam = cam; e._body = body;
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsInactive.Include)) { l.enabled = false; if (l.gameObject == cam.gameObject) e._old = l; }
            go.AddComponent<AudioListener>(); go.AddComponent<MasterBus>(); e.Tick(0f); return e;
        }

        void OnDestroy() { if (_old) _old.enabled = true; }

        public void Tick(float dt)
        {
            if (!_cam) return;
            var t = _cam.transform; Vector3 cam = t.position, p = cam; float want = 1f;
            if (_body?.Invoke() is { } b) { float d = (cam - b).magnitude; want = d < 1f ? 1f : d < 10f ? 0.32f : Mathf.Lerp(0.32f, 1f, (d - 10f) / 12f); _k = dt <= 0f ? want : Mathf.MoveTowards(_k, want, dt * 1.6f); p = Vector3.Lerp(b, cam, _k); } else _k = 1f;
            Cut = (p - _last).sqrMagnitude > 16f; _last = p; Pos = p; Right = t.right; Fwd = t.forward; Space = SoundSpace.Of(p); transform.SetPositionAndRotation(p, t.rotation);
        }
    }
}
