using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Человек на полигоне: стоит, на «Иа!»/гудок рядом — отходит в сторону от транспорта, потом возвращается.</summary>
    public sealed class LabPedestrian : MonoBehaviour
    {
        Vector3 _home, _target;
        float _back;
        Animator _anim;
        static readonly int SpeedId = Animator.StringToHash("Speed");

        void Awake()
        {
            _home = _target = transform.position;
            _anim = GetComponentInChildren<Animator>();
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        void OnEnable() => RideEvents.Honk += OnHonk;
        void OnDisable() => RideEvents.Honk -= OnHonk;

        void OnHonk(Vector3 pos, float radius, Transform source)
        {
            var d = transform.position - pos; d.y = 0f;
            if (d.magnitude > radius) return;
            var fwd = source ? source.forward : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, fwd).normalized;
            if (Vector3.Dot(d, side) < 0f) side = -side;
            _target = transform.position + side * 2.5f;
            _back = Time.time + 4f;
        }

        void Update()
        {
            if (Time.time > _back) _target = _home;
            var p = transform.position;
            var to = _target - p; to.y = 0f;
            float speed = to.magnitude > 0.1f ? 2.4f : 0f;
            if (speed > 0f)
            {
                transform.position = Vector3.MoveTowards(p, new Vector3(_target.x, p.y, _target.z), speed * Time.deltaTime);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * 8f);
            }
            if (_anim && _anim.runtimeAnimatorController) _anim.SetFloat(SpeedId, speed, 0.1f, Time.deltaTime);
        }
    }
}
