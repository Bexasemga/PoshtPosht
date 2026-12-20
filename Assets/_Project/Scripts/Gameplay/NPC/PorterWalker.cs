using UnityEngine;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Грузчик оптовки: ходит туда-обратно по маршруту (без NavMesh). В начале маршрута берёт ящик (PickUp → Carrying),
    /// несёт до конца, ставит (PickUp, без груза) и возвращается порожняком. Ящик в руках — дочерний объект «Load».
    /// Кинематическое тело: тачка игрока об него толкается, толпа обходит (NavMeshObstacle).
    /// </summary>
    public sealed class PorterWalker : MonoBehaviour
    {
        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int CarryId = Animator.StringToHash("Carrying");
        static readonly int PickId = Animator.StringToHash("PickUp");

        [SerializeField] Vector3[] route;
        [SerializeField] float speed = 1.15f;
        [SerializeField] float turnSpeed = 240f;
        [SerializeField] float pauseAtEnds = 2.4f;

        Animator _anim;
        Rigidbody _rb;
        Transform _load;
        int _target = 1, _dir = 1;
        float _waitUntil;
        bool _carrying = true;

        public bool Carrying => _carrying;
        public float CurrentSpeed { get; private set; }
        /// <summary>Множитель скорости (события зала: воришка убегает, грузчики спешат).</summary>
        public float SpeedScale { get; set; } = 1f;

        public void Configure(Vector3[] points, float walkSpeed = 1.15f)
        {
            route = points;
            speed = walkSpeed;
        }

        void Awake()
        {
            _anim = GetComponentInChildren<Animator>();
            _rb = GetComponent<Rigidbody>();
            _load = transform.Find("Load");
            SetCarry(true);
        }

        void FixedUpdate()
        {
            if (route == null || route.Length < 2) return;
            float dt = Time.fixedDeltaTime;
            Vector3 pos = _rb ? _rb.position : transform.position;
            Quaternion rot = _rb ? _rb.rotation : transform.rotation;
            float v = 0f;

            if (Time.time >= _waitUntil)
            {
                var to = route[_target] - pos; to.y = 0;
                float dist = to.magnitude;
                if (dist < 0.15f)
                {
                    bool end = _target == route.Length - 1 || _target == 0;
                    if (end)
                    {
                        // конец маршрута: поставить/взять ящик, развернуться
                        SetCarry(_target == 0);
                        if (_anim) _anim.SetTrigger(PickId);
                        _waitUntil = Time.time + pauseAtEnds;
                        _dir = -_dir;
                    }
                    _target = Mathf.Clamp(_target + _dir, 0, route.Length - 1);
                }
                else
                {
                    var want = Quaternion.LookRotation(to / dist);
                    rot = Quaternion.RotateTowards(rot, want, turnSpeed * dt);
                    float align = Mathf.Clamp01(Vector3.Dot(rot * Vector3.forward, to / dist));
                    v = speed * SpeedScale * align * align;
                    pos += rot * Vector3.forward * Mathf.Min(v * dt, dist);
                }
            }
            CurrentSpeed = v;
            if (_rb)
            {
                _rb.MovePosition(pos);
                _rb.MoveRotation(rot);
            }
            else transform.SetPositionAndRotation(pos, rot);
            if (_anim) _anim.SetFloat(SpeedId, v, 0.12f, dt);
        }

        void SetCarry(bool on)
        {
            _carrying = on;
            if (_anim) _anim.SetBool(CarryId, on);
            if (_load) _load.gameObject.SetActive(on);
        }
    }
}
