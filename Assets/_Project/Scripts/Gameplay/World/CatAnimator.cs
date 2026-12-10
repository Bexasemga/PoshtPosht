using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>
    /// Спящая кошка (BlenderScripts/generate_animals.py: части head, ear_L/R, tail).
    /// Дышит (бока поднимаются), подёргивает ушами, кончик хвоста вздрагивает и постукивает,
    /// изредка поднимает голову и сонно оглядывается; если игрок подошёл ближе 3 м — поднимает голову и смотрит на него.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CatAnimator : MonoBehaviour
    {
        [SerializeField] float noticeRadius = 3f;
        [SerializeField] float sleepRadius = 40f;   // дальше от камеры — не считаем

        AnimalParts _p;
        Transform _body, _player;
        Vector3 _bodyScale;
        System.Random _rng;
        float _seed, _earL, _earR, _flick, _lift, _liftTarget, _look, _lookTarget;
        float _nextEar, _nextFlick, _nextLift, _liftUntil;

        void Awake()
        {
            _p = new AnimalParts(transform, ("ear_L", "head"), ("ear_R", "head"));
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("SM_") && t.name.EndsWith("_LOD0")) { _body = t; break; }
            if (_body != null) _bodyScale = _body.localScale;
            var pos = transform.position;
            _seed = Mathf.Abs(pos.x * 12.9898f + pos.z * 78.233f) % 100f;
            _rng = new System.Random(Mathf.RoundToInt(_seed * 1000f));
            _nextEar = R(1f, 4f); _nextFlick = R(2f, 6f); _nextLift = R(8f, 20f);
        }

        float R(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float t = Time.time;
            if (_player == null) { var go = GameObject.FindWithTag("Player"); if (go != null) _player = go.transform; }
            // далеко от игрока (или от камеры, если игрока нет) — не считаем
            var eye = _player != null ? _player : (Camera.main != null ? Camera.main.transform : null);
            if (eye != null && (eye.position - transform.position).sqrMagnitude > sleepRadius * sleepRadius) return;

            if (t > _nextEar) { if (_rng.NextDouble() < 0.5) _earL = 1f; else _earR = 1f; _nextEar = t + R(2f, 7f); }
            if (t > _nextFlick) { _flick = 1f; _nextFlick = t + R(3f, 9f); }
            if (t > _nextLift)
            {
                _liftTarget = 1f; _lookTarget = R(-40f, 40f);
                _liftUntil = t + R(2.5f, 5f); _nextLift = _liftUntil + R(12f, 30f);
            }
            if (t > _liftUntil) { _liftTarget = 0f; _lookTarget = 0f; }
            else if (_rng.NextDouble() < dt * 0.6) _lookTarget = R(-40f, 40f);   // сонно поводит головой

            if (_player != null)
            {
                var d = _player.position - transform.position; d.y = 0f;
                if (d.sqrMagnitude < noticeRadius * noticeRadius)
                {
                    _liftTarget = 1f;
                    _lookTarget = Mathf.Clamp(Vector3.SignedAngle(transform.forward, d, Vector3.up), -70f, 70f);
                    _liftUntil = Mathf.Max(_liftUntil, t + 1.5f);
                    _earL = Mathf.Max(_earL, 0.2f);
                }
            }

            float k = 1f - Mathf.Exp(-3f * dt);
            _lift = Mathf.Lerp(_lift, _liftTarget, k);
            _look = Mathf.Lerp(_look, _lookTarget * _lift, k);
            _earL = Mathf.Max(0f, _earL - dt * 5f);
            _earR = Mathf.Max(0f, _earR - dt * 5f);
            _flick = Mathf.Max(0f, _flick - dt * 2f);

            // дыхание: медленно (~20 вдохов/мин во сне), бока поднимаются
            float br = Mathf.Sin((t + _seed) * Mathf.PI * 2f / 3f);
            if (_body != null)
                _body.localScale = Vector3.Scale(_bodyScale, new Vector3(1f + 0.015f * br, 1f + 0.04f * br, 1f + 0.01f * br));

            // голова: лежит на лапах и чуть кивает с дыханием; поднимается и поворачивается к звуку/игроку
            _p.Rotate("head", 2f * br - 28f * _lift, _look, Mathf.Sin(t * 0.4f) * 2f * (1f - _lift));

            float fl = Twitch(_earL), fr = Twitch(_earR);
            _p.Rotate("ear_L", -fl * 30f - _lift * 10f, -fl * 15f, -fl * 20f);
            _p.Rotate("ear_R", -fr * 30f - _lift * 10f, fr * 15f, fr * 20f);

            // кончик хвоста: еле заметно «тикает», иногда резко дёргается вверх-вбок
            float tick = Mathf.Sin((t + _seed) * 2.3f) * 6f + Mathf.Sin((t + _seed) * 5.1f) * 2f;
            float flick = Mathf.Sin(_flick * Mathf.PI * 3f) * _flick;
            _p.Rotate("tail", 0f, tick + flick * 30f + _lift * 10f, flick * 25f);   // хвост лежит вдоль +X: вверх — это roll
        }

        // дёрг: резко туда (первые 20%) и плавно обратно
        static float Twitch(float e) => e > 0.8f ? (1f - e) / 0.2f : e / 0.8f;
    }
}
