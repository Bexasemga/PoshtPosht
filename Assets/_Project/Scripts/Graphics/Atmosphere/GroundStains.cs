using System.Collections.Generic;
using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Пятна на земле (2026-12-22). В атласе грязи пятно (GrimeStain) — непрозрачный бурый круг с кольцами: на плитке зала и площади
    /// он лежал «блином». При запуске убираем эти круги из мешей грязи и на тех же местах рисуем мягкие влажные кляксы,
    /// сквозь которые видны плитка и швы. Трещины, мусор и шелуха остаются как были. Ассеты мешей не меняются.
    /// </summary>
    public static class GroundStains
    {
        static Texture2D _tex;

        /// <summary>Возвращает число заменённых пятен. sample — любой материал на шейдере Posht/SoftParticle.</summary>
        public static int Soften(Material sample)
        {
            var holder = GameObject.Find("Grime");
            if (!holder || !sample) return 0;
            Material mat = null;
            int n = 0;
            foreach (var mf in holder.GetComponentsInChildren<MeshFilter>(true))
            {
                var src = mf.sharedMesh;
                if (!src || !src.isReadable || !mf.name.StartsWith("Grime_")) continue;
                var v = src.vertices; var uv = src.uv; var tri = src.triangles;
                var stain = new HashSet<int>();                                        // номер четвёрки вершин
                for (int i = 0; i + 3 < v.Length; i += 4)
                {
                    var c = (uv[i] + uv[i + 2]) * 0.5f;                                // ячейка пятна в атласе — правая нижняя
                    if (c.x > 0.6f && c.y < 0.4f) stain.Add(i / 4);
                }
                if (stain.Count == 0) continue;

                var keep = new List<int>(tri.Length);
                for (int i = 0; i + 2 < tri.Length; i += 3)
                    if (!stain.Contains(tri[i] / 4)) { keep.Add(tri[i]); keep.Add(tri[i + 1]); keep.Add(tri[i + 2]); }
                var rest = Object.Instantiate(src);
                rest.name = src.name + "_NoStains";
                rest.SetTriangles(keep, 0);
                mf.sharedMesh = rest;

                var sv = new List<Vector3>(); var su = new List<Vector2>(); var sc = new List<Color32>(); var st = new List<int>();
                foreach (int q in stain)
                {
                    int k = sv.Count, i = q * 4;
                    var c = (v[i] + v[i + 2]) * 0.5f;
                    float h = Mathf.Repeat(Mathf.Sin(c.x * 12.9898f + c.z * 78.233f) * 43758.5453f, 1f);   // своя сила у каждого пятна
                    var a = (byte)Mathf.Lerp(150f, 255f, h);
                    for (int j = 0; j < 4; j++) { sv.Add(c + (v[i + j] - c) * 1.12f); sc.Add(new Color32(255, 255, 255, a)); }
                    bool flip = h > 0.5f;                                              // рисунок один — половину пятен зеркалим
                    su.Add(new Vector2(flip ? 1 : 0, 0)); su.Add(new Vector2(flip ? 0 : 1, 0)); su.Add(new Vector2(flip ? 0 : 1, 1)); su.Add(new Vector2(flip ? 1 : 0, 1));
                    st.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
                    n++;
                }
                var mesh = new Mesh { name = "Stains_" + mf.name };
                mesh.SetVertices(sv); mesh.SetUVs(0, su); mesh.SetColors(sc); mesh.SetTriangles(st, 0);
                mesh.RecalculateBounds();
                var go = new GameObject("Stains_" + mf.name) { layer = mf.gameObject.layer };
                go.transform.SetParent(mf.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                if (!mat) mat = Make(sample);
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return n;
        }

        static Material Make(Material sample)
        {
            var m = new Material(sample) { name = "M_GroundStain", renderQueue = 2939 };   // до контактных теней и луж
            m.SetTexture("_MainTex", _tex ? _tex : _tex = Blot(256));
            m.SetFloat("_SrcBlend", 5f); m.SetFloat("_DstBlend", 10f);
            m.SetFloat("_Lit", 0f); m.SetFloat("_SunBoost", 0f); m.SetFloat("_Gain", 1f);
            m.SetColor("_Tint", Color.white);
            return m;
        }

        /// <summary>Влажное пятно: рваный край, мягкий спад, чуть темнее ободок — как подсохшая вода.</summary>
        static Texture2D Blot(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "T_GroundStain", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    float d = new Vector2(u - 0.5f, v - 0.5f).magnitude * 2f;
                    float r = d + (Mathf.PerlinNoise(u * 3.1f + 7.3f, v * 3.1f + 3.1f) - 0.5f) * 0.6f + (Mathf.PerlinNoise(u * 9f + 1.7f, v * 9f + 21.3f) - 0.5f) * 0.2f;
                    float body = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.36f, 0.74f, r));
                    float rim = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.46f, 0.56f, r)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 0.7f, r)));
                    float grain = 0.75f + 0.5f * Mathf.PerlinNoise(u * 15f + 4f, v * 15f + 9f);
                    float a = (body * 0.5f + rim * 0.16f) * grain * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.82f, 0.97f, d)));
                    px[y * n + x] = new Color(0.15f, 0.115f, 0.09f, Mathf.Clamp01(a));
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }
    }
}
