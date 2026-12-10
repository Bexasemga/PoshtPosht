using System.Collections.Generic;
using Posht.Gameplay.Items;
using UnityEngine;

namespace Posht.Gameplay.Cart
{
    /// <summary>
    /// Объём над платформой тачки: какие товары сейчас «на тачке». Проверяется геометрией (OBB),
    /// а не триггерами — надёжно при любых скоростях и без лишних физ-событий.
    /// </summary>
    public sealed class CartCargoZone : MonoBehaviour
    {
        public Vector3 centerLocal = new(0f, 0.75f, 0f);
        public Vector3 sizeLocal = new(0.9f, 0.6f, 1.4f);
        [Tooltip("Слоты для погрузки руками (локально, над платформой). Первые 6 — нижний ряд 2×3, " +
                 "ещё 3 — верхний ряд «горкой» в ложбине между нижними (как на референсе). Бриф: 6–10 дынь.")]
        public Vector3[] slots =
        {
            new(-0.2f, 0.7f, 0.4f), new(0.2f, 0.7f, 0.4f),
            new(-0.2f, 0.7f, 0f), new(0.2f, 0.7f, 0f),
            new(-0.2f, 0.7f, -0.4f), new(0.2f, 0.7f, -0.4f),
            new(0f, 0.84f, 0.4f), new(0f, 0.84f, 0f), new(0f, 0.84f, -0.4f),
        };

        public int Capacity => slots.Length;

        readonly List<CargoItem> _tracked = new();

        /// <summary>Товары, за которыми следим (все, что когда-либо грузили/положили на эту тачку).</summary>
        public void Track(CargoItem item)
        {
            if (item && !_tracked.Contains(item)) _tracked.Add(item);
        }

        public bool Contains(Vector3 world)
        {
            var p = transform.InverseTransformPoint(world) - centerLocal;
            var h = sizeLocal * 0.5f;
            return Mathf.Abs(p.x) <= h.x && Mathf.Abs(p.y) <= h.y && Mathf.Abs(p.z) <= h.z;
        }

        public int Count(out float mass, out int damaged)
        {
            int n = 0; mass = 0f; damaged = 0;
            foreach (var it in _tracked)
            {
                if (!it || !it.gameObject.activeInHierarchy || it.IsCarried || !Contains(it.transform.position)) continue;
                n++;
                mass += it.Mass;
                if (it.Damage > 0f) damaged++;
            }
            return n;
        }

        public int Count() => Count(out _, out _);

        /// <summary>Сколько на тачке и среднее состояние (1 − повреждение) лежащего товара, 0..1.</summary>
        public int CountWithCondition(out float avgCondition)
        {
            int n = 0; float sum = 0f;
            foreach (var it in _tracked)
            {
                if (!it || !it.gameObject.activeInHierarchy || it.IsCarried || !Contains(it.transform.position)) continue;
                n++;
                sum += 1f - it.Damage;
            }
            avgCondition = n > 0 ? sum / n : 0f;
            return n;
        }

        /// <summary>Товары, за которыми следит тачка.</summary>
        public IReadOnlyList<CargoItem> Tracked => _tracked;

        /// <summary>Свободный слот для погрузки (мировая точка) или null.</summary>
        public Vector3? FreeSlot(float clearance = 0.12f)
        {
            foreach (var s in slots)
            {
                var w = transform.TransformPoint(s);
                if (!Physics.CheckSphere(w, clearance, 1 << Core.ProjectLayers.Cargo, QueryTriggerInteraction.Ignore))
                    return w;
            }
            return null;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.3f, 1f, 0.3f, 0.3f);
            Gizmos.DrawWireCube(centerLocal, sizeLocal);
            foreach (var s in slots) Gizmos.DrawSphere(s, 0.04f);
        }
    }
}
