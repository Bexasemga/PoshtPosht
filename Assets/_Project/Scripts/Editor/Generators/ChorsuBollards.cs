using System.Collections.Generic;
using System.IO;
using Posht.App;
using Posht.Core;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Ф7.1: чугунные столбики (боларды) по краю рядов и поперёк входов в купол — машина в ряды не въезжает.
    /// Просвет между столбиками 1.4 м (видимый). Коллайдер столбика шире модели (0.36 м против 0.2 м), поэтому физический
    /// просвет 1.24 м: ишак, арава (1.2 м), тачка и люди проходят, микровэн (кузов-коллайдер 1.36 м, габарит 1.6 м) — нет.
    /// Ряды берутся по объектам <c>Rows_*/Sidewalk</c> болванки, входы купола — по <c>Portal_*_L/R</c>.
    /// На каждую линию — ОДИН меш (все столбики склеены) и один объект с BoxCollider-ами: ~5 draw calls на весь базар.
    /// Меши — <c>Art/Models/Generated/SM_Bollards_*.asset</c>, перезапуск перезаписывает их с тем же GUID.
    /// Вызывается из <see cref="ChorsuSceneGenerator.GenerateChorsu"/> до запекания NavMesh (столбики — препятствия для толпы).
    /// </summary>
    public static class ChorsuBollards
    {
        public const string MaterialPath = "Assets/_Project/Art/Materials/Palette/M_PAL_CastIron.mat";
        const float Pitch = ChorsuBollardsInfo.Pitch;       // шаг: 0.2 столбик + 1.4 просвет
        const float Size = 0.2f, Height = 0.8f, CapSize = 0.26f, CapHeight = 0.08f;
        const float ColliderSize = 0.36f, ColliderHeight = 1.0f;
        const float Inset = ChorsuBollardsInfo.Inset;        // от края тротуара рядов внутрь

        public static int Build(GameObject root)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (!mat) Debug.LogError("[ChorsuBollards] нет материала " + MaterialPath);
            var parent = new GameObject("Bollards").transform;
            parent.SetParent(root.transform, false);
            int posts = 0;

            foreach (Transform group in root.transform)
            {
                if (!group.name.StartsWith("Rows_")) continue;
                var walk = group.Find("Sidewalk");
                if (!walk) continue;
                var c = walk.position; var s = walk.lossyScale;
                float hx = s.x / 2 - Inset, hz = s.z / 2 - Inset, top = c.y + s.y / 2;
                var pts = new List<Vector3>();
                Side(pts, new Vector3(c.x - hx, top, c.z + hz), new Vector3(c.x + hx, top, c.z + hz)); // север
                Side(pts, new Vector3(c.x + hx, top, c.z - hz), new Vector3(c.x - hx, top, c.z - hz)); // юг
                Side(pts, new Vector3(c.x + hx, top, c.z + hz - Pitch), new Vector3(c.x + hx, top, c.z - hz + Pitch)); // восток (углы уже стоят)
                Side(pts, new Vector3(c.x - hx, top, c.z - hz + Pitch), new Vector3(c.x - hx, top, c.z + hz - Pitch)); // запад
                posts += Line(parent, $"Bollards_{group.name}", pts, mat);
                if (group.name == "Rows_Textiles" &&
                    (Mathf.Abs(c.x - ChorsuBollardsInfo.TextilesCenterX) > 0.01f || Mathf.Abs(c.z + hz - ChorsuBollardsInfo.TextilesNorthLineZ) > 0.01f))
                    Debug.LogError($"[ChorsuBollards] ряды тканей сдвинулись — поправь ChorsuBollardsInfo (центр x {c.x}, северная линия z {c.z + hz})");
            }

            // входы в купол: проём 8 м между пилонами портала — 4 столбика, 5 просветов по 1.44 м
            var dome = new List<Vector3>();
            var domeGroup = root.transform.Find("Dome_Chorsu");
            if (domeGroup)
                foreach (float a in new[] { 0f, 90f, 180f, 270f })
                {
                    var l = domeGroup.Find($"Portal_{a:0}_L"); var r = domeGroup.Find($"Portal_{a:0}_R");
                    if (!l || !r) continue;
                    var pl = l.position; var pr = r.position; pl.y = pr.y = 0f;
                    var right = (pr - pl).normalized;
                    var a0 = pl + right * (l.lossyScale.x / 2); var a1 = pr - right * (r.lossyScale.x / 2);
                    float span = Vector3.Distance(a0, a1);
                    const int n = 4;
                    float gap = (span - n * Size) / (n + 1);
                    for (int i = 0; i < n; i++) dome.Add(a0 + right * (gap * (i + 1) + Size * (i + 0.5f)));
                }
            posts += Line(parent, "Bollards_DomeGates", dome, mat);
            Debug.Log($"[ChorsuBollards] столбиков: {posts}");
            return posts;
        }

        /// <summary>Точки с шагом Pitch от a до b включительно (последний шаг — равномерно подогнан).</summary>
        static void Side(List<Vector3> pts, Vector3 a, Vector3 b)
        {
            float len = Vector3.Distance(a, b);
            int n = Mathf.Max(1, Mathf.RoundToInt(len / Pitch));
            for (int i = 0; i <= n; i++) pts.Add(Vector3.Lerp(a, b, i / (float)n));
        }

        static int Line(Transform parent, string name, List<Vector3> pts, Material mat)
        {
            if (pts.Count == 0) return 0;
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.layer = ProjectLayers.Environment;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);

            var v = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            foreach (var p in pts)
            {
                AddBox(v, nrm, uv, tri, p + Vector3.up * (Height / 2), new Vector3(Size, Height, Size));
                AddBox(v, nrm, uv, tri, p + Vector3.up * (Height + CapHeight / 2 - 0.02f), new Vector3(CapSize, CapHeight, CapSize));
                var col = go.AddComponent<BoxCollider>();
                col.center = p + Vector3.up * (ColliderHeight / 2);
                col.size = new Vector3(ColliderSize, ColliderHeight, ColliderSize);
            }
            var mesh = new Mesh { name = "SM_" + name, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(nrm); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            go.GetComponent<MeshFilter>().sharedMesh = Save(mesh, $"{ChorsuSceneGenerator.GeneratedModels}/SM_{name}.asset");
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // тонкие и низкие — тень почти не видна, а проход теней дорогой
            return pts.Count;
        }

        /// <summary>Коробка без нижней грани (5 граней, 10 треугольников).</summary>
        static void AddBox(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 c, Vector3 size)
        {
            var h = size / 2;
            void Face(Vector3 normal, Vector3 u, Vector3 w)
            {
                int i = v.Count;
                var center = c + Vector3.Scale(normal, h);
                var du = Vector3.Scale(u, h); var dw = Vector3.Scale(w, h);
                v.Add(center - du - dw); v.Add(center - du + dw); v.Add(center + du + dw); v.Add(center + du - dw);
                for (int k = 0; k < 4; k++) { n.Add(normal); uv.Add(new Vector2(0.5f, 0.5f)); }
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            Face(Vector3.up, Vector3.right, Vector3.forward);
            Face(Vector3.forward, Vector3.left, Vector3.up);
            Face(Vector3.back, Vector3.right, Vector3.up);
            Face(Vector3.right, Vector3.forward, Vector3.up);
            Face(Vector3.left, Vector3.back, Vector3.up);
        }

        static Mesh Save(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!existing) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = Path.GetFileNameWithoutExtension(path);
            EditorUtility.SetDirty(existing);
            return existing;
        }
    }
}
