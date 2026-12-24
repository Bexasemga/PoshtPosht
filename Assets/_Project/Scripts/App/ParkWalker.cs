using UnityEngine;

namespace Posht.App
{
    /// <summary>Гуляющий по парку: ходит по точкам туда и обратно, перед игроком останавливается. NavMesh в парке нет — дорожки ровные.</summary>
    public sealed class ParkWalker : MonoBehaviour
    {
        static readonly int SpeedId = Animator.StringToHash("Speed");
        public Vector3[] route;
        public float speed = 1.1f;
        /// <summary>Рядом с кем идёт (пара): держится сбоку на шаг.</summary>
        public float side;

        Animator _anim; int _to = 1, _dir = 1; float _v, _pause;
        public Transform Player { get; set; }

        void Awake() => _anim = GetComponentInChildren<Animator>();

        void Update()
        {
            if (route == null || route.Length < 2) return;
            float dt = Time.deltaTime, want = speed;
            var pos = transform.position;
            var leg = route[_to] - route[_to - _dir]; leg.y = 0f; leg.Normalize();
            var goal = route[_to] + Vector3.Cross(Vector3.up, leg) * side * _dir;
            var to = goal - pos; to.y = 0f;
            if (to.magnitude < 0.35f)
            {
                int n = _to + _dir;
                if (n < 0 || n >= route.Length) { _dir = -_dir; n = _to + _dir; _pause = Time.time + 1.6f; }
                _to = n; return;
            }
            if (Time.time < _pause) want = 0f;
            if (Player) { var d = Player.position - pos; d.y = 0f; if (d.magnitude < 1.3f && Vector3.Dot(d.normalized, to.normalized) > 0.2f) want = 0f; }
            _v = Mathf.MoveTowards(_v, want, 2.4f * dt);
            if (want > 0f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 160f * dt);
            pos += transform.forward * (_v * Mathf.Clamp01(Vector3.Dot(transform.forward, to.normalized)) * dt);
            pos.y = Height(pos);
            transform.position = pos;
            if (_anim) _anim.SetFloat(SpeedId, _v, 0.12f, dt);
        }

        /// <summary>Высота дорожки: у горбатого моста — его дуга (числа — generate_park.BR_*).</summary>
        float Height(Vector3 p)
        {
            float z = p.z - ParkLife.Origin.z + 10f, x = p.x - ParkLife.Origin.x;
            return ParkLife.Origin.y + (Mathf.Abs(x) < 1.8f && Mathf.Abs(z) < 6.5f ? 1.35f * 0.5f * (1f + Mathf.Cos(Mathf.PI * z / 6.5f)) + 0.02f : 0.03f);
        }
    }
}
