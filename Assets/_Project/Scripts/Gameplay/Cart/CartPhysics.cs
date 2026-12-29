using System;
using Posht.Core;
using Posht.Core.Diagnostics;
using UnityEngine;

namespace Posht.Gameplay.Cart
{
    /// <summary>
    /// Двухколёсная тачка на raycast-подвеске (без WheelCollider): луч вниз из точки крепления колеса,
    /// пружина+демпфер, боковое трение и сопротивление качению — вручную. Задние ножки (коллайдеры) держат
    /// отпущенную тачку; на склоне она с них соскальзывает и катится.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CartPhysics : MonoBehaviour, IDebugInfoSource
    {
        [Serializable]
        public struct Wheel
        {
            public Vector3 attachLocal;   // точка крепления подвески (локально)
            public Transform visual;      // визуал колеса (вращается)
        }

        [Header("Колёса")]
        public Wheel[] wheels = Array.Empty<Wheel>();
        public float wheelRadius = 0.25f;
        public float suspensionTravel = 0.2f;

        [Header("Подвеска (апгрейд «подвеска»)")]
        public float stiffness = 5000f;   // под массу 30 кг + до 9 дынь: покой ≈ 0.06 м сжатия
        public float damping = 480f;
        [Tooltip("Ограничение скорости сжатия для демпфера, м/с: удар о бордюр не превращается в катапульту")]
        public float maxCompressionSpeed = 2.5f;
        [Tooltip("Радиус сферы-«щупа» относительно радиуса колеса")]
        [Range(0.3f, 1f)] public float castRadiusFactor = 0.9f;

        const float CastLift = 0.1f;

        [Header("Сцепление (апгрейд «колёса»)")]
        [Range(0, 1)] public float grip = 0.85f;
        public float frictionMu = 1.0f;
        /// <summary>Сцепление с землёй 0..1 (ставит время года): на снегу колёса сносит вбок.</summary>
        [System.NonSerialized] public float surfaceGrip = 1f;
        public float rollingResistance = 0.03f;

        [Header("Устойчивость")]
        [Tooltip("Жёсткость стабилизатора крена, Н·м/рад: мягко возвращает тачку на оба колеса")]
        public float antiRollStiffness = 1600f;
        public float antiRollDamping = 220f;
        [Tooltip("Крен, после которого стабилизатор сдаётся и тачка честно опрокидывается, градусы")]
        public float antiRollMaxAngle = 35f;
        [Tooltip("Доп. прижим, пока колесо в воздухе (доля g): тачка не «летит» после кочки")]
        public float airborneExtraGravity = 0.8f;
        [Tooltip("«Ручник» отпущенной тачки: коэффициент трения колёс вдоль хода. 0.5 держит тачку на склоне до ~25°")]
        public float parkedBrakeMu = 0.5f;

        /// <summary>Тачка в руках игрока — ручник снят. Ставит CartHarness.</summary>
        public bool Harnessed { get; set; }

        [Header("Масса")]
        public Vector3 centerOfMassLocal = new(0f, 0.3f, 0.05f);

        public LayerMask groundMask = (1 << 0) | (1 << ProjectLayers.Environment);

        Rigidbody _rb;
        float[] _lastCompression;
        float[] _lastForce;
        Vector3[] _lastHit;
        bool[] _grounded;
        float[] _spin;

        public Rigidbody Body => _rb;
        public int GroundedWheels { get; private set; }
        public float ForwardSpeed { get; private set; }
        /// <summary>Крен, градусы (наклон по бокам) — для тряски камеры/подсказок.</summary>
        public float RollDeg => Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.up, transform.forward), Vector3.up, transform.forward);

        public float RayLength => suspensionTravel + wheelRadius;

        /// <summary>Колесо i: стоит ли на земле, сжатие подвески (м) и точка контакта — для звука.</summary>
        public (bool grounded, float compression, Vector3 at) WheelState(int i) =>
            _grounded == null || i >= _grounded.Length ? (false, 0f, transform.position) : (_grounded[i], _lastCompression[i], _grounded[i] ? _lastHit[i] : transform.TransformPoint(wheels[i].attachLocal));

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            EnsureBuffers();
        }

        // Start, а не Awake: при сборке из кода (фабрика, тесты) колёса и коллайдеры добавляются после AddComponent
        void Start()
        {
            _rb.centerOfMass = centerOfMassLocal; // занижен: тачку не переворачивает от каждого бордюра
            EnsureBuffers();
        }

        void EnsureBuffers()
        {
            int n = wheels.Length;
            if (_grounded != null && _grounded.Length == n) return;
            _lastCompression = new float[n];
            _lastForce = new float[n];
            _lastHit = new Vector3[n];
            _grounded = new bool[n];
            _spin = new float[n];
        }

        void FixedUpdate()
        {
            EnsureBuffers();
            float dt = Time.fixedDeltaTime;
            Vector3 up = transform.up;
            float massShare = _rb.mass / Mathf.Max(1, wheels.Length);
            GroundedWheels = 0;

            for (int i = 0; i < wheels.Length; i++)
            {
                Vector3 origin = transform.TransformPoint(wheels[i].attachLocal);
                // Сфера радиуса колеса, а не тонкий луч: колесо «нащупывает» край бордюра заранее
                // и плавно на него вкатывается, без мгновенного скачка подвески на всю высоту.
                Vector3 castFrom = origin + up * CastLift;
                float castR = wheelRadius * castRadiusFactor;
                if (!Physics.SphereCast(castFrom, castR, -up, out var hit, CastLift + suspensionTravel + (wheelRadius - castR), groundMask, QueryTriggerInteraction.Ignore))
                {
                    _grounded[i] = false;
                    _lastCompression[i] = 0f;
                    _lastForce[i] = 0f;
                    continue;
                }
                _grounded[i] = true;
                GroundedWheels++;
                _lastHit[i] = hit.point;

                // Эквивалентная дистанция луча от точки крепления до земли под осью
                float rayDistance = hit.distance - CastLift + castR;
                float compression = SuspensionMath.Compression(rayDistance, RayLength);
                float compVel = Mathf.Clamp((compression - _lastCompression[i]) / dt, -maxCompressionSpeed, maxCompressionSpeed);
                _lastCompression[i] = compression;
                float normal = SuspensionMath.SpringForce(compression, compVel, stiffness, damping);
                _lastForce[i] = normal;
                // Колесо на оси передаёт только нормальную реакцию опоры (плюс трение ниже):
                // сила вдоль нормали контакта, а не вдоль наклонённого transform.up — иначе стоящая
                // на ножках тачка сама уползает назад. На склоне/краю бордюра нормаль даёт честную горизонтальную составляющую.
                _rb.AddForceAtPosition(hit.normal * normal, hit.point);

                // Трение в пятне контакта
                Vector3 v = _rb.GetPointVelocity(hit.point);
                Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, hit.normal).normalized;
                Vector3 right = Vector3.Cross(hit.normal, fwd);
                float lateral = SuspensionMath.LateralForce(Vector3.Dot(v, right), massShare, dt, grip * Mathf.Lerp(0.25f, 1f, surfaceGrip), normal, frictionMu * surfaceGrip);
                float vFwd = Vector3.Dot(v, fwd);
                // Отпущенная тачка — на ручнике: гасим продольную скорость плавно (как боковое трение), без «дребезга» знака
                float rolling = Harnessed
                    ? SuspensionMath.RollingResistance(vFwd, normal, rollingResistance)
                    : SuspensionMath.LateralForce(vFwd, massShare, dt, 0.5f, normal, parkedBrakeMu);
                _rb.AddForceAtPosition(right * lateral + fwd * rolling, hit.point);
            }

            Stabilize();
            ForwardSpeed = Vector3.Dot(_rb.linearVelocity, transform.forward);
        }

        /// <summary>
        /// Стабилизатор крена (как торсион у телеги) и прижим в воздухе. Тангаж не трогаем: его задают ручки и ножки.
        /// После antiRollMaxAngle тачка опрокидывается честно — небрежность всё ещё наказуема.
        /// </summary>
        void Stabilize()
        {
            // Только в руках: отпущенная тачка стоит на 4 опорах (колёса + ножки), и стабилизатор там
            // раскачивал её с боку на бок, «споря» с жёсткими контактами ножек.
            if (!Harnessed) return;
            float roll = RollDeg;
            if (Mathf.Abs(roll) < antiRollMaxAngle)
            {
                Vector3 fwd = transform.forward;
                // Сила слабеет к пределу: без «стены» на 35°
                float fade = 1f - Mathf.Abs(roll) / antiRollMaxAngle;
                float rate = Vector3.Dot(_rb.angularVelocity, fwd);
                float torque = antiRollStiffness * roll * Mathf.Deg2Rad * (0.4f + 0.6f * fade) - antiRollDamping * rate;
                _rb.AddTorque(fwd * torque);
            }
            // Прижим только в упряжке и когда оба колеса в воздухе: у стоящей на ножках тачки колесо может
            // мигать «есть контакт / нет», и переключение силы раскачивало бы груз.
            if (Harnessed && GroundedWheels == 0)
                _rb.AddForce(Physics.gravity * airborneExtraGravity, ForceMode.Acceleration);
        }

        void Update()
        {
            // Визуал: колесо на точке контакта, вращение по скорости
            EnsureBuffers();
            for (int i = 0; i < wheels.Length; i++)
            {
                var vis = wheels[i].visual;
                if (!vis) continue;
                float travel = _grounded[i] ? Mathf.Max(0f, RayLength - _lastCompression[i] - wheelRadius) : suspensionTravel;
                vis.localPosition = wheels[i].attachLocal - Vector3.up * travel;
                _spin[i] += ForwardSpeed / wheelRadius * Mathf.Rad2Deg * Time.deltaTime;
                vis.localRotation = Quaternion.Euler(_spin[i], 0, 90f);
            }
        }

        public string DebugInfo
        {
            get
            {
                var com = _rb ? _rb.worldCenterOfMass : Vector3.zero;
                string forces = "";
                for (int i = 0; i < wheels.Length; i++) forces += $" {(_grounded[i] ? _lastForce[i] : 0f):0}Н";
                return $"Тачка: v={ForwardSpeed:0.0} м/с  колёс на земле {GroundedWheels}/{wheels.Length}  крен {RollDeg:0}°\n" +
                       $"  ЦМ {transform.InverseTransformPoint(com):F2}  подвеска:{forces}";
            }
        }

        void OnDrawGizmos()
        {
            for (int i = 0; i < wheels.Length; i++)
            {
                Vector3 origin = transform.TransformPoint(wheels[i].attachLocal);
                bool g = Application.isPlaying && _grounded != null && _grounded[i];
                Gizmos.color = g ? Color.green : Color.red;
                Gizmos.DrawLine(origin, origin - transform.up * RayLength);
                if (g)
                {
                    Gizmos.color = Color.yellow; // сила подвески: 1 м = 500 Н
                    Gizmos.DrawLine(_lastHit[i], _lastHit[i] + transform.up * (_lastForce[i] / 500f));
                }
            }
            var rb = _rb ? _rb : GetComponent<Rigidbody>();
            if (rb)
            {
                Gizmos.color = Color.magenta;
                Gizmos.DrawSphere(Application.isPlaying ? rb.worldCenterOfMass : transform.TransformPoint(centerOfMassLocal), 0.05f);
            }
        }
    }
}
