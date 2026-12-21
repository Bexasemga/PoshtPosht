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

        // единичный меш: усечённая коробка, верх уже низа, провисшие складки по бокам
        static Mesh CoverMesh()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            bool isNew = !mesh;
            if (isNew) mesh = new Mesh { name = "StallCover" };
            mesh.Clear();
            var v = new List<Vector3>(); var t = new List<int>();
            const int NX = 10, NY = 6;
            var rng = new System.Random(5);
            float Fold(float a, float b) => (float)(Mathf.Sin(a * 14f + b * 3f) * 0.5 + Mathf.Sin(a * 31f - b * 5f) * 0.25) * 0.035f;
            Vector3 P(float u, float w, float side) // u вдоль стороны 0..1, w высота 0..1
            {
                float taper = Mathf.Lerp(1f, 0.82f, Mathf.SmoothStep(0, 1, w));      // сужение кверху
                float sag = 1f + Fold(u, w + side) * (1f - w * 0.5f);                // складки
                return new Vector3(u - 0.5f, w, 0f) * 1f * 0f + new Vector3((u - 0.5f) * taper * sag, w, 0.5f * taper * sag);
            }
            // четыре стороны (поворот профиля вокруг оси Y)
            for (int sd = 0; sd < 4; sd++)
            {
                int b0 = v.Count;
                for (int j = 0; j <= NY; j++)
                    for (int i = 0; i <= NX; i++)
                    {
                        var p = P(i / (float)NX, j / (float)NY, sd);
                        var q = Quaternion.Euler(0, sd * 90f, 0) * p;
                        v.Add(q);
                    }
                for (int j = 0; j < NY; j++)
                    for (int i = 0; i < NX; i++)
                    {
                        int a = b0 + j * (NX + 1) + i, b = a + 1, c = a + NX + 1, d = c + 1;
                        t.AddRange(new[] { a, c, b, b, c, d });
                    }
            }
            // крышка: слегка выпуклая
            int c0 = v.Count;
            const int TN = 8;
            for (int j = 0; j <= TN; j++)
                for (int i = 0; i <= TN; i++)
                {
                    float x = (i / (float)TN - 0.5f) * 0.82f, z = (j / (float)TN - 0.5f) * 0.82f;
                    float bump = 0.04f * (1f - (x * x + z * z) * 3f) + Fold(x * 2f, z * 2f) * 0.6f;
                    v.Add(new Vector3(x, 1f + bump, z));
                }
            for (int j = 0; j < TN; j++)
                for (int i = 0; i < TN; i++)
                {
                    int a = c0 + j * (TN + 1) + i, b = a + 1, c = a + TN + 1, d = c + 1;
                    t.AddRange(new[] { a, b, c, b, d, c });
                }
            mesh.SetVertices(v); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, MeshPath); else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static Material TarpMat(string name, Color col)
        {
            string path = $"{MatDir}/M_StallCover_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!m) { m = new Material(sh) { name = "M_StallCover_" + name }; AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", col); m.SetFloat("_Smoothness", 0.12f); m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Cull", 0f);   // двусторонний: изнутри не видно, но края складок не дырявят
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
