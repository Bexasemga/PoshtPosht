using Posht.Core;
using UnityEngine;

namespace Posht.Gameplay.Player
{
    /// <summary>
    /// Передвижение игрока на динамическом Rigidbody (чтобы на M2 тачка на джойнте честно тянула назад).
    /// Скорость задаётся в FixedUpdate через velocity; есть прилипание к земле, подъём на бордюры (step assist)
    /// и поворот по направлению движения. Камера-относительное управление.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [Header("Скорости, м/с")]
        public float walkSpeed = 1.6f;
        public float runSpeed = 4.2f;
        [Header("Разгон, м/с²")]
        public float groundAcceleration = 22f;
        public float airAcceleration = 4f;
        [Header("Поворот, °/с")]
        public float turnSpeed = 720f;
        [Header("Земля")]
        public float maxSlopeDeg = 40f;
        public float stepHeight = 0.32f;
        public float gravityMultiplier = 2f;
        [Header("Модификаторы (тачка, груз)")]
        [HideInInspector] public float speedMultiplier = 1f;
        [HideInInspector] public float turnSpeedMultiplier = 1f;
        [HideInInspector] public float accelerationMultiplier = 1f;
        /// <summary>Сцепление с землёй 0..1: на льду и снегу разгон и остановка дольше (ставит время года).</summary>
        [System.NonSerialized] public float surfaceGrip = 1f;

        public LayerMask groundMask = ~((1 << ProjectLayers.Player) | (1 << ProjectLayers.Triggers) | (1 << ProjectLayers.NPC) | (1 << ProjectLayers.Cart) | (1 << ProjectLayers.Cargo));

        Rigidbody _rb;
        CapsuleCollider _capsule;
        IMoveInput _input;
        Transform _camera;

        public bool IsGrounded { get; private set; }
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        /// <summary>Горизонтальная скорость, м/с (для анимации и камеры).</summary>
        public float HorizontalSpeed { get; private set; }
        public Vector3 DesiredDirection { get; private set; }

        /// <summary>Внедрение зависимостей (composition root). camera может быть null — тогда управление в мировых осях.</summary>
        public void Init(IMoveInput input, Transform camera)
        {
            _input = input;
            _camera = camera;
        }

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            _rb.useGravity = false; // гравитацию считаем сами: на земле — прилипание, в воздухе — ×gravityMultiplier
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            CheckGround();

            Vector2 move = _input?.Move ?? Vector2.zero;
            bool walk = _input?.WalkHeld ?? false;
            float yaw = _camera ? _camera.eulerAngles.y : 0f;
            Vector3 dir = LocomotionMath.CameraRelative(move, yaw);
            float speed = LocomotionMath.SpeedForInput(move.magnitude, walk, walkSpeed, runSpeed) * speedMultiplier;
            DesiredDirection = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.zero;
            Vector3 targetH = DesiredDirection * speed;

            Vector3 v = _rb.linearVelocity;
            Vector3 vH = new(v.x, 0f, v.z);
            vH = LocomotionMath.Accelerate(vH, targetH, (IsGrounded ? groundAcceleration : airAcceleration) * accelerationMultiplier * Mathf.Lerp(0.28f, 1f, surfaceGrip) * dt);

            float vy;
            if (IsGrounded)
            {
                // Двигаемся вдоль поверхности (спуск по пандусу без подпрыгиваний) + лёгкое прижатие
                Vector3 along = Vector3.ProjectOnPlane(vH, GroundNormal);
                vy = along.y - 0.5f;
                if (TryStepUp(DesiredDirection, speed, out float climb)) vy = climb;
            }
            else
            {
                vy = v.y + Physics.gravity.y * gravityMultiplier * dt;
            }

            _rb.linearVelocity = new Vector3(vH.x, vy, vH.z);
            HorizontalSpeed = vH.magnitude;

            if (DesiredDirection != Vector3.zero && speed > 0.05f)
            {
                var target = Quaternion.LookRotation(DesiredDirection, Vector3.up);
                _rb.MoveRotation(Quaternion.RotateTowards(_rb.rotation, target, turnSpeed * turnSpeedMultiplier * dt));
            }
        }

        void CheckGround()
        {
            float r = _capsule.radius * 0.95f;
            Vector3 origin = _rb.position + Vector3.up * (r + 0.05f);
            if (Physics.SphereCast(origin, r, Vector3.down, out var hit, 0.15f, groundMask, QueryTriggerInteraction.Ignore)
                && Vector3.Angle(hit.normal, Vector3.up) <= maxSlopeDeg)
            {
                IsGrounded = true;
                GroundNormal = hit.normal;
            }
            else
            {
                IsGrounded = false;
                GroundNormal = Vector3.up;
            }
        }

        /// <summary>Препятствие ниже stepHeight впереди и свободное место сверху → вертикальная скорость подъёма.</summary>
        bool TryStepUp(Vector3 dir, float speed, out float climbVelocity)
        {
            climbVelocity = 0f;
            if (dir == Vector3.zero || speed < 0.1f) return false;
            float reach = _capsule.radius + 0.15f;
            Vector3 feet = _rb.position + Vector3.up * 0.03f;
            if (!Physics.Raycast(feet, dir, out var wall, reach, groundMask, QueryTriggerInteraction.Ignore)) return false;
            if (Vector3.Angle(wall.normal, Vector3.up) <= maxSlopeDeg) return false; // это пандус, а не ступенька

            Vector3 probe = wall.point + dir * 0.05f + Vector3.up * (stepHeight + 0.05f);
            if (!Physics.Raycast(probe, Vector3.down, out var top, stepHeight + 0.05f, groundMask, QueryTriggerInteraction.Ignore)) return false;
            float rise = top.point.y - _rb.position.y;
            if (rise <= 0.01f || rise > stepHeight) return false;
            if (Vector3.Angle(top.normal, Vector3.up) > maxSlopeDeg) return false;

            // Хватит ли места для капсулы наверху
            float h = _capsule.height, r = _capsule.radius * 0.9f;
            Vector3 basePos = new(top.point.x, top.point.y, top.point.z);
            if (Physics.CheckCapsule(basePos + Vector3.up * (r + 0.02f), basePos + Vector3.up * (h - r), r, groundMask, QueryTriggerInteraction.Ignore))
                return false;

            climbVelocity = Mathf.Min(rise / Time.fixedDeltaTime, 4f);
            return true;
        }
    }
}
