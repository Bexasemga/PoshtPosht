using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Posht.Core;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Контактные тени (2026-12-22): под каждым предметом, стоящим на поверхности, кладём мягкое тёмное пятно по его
    /// следу (<see cref="FootprintTracer"/>): тумба — целиком, беседка или зонт — только у столбов. Все пятна — один меш без коллайдера (<c>[ContactAO]</c>), шейдер <c>Posht/ContactAO</c>. Дополняет пробы
    /// света и SSAO: контакт колонны/прилавка/ящика с полом читается всегда, днём и ночью.
    /// Запускать ДО <c>StallChunkCombiner</c> (иначе прилавки слиты в куски по 10 м и габариты теряются).
    /// Стоящим считается предмет, под низом которого в пределах 0.2 м есть горизонтальная поверхность Environment.
    /// </summary>
    public static class ChorsuContactAO
    {
        public const string RootName = "[ContactAO]";
        const string MeshPath = "Assets/_Project/Scenes/Chorsu/ContactAO.asset";
        const string MatPath = "Assets/_Project/Art/Materials/M_ContactAO.mat";

        [MenuItem("Tools/Posht/Contact AO/Build in open scene")]
        static void Menu() { Debug.Log("[ContactAO] " + Build()); }

        /// <summary>Batch: открыть Chorsu, собрать пятна, сохранить сцену.</summary>
        public static void BuildBatch()
        {
            EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);
            Debug.Log("[ContactAO] " + Build());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
        }

        public static void Diag()
        {
            EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);
            var go = GameObject.Find(RootName);
            if (!go) { Debug.Log("[ContactAO-diag] нет объекта"); return; }
            var r = go.GetComponent<MeshRenderer>(); var mf = go.GetComponent<MeshFilter>();
            Debug.Log($"[ContactAO-diag] active={go.activeInHierarchy} layer={go.layer} enabled={r.enabled} shader={(r.sharedMaterial ? (r.sharedMaterial.shader ? r.sharedMaterial.shader.name : "null") : "nomat")} supported={(r.sharedMaterial && r.sharedMaterial.shader ? r.sharedMaterial.shader.isSupported : false)} verts={mf.sharedMesh.vertexCount} bounds={r.bounds} queue={r.sharedMaterial.renderQueue} color={r.sharedMaterial.GetColor("_Color")} pos={go.transform.position}");
            var v = mf.sharedMesh.vertices; Debug.Log($"[ContactAO-diag] v0={v[0]} v1={v[1]} ymin={System.Linq.Enumerable.Min(v, x => x.y)} ymax={System.Linq.Enumerable.Max(v, x => x.y)}");
        }

        static bool IsTree(string n) => n.Contains("Tree_") || n.Contains("Flora_") || n.Contains("Bush_");

        struct Quad { public Vector3 c; public Vector2 half; public Vector2 inner; public float a; public Vector3 ax, az; }

        /// <summary>Габарит в осях самого предмета (поворот вокруг вертикали приведён к ±45°): прилавки кольца стоят под
        /// углом, и рамка по осям мира давала тёмные углы далеко за их краем. Размер — вдоль ax/az, центр — мировой.</summary>
        static Bounds LocalBox(MeshRenderer mr, Bounds world, out Vector3 ax, out Vector3 az)
        {
            var tr = mr.transform;
            var d = Mathf.Abs(tr.right.y) < 0.5f ? tr.right : tr.forward;
            float yaw = Mathf.Atan2(-d.z, d.x) * Mathf.Rad2Deg;
            yaw -= Mathf.Round(yaw / 90f) * 90f;
            var q = Quaternion.Euler(0f, yaw, 0f);
            ax = q * Vector3.right; az = q * Vector3.forward;
            var lb = mr.localBounds;
            float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
            for (int i = 0; i < 8; i++)
            {
                var p = tr.TransformPoint(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i >> 2) * 2 - 1)));
                float x = Vector3.Dot(p, ax), z = Vector3.Dot(p, az);
                x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); z0 = Mathf.Min(z0, z); z1 = Mathf.Max(z1, z);
            }
            var c = ax * ((x0 + x1) / 2f) + az * ((z0 + z1) / 2f);
            return new Bounds(new Vector3(c.x, world.center.y, c.z), new Vector3(x1 - x0, world.size.y, z1 - z0));
        }

        /// <summary>Номер LOD по имени части модели; без LOD — 0.</summary>
        static int Lod(string n) => n.Length > 5 && n[^5..^1] == "_LOD" && char.IsDigit(n[^1]) ? n[^1] - '0' : 0;

        static Matrix4x4 NoShift(Transform t) { var m = t.localToWorldMatrix; m.SetColumn(3, new Vector4(0, 0, 0, 1)); return m; }

        /// <summary>Опора: горизонтальная поверхность сразу под низом, не он сам.</summary>
        static bool Support(MeshRenderer mr, Vector3 origin, int mask, out float y)
        {
            y = float.MinValue;
            foreach (var h in Physics.RaycastAll(origin, Vector3.down, 0.3f, mask, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(mr.transform) || mr.transform.IsChildOf(h.collider.transform)) continue;
                if (h.normal.y >= 0.9f) y = Mathf.Max(y, h.point.y);
            }
            return y > float.MinValue;
        }

        public static string Build()
        {
            var old = GameObject.Find(RootName);
            if (old) Object.DestroyImmediate(old);
            Physics.SyncTransforms();

            int mask = 1 << ProjectLayers.Environment;
            var quads = new List<Quad>();
            int seen = 0, noSupport = 0, tooBig = 0, tooSmall = 0, open = 0;
            FootprintTracer.ClearCache();
            var byDetail = new List<MeshRenderer>(Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude));
            byDetail.Sort((a, b) => Lod(a.name) != Lod(b.name) ? Lod(a.name).CompareTo(Lod(b.name)) : 0);
            var done = new HashSet<Transform>();                          // модели, у которых след уже снят с LOD0
            foreach (var mr in byDetail)
            {
                if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                if (mr.gameObject.layer != ProjectLayers.Environment) continue;
                var m = mr.sharedMaterial;
                if (!m || !m.shader || m.renderQueue >= 2450) continue;      // прозрачное, стёкла, пятна света
                var n = mr.name;
                if (n.StartsWith("Ground") || n.Contains("Floor") || n.Contains("Road") || n.Contains("Street")) continue;
                if (n.StartsWith("SM_Ball")) continue;                       // мяч катается
                if (Lod(n) > 0 && done.Contains(mr.transform.parent)) continue;
                var b = mr.bounds;
                Vector3 ax = Vector3.right, az = Vector3.forward;             // оси пятна: у повёрнутых предметов — свои
                bool post = false;
                seen++;
                if (n.Contains("Pergola_") || n.Contains("Kukeldash") || n.Contains("Mosque")) continue;
                if (n.Contains("Lamp_") || n.Contains("StreetLamp") || n.Contains("UtilityPole") || n.Contains("RoadSign") || n.Contains("Signpost"))   // столб: пятно у основания, не под плафоном
                {
                    if (!n.EndsWith("_LOD0")) continue;
                    var foot = mr.transform.position;
                    b = new Bounds(new Vector3(foot.x, b.center.y, foot.z), new Vector3(0.5f, b.size.y, 0.5f));
                    post = true;
                }
                if (IsTree(n))   // дерево стоит на стволе: пятно по стволу, а не чёрный квадрат на всю крону
                {
                    if (!n.EndsWith("_LOD0")) continue;
                    var foot = mr.transform.position;
                    b = new Bounds(new Vector3(foot.x, b.center.y, foot.z), new Vector3(0.7f, b.size.y, 0.7f));
                    post = true;
                }
                if (!post) b = LocalBox(mr, b, out ax, out az);
                if (b.size.y < 0.15f) { tooSmall++; continue; }              // плоские накладки (разметка, лужи)
                bool place = mr.transform.root.name == "[Places]";           // канат, задник, подстилки: один меш из многих предметов — только по следу
                if (!place && (b.size.x > 9f || b.size.z > 9f)) { tooBig++; continue; }  // пол, стены, купол
                if (b.size.x * b.size.z < 0.04f) { tooSmall++; continue; }
                if (Lod(n) == 0) done.Add(mr.transform.parent);

                float tall = Mathf.Clamp01(b.size.y / 1.2f), full = Mathf.Lerp(0.5f, 0.75f, tall);
                float pad = Mathf.Clamp(0.25f + 0.1f * b.size.y, 0.3f, 0.6f);
                float lift = n.Contains("Flea_") || n.Contains("Show_Hat") ? 0.032f : 0.02f;   // над складками подстилки
                bool any = false;
                void Put(Vector3 at, Vector2 half, float soft, float a)
                {
                    if (!Support(mr, new Vector3(at.x, b.min.y + 0.05f, at.z), mask, out float y)) return;
                    any = true;
                    quads.Add(new Quad { c = new Vector3(at.x, y + lift, at.z), half = half + Vector2.one * soft, inner = new Vector2(half.x / (half.x + soft), half.y / (half.y + soft)), a = a, ax = ax, az = az });
                }

                var shape = post ? null : mr.TryGetComponent<MeshFilter>(out var mf) ? mf.sharedMesh : null;
                var print = shape ? FootprintTracer.Trace(shape, Matrix4x4.Rotate(Quaternion.Inverse(Quaternion.LookRotation(az, Vector3.up))) * NoShift(mr.transform)) : null;
                if (place && !post && (print == null || print.Parts.Count is 0 or > 60)) { tooBig++; continue; }
                if (print == null || print.Parts.Count == 0 || !place && print.Parts.Count > 18)
                    Put(b.center, new Vector2(b.extents.x, b.extents.z), pad, full * (print == null ? 1f : print.Dense));
                else
                {
                    bool one = print.Parts.Count == 1;
                    if (!one) open++;
                    foreach (var part in print.Parts)
                    {
                        // у тонкой опоры и пятно узкое; соседние куски одного предмета не должны перекрываться широкими краями
                        float soft = one && part.Half.x > 0.3f && part.Half.y > 0.3f ? pad : Mathf.Min(pad, 0.16f + 1.2f * Mathf.Min(part.Half.x, part.Half.y));
                        Put(mr.transform.position + ax * part.Center.x + az * part.Center.y, part.Half, soft, full * Mathf.Lerp(0.55f, 1f, part.Weight));
                    }
                }
                if (!any) noSupport++;
            }

            // дубли: части одного предмета дают почти совпадающие пятна
            var kept = new List<Quad>();
            foreach (var q in quads)
            {
                bool dup = false;
                foreach (var k in kept)
                    if (Mathf.Abs(k.c.x - q.c.x) < 0.15f && Mathf.Abs(k.c.z - q.c.z) < 0.15f && Mathf.Abs(k.c.y - q.c.y) < 0.2f
                        && Mathf.Abs(k.half.x - q.half.x) < 0.3f && Mathf.Abs(k.half.y - q.half.y) < 0.3f) { dup = true; break; }
                if (!dup) kept.Add(q);
            }
            if (kept.Count > 12000) kept.RemoveRange(12000, kept.Count - 12000);

            var verts = new List<Vector3>(kept.Count * 4);
            var uvs = new List<Vector2>(kept.Count * 4);
            var cols = new List<Color>(kept.Count * 4);
            var tris = new List<int>(kept.Count * 6);
            foreach (var q in kept)
            {
                int i0 = verts.Count;
                verts.Add(q.c - q.ax * q.half.x - q.az * q.half.y); uvs.Add(new Vector2(-1, -1));
                verts.Add(q.c - q.ax * q.half.x + q.az * q.half.y); uvs.Add(new Vector2(-1, 1));
                verts.Add(q.c + q.ax * q.half.x + q.az * q.half.y); uvs.Add(new Vector2(1, 1));
                verts.Add(q.c + q.ax * q.half.x - q.az * q.half.y); uvs.Add(new Vector2(1, -1));
                for (int k = 0; k < 4; k++) cols.Add(new Color(q.inner.x, q.inner.y, 0, q.a));
                tris.AddRange(new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3 });
            }

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            bool isNew = !mesh;
            if (isNew) mesh = new Mesh { name = "ContactAO" };
            mesh.Clear();
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, MeshPath); else EditorUtility.SetDirty(mesh);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (!mat)
            {
                mat = new Material(Shader.Find("Posht/ContactAO")) { name = "M_ContactAO" };
                AssetDatabase.CreateAsset(mat, MatPath);
            }

            mat.shader = Shader.Find("Posht/ContactAO");
            mat.SetColor("_Color", new Color(0.07f, 0.05f, 0.04f, 1f));
            mat.SetFloat("_Strength", 1f);
            EditorUtility.SetDirty(mat);

            var go = new GameObject(RootName);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.allowOcclusionWhenDynamic = false;
            GameObjectUtility.SetStaticEditorFlags(go, 0);
            return $"пятен {kept.Count} (рассмотрено {seen}, без опоры {noSupport}, открытых на опорах {open}, крупных {tooBig}, мелких {tooSmall}, дублей {quads.Count - kept.Count})";
        }
    }
}
