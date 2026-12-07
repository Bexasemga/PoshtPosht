using System.Collections.Generic;
using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>
    /// Зона уважения вокруг религиозных зданий: здесь не происходят комедийные события,
    /// аварии и ссоры (дизайн, раздел 5). Триггер на слое Triggers.
    /// Системы (сплетни, события, физ.комедия) спрашивают RespectZone.Contains(pos).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class RespectZone : MonoBehaviour
    {
        static readonly List<RespectZone> Active = new();
        BoxCollider _box;

        void OnEnable() { _box = GetComponent<BoxCollider>(); Active.Add(this); }
        void OnDisable() => Active.Remove(this);

        public static bool Contains(Vector3 worldPos)
        {
            foreach (var z in Active)
                if (z._box.bounds.Contains(worldPos)) return true;
            return false;
        }

        void OnDrawGizmos()
        {
            var b = GetComponent<BoxCollider>();
            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.2f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(b.center, b.size);
        }
    }
}
