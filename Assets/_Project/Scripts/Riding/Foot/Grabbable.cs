using System.Collections.Generic;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Предмет, который можно взять рукой от первого лица. Подсветка цели — осветление цвета.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class Grabbable : MonoBehaviour
    {
        public static readonly List<Grabbable> All = new();
        public string Title = "предмет";
        public float Radius = 0.15f;
        public float HalfHeight = 0.1f;
        /// <summary>Чем звучит: когда берут и когда стукнулся.</summary>
        public string TakeCue = "hand", HitCue = "crate_put";

        Rigidbody _rb;
        Collider[] _cols;
        Renderer[] _rs;
        Color[] _base;
        MaterialPropertyBlock _mpb;
        float _glow;

        public bool Held { get; private set; }
        public bool Highlighted { get; set; }
        public Rigidbody Body => _rb;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _cols = GetComponentsInChildren<Collider>();
            _rs = GetComponentsInChildren<Renderer>();
            _base = new Color[_rs.Length];
            for (int i = 0; i < _rs.Length; i++)
            {
                var m = _rs[i].sharedMaterial;
                _base[i] = m && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
            }
            _mpb = new MaterialPropertyBlock();
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public Vector3 Center => transform.position;

        public void Take(Transform hold)
        {
            Held = true;
            Highlighted = false;
            _rb.isKinematic = true;
            _rb.interpolation = RigidbodyInterpolation.None;
            foreach (var c in _cols) if (c) c.enabled = false;
            foreach (var r in _rs) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            transform.SetParent(hold, true);
            Posht.Audio.Sound.Play(TakeCue, transform.position); Posht.Audio.Sound.Play("hand", transform.position, 0.6f);
        }

        public void Put(Vector3 pos, Quaternion rot, Vector3 velocity)
        {
            transform.SetParent(null, true);
            transform.SetPositionAndRotation(pos, rot);
            _rb.position = pos; _rb.rotation = rot;            // иначе тело падает оттуда, где была рука
            Physics.SyncTransforms();
            foreach (var c in _cols) if (c) c.enabled = true;
            foreach (var r in _rs) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            _rb.isKinematic = false;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.linearVelocity = velocity;
            _rb.angularVelocity = Vector3.zero;
            Held = false;
            if (velocity.sqrMagnitude < 0.01f) Posht.Audio.Sound.Play(HitCue, pos, 0.5f);      // поставили аккуратно
        }

        void OnCollisionEnter(Collision c)
        {
            float v = c.relativeVelocity.magnitude;
            if (v > 0.5f && Time.timeSinceLevelLoad > 1.5f) Posht.Audio.Sound.Play(HitCue, c.GetContact(0).point, Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(0.5f, 4f, v)));
        }

        void Update()
        {
            float goal = Highlighted ? 0.25f + 0.12f * Mathf.Sin(Time.time * 7f) : 0f;
            if (Mathf.Approximately(goal, _glow) && goal == 0f) return;
            _glow = Mathf.MoveTowards(_glow, goal, Time.deltaTime * 3f);
            for (int i = 0; i < _rs.Length; i++)
            {
                _rs[i].GetPropertyBlock(_mpb);
                _mpb.SetColor("_BaseColor", Color.Lerp(_base[i], Color.white, _glow));
                _rs[i].SetPropertyBlock(_mpb);
            }
        }
    }
}
