using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>Парк «Анхор»: газон с травой по своему плану (край режет шейдер, как на площади), вода канала и фонтана.</summary>
    public static partial class ChorsuAtmosphereDresser
    {
        static int DressPark(Material water)
        {
            var root = GameObject.Find("[Park]");
            if (!root) return 0;
            const float size = 128f;
            var plan = Tex("T_Park_Plan", 1024, (u, v) =>
            {
                float d = ChorsuAmbientLifeBuilder.ParkLawn((u - 0.5f) * size, (v - 0.5f) * size);
                return new Color(0, 0, Mathf.Clamp01(0.5f + (d + 0.12f) / SdRange), 1);
            }, linear: true, clamp: true);
            var blades = Mat("M_GrassPark", "Grass.shader");
            blades.enableInstancing = true;
            blades.SetTexture("_Plan", plan); blades.SetFloat("_UsePlan", 1f); blades.SetFloat("_PlanSize", size);
            blades.SetVector("_PlanCenter", Posht.App.ParkLife.Origin);
            var lawn = AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/M_Lawn.mat");
            root.transform.Find("Decor/ParkLawn").GetComponent<MeshRenderer>().sharedMaterial = lawn;
            foreach (var (n, mat) in new[] { ("ParkWalk", "M_Sidewalk"), ("ParkRoad", "M_Ground_Street"), ("ParkYards", "M_Ground_Plaza"), ("ParkFar", "M_Ground_Street") })
                if (root.transform.Find("Decor/" + n) is { } g) g.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/{mat}.mat");
            var meadow = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Generated/M_GrassMeadow.asset");
            var holder = new GameObject("Grass").transform; holder.SetParent(root.transform, false);
            for (float x = -54f; x < 55f; x += Chunk)
                for (float z = -54f; z < 45f; z += Chunk)
                {
                    float best = -9f;
                    foreach (var (ox, oz) in new[] { (0f, 0f), (-1.8f, -1.8f), (1.8f, -1.8f), (-1.8f, 1.8f), (1.8f, 1.8f) }) best = Mathf.Max(best, ChorsuAmbientLifeBuilder.ParkLawn(x + ox, z + oz));
                    if (best < 0.1f) continue;
                    var go = new GameObject("GrassPatch", typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(holder, false);
                    go.transform.localPosition = new Vector3(x, 0, z);
                    go.transform.localRotation = Quaternion.Euler(0, Mathf.FloorToInt(Hash(Mathf.RoundToInt(x), Mathf.RoundToInt(z), 67) * 4f) * 90f, 0);
                    go.GetComponent<MeshFilter>().sharedMesh = meadow;
                    var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = blades; r.shadowCastingMode = ShadowCastingMode.Off;
                    var lod = go.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(0.045f, new Renderer[] { r }) }); lod.fadeMode = LODFadeMode.None;
                }

            var pool = new GameObject("Water").transform; pool.SetParent(root.transform, false);
            GameObject Mirror(string name, Mesh mesh, Material mat, Vector3 at, Vector3 scale, float yaw)
            {
                var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(pool, false); go.transform.localPosition = at; go.transform.localScale = scale; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
                return go;
            }
            var canal = Mat("M_WaterCanal", "Water.shader");                       // Анхор: зелёная медленная вода, глубже арыка
            canal.SetTexture("_Noise", water.GetTexture("_Noise"));
            canal.SetColor("_Shallow", new Color(0.13f, 0.38f, 0.34f, 0.86f)); canal.SetColor("_Deep", new Color(0.03f, 0.17f, 0.18f, 0.97f));
            canal.SetVector("_Flow", new Vector4(0.02f, 0.16f, 0f, 0f)); canal.SetFloat("_DepthMeters", 0.8f); canal.SetFloat("_WaveHeight", 0.018f);
            var strip = SaveMesh(StripMesh(9.2f, 31f, 14, 48), "Assets/_Project/Art/Generated/M_CanalStrip.asset");
            for (int i = 0; i < 4; i++) Mirror("Canal" + i, strip, canal, new Vector3(-46.5f + i * 31f, -0.5f, ChorsuAmbientLifeBuilder.CanalZ), Vector3.one, 90f);
            var disc = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Generated/M_PuddleDisc.asset");
            var basin = AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/M_WaterBasin.mat");
            Mirror("Basin", disc, basin, new Vector3(0, 0.42f, 14f), new Vector3(4.45f, 1, 4.45f), 0); Mirror("Bowl", disc, basin, new Vector3(0, 1.31f, 14f), new Vector3(1.86f, 1, 1.86f), 0);
            Jets(pool, new Vector3(0, 0, 14f), true);
            return 6;
        }

        /// <summary>Струи фонтана: столб, восемь дуг с борта к чаше и вода, стекающая с её края (шейдер Posht/WaterJet).</summary>
        static void Jets(Transform parent, Vector3 local, bool big)
        {
            var m = Mat("M_WaterJet", "WaterJet.shader");
            m.SetTexture("_Noise", AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/M_Water.mat").GetTexture("_Noise"));
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector4>(); var t = new List<int>();
            // трубка по параболе: uv.xy — вокруг и вдоль, z — длина в метрах, w — «туман» к концу
            void Arc(Vector3 a, Vector3 b, float top, float r0, float r1, float len)
            {
                const int NS = 22, NR = 8; int o = v.Count;
                Vector3 At(float s) { var p = Vector3.Lerp(a, b, s); p.y += 4f * top * s * (1f - s); return p; }
                for (int j = 0; j <= NS; j++)
                {
                    float s = j / (float)NS; var c = At(s); var d = (At(s + 0.01f) - At(s - 0.01f)).normalized;
                    var side = Vector3.Cross(d, Mathf.Abs(d.y) > 0.97f ? Vector3.right : Vector3.up).normalized; var up = Vector3.Cross(side, d);
                    for (int i = 0; i <= NR; i++) { float q = i / (float)NR * Mathf.PI * 2f; var e = side * Mathf.Cos(q) + up * Mathf.Sin(q); v.Add(c + e * Mathf.Lerp(r0, r1, s)); n.Add(e); uv.Add(new Vector4(i / (float)NR, s, len, s)); }
                }
                for (int j = 0; j < NS; j++) for (int i = 0; i < NR; i++) { int k = o + j * (NR + 1) + i; t.AddRange(new[] { k, k + 1, k + NR + 1, k + 1, k + NR + 2, k + NR + 1 }); }
            }
            Arc(new Vector3(0, 1.45f, 0), new Vector3(0.02f, 3.15f, 0), 0f, 0.045f, 0.10f, 1.7f);
            for (int i = 0; i < 10; i++) { float q = i * Mathf.PI / 5f; var d = new Vector3(Mathf.Cos(q), 0, Mathf.Sin(q)); Arc(new Vector3(0, 3.1f, 0) + d * 0.04f, d * 0.72f + Vector3.up * 1.36f, 0.42f, 0.05f, 0.10f, 2.3f); }
            for (int i = 0; i < 8; i++) { float q = (i + 0.5f) * Mathf.PI / 4f; var d = new Vector3(Mathf.Cos(q), 0, Mathf.Sin(q)); Arc(d * 2.02f + Vector3.up * 0.46f, d * 1.16f + Vector3.up * 0.44f, 1.05f, 0.026f, 0.07f, 2.4f); }
            {   // завеса с края чаши
                const int NU = 48, NV = 8; int o = v.Count;
                for (int j = 0; j <= NV; j++) for (int i = 0; i <= NU; i++)
                { float s = j / (float)NV, q = i / (float)NU * Mathf.PI * 2f; var d = new Vector3(Mathf.Cos(q), 0, Mathf.Sin(q)); v.Add(d * (0.95f + 0.12f * Mathf.Sqrt(s)) + Vector3.up * Mathf.Lerp(1.33f, 0.43f, s * s * 0.6f + s * 0.4f)); n.Add(d); uv.Add(new Vector4(i / 6f, s, 0.95f, 0.35f + s * 0.4f)); }
                for (int j = 0; j < NV; j++) for (int i = 0; i < NU; i++) { int k = o + j * (NU + 1) + i; t.AddRange(new[] { k, k + 1, k + NU + 1, k + 1, k + NU + 2, k + NU + 1 }); }
            }
            var mesh = new Mesh { name = "FountainJets" }; mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
            var go = new GameObject("Jets", typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(parent, false); go.transform.localPosition = local;
            go.GetComponent<MeshFilter>().sharedMesh = SaveMesh(mesh, "Assets/_Project/Art/Generated/M_FountainJets.asset");
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
