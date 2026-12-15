using System.Collections.Generic;
using Posht.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Графика 15.12: гирлянды лампочек над проходами рядов — зигзагом между передними краями навесов, с провисом (низ ~2.1 м).
    /// Лампочки — материал M_PAL_BulbGlow: его свечение NightLights усиливает в сумерках (днём — едва тлеют).
    /// Раскладка рядов повторяет ChorsuGreyboxBuilder.BuildStallBlock (те же формулы). Без коллайдеров и теней.
    /// </summary>
    public static class ChorsuGarlands
    {
        static readonly (string name, Vector3 c, float sx, float sz)[] Blocks =
        {
            ("Fruits", new Vector3(75, 0, 50), 60, 50), ("Non", new Vector3(75, 0, -5), 50, 30),
            ("Dishes", new Vector3(70, 0, -55), 50, 30), ("Textiles", new Vector3(-75, 0, -5), 50, 50),
        };

        public static string Build(GameObject root)
        {
            var parent = new GameObject("Art_Garlands").transform;
            parent.SetParent(root.transform, false);
            var wireMat = AssetDatabase.LoadAssetAtPath<Material>(Art.PaletteMaterials.PathFor("Rubber"));
            var bulbMat = AssetDatabase.LoadAssetAtPath<Material>(Art.PaletteMaterials.PathFor("BulbGlow"));
            int bulbs = 0;
            foreach (var b in Blocks)
            {
                var wv = new List<Vector3>(); var wt = new List<int>();
                var bv = new List<Vector3>(); var bt = new List<int>();
                const float tableDepth = 1.1f, rowDepth = tableDepth * 2 + 0.3f, aisle = 4f, stall = 2.2f;
                float segLen = stall * 6, curb = ChorsuGreyboxBuilder.CurbHeight, top = curb + 2.17f; // передний край навеса арт-прилавка (generate_stalls_v2: 2.2 м, FZ + 0.45)
                var rows = new List<float>();
                for (float z = b.c.z - b.sz / 2 + 3f + rowDepth / 2; z + rowDepth / 2 <= b.c.z + b.sz / 2 - 3f; z += rowDepth + aisle) rows.Add(z);
                for (int r = 0; r + 1 < rows.Count; r++)
                {
                    // прилавки стоят у переднего края стола (row ± 1.25) лицом в проход, навес выступает ещё на 0.65 м
                    float zS = rows[r] + 1.25f + 0.72f, zN = rows[r + 1] - 1.25f - 0.72f;
                    for (float x = b.c.x - b.sx / 2 + 3f; x + segLen <= b.c.x + b.sx / 2 - 3f; x += segLen + 3f)
                    {
                        // точки крепления: зигзаг через проход каждые 2.2 м
                        var pts = new List<Vector3>();
                        for (int k = 0; k <= 6; k++) pts.Add(new Vector3(x + k * stall, top, k % 2 == 0 ? zS : zN));
                        for (int k = 0; k + 1 < pts.Count; k++)
                        {
                            Vector3 a = pts[k], e = pts[k + 1];
                            const int N = 10;
                            Vector3 prev = a;
                            for (int i = 1; i <= N; i++)
                            {
                                float t = i / (float)N;
                                var p = Vector3.Lerp(a, e, t) + Vector3.down * (0.22f * 4f * t * (1 - t));
                                Strip(wv, wt, prev, p, 0.012f);
                                prev = p;
                            }
                            float len = Vector3.Distance(a, e);
                            int nb = Mathf.Max(2, Mathf.RoundToInt(len / 0.45f));
                            for (int i = 1; i < nb; i++)
                            {
                                float t = i / (float)nb;
                                var p = Vector3.Lerp(a, e, t) + Vector3.down * (0.22f * 4f * t * (1 - t) + 0.05f);
                                Octa(bv, bt, p, 0.045f);
                                bulbs++;
                            }
                        }
                    }
                }
                var mesh = new Mesh { name = $"Garlands_{b.name}", indexFormat = IndexFormat.UInt32 };
                var all = new List<Vector3>(wv); all.AddRange(bv);
                mesh.SetVertices(all);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(wt, 0);
                var bt2 = new List<int>(bt.Count); foreach (var i in bt) bt2.Add(i + wv.Count);
                mesh.SetTriangles(bt2, 1);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                string path = $"Assets/_Project/Art/Generated/M_Garlands_{b.name}.asset";
                var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (old) { old.Clear(); EditorUtility.CopySerialized(mesh, old); mesh = old; }
                else AssetDatabase.CreateAsset(mesh, path);
                var go = new GameObject($"Garlands_{b.name}", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(parent, false);
                go.layer = ProjectLayers.Environment;
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { wireMat, bulbMat };
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            return $"гирлянды: {bulbs} лампочек";
        }

        // провод: два скрещённых узких квада
        static void Strip(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, float w)
        {
            var d = (b - a).normalized;
            foreach (var side in new[] { Vector3.Cross(d, Vector3.up).normalized, Vector3.up })
            {
                var o = side * (w * 0.5f);
                int i = v.Count;
                v.Add(a - o); v.Add(a + o); v.Add(b + o); v.Add(b - o);
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3, i, i + 2, i + 1, i, i + 3, i + 2 });
            }
        }

        static void Octa(List<Vector3> v, List<int> t, Vector3 c, float r)
        {
            int i = v.Count;
            v.Add(c + Vector3.up * r * 1.3f); v.Add(c + Vector3.down * r * 1.3f);
            v.Add(c + Vector3.right * r); v.Add(c + Vector3.forward * r); v.Add(c + Vector3.left * r); v.Add(c + Vector3.back * r);
            for (int k = 0; k < 4; k++)
            {
                int a = 2 + k, b = 2 + (k + 1) % 4;
                t.AddRange(new[] { i, i + b, i + a, i + 1, i + a, i + b });
            }
        }
    }
}
