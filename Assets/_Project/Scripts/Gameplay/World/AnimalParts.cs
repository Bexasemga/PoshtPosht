using System.Collections.Generic;
using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>
    /// Подвижные части животного из FBX (имена part_LODn, pivot в суставе). В FBX все части — дети тела
    /// (экспорт портит 3-й уровень иерархии), поэтому цепочки «ухо → голова» собираются здесь.
    /// Оси Pitch/Yaw/Roll — оси X/Y/Z корня модели в пространстве родителя части: повороты не зависят от того,
    /// как импорт повернул узлы. Pitch&gt;0 — опускает вперёд смотрящую часть, Roll&gt;0 — клонит +X вверх.
    /// </summary>
    public sealed class AnimalParts
    {
        sealed class Part
        {
            public Transform T;
            public Quaternion Base;
            public Vector3 BasePos, Pitch, Yaw, Roll, Fwd;
        }

        readonly Dictionary<string, List<Part>> _parts = new();

        public AnimalParts(Transform root, params (string child, string parent)[] chains)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            foreach (var t in all)
                foreach (var (child, parent) in chains)
                {
                    if (!t.name.StartsWith(child + "_LOD")) continue;
                    var want = parent + t.name.Substring(child.Length);
                    if (t.parent != null && t.parent.name == want) break;
                    foreach (var j in all)
                        if (j.name == want && j.parent == t.parent) { t.SetParent(j, true); break; }
                    break;
                }
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root || t.parent == null) continue;
                int i = t.name.IndexOf("_LOD");
                if (i <= 0) continue;
                var key = t.name.Substring(0, i);
                if (key.StartsWith("SM_")) continue;
                var q = Quaternion.Inverse(t.parent.rotation) * root.rotation;
                // масштаб родителя: смещение в метрах корня → в локальных единицах родителя
                float s = t.parent.lossyScale.x / root.lossyScale.x;
                if (!_parts.TryGetValue(key, out var list)) _parts[key] = list = new List<Part>();
                list.Add(new Part
                {
                    T = t, Base = t.localRotation, BasePos = t.localPosition,
                    Pitch = q * Vector3.right, Yaw = q * Vector3.up, Roll = q * Vector3.forward,
                    Fwd = q * Vector3.forward / Mathf.Max(1e-4f, s),
                });
            }
        }

        public bool Has(string key) => _parts.ContainsKey(key);

        /// <summary>Поворот части от исходной позы: pitch/yaw/roll в градусах вокруг осей корня.</summary>
        public void Rotate(string key, float pitch, float yaw, float roll = 0f)
        {
            if (!_parts.TryGetValue(key, out var list)) return;
            foreach (var p in list)
                p.T.localRotation = Quaternion.AngleAxis(yaw, p.Yaw) * Quaternion.AngleAxis(pitch, p.Pitch) *
                                    Quaternion.AngleAxis(roll, p.Roll) * p.Base;
        }

        /// <summary>Сдвиг части вдоль «вперёд» корня (м) от исходной позиции — кивок голубя.</summary>
        public void Shift(string key, float forward)
        {
            if (!_parts.TryGetValue(key, out var list)) return;
            foreach (var p in list) p.T.localPosition = p.BasePos + p.Fwd * forward;
        }
    }
}
