using Posht.Core;
using UnityEngine;

namespace Posht.Gameplay.Items
{
    /// <summary>Физическая сборка товаров (для генератора префабов и PlayMode-тестов).</summary>
    public static class CargoFactory
    {
        // Дыня-«торпеда»: продолговатая, ~0.3 м, 4 кг. Капсула катится только вдоль длинной оси — смешно, но предсказуемо.
        public const float MelonLength = 0.32f;
        public const float MelonRadius = 0.12f;
        public const float MelonMass = 4f;

        public static CargoItem BuildMelon(GameObject root, PhysicsMaterial material = null, Material visual = null)
        {
            root.layer = ProjectLayers.Cargo;
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = MelonMass;
            rb.linearDamping = 0.05f;
            rb.angularDamping = 1.2f; // гасит бесконечное катание
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.centerOfMass = Vector3.zero;

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 2; // вдоль Z
            col.radius = MelonRadius;
            col.height = MelonLength;
            col.sharedMaterial = material ? material : CreateMelonMaterial();

            if (visual)
            {
                var v = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Object.DestroyImmediate(v.GetComponent<Collider>());
                v.name = "Visual";
                v.layer = ProjectLayers.Cargo;
                v.transform.SetParent(root.transform, false);
                v.transform.localRotation = Quaternion.Euler(90, 0, 0);
                v.transform.localScale = new Vector3(MelonRadius * 2, MelonLength / 2, MelonRadius * 2);
                v.GetComponent<MeshRenderer>().sharedMaterial = visual;
            }

            var item = root.AddComponent<CargoItem>();
            item.itemId = "melon";
            return item;
        }

        public static PhysicsMaterial CreateMelonMaterial() => new("PM_Melon")
        {
            dynamicFriction = 0.55f,
            staticFriction = 0.7f,
            bounciness = 0.15f,
            frictionCombine = PhysicsMaterialCombine.Average,
            bounceCombine = PhysicsMaterialCombine.Average,
        };
    }
}
