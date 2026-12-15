using System.Collections.Generic;
using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>
    /// Процедурное оживление ишака и лошади (те же части; размер — Configure) (модели BlenderScripts/generate_transport.py: части head, ear_L/R, tail,
    /// leg_FL/FR/BL/BR с голенями shin_* (шарнир в колене), wheel_L/R с pivot в шарнирах; во всех LOD одни и те же имена с суффиксом _LODn).
    /// Стоя: уши подёргиваются и поворачиваются, хвост помахивает и иногда отгоняет мух, голова покачивается,
    /// иногда оглядывается или опускается. В движении (скорость считается по смещению корня): шаг в 4 такта с опорой и переносом ноги,
    /// кивок головой в такт, колёса повозки катятся без проскальзывания.
    /// Оси вращения заданы в пространстве корня модели и пересчитаны в пространство родителя каждой части,
    /// поэтому не зависят от того, как FBX-импорт повернул узлы.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DonkeyAnimator : MonoBehaviour
    {
        [Tooltip("Длина шага, м: за это расстояние ноги делают полный цикл.")]
        [SerializeField] float strideLength = 0.9f;
        [Tooltip("Радиус колёс повозки, м (generate_transport.ARAVA_R).")]
        [SerializeField] float wheelRadius = 0.52f;
        [Tooltip("Максимальный сгиб колена при переносе ноги, градусы.")]
        [SerializeField] float kneeBend = 70f;
        [Tooltip("От плечевого/тазобедренного шарнира до земли, м (ишак 0.78, лошадь — generate_transport.HORSE_HIP).")]
        [SerializeField] float legLength = 0.78f;

        /// <summary>Размер животного: у лошади шаг длиннее и ноги выше (вызывает генератор сцены).</summary>
        public void Configure(float stride, float leg) { strideLength = stride; legLength = leg; }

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

        // ---- управление для езды (ишак под седлом): DonkeyRide задаёт аллюр, уши, взгляд
        /// <summary>Длина шага, м (0 — своя strideLength). Чем быстрее аллюр, тем длиннее шаг: ноги не мельтешат.</summary>
        [System.NonSerialized] public float StrideOverride;
        /// <summary>0 — шаг в 4 такта, 1 — галоп (задние почти вместе, передние почти вместе).</summary>
        [System.NonSerialized] public float GallopBlend;
        /// <summary>Уши прижаты назад (рывок), 0..1.</summary>
        [System.NonSerialized] public float EarsBack;
        /// <summary>Уши опущены (грусть/обида), 0..1.</summary>
        [System.NonSerialized] public float EarsDown;
        /// <summary>Голова смотрит в сторону поворота, градусы.</summary>
        [System.NonSerialized] public float HeadYaw;
        /// <summary>Кат-сцены: ест из кормушки (0..1) — голова внизу, жуёт, уши расслаблены. Отрицательное — как обычно.</summary>
        [System.NonSerialized] public float GrazeOverride = -1f;
        /// <summary>Постановка копыта (начало опоры): 0 — левая задняя (такт), 1 — левая передняя, 2 — правая задняя, 3 — правая передняя.</summary>
        public event System.Action<int> Footfall;
        /// <summary>Фаза цикла шага (обороты): для покачивания камеры в такт.</summary>
        public float Cycle => _gait / (Mathf.PI * 2f);
        float _prevCycle;

        /// <summary>Сустав → родитель. В FBX все части — дети тела (экспорт портит 3-й уровень), здесь собираем цепочки.</summary>
        static readonly (string child, string parent)[] Chains =
        {
            ("shin_FL", "leg_FL"), ("shin_FR", "leg_FR"), ("shin_BL", "leg_BL"), ("shin_BR", "leg_BR"),
            ("ear_L", "head"), ("ear_R", "head"),
        };

        void Awake()
        {
            var all = GetComponentsInChildren<Transform>(true);
            foreach (var t in all)
                foreach (var (child, parent) in Chains)
                {
                    if (!t.name.StartsWith(child + "_LOD")) continue;
                    var want = parent + t.name.Substring(child.Length);
                    if (t.parent != null && t.parent.name == want) break;
                    foreach (var j in all)
                        if (j.name == want && j.parent == t.parent) { t.SetParent(j, true); break; }
                    break;
                }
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
            float stride = StrideOverride > 0.01f ? StrideOverride : strideLength;
            _gait += fwd / stride * Mathf.PI * 2f;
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
            _graze = Mathf.Lerp(_graze, GrazeOverride >= 0f ? GrazeOverride : _grazeTarget * (1f - moving), k * 0.6f);
            float chew = GrazeOverride > 0f ? Mathf.Sin(t * 9f) * Mathf.Max(0f, Mathf.Sin(t * 1.3f)) * 3.5f * _graze : 0f;
            _earL = Mathf.Max(0f, _earL - dt * 3.5f);
            _earR = Mathf.Max(0f, _earR - dt * 3.5f);
            _swat = Mathf.Max(0f, _swat - dt * 1.6f);

            // --- голова: дыхание/покачивание, кивок в такт шагу, взгляд, «пасётся»
            float nod = Mathf.Sin(t * 0.9f) * 2.5f + Mathf.Sin(_gait * 2f) * 5f * moving + _graze * 28f + chew;
            Apply("head", nod - EarsBack * 6f + EarsDown * 14f, _look + HeadYaw, Mathf.Sin(t * 0.6f) * 2f);

            // --- уши: медленно «сканируют», резко дёргаются назад-вбок; в шаге прижаты чуть назад
            float scan = Mathf.Sin(t * 0.7f) * 8f;
            float flickL = Flick(_earL), flickR = Flick(_earR);
            float back = EarsBack * 55f, down = EarsDown * 50f;
            Apply("ear_L", -10f * moving - flickL * 35f - back, scan + flickL * 10f, 6f + flickL * 25f + down);
            Apply("ear_R", -10f * moving - flickR * 35f - back, -scan * 0.8f - flickR * 10f, -6f - flickR * 25f - down);

            // --- хвост: ленивое покачивание + взмах (отгоняет мух)
            float swat = Mathf.Sin(_swat * Mathf.PI * 3f) * _swat * 45f;
            Apply("tail", 4f + 10f * moving + _swat * 15f, 0f, Mathf.Sin(t * 1.3f) * 6f + swat);

            // --- ноги: шаг в 4 такта (как у лошадей и ослов): левая задняя → левая передняя → правая задняя → правая передняя,
            // сдвиг четверть цикла. Каждая нога ~62% цикла опирается (копыто стоит, нога уходит назад со скоростью хода),
            // остальное — перенос: сустав сгибается, нога быстро выносится вперёд. Стоя — изредка «отставляет» заднюю ногу.
            float cyc = _gait / (Mathf.PI * 2f);
            float rest = (1f - moving) * Mathf.Max(0f, Mathf.Sin(t * 0.21f));
            float g = GallopBlend;
            float oFL = Mathf.Lerp(0.25f, 0.50f, g), oBR = Mathf.Lerp(0.50f, 0.10f, g), oFR = Mathf.Lerp(0.75f, 0.60f, g);
            Leg("BL", "leg_BL", "shin_BL", cyc, moving, 0f);
            Leg("FL", "leg_FL", "shin_FL", cyc + oFL, moving, 0f);
            Leg("BR", "leg_BR", "shin_BR", cyc + oBR, moving, rest);
            Leg("FR", "leg_FR", "shin_FR", cyc + oFR, moving, 0f);
            if (Footfall != null && moving > 0.3f && cyc > _prevCycle)
            {
                if (Crossed(_prevCycle, cyc, 0f)) Footfall(0);
                if (Crossed(_prevCycle, cyc, oFL)) Footfall(1);
                if (Crossed(_prevCycle, cyc, oBR)) Footfall(2);
                if (Crossed(_prevCycle, cyc, oFR)) Footfall(3);
            }
            _prevCycle = cyc;

            // --- колёса
            Apply("wheel_L", _wheelAngle, 0, 0);
            Apply("wheel_R", _wheelAngle, 0, 0);
        }

        static bool Crossed(float a, float b, float offset) => Mathf.Floor(a + offset) != Mathf.Floor(b + offset);

        const float Duty = 0.62f;       // доля цикла, когда копыто на земле

        /// <summary>
        /// Поза одной ноги. pitch > 0 — копыто назад. Передний нижний сустав (запястье) складывается копытом назад,
        /// задний (скакательный) — копытом вперёд, как у настоящих копытных.
        /// </summary>
        void Leg(string side, string legKey, string shinKey, float phase, float moving, float rest)
        {
            bool front = side[0] == 'F';
            phase -= Mathf.Floor(phase);
            // размах бедра такой, чтобы копыто на опоре проходило ровно путь корпуса — без скольжения
            float sweep = Mathf.Asin(Mathf.Clamp(strideLength * Duty / (2f * legLength), 0f, 0.9f)) * Mathf.Rad2Deg;
            float hip, joint;
            if (phase < Duty)
            {
                float u = phase / Duty;
                hip = Mathf.Lerp(-sweep, sweep, u);
                joint = front ? 0f : -6f * Mathf.Sin(u * Mathf.PI);          // задняя чуть пружинит под весом
            }
            else
            {
                float s = (phase - Duty) / (1f - Duty);
                hip = Mathf.Lerp(sweep, -sweep, Mathf.SmoothStep(0f, 1f, s));
                float lift = Mathf.Sin(Mathf.Pow(s, 0.8f) * Mathf.PI);       // сгиб раньше, разгиб к постановке
                joint = front ? kneeBend * lift : -kneeBend * 0.55f * lift;
            }
            hip *= moving; joint *= moving;
            hip -= rest * 4f;                                                  // отставленная нога чуть вперёд,
            joint -= rest * 22f;                                               // скакательный сустав согнут, копыто на зацепе
            Apply(legKey, hip, 0, 0);
            Apply(shinKey, joint, 0, 0);
        }

        /// <summary>Быстрый рывок и плавный возврат: 0 → 1 → 0 за время события.</summary>
        static float Flick(float e) => e <= 0f ? 0f : Mathf.Sin((1f - e) * Mathf.PI) * (e > 0.7f ? 1f : e / 0.7f);

        static Quaternion Rot(Part q, float pitch, float yaw, float roll) =>
            Quaternion.AngleAxis(yaw, q.Yaw) * Quaternion.AngleAxis(pitch, q.Pitch) * Quaternion.AngleAxis(roll, q.Roll) * q.Base;

        // Без лямбд и склейки строк: Update вызывается каждый кадр у каждого осла, замыкания давали ~9 КБ мусора за кадр.
        void Apply(string key, float pitch, float yaw, float roll)
        {
            if (!_parts.TryGetValue(key, out var list)) return;
            for (int i = 0; i < list.Count; i++) list[i].T.localRotation = Rot(list[i], pitch, yaw, roll);
        }
    }
}
