using System.Collections.Generic;
using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>
    /// Процедурное оживление ишака (модели BlenderScripts/generate_transport.py: части head, ear_L/R, tail,
    /// leg_FL/FR/BL/BR, wheel_L/R с pivot в шарнирах; во всех LOD одни и те же имена с суффиксом _LODn).
    /// Стоя: уши подёргиваются и поворачиваются, хвост помахивает и иногда отгоняет мух, голова покачивается,
    /// иногда оглядывается или опускается. В движении (скорость считается по смещению корня): диагональный шаг,
    /// кивок головой в такт, колёса повозки катятся без проскальзывания.
    /// Оси вращения заданы в пространстве корня модели и пересчитаны в пространство родителя каждой части,
    /// поэтому не зависят от того, как FBX-импорт повернул узлы.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DonkeyAnimator : MonoBehaviour
    {
        [Tooltip("Длина шага, м: за это расстояние ноги делают полный цикл.")]
        [SerializeField] float strideLength = 1.1f;
        [Tooltip("Радиус колёс повозки, м (generate_transport.ARAVA_R).")]
        [SerializeField] float wheelRadius = 0.52f;
        [SerializeField] float legSwing = 24f;

        sealed class Part
        {
            public Transform T;
            public Quaternion Base;
            public Vector3 Pitch, Yaw, Roll;   // оси корня (X, Y, Z) в пространстве родителя части
        }

        readonly Dictionary<string, List<Part>> _parts = new();
        Vector3 _lastPos;
        float _speed, _gait, _wheelAngle;
        float _seed;
        // «события»: подёргивание уха, взмах хвоста, взгляд в сторону, опущенная голова
        float _earL, _earR, _swat, _look, _lookTarget, _graze, _grazeTarget;
        float _nextEar, _nextSwat, _nextLook;
        System.Random _rng;

        public float Speed => _speed;

        void Awake()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t == transform || t.parent == null) continue;
                var n = t.name;
                int i = n.IndexOf("_LOD");
                if (i <= 0) continue;
                var key = n.Substring(0, i);
                if (key.StartsWith("SM_")) continue;
                var rootToParent = Quaternion.Inverse(t.parent.rotation) * transform.rotation;
                if (!_parts.TryGetValue(key, out var list)) _parts[key] = list = new List<Part>();
                list.Add(new Part
                {
                    T = t, Base = t.localRotation,
                    Pitch = rootToParent * Vector3.right, Yaw = rootToParent * Vector3.up, Roll = rootToParent * Vector3.forward,
                });
            }
            var p = transform.position;
            _seed = Mathf.Abs(p.x * 12.9898f + p.z * 78.233f) % 100f;
            _rng = new System.Random(Mathf.RoundToInt(_seed * 1000f));
            _lastPos = p;
            _nextEar = 0.5f + R(0f, 2f);
            _nextSwat = 2f + R(0f, 4f);
            _nextLook = 3f + R(0f, 5f);
        }

        float R(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        public bool HasPart(string key) => _parts.ContainsKey(key);

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float t = Time.time + _seed;

            // --- скорость по смещению корня (вперёд по модели)
            var p = transform.position;
            float fwd = Vector3.Dot(p - _lastPos, transform.forward);
            _lastPos = p;
            _speed = Mathf.Lerp(_speed, fwd / dt, 1f - Mathf.Exp(-8f * dt));
            float moving = Mathf.Clamp01(Mathf.Abs(_speed) / 0.4f);
            _gait += fwd / strideLength * Mathf.PI * 2f;
            _wheelAngle += fwd / wheelRadius * Mathf.Rad2Deg;

            // --- случайные события (стоя — чаще)
            if (t > _nextEar + _seed)
            {
                if (_rng.NextDouble() < 0.5) _earL = 1f; else _earR = 1f;
                _nextEar = t - _seed + R(1.2f, 4f);
            }
            if (t > _nextSwat + _seed)
            {
                _swat = 1f;
                _nextSwat = t - _seed + R(2.5f, 7f);
            }
            if (t > _nextLook + _seed)
            {
                float roll = (float)_rng.NextDouble();
                _lookTarget = roll < 0.35f ? R(-35f, 35f) : 0f;
                _grazeTarget = moving < 0.1f && roll > 0.75f ? 1f : 0f;   // постоять, опустив голову
                _nextLook = t - _seed + R(3f, 8f);
            }
            float k = 1f - Mathf.Exp(-2.5f * dt);
            _look = Mathf.Lerp(_look, _lookTarget * (1f - moving * 0.7f), k);
            _graze = Mathf.Lerp(_graze, _grazeTarget * (1f - moving), k * 0.6f);
            _earL = Mathf.Max(0f, _earL - dt * 3.5f);
            _earR = Mathf.Max(0f, _earR - dt * 3.5f);
            _swat = Mathf.Max(0f, _swat - dt * 1.6f);

            // --- голова: дыхание/покачивание, кивок в такт шагу, взгляд, «пасётся»
            float nod = Mathf.Sin(t * 0.9f) * 2.5f + Mathf.Sin(_gait * 2f) * 5f * moving + _graze * 28f;
            Apply("head", q => Rot(q, nod, _look, Mathf.Sin(t * 0.6f) * 2f));

            // --- уши: медленно «сканируют», резко дёргаются назад-вбок; в шаге прижаты чуть назад
            float scan = Mathf.Sin(t * 0.7f) * 8f;
            float flickL = Flick(_earL), flickR = Flick(_earR);
            Apply("ear_L", q => Rot(q, -10f * moving - flickL * 35f, scan + flickL * 10f, 6f + flickL * 25f));
            Apply("ear_R", q => Rot(q, -10f * moving - flickR * 35f, -scan * 0.8f - flickR * 10f, -6f - flickR * 25f));

            // --- хвост: ленивое покачивание + взмах (отгоняет мух)
            float swat = Mathf.Sin(_swat * Mathf.PI * 3f) * _swat * 45f;
            Apply("tail", q => Rot(q, 4f + 10f * moving + _swat * 15f, 0f, Mathf.Sin(t * 1.3f) * 6f + swat));

            // --- ноги: диагональная рысь шагом (FL+BR, FR+BL); стоя — изредка переносит вес на заднюю ногу
            float a = Mathf.Sin(_gait) * legSwing * moving;
            float rest = (1f - moving) * Mathf.Max(0f, Mathf.Sin(t * 0.21f)) * 6f;
            Apply("leg_FL", q => Rot(q, a, 0, 0));
            Apply("leg_BR", q => Rot(q, a + rest, 0, 0));
            Apply("leg_FR", q => Rot(q, -a, 0, 0));
            Apply("leg_BL", q => Rot(q, -a, 0, 0));

            // --- колёса
            Apply("wheel_L", q => Rot(q, _wheelAngle, 0, 0));
            Apply("wheel_R", q => Rot(q, _wheelAngle, 0, 0));
        }

        /// <summary>Быстрый рывок и плавный возврат: 0 → 1 → 0 за время события.</summary>
        static float Flick(float e) => e <= 0f ? 0f : Mathf.Sin((1f - e) * Mathf.PI) * (e > 0.7f ? 1f : e / 0.7f);

        static Quaternion Rot(Part q, float pitch, float yaw, float roll) =>
            Quaternion.AngleAxis(yaw, q.Yaw) * Quaternion.AngleAxis(pitch, q.Pitch) * Quaternion.AngleAxis(roll, q.Roll) * q.Base;

        void Apply(string key, System.Func<Part, Quaternion> f)
        {
            if (!_parts.TryGetValue(key, out var list)) return;
            foreach (var part in list) part.T.localRotation = f(part);
        }
    }
}
