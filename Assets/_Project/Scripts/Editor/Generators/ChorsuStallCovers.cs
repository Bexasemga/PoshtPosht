using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Posht.Graphics;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Вечернее закрытие (2026-12-22): над каждым прилавком/столом зала и галереи готовим брезент — «обёрнутый» прилавок
    /// (усечённая коробка с провисшими складками). Объекты выключены; <see cref="StallCovers"/> включает их, когда ряды
    /// закрываются (19:30). Запускать ДО <c>StallChunkCombiner</c> — потом прилавки слиты и габариты потеряны.
    /// </summary>
    public static class ChorsuStallCovers
    {
        public const string RootName = "[StallCovers]";
        const string MeshPath = "Assets/_Project/Scenes/Chorsu/StallCover.asset";
        const string MatDir = "Assets/_Project/Art/Materials";
        static readonly (string name, Color col)[] Tarps =
        {
            ("Khaki", new Color(0.46f, 0.40f, 0.26f)), ("Slate", new Color(0.26f, 0.32f, 0.38f)),
            ("Olive", new Color(0.30f, 0.34f, 0.20f)), ("Rust", new Color(0.46f, 0.24f, 0.16f)),
            ("Navy", new Color(0.16f, 0.2f, 0.32f)), ("Sand", new Color(0.55f, 0.48f, 0.36f)),
        };

        [MenuItem("Tools/Posht/Stall Covers/Build in open scene")]
        static void Menu() { Debug.Log("[StallCovers] " + Build()); }

        public static string Build()
        {
            var old = GameObject.Find(RootName);
            if (old) Object.DestroyImmediate(old);

            var mesh = CoverMesh();
            var mats = new Material[Tarps.Length];
            for (int i = 0; i < Tarps.Length; i++) mats[i] = TarpMat(Tarps[i].name, Tarps[i].col);

            var root = new GameObject(RootName);
            var list = new List<Transform>();
            var rng = new System.Random(77);
            int n = 0;
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude))
            {
                string nm = g.name;
                bool hall = nm.StartsWith("SM_HallCounter_"), stall = nm.StartsWith("SM_Stall_"), gal = nm.StartsWith("SM_GalleryCounter_");
                if (!hall && !stall && !gal) continue;
                var lods = g.GetLODs();
                if (lods.Length == 0 || lods[0].renderers == null) continue;
                // габарит нулевого LOD в локальных осях прилавка
                bool any = false; Bounds lb = default;
                foreach (var r in lods[0].renderers)
                {
                    if (!r) continue;
                    var b = r.bounds;
                    for (int c = 0; c < 8; c++)
                    {
                        var wp = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                        var lp = g.transform.InverseTransformPoint(wp);
                        if (!any) { lb = new Bounds(lp, Vector3.zero); any = true; } else lb.Encapsulate(lp);
                    }
                }
                if (!any || lb.size.x < 0.6f || lb.size.z < 0.3f) continue;

                float h = stall ? 1.25f : 1.35f;                    // накрывает стол и товар на нём
                var go = new GameObject("Cover_" + nm);
                go.transform.SetParent(root.transform, false);
                var yaw = g.transform.eulerAngles.y;
                // центр по XZ — центр габарита прилавка, основание — на уровне пола прилавка
                var center = g.transform.TransformPoint(new Vector3(lb.center.x, 0f, lb.center.z));
                go.transform.SetPositionAndRotation(center + Vector3.up * 0.02f, Quaternion.Euler(0, yaw, 0));
                float sx = lb.size.x * 1.02f, sz = Mathf.Min(lb.size.z, stall ? 1.5f : 1.6f) * 1.04f;
                go.transform.localScale = new Vector3(sx, h, sz);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mats[rng.Next(mats.Length)];
                mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
                GameObjectUtility.SetStaticEditorFlags(go, 0);
                go.SetActive(false);
                list.Add(go.transform);
                n++;
            }
            var sc = root.AddComponent<StallCovers>();
            sc.covers = list.ToArray();
            return $"брезентов {n}";
        }

        /// <summary>
        /// Полотно, накинутое на прилавок (единичный ящик: x, z ±0.5, верх 1): ровный верх с провисами и буграми товара, подол складками, по углам — «конверт».
        /// uv0 — поперёк, м, и вдоль 0…1 (по нему раскатывает рулон шейдер Posht/Tarp); uv1.x = 1 — верёвка, которой прилавок обвязан.
        /// </summary>
        static Mesh CoverMesh()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            bool isNew = !mesh;
            if (isNew) mesh = new Mesh { name = "StallCover" };
            mesh.Clear();
            mesh.indexFormat = IndexFormat.UInt32;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var k = new List<Vector2>(); var t = new List<int>();
            const float Hem = 0.10f, V0 = 0.29f, V1 = 0.71f, SX = 2.3f, SY = 1.3f, SZ = 1.55f;   // размеры типичного прилавка: складки считаем в метрах
            const int NU = 72, NV = 64;
            float drop = 1f - Hem;
            Vector3 At(float a, float b)                                         // a, b — полотно, м: верх |a| < SX/2, |b| < SZ/2, дальше свисает
            {
                float hx = SX / 2f, hz = SZ / 2f, dx = Mathf.Max(0f, Mathf.Abs(a) - hx), dz = Mathf.Max(0f, Mathf.Abs(b) - hz);
                float x = Mathf.Clamp(a, -hx, hx), z = Mathf.Clamp(b, -hz, hz), down = Mathf.Min(Mathf.Sqrt(dx * dx + dz * dz), drop * SY);
                float hang = down / (drop * SY);
                if (hang <= 0f)
                {   // верх: товар под полотном буграми, между ними провисы, к краю — гладко
                    float ex = 1f - Mathf.Abs(a) / hx, ez = 1f - Mathf.Abs(b) / hz, inner = Mathf.SmoothStep(0f, 1f, Mathf.Min(ex, ez) * 4f);
                    float y = 0.030f * Mathf.Sin(a * 5.1f + 0.6f) * Mathf.Cos(b * 4.3f) + 0.016f * Mathf.Sin(a * 11f + b * 7f) + 0.045f * Mathf.PerlinNoise(a * 2.1f + 9f, b * 2.4f + 4f);
                    return new Vector3(x / SX, 1f + y * inner / SY, z / SZ);
                }
                var o = new Vector2(dx * Mathf.Sign(a), dz * Mathf.Sign(b)).normalized;
                float corner = dx > 0f && dz > 0f ? 2f * Mathf.Min(dx, dz) / Mathf.Max(0.001f, Mathf.Max(dx, dz)) : 0f;
                float along = dx > dz ? b : a;                                    // складки идут сверху вниз, к подолу глубже
                float fold = Mathf.Sin(along * 9.5f + 1.3f * Mathf.Sin(along * 2.7f)) * 0.030f + Mathf.Sin(along * 21f + 2f) * 0.012f + Mathf.Sin(along * 4.1f + 0.7f) * 0.020f;
                float outw = 0.030f + 0.045f * hang + fold * Mathf.SmoothStep(0f, 1f, hang * 1.5f) + corner * hang * 0.10f * (0.6f + 0.4f * Mathf.Cos((dx - dz) * 26f));
                float tie = Mathf.Exp(-Mathf.Pow((1f - hang * drop - 0.52f) / 0.075f, 2f));   // верёвка поджимает полотно
                outw = Mathf.Lerp(outw, 0.022f, tie * 0.75f);
                float edge = Mathf.Sin(along * 7f) * 0.018f * hang;
                float round = 0.02f * Mathf.Exp(-down * 18f);
                return new Vector3((x + o.x * outw) / SX, 1f - (down + round) / SY + edge / SY, (z + o.y * outw) / SZ);
            }
            float full = SX / 2f + drop * SY;
            for (int j = 0; j <= NV; j++)
                for (int i = 0; i <= NU; i++)
                {
                    float w = j / (float)NV, a = Mathf.Lerp(-full, full, i / (float)NU);
                    float b = w < V0 ? -SZ / 2f - drop * SY * (1f - w / V0) : w < V1 ? Mathf.Lerp(-SZ / 2f, SZ / 2f, (w - V0) / (V1 - V0)) : SZ / 2f + drop * SY * (w - V1) / (1f - V1);
                    v.Add(At(a, b)); uv.Add(new Vector2(a, w)); k.Add(Vector2.zero);
                }
            for (int j = 0; j < NV; j++)
                for (int i = 0; i < NU; i++) { int q = j * (NU + 1) + i; t.AddRange(new[] { q, q + NU + 1, q + 1, q + 1, q + NU + 1, q + NU + 2 }); }
            mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals();
            var n = new List<Vector3>(); mesh.GetNormals(n);
            // верёвка вокруг прилавка на высоте 0.52 и поперёк верха, в середине узел
            void Rope(System.Func<float, Vector3> at, int seg, bool loop)
            {
                const int R = 6; int o = v.Count;
                for (int s = 0; s <= seg; s++)
                {
                    float f = s / (float)seg; Vector3 S3(Vector3 q) => Vector3.Scale(q, new Vector3(SX, SY, SZ));
                    var c = S3(at(f)); var d = (S3(at(Mathf.Min(1f, f + 0.004f))) - S3(at(Mathf.Max(0f, f - 0.004f)))).normalized;
                    var s1 = Vector3.Cross(d, Mathf.Abs(d.y) > 0.8f ? Vector3.right : Vector3.up).normalized; var s2 = Vector3.Cross(s1, d);
                    for (int r = 0; r <= R; r++)
                    {
                        float g = r / (float)R * Mathf.PI * 2f; var e = s1 * Mathf.Cos(g) + s2 * Mathf.Sin(g); var q = c + e * 0.011f;
                        v.Add(new Vector3(q.x / SX, q.y / SY, q.z / SZ)); n.Add(new Vector3(e.x * SX, e.y * SY, e.z * SZ).normalized); uv.Add(new Vector2(f * 6f, r / (float)R)); k.Add(Vector2.right);
                    }
                }
                for (int s = 0; s < seg; s++) for (int r = 0; r < R; r++) { int q = o + s * (R + 1) + r; t.AddRange(new[] { q, q + 1, q + R + 1, q + 1, q + R + 2, q + R + 1 }); }
            }
            float per = 2f * (SX + SZ);
            Rope(f =>
            {
                float d = f * per, x, z; const float Out = 0.034f;
                if (d < SX) { x = -SX / 2 + d; z = SZ / 2 + Out; } else if (d < SX + SZ) { x = SX / 2 + Out; z = SZ / 2 - (d - SX); }
                else if (d < 2 * SX + SZ) { x = SX / 2 - (d - SX - SZ); z = -SZ / 2 - Out; } else { x = -SX / 2 - Out; z = -SZ / 2 + (d - 2 * SX - SZ); }
                return new Vector3(x / SX, 0.52f + 0.012f * Mathf.Sin(f * 38f), z / SZ);
            }, 96, true);
            foreach (float x0 in new[] { -0.24f, 0.24f })
                Rope(f =>
                {
                    float b = Mathf.Lerp(-(SZ / 2f + 0.48f * SY), SZ / 2f + 0.48f * SY, f); var p = At(x0 * SX, b);
                    return p + (Mathf.Abs(b) < SZ / 2f ? new Vector3(0, 0.012f / SY, 0) : new Vector3(0, 0, Mathf.Sign(b) * 0.012f / SZ));
                }, 60, false);
            foreach (float s in new[] { -1f, 1f })                                // узел и два хвоста
            {
                Rope(f => new Vector3((0.05f * Mathf.Sin(f * 6.283f) * s + 0.02f * s) / SX, 0.52f + 0.03f * Mathf.Sin(f * 12.566f) / SY, (SZ / 2 + 0.055f + 0.015f * Mathf.Cos(f * 6.283f)) / SZ), 20, false);
                Rope(f => new Vector3((0.02f + 0.07f * f) * s / SX, 0.52f - 0.24f * f * f, (SZ / 2 + 0.05f) / SZ), 10, false);
            }
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetUVs(1, k); mesh.SetTriangles(t, 0);
            var box = mesh.bounds; mesh.RecalculateBounds(); box = mesh.bounds; box.Expand(new Vector3(0.1f, 0.3f, 0.25f)); mesh.bounds = box;   // рулон выше и шире полотна
            if (isNew) AssetDatabase.CreateAsset(mesh, MeshPath); else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static Material TarpMat(string name, Color col)
        {
            string path = $"{MatDir}/M_StallCover_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("Posht/Tarp");
            if (!m) { m = new Material(sh) { name = "M_StallCover_" + name }; AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", col); m.SetFloat("_Roll", 1f);
            m.SetColor("_Stripe", name switch { "Navy" => new Color(0.62f, 0.60f, 0.54f, 1f), "Rust" => new Color(0.60f, 0.52f, 0.38f, 1f), _ => new Color(0, 0, 0, 0) });
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
