using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Graphics
{
    /// <summary>
    /// Контактные тени-пятна под людьми, колёсами, ишаками и товаром — один инстансинг-вызов на все.
    /// Каждый кадр луч вниз от цели (≤ 2.5 м) кладёт пятно на землю/прилавок/кузов; чем выше цель над опорой — тем
    /// пятно бледнее и шире. Дальше <see cref="MaxDistance"/> от камеры пятна не рисуются.
    /// На LOW (без настоящих теней у людей) пятно — главная тень; на HIGH — лишь притемнение у ног.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlobShadows : MonoBehaviour
    {
        [SerializeField] Material material;
        [SerializeField] LayerMask groundMask = ~0;
        public float MaxDistance = 40f;
        /// <summary>Не рисовать пятно под этой целью (кат-сцены прячут людей рендерами, объект остаётся включённым).</summary>
        public System.Predicate<Transform> Skip;

        struct Target { public Transform t; public float radius; public float lift; }
        readonly List<Target> _targets = new();
        readonly Matrix4x4[] _matrices = new Matrix4x4[1023];
        Mesh _quad;
        Camera _cam;
        RenderParams _rp;

        public int Count => _targets.Count;
        public int Drawn { get; private set; }

        public void Init(Material mat, LayerMask ground, Camera cam)
        {
            material = mat;
            groundMask = ground;
            _cam = cam;
            if (material) material.enableInstancing = true;
            _quad = BuildQuad();
            _rp = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
        }

        /// <summary>Пятно под целью. lift — высота опорной точки цели над её pivot (у тачки — ось колёс).</summary>
        public void Add(Transform t, float radius, float lift = 0f)
        {
            if (!t) return;
            foreach (var x in _targets) if (x.t == t) return;
            _targets.Add(new Target { t = t, radius = radius, lift = lift });
        }

        public void Remove(Transform t) => _targets.RemoveAll(x => x.t == t);

        static Mesh BuildQuad()
        {
            var m = new Mesh { name = "BlobQuad" };
            m.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateBounds();
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return m;
        }

        void LateUpdate()
        {
            Drawn = 0;
            if (!material || !_quad) return;
            var cam = _cam ? _cam : Camera.main;
            if (!cam) return;
            var cp = cam.transform.position;
            float max2 = MaxDistance * MaxDistance;
            int n = 0;
            for (int i = _targets.Count - 1; i >= 0; i--)
            {
                var tg = _targets[i];
                if (!tg.t) { _targets.RemoveAt(i); continue; }
                if (!tg.t.gameObject.activeInHierarchy) continue;
                if (Skip != null && Skip(tg.t)) continue;
                var p = tg.t.position;
                if ((p - cp).sqrMagnitude > max2) continue;
                var origin = p + Vector3.up * (0.35f + tg.lift);
                if (!Physics.Raycast(origin, Vector3.down, out var hit, 2.5f + tg.lift, groundMask, QueryTriggerInteraction.Ignore)) continue;
                float h = Mathf.Max(0f, p.y - tg.lift - hit.point.y);
                float fade = Mathf.Clamp01(1f - h / 1.6f);
                if (fade <= 0.02f) continue;
                float s = tg.radius * 2f * (1f + h * 0.6f);
                var rot = Quaternion.FromToRotation(Vector3.up, hit.normal);
                // бледность от высоты — масштабом по Y (шейдер его не видит), поэтому в альфу — через размер: шире = бледнее
                _matrices[n++] = Matrix4x4.TRS(hit.point + hit.normal * 0.015f, rot, new Vector3(s, 1f, s) * Mathf.Lerp(1.25f, 1f, fade));
                if (n == _matrices.Length) break;
            }
            Drawn = n;
            if (n > 0) UnityEngine.Graphics.RenderMeshInstanced(_rp, _quad, 0, _matrices, n);
        }
    }
}
