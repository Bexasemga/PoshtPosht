using Posht.Core;
using UnityEngine;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Грузчик оптовки: ходит туда-обратно по маршруту (без NavMesh). В начале маршрута берёт ящик (PickUp → Carrying),
    /// несёт до конца, ставит (PickUp, без груза) и возвращается порожняком. Ящик в руках — дочерний объект «Load».
    /// Кинематическое тело: тачка игрока об него толкается, толпа обходит (NavMeshObstacle),
    /// машине он уступает дорогу.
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
            _col = GetComponent<Collider>();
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

            if (Yield(pos, dt, out var aside))
            {
                rot = Quaternion.RotateTowards(rot, Quaternion.LookRotation(aside), turnSpeed * 2f * dt);
                v = DodgeSpeed;
                pos += aside * (v * dt);
            }
            else if (Time.time >= _waitUntil)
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

        // ---- уступить дорогу машине: кинематическое тело для неё — столб, вэн упирался в грузчика и стоял
        const float DodgeSpeed = 3.2f, VehicleMass = 150f, HalfLane = 1.6f;
        static readonly Collider[] Near = new Collider[16];
        Collider _col;
        Vector3 _aside;
        float _nextLook, _asideUntil, _solidAt;

        /// <summary>Едет ли на грузчика транспорт; если да — куда отойти с его линии.</summary>
        bool Yield(Vector3 pos, float dt, out Vector3 aside)
        {
            if (_col && !_col.enabled && Time.time >= _solidAt && !VehicleWithin(pos, 0.5f)) _col.enabled = true;
            if (Time.time >= _nextLook)
            {
                _nextLook = Time.time + 0.1f;
                int n = Physics.OverlapSphereNonAlloc(pos, 14f, Near, 1 << ProjectLayers.Cart, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var body = Near[i].attachedRigidbody;
                    if (!body || body.mass < VehicleMass) continue;
                    var vel = body.linearVelocity; vel.y = 0f;
                    float speed = vel.magnitude;
                    if (speed < 1f) continue;
                    var dir = vel / speed;
                    var to = pos - body.position; to.y = 0f;
                    float ahead = Vector3.Dot(to, dir);
                    if (ahead < -1f || ahead > 4f + speed * 1.2f) continue;
                    var side = to - dir * ahead;
                    if (side.magnitude > HalfLane) continue;
                    var right = Vector3.Cross(Vector3.up, dir);
                    _aside = Vector3.Dot(side, right) >= 0f ? right : -right;
                    if (Blocked(pos, _aside) && !Blocked(pos, -_aside)) _aside = -_aside;
                    _asideUntil = Time.time + 0.25f;
                    break;
                }
            }
            aside = _aside;
            return Time.time < _asideUntil && !Blocked(pos, _aside);
        }

        static bool Blocked(Vector3 pos, Vector3 dir) =>
            Physics.SphereCast(pos + Vector3.up * 0.9f, 0.3f, dir, out _, 0.4f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore);

        static bool VehicleWithin(Vector3 pos, float r)
        {
            int n = Physics.OverlapSphereNonAlloc(pos + Vector3.up * 0.8f, r, Near, 1 << ProjectLayers.Cart, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (Near[i].attachedRigidbody && Near[i].attachedRigidbody.mass >= VehicleMass) return true;
            return false;
        }

        /// <summary>Отойти не успел — машина не встаёт намертво: на миг перестаём быть твёрдым.</summary>
        void OnCollisionEnter(Collision c)
        {
            if (!_col || !c.rigidbody || c.rigidbody.mass < VehicleMass) return;
            _col.enabled = false;
            _solidAt = Time.time + 0.8f;
        }

        void SetCarry(bool on)
        {
            _carrying = on;
            if (_anim) _anim.SetBool(CarryId, on);
            if (_load) _load.gameObject.SetActive(on);
        }
    }
}
