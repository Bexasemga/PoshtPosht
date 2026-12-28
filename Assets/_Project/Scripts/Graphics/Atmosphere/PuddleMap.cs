using System.Collections.Generic;
using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Где лежат лужи — для кода: ноги и колёса узнают, что ступили в воду. Берёт сами диски луж сцены (шейдер Posht/Puddle — улица, прилавки, арыки, зал),
    /// форма — та же, что в шейдере: вода до r ≈ 0.7, после дождя шире. Рваный край из шума не повторяем — разница в ладонь.
    /// </summary>
    public sealed class PuddleMap
    {
        struct P { public Matrix4x4 Inv; public Vector3 At; public float R; }
        readonly List<P> _all = new();
        public int Count => _all.Count;

        public static PuddleMap Collect()
        {
            var map = new PuddleMap();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (r.enabled && r.sharedMaterial && r.sharedMaterial.shader.name == "Posht/Puddle") map.Add(r.transform);
            return map;
        }

        public void Add(Transform disc)
        {
            var s = disc.lossyScale;
            _all.Add(new P { Inv = disc.worldToLocalMatrix, At = disc.position, R = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) * 0.5f });
        }

        /// <summary>Точка в воде? wet — влажность погоды 0..1 (от неё лужа шире), y — уровень воды.</summary>
        public bool In(Vector3 p, float wet, out float y)
        {
            foreach (var q in _all)
            {
                float dx = p.x - q.At.x, dz = p.z - q.At.z;
                if (dx * dx + dz * dz > q.R * q.R || Mathf.Abs(p.y - q.At.y) > 0.5f) continue;
                var l = q.Inv.MultiplyPoint3x4(new Vector3(p.x, q.At.y, p.z));
                if (2f * Mathf.Sqrt(l.x * l.x + l.z * l.z) / (0.8f + 0.35f * wet) > 0.7f) continue;
                y = q.At.y; return true;
            }
            y = 0f; return false;
        }

        /// <summary>Ближайшая к точке лужа (проверка и съёмка).</summary>
        public Vector3 Nearest(Vector3 p)
        {
            var best = p; float d = float.MaxValue;
            foreach (var q in _all) { float k = (q.At - p).sqrMagnitude; if (k < d) { d = k; best = q.At; } }
            return best;
        }
    }
}
