using Posht.Core;
using UnityEngine;

namespace Posht.Gameplay.Player
{
    /// <summary>
    /// Собирает физическую основу игрока (без визуала) — используется генератором префаба и PlayMode-тестами,
    /// чтобы тесты проверяли ровно ту же конфигурацию, что и в игре.
    /// </summary>
    public static class PlayerRigFactory
    {
        public const float Height = 1.75f;
        public const float Radius = 0.3f;
        public const float Mass = 70f;

        public static PlayerMotor Build(GameObject root, PhysicsMaterial material = null)
        {
            root.layer = ProjectLayers.Player;

            if (!root.TryGetComponent<Rigidbody>(out var rb)) rb = root.AddComponent<Rigidbody>();
            rb.mass = Mass;
            rb.linearDamping = 0f;
            rb.angularDamping = 0f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            if (!root.TryGetComponent<CapsuleCollider>(out var col)) col = root.AddComponent<CapsuleCollider>();
            col.height = Height;
            col.radius = Radius;
            col.center = new Vector3(0f, Height / 2f, 0f);
            col.sharedMaterial = material ? material : CreateFrictionlessMaterial();

            return root.TryGetComponent<PlayerMotor>(out var motor) ? motor : root.AddComponent<PlayerMotor>();
        }

        /// <summary>Без трения: иначе капсула «липнет» к стенам и бордюрам.</summary>
        public static PhysicsMaterial CreateFrictionlessMaterial() => new("PM_Player")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum,
        };
    }
}
