using Posht.Core;
using UnityEngine;

namespace Posht.Gameplay.Cart
{
    /// <summary>
    /// Сборка двухколёсной тачки (pivot — на земле между колёсами, +Z вперёд, игрок толкает сзади).
    /// Размеры: платформа 0.8×1.3 м на высоте 0.5, решётчатые борта 0.26 м, колёса R 0.25, ручки назад-вверх до хвата на 0.85 м.
    /// Масса 30 кг (была 18): тяжёлая деревянная арба не «порхает» на кочках и не опрокидывается от каждого толчка.
    /// Используется генератором префаба и PlayMode-тестами.
    /// </summary>
    public static class CartRigFactory
    {
        public const float Mass = 30f;
        public const float PlatformY = 0.5f;
        /// <summary>Высота бортов над платформой: держат нижний ряд и половину верхнего ряда дынь.</summary>
        public const float BoardHeight = 0.26f;

        public sealed class Materials
        {
            public Material Body, Wheel, Handle;
            public PhysicsMaterial Platform, Legs;
        }

        public static CartPhysics Build(GameObject root, Materials m = null)
        {
            m ??= new Materials();
            m.Platform ??= new PhysicsMaterial("PM_CartPlatform") { dynamicFriction = 0.6f, staticFriction = 0.75f, frictionCombine = PhysicsMaterialCombine.Average };
            m.Legs ??= new PhysicsMaterial("PM_CartLegs") { dynamicFriction = 0.1f, staticFriction = 0.12f, frictionCombine = PhysicsMaterialCombine.Minimum };

            root.layer = ProjectLayers.Cart;
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = Mass;
            rb.linearDamping = 0.08f;
            rb.angularDamping = 1.2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            // Платформа и борта (коллайдеры на дочерних объектах, визуал — там же; модель заменит только MeshRenderer'ы)
            Part(root, "Platform", new Vector3(0, PlatformY - 0.025f, 0), new Vector3(0.8f, 0.05f, 1.3f), m.Body, m.Platform);
            float by = PlatformY + BoardHeight / 2;
            Part(root, "Board_L", new Vector3(-0.385f, by, 0), new Vector3(0.03f, BoardHeight, 1.3f), m.Body, m.Platform);
            Part(root, "Board_R", new Vector3(0.385f, by, 0), new Vector3(0.03f, BoardHeight, 1.3f), m.Body, m.Platform);
            Part(root, "Board_F", new Vector3(0, by, 0.635f), new Vector3(0.8f, BoardHeight, 0.03f), m.Body, m.Platform);
            Part(root, "Board_B", new Vector3(0, by, -0.635f), new Vector3(0.8f, BoardHeight, 0.03f), m.Body, m.Platform);

            // Ручки: от заднего края платформы назад-вверх к хвату (0.85 м)
            foreach (float x in new[] { -0.33f, 0.33f })
            {
                Vector3 a = new(x, PlatformY, -0.6f), b = new(x, 0.85f, -1.25f);
                var h = Part(root, x < 0 ? "Handle_L" : "Handle_R", (a + b) / 2, new Vector3(0.04f, 0.04f, Vector3.Distance(a, b)), m.Handle, null, collider: false);
                h.transform.localRotation = Quaternion.LookRotation(b - a);
            }
            Part(root, "Grip", new Vector3(0, 0.85f, -1.22f), new Vector3(0.7f, 0.04f, 0.04f), m.Handle, null, collider: false);

            // Задние ножки: держат отпущенную тачку (наклон назад ~18°). Низ на 0.2 м: в руках проходят над бордюром 0.15
            // (ножки длиннее цепляются за бордюр, когда колёса уже съехали с него). Скользкие — на склоне брошенная тачка уедет.
            // Рывок при «впрячься» гасит мягкий подхват CartHarness.engageTime.
            Part(root, "Leg_L", new Vector3(-0.3f, 0.34f, -0.55f), new Vector3(0.05f, 0.28f, 0.05f), m.Handle, m.Legs);
            Part(root, "Leg_R", new Vector3(0.3f, 0.34f, -0.55f), new Vector3(0.05f, 0.28f, 0.05f), m.Handle, m.Legs);
            // Передний упор (на случай клевка носом)
            Part(root, "NoseBumper", new Vector3(0, 0.38f, 0.62f), new Vector3(0.6f, 0.2f, 0.05f), m.Handle, m.Legs);

            // Колёса: визуал без коллайдеров, физика — лучи
            var phys = root.AddComponent<CartPhysics>();
            const float wheelZ = 0.1f, attachY = 0.40f; // покой: ось на 0.25 м при сжатии 0.05
            phys.wheels = new[]
            {
                new CartPhysics.Wheel { attachLocal = new Vector3(-0.48f, attachY, wheelZ), visual = WheelVisual(root, "Wheel_L", m.Wheel) },
                new CartPhysics.Wheel { attachLocal = new Vector3(0.48f, attachY, wheelZ), visual = WheelVisual(root, "Wheel_R", m.Wheel) },
            };
            phys.centerOfMassLocal = new Vector3(0f, 0.28f, 0.05f); // почти на оси колёс: устойчиво и не клюёт
            // Визуал колёс в покое (в Play их двигает CartPhysics.Update): ось на высоте радиуса
            foreach (var w in phys.wheels) w.visual.localPosition = new Vector3(w.attachLocal.x, phys.wheelRadius, w.attachLocal.z);

            root.AddComponent<CartHarness>();
            root.AddComponent<CartCargoZone>();
            return phys;
        }

        static GameObject Part(GameObject root, string name, Vector3 pos, Vector3 size, Material mat, PhysicsMaterial pm, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = ProjectLayers.Cart;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            if (mat) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var c = go.GetComponent<BoxCollider>();
            if (!collider) Object.DestroyImmediate(c);
            else c.sharedMaterial = pm;
            return go;
        }

        static Transform WheelVisual(GameObject root, string name, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.layer = ProjectLayers.Cart;
            go.transform.SetParent(root.transform, false);
            go.transform.localScale = new Vector3(0.5f, 0.03f, 0.5f);
            go.transform.localRotation = Quaternion.Euler(0, 0, 90);
            if (mat) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }
    }
}
